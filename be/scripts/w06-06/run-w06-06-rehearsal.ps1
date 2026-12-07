# MealTrace — W06-06 Three-Year Performance, Vietnamese PDF & Backup/Restore Engineering Rehearsal
# ENGINEERING REHEARSAL ONLY — NEVER RUN AGAINST DEV / STAGING / PRODUCTION / GOLDEN.
# Spins up a completely isolated ephemeral PostgreSQL 18 cluster on 127.0.0.1:<random-port>.
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string]$PostgresBin,
    [string]$RepoRoot = (Resolve-Path (Join-Path (Split-Path -Parent $MyInvocation.MyCommand.Path) '../../..')).Path,
    [string]$ArtifactDir = (Join-Path ([IO.Path]::GetTempPath()) ("mealtrace-w06-06-rehearsal-" + (Get-Date -Format 'yyyyMMdd-HHmmss'))),
    [int]$WarmupCount = 3,
    [int]$MeasuredCount = 30
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Net.Http
Add-Type -AssemblyName System.Drawing

function Normalize-DirectoryPath {
    param([Parameter(Mandatory)][string]$PathValue)
    if ([string]::IsNullOrWhiteSpace($PathValue)) {
        throw "Path cannot be null or whitespace."
    }
    if ($PathValue.StartsWith('\\')) {
        throw "Refusing UNC or device path: '$PathValue'."
    }
    $full = [IO.Path]::GetFullPath($PathValue)
    $root = [IO.Path]::GetPathRoot($full)
    if ($full.Length -gt $root.Length) {
        $full = $full.TrimEnd('\', '/')
    }
    return $full
}

function Test-HasReparsePointInPath {
    param([Parameter(Mandatory)][string]$FullPath)
    $root = [IO.Path]::GetPathRoot($FullPath)
    $rel = $FullPath.Substring($root.Length).Trim('\', '/')
    if ([string]::IsNullOrEmpty($rel)) { return $false }
    $cur = $root.TrimEnd('\', '/')
    foreach ($seg in ($rel -split '[\\/]+')) {
        if ([string]::IsNullOrEmpty($seg)) { continue }
        $cur = "$cur\$seg"
        if (Test-Path -LiteralPath $cur) {
            $attrs = [IO.File]::GetAttributes($cur)
            if (($attrs -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
                return $true
            }
        }
    }
    return $false
}

function Test-SubtreeHasReparsePoint {
    param([Parameter(Mandatory)][string]$DirectoryPath)
    if (-not (Test-Path -LiteralPath $DirectoryPath)) { return $false }
    if (Test-HasReparsePointInPath -FullPath $DirectoryPath) { return $true }
    $items = Get-ChildItem -LiteralPath $DirectoryPath -Recurse -Force -ErrorAction Stop
    foreach ($item in $items) {
        if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
            return $true
        }
    }
    return $false
}

function Test-IsSameOrDescendantPath {
    param([string]$Candidate, [string]$Base)
    $c = $Candidate.TrimEnd('\', '/')
    $b = $Base.TrimEnd('\', '/')
    if ([string]::Equals($c, $b, [StringComparison]::OrdinalIgnoreCase)) { return $true }
    return $c.StartsWith($b + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)
}

function Initialize-RunOwnedArtifactDir {
    param([string]$RawArtifactDir, [string]$NormalizedRepoRoot)
    $norm = Normalize-DirectoryPath -PathValue $RawArtifactDir
    $fsRoot = [IO.Path]::GetPathRoot($norm).TrimEnd('\', '/')
    if ([string]::Equals($norm.TrimEnd('\', '/'), $fsRoot, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Refusing ArtifactDir at filesystem root: '$norm'."
    }
    if ((Test-IsSameOrDescendantPath -Candidate $norm -Base $NormalizedRepoRoot) -or
        (Test-IsSameOrDescendantPath -Candidate $NormalizedRepoRoot -Base $norm)) {
        throw "Refusing ArtifactDir overlapping repository/worktree '$NormalizedRepoRoot': '$norm'."
    }
    $protectedRoots = @(
        (Normalize-DirectoryPath ([IO.Path]::GetTempPath())),
        $(if ($env:SystemRoot) { Normalize-DirectoryPath $env:SystemRoot } else { $null }),
        $(if ($env:USERPROFILE) { Normalize-DirectoryPath $env:USERPROFILE } else { $null }),
        $(if ($env:ProgramFiles) { Normalize-DirectoryPath $env:ProgramFiles } else { $null })
    ) | Where-Object { $_ }
    foreach ($pr in $protectedRoots) {
        if ([string]::Equals($norm, $pr, [StringComparison]::OrdinalIgnoreCase)) {
            throw "Refusing ArtifactDir at protected system/temp root: '$norm'."
        }
    }
    if (Test-Path -LiteralPath $norm) {
        throw "ArtifactDir already exists ('$norm'). A fresh dedicated non-existent directory is required for every run; aborting without modifying existing files."
    }
    $parent = Split-Path -Parent $norm
    if ([string]::IsNullOrWhiteSpace($parent)) {
        throw "Refusing ArtifactDir without a valid parent directory: '$norm'."
    }
    if (Test-HasReparsePointInPath -FullPath $parent) {
        throw "Refusing ArtifactDir with symlink/junction/reparse-point in ancestor path: '$parent'."
    }
    if (-not (Test-Path -LiteralPath $parent -PathType Container)) {
        New-Item -ItemType Directory -Path $parent -ErrorAction Stop | Out-Null
    }
    if (Test-HasReparsePointInPath -FullPath $parent) {
        throw "Refusing ArtifactDir with symlink/junction/reparse-point in parent path: '$parent'."
    }
    New-Item -ItemType Directory -Path $norm -ErrorAction Stop | Out-Null
    if (Test-HasReparsePointInPath -FullPath $norm) {
        throw "Created ArtifactDir resolved through an unexpected reparse point: '$norm'."
    }
    $runId = [Guid]::NewGuid().ToString('N')
    $markerPath = Join-Path $norm '.w06-06-run-owner.json'
    $markerObj = [ordered]@{
        schemaVersion = 'w06-06-run-owner-v1'
        runId         = $runId
        pid           = $PID
        createdAtUtc  = (Get-Date).ToUniversalTime().ToString('O')
        rootPath      = $norm
    }
    $markerJson = $markerObj | ConvertTo-Json -Depth 4
    $fs = [IO.File]::Open($markerPath, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
    try {
        $bytes = (New-Object System.Text.UTF8Encoding($false)).GetBytes($markerJson)
        $fs.Write($bytes, 0, $bytes.Length)
    }
    finally { $fs.Dispose() }
    return @{ Path = $norm; RunId = $runId; MarkerPath = $markerPath }
}

function Assert-RunOwnedChildPath {
    param(
        [Parameter(Mandatory)][string]$TargetPath,
        [Parameter(Mandatory)][string]$OwnedRoot,
        [Parameter(Mandatory)][string]$ExpectedRunId,
        [switch]$MustNotExist,
        [switch]$MustExist,
        [switch]$CheckSubtreeReparsePoints
    )
    $normRoot = Normalize-DirectoryPath -PathValue $OwnedRoot
    $normTarget = Normalize-DirectoryPath -PathValue $TargetPath
    if ([string]::Equals($normTarget, $normRoot, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Refusing operation directly on ArtifactDir root '$normRoot'."
    }
    if (-not $normTarget.StartsWith($normRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Refusing path outside run-owned ArtifactDir '$normRoot': '$normTarget'."
    }
    $markerPath = Join-Path $normRoot '.w06-06-run-owner.json'
    if (-not (Test-Path -LiteralPath $markerPath -PathType Leaf)) {
        throw "Missing run-ownership marker at '$markerPath'; aborting."
    }
    if (Test-HasReparsePointInPath -FullPath $markerPath) {
        throw "Ownership marker path contains a reparse point: '$markerPath'; aborting."
    }
    $marker = Get-Content -LiteralPath $markerPath -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($marker.runId -ne $ExpectedRunId -or -not [string]::Equals($marker.rootPath, $normRoot, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Run-ownership marker mismatch at '$markerPath'; aborting."
    }
    if (Test-HasReparsePointInPath -FullPath $normTarget) {
        throw "Refusing target path with symlink/junction/reparse-point: '$normTarget'."
    }
    if ($MustNotExist -and (Test-Path -LiteralPath $normTarget)) {
        throw "Target path already exists and will not be overwritten: '$normTarget'."
    }
    if ($MustExist -and -not (Test-Path -LiteralPath $normTarget)) {
        throw "Expected run-owned target path does not exist: '$normTarget'."
    }
    if ($CheckSubtreeReparsePoints -and (Test-Path -LiteralPath $normTarget -PathType Container)) {
        if (Test-SubtreeHasReparsePoint -DirectoryPath $normTarget) {
            throw "Refusing recursive operation on directory containing symlink/junction/reparse-point: '$normTarget'."
        }
    }
    return $normTarget
}

function Get-PgClusterStatus {
    param([string]$PgCtlExe, [string]$PgDataDir)
    $prevEap = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $out = & $PgCtlExe -D $PgDataDir status 2>&1
        $code = $LASTEXITCODE
        return @{ ExitCode = $code; Output = (($out | ForEach-Object { "$_" }) -join "`n").Trim() }
    }
    finally {
        $ErrorActionPreference = $prevEap
    }
}

function Stop-RunOwnedPgCluster {
    param([string]$PgCtlExe, [string]$PgDataDir, [string]$OwnedRoot, [string]$ExpectedRunId)
    if (-not (Test-Path -LiteralPath $PgDataDir)) {
        return @{ WasRunning = $false; Stopped = $true; Message = 'PGDATA directory not present.' }
    }
    Assert-RunOwnedChildPath -TargetPath $PgDataDir -OwnedRoot $OwnedRoot -ExpectedRunId $ExpectedRunId -MustExist | Out-Null
    $stBefore = Get-PgClusterStatus -PgCtlExe $PgCtlExe -PgDataDir $PgDataDir
    $pidFile = Join-Path $PgDataDir 'postmaster.pid'
    if ($stBefore.ExitCode -eq 3 -and -not (Test-Path -LiteralPath $pidFile)) {
        return @{ WasRunning = $false; Stopped = $true; Message = 'Cluster already stopped.' }
    }
    if ($stBefore.ExitCode -eq 4 -and -not (Test-Path -LiteralPath $pidFile)) {
        return @{ WasRunning = $false; Stopped = $true; Message = 'PGDATA not initialized to a runnable cluster.' }
    }
    $prevEap = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $stopOut = & $PgCtlExe -D $PgDataDir -m fast -w -t 30 stop 2>&1
        $stopCode = $LASTEXITCODE
    }
    finally {
        $ErrorActionPreference = $prevEap
    }
    $stAfter = Get-PgClusterStatus -PgCtlExe $PgCtlExe -PgDataDir $PgDataDir
    if ($stopCode -ne 0 -or $stAfter.ExitCode -ne 3) {
        $stopText = (($stopOut | ForEach-Object { "$_" }) -join "`n").Trim()
        throw "Failed to stop run-owned PostgreSQL cluster at '$PgDataDir' (stopExit=$stopCode, postStatusExit=$($stAfter.ExitCode)). stopOut=[$stopText] postStatus=[$($stAfter.Output)]"
    }
    return @{ WasRunning = $true; Stopped = $true; Message = 'Cluster stopped and verified via pg_ctl status (exit 3).' }
}

$RepoRoot = Normalize-DirectoryPath -PathValue ((Resolve-Path -LiteralPath $RepoRoot).Path)
$artifactCtx = Initialize-RunOwnedArtifactDir -RawArtifactDir $ArtifactDir -NormalizedRepoRoot $RepoRoot
$ArtifactDir = $artifactCtx.Path
$runId = $artifactCtx.RunId
$tmpSqlDir = Join-Path $ArtifactDir 'tmp-sql'
Assert-RunOwnedChildPath -TargetPath $tmpSqlDir -OwnedRoot $ArtifactDir -ExpectedRunId $runId -MustNotExist | Out-Null
New-Item -ItemType Directory -Path $tmpSqlDir -ErrorAction Stop | Out-Null

$pg = @{}
foreach ($name in 'initdb', 'pg_ctl', 'psql', 'pg_dump', 'pg_restore', 'createdb', 'dropdb') {
    $pg[$name] = (Get-Command (Join-Path $PostgresBin $name) -CommandType Application).Source
}

function Invoke-Checked {
    param([string]$Program, [string[]]$Arguments)
    & $Program @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "$([IO.Path]::GetFileName($Program)) exited with code $LASTEXITCODE."
    }
}

function Invoke-Psql {
    param([string]$Conn, [string]$Sql)
    $tmp = Join-Path $tmpSqlDir ("mt-psql-" + [Guid]::NewGuid().ToString('N') + '.sql')
    try {
        [IO.File]::WriteAllText($tmp, $Sql, (New-Object System.Text.UTF8Encoding($false)))
        $out = & $pg.psql -X -w -At -v ON_ERROR_STOP=1 --dbname $Conn -f $tmp
        if ($LASTEXITCODE -ne 0) {
            throw "psql failed with exit code $LASTEXITCODE."
        }
        return $out
    }
    finally {
        if (Test-Path -LiteralPath $tmp) {
            Assert-RunOwnedChildPath -TargetPath $tmp -OwnedRoot $ArtifactDir -ExpectedRunId $runId -MustExist | Out-Null
            Remove-Item -LiteralPath $tmp -ErrorAction Stop
        }
    }
}

function Get-FreeTcpPort {
    $listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
    $listener.Start()
    try { return $listener.LocalEndpoint.Port }
    finally { $listener.Stop() }
}

function New-IdentityV3PasswordHash {
    param([string]$Password)
    $salt = New-Object byte[] 16
    $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    try { $rng.GetBytes($salt) } finally { $rng.Dispose() }
    $iter = 100000
    $kdf = New-Object System.Security.Cryptography.Rfc2898DeriveBytes($Password, $salt, $iter, [System.Security.Cryptography.HashAlgorithmName]::SHA512)
    try { $subkey = $kdf.GetBytes(32) } finally { $kdf.Dispose() }

    $out = New-Object byte[] (13 + $salt.Length + $subkey.Length)
    $out[0] = 0x01 # Identity v3 format marker
    # PRF = HMACSHA512 (2) big-endian
    $out[1] = 0; $out[2] = 0; $out[3] = 0; $out[4] = 2
    # iterCount big-endian
    $out[5] = [byte](($iter -shr 24) -band 0xFF)
    $out[6] = [byte](($iter -shr 16) -band 0xFF)
    $out[7] = [byte](($iter -shr 8)  -band 0xFF)
    $out[8] = [byte]($iter -band 0xFF)
    # saltLength (16) big-endian
    $out[9] = 0; $out[10] = 0; $out[11] = 0; $out[12] = 16
    [Array]::Copy($salt, 0, $out, 13, 16)
    [Array]::Copy($subkey, 0, $out, 29, 32)
    return [Convert]::ToBase64String($out)
}

function New-SyntheticFoodJpegBytes {
    param([string]$Label, [int]$SeedVariant = 1)
    $bmp = New-Object System.Drawing.Bitmap(320, 240)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    try {
        $bg = [System.Drawing.Color]::FromArgb(255, 248, 240 - (($SeedVariant * 7) % 30), 220)
        $g.Clear($bg)
        $plateBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::White)
        $g.FillEllipse($plateBrush, 50, 25, 220, 190)
        $foodBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 230, 140 + (($SeedVariant * 15) % 60), 40))
        $g.FillEllipse($foodBrush, 95, 65, 130, 110)
        $herbBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::ForestGreen)
        $g.FillEllipse($herbBrush, 135, 95, 45, 35)
        $font = New-Object System.Drawing.Font('Arial', 10, [System.Drawing.FontStyle]::Bold)
        $textBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::Black)
        $g.DrawString("SYNTHETIC FOOD ONLY #$SeedVariant", $font, $textBrush, 45, 5)
        $g.DrawString($Label, $font, $textBrush, 45, 218)
        $plateBrush.Dispose(); $foodBrush.Dispose(); $herbBrush.Dispose(); $font.Dispose(); $textBrush.Dispose()
        $ms = New-Object System.IO.MemoryStream
        try {
            $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Jpeg)
            return $ms.ToArray()
        }
        finally { $ms.Dispose() }
    }
    finally {
        $g.Dispose()
        $bmp.Dispose()
    }
}

function Get-Sha256Hex {
    param([byte[]]$Bytes)
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try { return ([BitConverter]::ToString($sha.ComputeHash($Bytes)) -replace '-', '').ToLowerInvariant() }
    finally { $sha.Dispose() }
}

function Get-Percentile {
    param([double[]]$SortedValues, [double]$Percentile)
    if ($SortedValues.Count -eq 0) { return 0.0 }
    $idx = [int][Math]::Ceiling(($Percentile / 100.0) * $SortedValues.Count) - 1
    if ($idx -lt 0) { $idx = 0 }
    if ($idx -ge $SortedValues.Count) { $idx = $SortedValues.Count - 1 }
    return [Math]::Round($SortedValues[$idx], 3)
}

function Read-BoundedLogTask {
    param(
        $Task,
        [int]$TimeoutMs = 3000,
        [string]$StreamName = 'stream'
    )
    if ($null -eq $Task) {
        return @{ Completed = $true; Text = ''; Error = $null }
    }
    try {
        $completed = $Task.Wait($TimeoutMs)
        if (-not $completed) {
            return @{
                Completed = $false
                Text      = "[W06-06 LOG READER TIMED OUT after ${TimeoutMs}ms for $StreamName]"
                Error     = "Log reader for $StreamName did not complete within ${TimeoutMs}ms."
            }
        }
        if ($Task.Status -eq [System.Threading.Tasks.TaskStatus]::RanToCompletion) {
            return @{ Completed = $true; Text = $Task.Result; Error = $null }
        }
        if ($Task.IsFaulted -and $null -ne $Task.Exception) {
            $msg = $Task.Exception.GetBaseException().Message
            return @{ Completed = $false; Text = "[W06-06 LOG READER FAULTED for ${StreamName}: $msg]"; Error = "Log reader for $StreamName faulted: $msg" }
        }
        return @{ Completed = $false; Text = "[W06-06 LOG READER STATUS $($Task.Status) for $StreamName]"; Error = "Log reader for $StreamName ended with status $($Task.Status)." }
    }
    catch {
        $msg = $_.Exception.Message
        return @{ Completed = $false; Text = "[W06-06 LOG READER EXCEPTION for ${StreamName}: $msg]"; Error = "Log reader for $StreamName threw: $msg" }
    }
}

function Stop-ApiHost {
    param(
        $Handle,
        [int]$ExitTimeoutMs = 10000,
        [int]$LogTimeoutMs = 3000
    )
    if ($null -eq $Handle) { return $null }
    $proc = $Handle.Process
    $pidLabel = if ($Handle.ContainsKey('Pid') -and $null -ne $Handle.Pid) { $Handle.Pid } else { 'unknown' }
    $stopErrors = New-Object System.Collections.Generic.List[string]
    $exited = $false
    $exitCode = $null
    try {
        if ($null -ne $proc) {
            $proc.Refresh()
            if (-not $proc.HasExited) {
                try {
                    $proc.Kill()
                }
                catch {
                    $killErr = $_.Exception.Message
                    try { $proc.Refresh() } catch { }
                    if (-not $proc.HasExited) {
                        $stopErrors.Add("Kill() failed for owned API PID ${pidLabel}: $killErr") | Out-Null
                    }
                }
                $waitOk = $false
                try {
                    $waitOk = $proc.WaitForExit($ExitTimeoutMs)
                }
                catch {
                    $stopErrors.Add("WaitForExit(${ExitTimeoutMs}ms) threw for owned API PID ${pidLabel}: $($_.Exception.Message)") | Out-Null
                }
                try { $proc.Refresh() } catch { }
                if (-not $waitOk -or -not $proc.HasExited) {
                    $stopErrors.Add("Owned API process (PID $pidLabel) did not exit within ${ExitTimeoutMs}ms (WaitForExit=$waitOk, HasExited=$($proc.HasExited)).") | Out-Null
                }
                else {
                    $exited = $true
                    try { $exitCode = $proc.ExitCode } catch { }
                }
            }
            else {
                $exited = $true
                try { $exitCode = $proc.ExitCode } catch { }
            }
        }
        else {
            $exited = $true
        }

        $outRes = Read-BoundedLogTask -Task $Handle.OutTask -TimeoutMs $LogTimeoutMs -StreamName 'stdout'
        $errRes = Read-BoundedLogTask -Task $Handle.ErrTask -TimeoutMs $LogTimeoutMs -StreamName 'stderr'
        if (-not [string]::IsNullOrWhiteSpace($Handle.StdoutLog)) {
            try { Set-Content -LiteralPath $Handle.StdoutLog -Value $outRes.Text -Encoding UTF8 -ErrorAction Stop }
            catch { $stopErrors.Add("Failed writing stdout log '$($Handle.StdoutLog)': $($_.Exception.Message)") | Out-Null }
        }
        if (-not [string]::IsNullOrWhiteSpace($Handle.StderrLog)) {
            try { Set-Content -LiteralPath $Handle.StderrLog -Value $errRes.Text -Encoding UTF8 -ErrorAction Stop }
            catch { $stopErrors.Add("Failed writing stderr log '$($Handle.StderrLog)': $($_.Exception.Message)") | Out-Null }
        }
        if ($null -ne $outRes.Error) { $stopErrors.Add($outRes.Error) | Out-Null }
        if ($null -ne $errRes.Error) { $stopErrors.Add($errRes.Error) | Out-Null }
    }
    finally {
        if ($null -ne $proc) {
            try { $proc.Dispose() } catch { $stopErrors.Add("Process.Dispose() failed for PID ${pidLabel}: $($_.Exception.Message)") | Out-Null }
        }
    }

    if ($stopErrors.Count -gt 0) {
        throw "API process cleanup failed (PID $pidLabel): $($stopErrors -join '; ')"
    }
    return @{ Pid = $pidLabel; Exited = $exited; ExitCode = $exitCode }
}

function Start-ApiHost {
    param(
        [string]$ApiDll,
        [int]$ApiPort,
        [string]$DbConn,
        [string]$JwtKey,
        [string]$PhotoRoot,
        [string]$StdoutLog,
        [string]$StderrLog,
        [int]$StartupAttempts = 60,
        [int]$PollIntervalMs = 500,
        [int]$ExitTimeoutMs = 10000,
        [int]$LogTimeoutMs = 3000
    )
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = 'dotnet'
    $psi.Arguments = "`"$ApiDll`""
    $psi.WorkingDirectory = (Split-Path -Parent $ApiDll)
    $psi.UseShellExecute = $false
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.EnvironmentVariables['ASPNETCORE_ENVIRONMENT'] = 'Testing'
    $psi.EnvironmentVariables['ASPNETCORE_URLS'] = "http://127.0.0.1:$ApiPort"
    $psi.EnvironmentVariables['ConnectionStrings__MealTrace'] = $DbConn
    $psi.EnvironmentVariables['Jwt__Key'] = $JwtKey
    $psi.EnvironmentVariables['Jwt__Issuer'] = 'MealTrace.W0606.Rehearsal'
    $psi.EnvironmentVariables['Jwt__Audience'] = 'MealTrace.W0606.Rehearsal'
    $psi.EnvironmentVariables['PhotoStorage__RootPath'] = $PhotoRoot

    $proc = New-Object System.Diagnostics.Process
    $proc.StartInfo = $psi
    $started = $false
    try {
        $started = $proc.Start()
    }
    catch {
        try { $proc.Dispose() } catch { }
        throw "Failed to launch MealTrace.Api process on port ${ApiPort}: $($_.Exception.Message)"
    }
    if (-not $started) {
        try { $proc.Dispose() } catch { }
        throw "Process.Start() returned false for MealTrace.Api on port $ApiPort."
    }

    $handle = @{
        Process   = $proc
        Pid       = $proc.Id
        OutTask   = $null
        ErrTask   = $null
        StdoutLog = $StdoutLog
        StderrLog = $StderrLog
    }

    $startupFailure = $null
    $http = $null
    try {
        $handle.OutTask = $proc.StandardOutput.ReadToEndAsync()
        $handle.ErrTask = $proc.StandardError.ReadToEndAsync()

        $http = New-Object System.Net.Http.HttpClient
        $http.Timeout = [TimeSpan]::FromSeconds(5)
        $ready = $false
        for ($i = 0; $i -lt $StartupAttempts; $i++) {
            $proc.Refresh()
            if ($proc.HasExited) { break }
            try {
                $resp = $http.GetAsync("http://127.0.0.1:$ApiPort/api/health").GetAwaiter().GetResult()
                try {
                    if ($resp.StatusCode -eq [System.Net.HttpStatusCode]::OK) {
                        $ready = $true
                        break
                    }
                }
                finally {
                    $resp.Dispose()
                }
            }
            catch { }
            Start-Sleep -Milliseconds $PollIntervalMs
        }
        if (-not $ready) {
            $exitNote = if ($proc.HasExited) { "process exited early with code $($proc.ExitCode)" } else { "health endpoint not ready after $StartupAttempts attempts" }
            $startupFailure = "MealTrace.Api (PID $($handle.Pid)) failed to start on port $ApiPort ($exitNote). See $StderrLog / $StdoutLog."
        }
    }
    catch {
        $startupFailure = "MealTrace.Api (PID $($handle.Pid)) startup exception on port ${ApiPort}: $($_.Exception.Message)"
    }
    finally {
        if ($null -ne $http) {
            try { $http.Dispose() } catch { }
        }
    }

    if ($null -ne $startupFailure) {
        $cleanupFailure = $null
        try {
            Stop-ApiHost -Handle $handle -ExitTimeoutMs $ExitTimeoutMs -LogTimeoutMs $LogTimeoutMs | Out-Null
        }
        catch {
            $cleanupFailure = $_.Exception.Message
        }
        if ($null -ne $cleanupFailure) {
            throw "$startupFailure | Startup cleanup failure: $cleanupFailure"
        }
        throw $startupFailure
    }

    return $handle
}

function Invoke-ApiLogin {
    param([System.Net.Http.HttpClient]$Client, [string]$BaseUrl, [string]$Email, [string]$Password)
    $body = (@{ identifier = $Email; password = $Password } | ConvertTo-Json -Compress)
    $content = New-Object System.Net.Http.StringContent($body, [Text.Encoding]::UTF8, 'application/json')
    $resp = $Client.PostAsync("$BaseUrl/api/auth/login", $content).GetAwaiter().GetResult()
    $text = $resp.Content.ReadAsStringAsync().GetAwaiter().GetResult()
    if ([int]$resp.StatusCode -ne 200) {
        throw "Login failed for $Email : HTTP $([int]$resp.StatusCode) $text"
    }
    $tok = ($text | ConvertFrom-Json).accessToken
    if ([string]::IsNullOrWhiteSpace($tok)) {
        throw "Login returned empty accessToken for $Email : $text"
    }
    return $tok
}

function Invoke-TimedRequest {
    param(
        [System.Net.Http.HttpClient]$Client,
        [string]$Method,
        [string]$Url,
        [string]$Token,
        [string]$JsonBody = $null
    )
    $req = New-Object System.Net.Http.HttpRequestMessage($Method, $Url)
    if ($Token) {
        $req.Headers.Authorization = New-Object System.Net.Http.Headers.AuthenticationHeaderValue('Bearer', $Token)
    }
    if (-not [string]::IsNullOrEmpty($JsonBody)) {
        $req.Content = New-Object System.Net.Http.StringContent($JsonBody, [Text.Encoding]::UTF8, 'application/json')
    }
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $resp = $Client.SendAsync($req).GetAwaiter().GetResult()
    $bytes = $resp.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult()
    $sw.Stop()
    $result = [ordered]@{
        statusCode = [int]$resp.StatusCode
        durationMs = [Math]::Round($sw.Elapsed.TotalMilliseconds, 3)
        bodyBytes  = $bytes.Length
        bodyText   = if ($bytes.Length -lt 4096) { [Text.Encoding]::UTF8.GetString($bytes) } else { $null }
    }
    $resp.Dispose()
    $req.Dispose()
    return $result
}

function Compute-Stats {
    param([object[]]$Samples, [int]$ExpectedStatus, [double]$TargetMs)
    $durations = @($Samples | ForEach-Object { [double]$_.durationMs } | Sort-Object)
    $failures = @($Samples | Where-Object { $_.statusCode -ne $ExpectedStatus })
    $statusCounts = @{}
    foreach ($s in $Samples) {
        $k = "$($s.statusCode)"
        if (-not $statusCounts.ContainsKey($k)) { $statusCounts[$k] = 0 }
        $statusCounts[$k]++
    }
    $p50 = Get-Percentile $durations 50
    $p95 = Get-Percentile $durations 95
    $max = [Math]::Round($durations[-1], 3)
    $min = [Math]::Round($durations[0], 3)
    $avg = [Math]::Round((($durations | Measure-Object -Average).Average), 3)
    return [ordered]@{
        expectedStatus = $ExpectedStatus
        targetMs       = $TargetMs
        count          = $Samples.Count
        failureCount   = $failures.Count
        statusCounts   = $statusCounts
        minMs          = $min
        avgMs          = $avg
        p50Ms          = $p50
        p95Ms          = $p95
        maxMs          = $max
        passP95        = ($failures.Count -eq 0 -and $p95 -le $TargetMs)
        passMax        = ($failures.Count -eq 0 -and $max -le $TargetMs)
        samples        = $Samples
    }
}

$gitSha = (& git -C $RepoRoot rev-parse HEAD).Trim()
$pgData = Join-Path $ArtifactDir 'pgdata'
$photosPrimary = Join-Path $ArtifactDir 'photos-primary'
$photosRestored = Join-Path $ArtifactDir 'photos-restored'
Assert-RunOwnedChildPath -TargetPath $pgData -OwnedRoot $ArtifactDir -ExpectedRunId $runId -MustNotExist | Out-Null
Assert-RunOwnedChildPath -TargetPath $photosPrimary -OwnedRoot $ArtifactDir -ExpectedRunId $runId -MustNotExist | Out-Null
Assert-RunOwnedChildPath -TargetPath $photosRestored -OwnedRoot $ArtifactDir -ExpectedRunId $runId -MustNotExist | Out-Null
New-Item -ItemType Directory -Path $photosPrimary -ErrorAction Stop | Out-Null

$pgPort = Get-FreeTcpPort
$pgUser = 'mealtrace_w0606'
$pgPass = [Guid]::NewGuid().ToString('N') + 'A1!'
$jwtBytes = New-Object byte[] 48
$rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
try { $rng.GetBytes($jwtBytes) } finally { $rng.Dispose() }
$jwtKey = [Convert]::ToBase64String($jwtBytes)
$rehearsalPassword = 'Reh!' + [Guid]::NewGuid().ToString('N').Substring(0, 16) + '9z'
$passwordHash = New-IdentityV3PasswordHash -Password $rehearsalPassword
$grantExpires = (Get-Date).AddDays(30).ToString('yyyy-MM-dd')

$env:PGPASSWORD = $pgPass
$env:PGOPTIONS = '-c timezone=UTC'
$env:PGCLIENTENCODING = 'UTF8'
$pgDataInitialized = $false
$apiHandle = $null
$restoreApiHandle = $null
$primaryError = $null
$cleanupErrors = New-Object System.Collections.Generic.List[string]
$restoreLog = New-Object System.Collections.Generic.List[string]

function Log-Restore {
    param([string]$Message)
    $line = "[$(Get-Date -Format 'yyyy-MM-ddTHH:mm:ssK')] $Message"
    Write-Host $line
    $restoreLog.Add($line) | Out-Null
}

try {
    Write-Host "=== [1/7] Starting ephemeral PostgreSQL 18 cluster on 127.0.0.1:$pgPort ==="
    $pwFile = Join-Path $ArtifactDir 'initdb-pw.tmp'
    Assert-RunOwnedChildPath -TargetPath $pwFile -OwnedRoot $ArtifactDir -ExpectedRunId $runId -MustNotExist | Out-Null
    try {
        Set-Content -LiteralPath $pwFile -Value $pgPass -Encoding Ascii -NoNewline
        $pgDataInitialized = $true
        Invoke-Checked $pg.initdb @('-D', $pgData, '-U', $pgUser, '-A', 'scram-sha-256', "--pwfile=$pwFile", '--encoding=UTF8', '--locale=C')
    }
    finally {
        if (Test-Path -LiteralPath $pwFile) {
            Assert-RunOwnedChildPath -TargetPath $pwFile -OwnedRoot $ArtifactDir -ExpectedRunId $runId -MustExist | Out-Null
            Remove-Item -LiteralPath $pwFile -ErrorAction Stop
        }
    }
    Invoke-Checked $pg.pg_ctl @('-D', $pgData, '-l', (Join-Path $ArtifactDir 'postgres.log'), '-o', "-h 127.0.0.1 -p $pgPort", '-w', 'start')
    $stCheck = Get-PgClusterStatus -PgCtlExe $pg.pg_ctl -PgDataDir $pgData
    if ($stCheck.ExitCode -ne 0) {
        throw "PostgreSQL cluster status check failed after start (exit=$($stCheck.ExitCode)): $($stCheck.Output)"
    }

    $pgConnAdmin = "host=127.0.0.1 hostaddr=127.0.0.1 port=$pgPort dbname=postgres user=$pgUser"
    $pgConnPerf  = "host=127.0.0.1 hostaddr=127.0.0.1 port=$pgPort dbname=mealtrace_perf_3y user=$pgUser"
    $pgVersion = (Invoke-Psql $pgConnAdmin 'SHOW server_version;').Trim()
    Write-Host "PostgreSQL server_version: $pgVersion"
    Invoke-Psql $pgConnAdmin 'CREATE DATABASE mealtrace_perf_3y;' | Out-Null
    Invoke-Psql $pgConnAdmin "COMMENT ON DATABASE mealtrace_perf_3y IS 'mealtrace:w06-06:rehearsal:sentinel=$runId';" | Out-Null

    Write-Host "=== [2/7] Building Release binary and applying 31 EF Core migrations ==="
    $apiProj = Join-Path $RepoRoot 'be/src/MealTrace.Api/MealTrace.Api.csproj'
    $infraProj = Join-Path $RepoRoot 'be/src/MealTrace.Infrastructure/MealTrace.Infrastructure.csproj'
    Invoke-Checked dotnet @('build', $apiProj, '-c', 'Release', '-m:1')
    $apiDll = Join-Path $RepoRoot 'be/src/MealTrace.Api/bin/Release/net8.0/MealTrace.Api.dll'

    $npgsqlPerf = "Host=127.0.0.1;Port=$pgPort;Database=mealtrace_perf_3y;Username=$pgUser;Password=$pgPass;Ssl Mode=Disable"
    $env:ConnectionStrings__MealTrace = $npgsqlPerf
    $env:Jwt__Key = $jwtKey
    $env:Jwt__Issuer = 'MealTrace.W0606.Rehearsal'
    $env:Jwt__Audience = 'MealTrace.W0606.Rehearsal'
    $env:ASPNETCORE_ENVIRONMENT = 'Testing'

    Push-Location $RepoRoot
    try {
        Invoke-Checked dotnet @('ef', 'migrations', 'has-pending-model-changes', '--project', $infraProj, '--startup-project', $apiProj, '--configuration', 'Release', '--no-build')
        Invoke-Checked dotnet @('ef', 'database', 'update', '--project', $infraProj, '--startup-project', $apiProj, '--configuration', 'Release', '--no-build')
    }
    finally { Pop-Location }

    $migrationCount = [int](Invoke-Psql $pgConnPerf 'SELECT count(*) FROM "__EFMigrationsHistory";').Trim()
    if ($migrationCount -ne 31) { throw "Expected 31 migrations, found $migrationCount." }
    Write-Host "Applied migrations verified: $migrationCount"

    Write-Host "=== [3/7] Seeding 3-year synthetic dataset (2024-2025, 2025-2026, 2026-2027) ==="
    $seedSql = Join-Path $RepoRoot 'be/scripts/w06-06/seed-3year-dataset.sql'
    $swSeed = [System.Diagnostics.Stopwatch]::StartNew()
    Invoke-Checked $pg.psql @('-X', '-w', '-v', 'ON_ERROR_STOP=1', '-v', "password_hash=$passwordHash", '-v', "grant_expires=$grantExpires", '-v', "run_sentinel=$runId", '--dbname', $pgConnPerf, '-f', $seedSql)
    $swSeed.Stop()
    Write-Host "Seed completed in $([Math]::Round($swSeed.Elapsed.TotalSeconds, 2)) s"

    Write-Host "=== [4/7] Booting isolated MealTrace.Api & creating genuine approved report, recomputation & private photos ==="
    $apiPort = Get-FreeTcpPort
    $baseUrl = "http://127.0.0.1:$apiPort"
    $apiHandle = Start-ApiHost -ApiDll $apiDll -ApiPort $apiPort -DbConn $npgsqlPerf -JwtKey $jwtKey -PhotoRoot $photosPrimary `
        -StdoutLog (Join-Path $ArtifactDir 'api-primary-stdout.log') -StderrLog (Join-Path $ArtifactDir 'api-primary-stderr.log')

    $client = New-Object System.Net.Http.HttpClient
    $client.Timeout = [TimeSpan]::FromSeconds(60)
    $tokAdmin     = Invoke-ApiLogin $client $baseUrl 'admin.a@rehearsal.mealtrace.local' $rehearsalPassword
    $tokTeacher   = Invoke-ApiLogin $client $baseUrl 'teacher.a@rehearsal.mealtrace.local' $rehearsalPassword
    $tokKitchen   = Invoke-ApiLogin $client $baseUrl 'kitchen.k@rehearsal.mealtrace.local' $rehearsalPassword
    $tokParentA   = Invoke-ApiLogin $client $baseUrl 'parent.a@rehearsal.mealtrace.local' $rehearsalPassword
    $tokParentX   = Invoke-ApiLogin $client $baseUrl 'parent.x@rehearsal.mealtrace.local' $rehearsalPassword
    $tokInspector = Invoke-ApiLogin $client $baseUrl 'inspector.i@rehearsal.mealtrace.local' $rehearsalPassword

    # Look up deterministic IDs from DB
    $classAId = (Invoke-Psql $pgConnPerf "SELECT md5('mt3y:class:2026-2027:1')::uuid;").Trim()
    $childCAId = (Invoke-Psql $pgConnPerf "SELECT md5('mt3y:student:1')::uuid;").Trim()
    $inspectorUserId = (Invoke-Psql $pgConnPerf "SELECT md5('mt3y:user:inspector')::uuid;").Trim()
    $sampleMealDayId = (Invoke-Psql $pgConnPerf 'SELECT "Id" FROM "MealDays" WHERE "Date" = DATE ''2026-10-01'' AND "MealType" = ''Lunch'';').Trim()

    # Upload 6 synthetic food-only photos via real API
    $servingRows = @(Invoke-Psql $pgConnPerf @"
        SELECT s."Id", sv."Id", md."Date", c."Name"
        FROM "Servings" s
        JOIN "ServingVersions" sv ON sv."ServingId" = s."Id" AND sv."Version" = 1
        JOIN "MealDays" md ON md."Id" = s."MealDayId"
        JOIN "Classes" c ON c."Id" = s."ClassId"
        WHERE c."Id" = '$classAId' AND md."MealType" = 'Lunch' AND md."Date" >= DATE '2026-10-01'
        ORDER BY md."Date"
        LIMIT 6;
"@) | Where-Object { $_ -ne '' }
    $uploadedPhotos = @()
    $idx = 0
    foreach ($row in $servingRows) {
        $idx++
        $parts = $row.Split('|')
        $srvId = $parts[0]
        $srvVerId = $parts[1]
        $mDate = $parts[2]
        $jpegBytes = New-SyntheticFoodJpegBytes -Label "MealTrace $mDate" -SeedVariant $idx
        $jpegSha = Get-Sha256Hex $jpegBytes
        $clientPhotoId = [Guid]::NewGuid().ToString()
        $capturedAt = "${mDate}T11:30:00+07:00"
        $metaJson = (@{
            clientPhotoId    = $clientPhotoId
            servingVersionId = $srvVerId
            capturedAt       = $capturedAt
            sha256           = $jpegSha
            contentType      = 'image/jpeg'
        } | ConvertTo-Json -Compress)

        $mp = New-Object System.Net.Http.MultipartFormDataContent
        $fileContent = New-Object System.Net.Http.ByteArrayContent(,$jpegBytes)
        $fileContent.Headers.ContentType = [System.Net.Http.Headers.MediaTypeHeaderValue]::Parse('image/jpeg')
        $mp.Add($fileContent, 'file', "synthetic-dish-$idx.jpg")
        $mp.Add((New-Object System.Net.Http.StringContent($metaJson, [Text.Encoding]::UTF8, 'application/json')), 'metadata')

        $req = New-Object System.Net.Http.HttpRequestMessage('POST', "$baseUrl/api/kitchen/servings/$srvId/photos")
        $req.Headers.Authorization = New-Object System.Net.Http.Headers.AuthenticationHeaderValue('Bearer', $tokKitchen)
        $req.Content = $mp
        $resp = $client.SendAsync($req).GetAwaiter().GetResult()
        $respText = $resp.Content.ReadAsStringAsync().GetAwaiter().GetResult()
        if ([int]$resp.StatusCode -ne 201) {
            $wwwAuth = $resp.Headers.WwwAuthenticate.ToString()
            throw "Photo upload #$idx failed: HTTP $([int]$resp.StatusCode) WWW-Authenticate=[$wwwAuth] Body=[$respText]"
        }
        $pObj = $respText | ConvertFrom-Json
        $uploadedPhotos += [ordered]@{ index = $idx; photoId = $pObj.id; servingId = $srvId; date = $mDate }
        $resp.Dispose(); $req.Dispose(); $mp.Dispose()
    }

    # Approve photos #1, #4, #5, #6; Reject #2; Leave #3 PENDING
    foreach ($p in $uploadedPhotos) {
        if ($p.index -in @(1, 4, 5, 6)) {
            $revBody = (@{ decision = 'approve'; expectedVersion = 1; reason = 'Ảnh món ăn rõ nét, không có khuôn mặt trẻ' } | ConvertTo-Json -Compress)
            $r = Invoke-TimedRequest $client 'POST' "$baseUrl/api/admin/photos/$($p.photoId)/review" $tokAdmin $revBody
            if ($r.statusCode -ne 200) { throw "Photo approve #$($p.index) failed: HTTP $($r.statusCode) $($r.bodyText)" }
        }
        elseif ($p.index -eq 2) {
            $revBody = (@{ decision = 'reject'; expectedVersion = 1; reason = 'Ảnh bị mờ, cần chụp lại' } | ConvertTo-Json -Compress)
            $r = Invoke-TimedRequest $client 'POST' "$baseUrl/api/admin/photos/$($p.photoId)/review" $tokAdmin $revBody
            if ($r.statusCode -ne 200) { throw "Photo reject #2 failed: HTTP $($r.statusCode) $($r.bodyText)" }
        }
    }
    $approvedPhotoId = $uploadedPhotos[0].photoId
    $rejectedPhotoId = $uploadedPhotos[1].photoId
    $pendingPhotoId  = $uploadedPhotos[2].photoId

    # Capture pre-backup SHA-256 of approved photo bytes via real Parent PA endpoint
    $reqPhoto = New-Object System.Net.Http.HttpRequestMessage('GET', "$baseUrl/api/parent/students/$childCAId/photos/$approvedPhotoId/content")
    $reqPhoto.Headers.Authorization = New-Object System.Net.Http.Headers.AuthenticationHeaderValue('Bearer', $tokParentA)
    $respPhoto = $client.SendAsync($reqPhoto).GetAwaiter().GetResult()
    if ([int]$respPhoto.StatusCode -ne 200) { throw "Pre-backup Parent PA photo read failed: HTTP $([int]$respPhoto.StatusCode)" }
    $preBackupPhotoBytes = $respPhoto.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult()
    $preBackupPhotoSha = Get-Sha256Hex $preBackupPhotoBytes
    $respPhoto.Dispose(); $reqPhoto.Dispose()
    Write-Host "Approved photo $approvedPhotoId pre-backup SHA-256: $preBackupPhotoSha ($($preBackupPhotoBytes.Length) bytes)"

    # Create & Approve Vietnamese Monthly Report R1 (2026-10-01 .. 2026-10-31, Lớp Mầm 1, all 3 meals)
    $draftReqBody = (@{
        periodStart     = '2026-10-01'
        periodEnd       = '2026-10-31'
        classIds        = @($classAId)
        mealTypes       = @('Breakfast', 'Lunch', 'Snack')
        clientRequestId = [Guid]::NewGuid().ToString()
    } | ConvertTo-Json -Compress)
    $rDraft = Invoke-TimedRequest $client 'POST' "$baseUrl/api/admin/reports/drafts" $tokAdmin $draftReqBody
    if ($rDraft.statusCode -ne 201) { throw "Create R1 draft failed: HTTP $($rDraft.statusCode) $($rDraft.bodyText)" }
    # Read full draft via GET since bodyText may be null if > 4KB
    $reqDraftFull = New-Object System.Net.Http.HttpRequestMessage('POST', "$baseUrl/api/admin/reports/drafts")
    # Actually get Location or re-read via list — let's parse Id from DB for exact draft
    $r1Info = (Invoke-Psql $pgConnPerf 'SELECT r."Id", v."Version", v."InputsHash" FROM "MonthlyReports" r JOIN "MonthlyReportDraftVersions" v ON v."MonthlyReportId" = r."Id" ORDER BY r."CreatedAt" DESC LIMIT 1;').Trim().Split('|')
    $r1Id = $r1Info[0]; $r1Version = [int]$r1Info[1]; $r1InputsHash = $r1Info[2]

    $approveBody = (@{
        expectedVersion = $r1Version
        inputsHash      = $r1InputsHash
        reason          = 'Phê duyệt báo cáo dinh dưỡng tháng 10/2026 — Lớp Mầm 1 (thử nghiệm W06-06)'
    } | ConvertTo-Json -Compress)
    $rApprove = Invoke-TimedRequest $client 'POST' "$baseUrl/api/admin/reports/$r1Id/approve" $tokAdmin $approveBody
    if ($rApprove.statusCode -ne 200) { throw "Approve R1 failed: HTTP $($rApprove.statusCode) $($rApprove.bodyText)" }
    $r1ApprovedHash = (Invoke-Psql $pgConnPerf "SELECT `"ApprovedHash`" FROM `"MonthlyReportApprovals`" WHERE `"MonthlyReportId`" = '$r1Id';").Trim()
    Write-Host "Approved Vietnamese report R1=$r1Id ApprovedHash=$r1ApprovedHash"

    # Grant Inspector I scope on R1 and verify SupplierContact redaction + security headers
    $scopeBody = (@{ userId = $inspectorUserId; classId = $classAId; fromDate = '2026-10-01'; throughDate = '2026-10-31' } | ConvertTo-Json -Compress)
    $rScope = Invoke-TimedRequest $client 'POST' "$baseUrl/api/admin/reports/$r1Id/inspector-scopes" $tokAdmin $scopeBody
    if ($rScope.statusCode -ne 201) { throw "Grant Inspector scope failed: HTTP $($rScope.statusCode) $($rScope.bodyText)" }

    $reqInsp = New-Object System.Net.Http.HttpRequestMessage('GET', "$baseUrl/api/reports/$r1Id")
    $reqInsp.Headers.Authorization = New-Object System.Net.Http.Headers.AuthenticationHeaderValue('Bearer', $tokInspector)
    $respInsp = $client.SendAsync($reqInsp).GetAwaiter().GetResult()
    $inspBody = $respInsp.Content.ReadAsStringAsync().GetAwaiter().GetResult()
    $inspCacheControl = ($respInsp.Headers.CacheControl.ToString())
    $inspNoSniff = ($respInsp.Headers.GetValues('X-Content-Type-Options') -join ',')
    if ([int]$respInsp.StatusCode -ne 200) { throw "Inspector read failed: HTTP $([int]$respInsp.StatusCode)" }
    if ($inspBody -match 'secret-ncc') { throw "SECURITY DEFECT: SupplierContact leaked in Inspector response!" }
    $respInsp.Dispose(); $reqInsp.Dispose()

    # Export As-Approved Vietnamese PDF & CSV
    $pdfAsApprovedPath = Join-Path $ArtifactDir 'sample-vn-as-approved.pdf'
    $csvAsApprovedPath = Join-Path $ArtifactDir 'sample-vn-as-approved.csv'
    foreach ($pair in @(
        @{ url = "$baseUrl/api/reports/$r1Id/pdf?view=as-approved"; out = $pdfAsApprovedPath },
        @{ url = "$baseUrl/api/reports/$r1Id/csv?view=as-approved"; out = $csvAsApprovedPath }
    )) {
        $rq = New-Object System.Net.Http.HttpRequestMessage('GET', $pair.url)
        $rq.Headers.Authorization = New-Object System.Net.Http.Headers.AuthenticationHeaderValue('Bearer', $tokAdmin)
        $rs = $client.SendAsync($rq).GetAwaiter().GetResult()
        if ([int]$rs.StatusCode -ne 200) { throw "Export $($pair.url) failed: HTTP $([int]$rs.StatusCode)" }
        [IO.File]::WriteAllBytes($pair.out, $rs.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult())
        $rs.Dispose(); $rq.Dispose()
    }
    $preBackupCsvSha = Get-Sha256Hex ([IO.File]::ReadAllBytes($csvAsApprovedPath))
    $pdfAsApprovedSha = Get-Sha256Hex ([IO.File]::ReadAllBytes($pdfAsApprovedPath))

    # Post-approval nutrient correction (Trứng gà ta tươi: 156 -> 166 kcal/100g) & Supplier 1 v3 name revision -> Recompute artifact A1
    $postCorrectionSql = @"
INSERT INTO "IngredientVersions" (
    "Id", "IngredientId", "Version", "EnergyKcalPer100G", "ProteinGPer100G",
    "FatGPer100G", "CarbGPer100G", "PricePerKg", "EdibleFraction", "GramsPerMl",
    "EffectiveFrom", "EffectiveTo", "RecordedAt", "RecordedByUserId", "Source", "SourceRef", "SupersedesId"
) VALUES (
    md5('mt3y:ingv3:1')::uuid, md5('mt3y:ing:1')::uuid, 3,
    166.000, 12.700, 10.600, 1.100, 60000.00, 0.8900, NULL,
    TIMESTAMPTZ '2025-09-01 00:00:00+00', NULL, NOW(),
    md5('mt3y:user:kitchen')::uuid, 'SYNTHETIC-REHEARSAL', 'SYNTHETIC-3Y-VDD-V3', md5('mt3y:ingv2:1')::uuid
);
INSERT INTO "SupplierRevisions" (
    "Id", "SupplierId", "Version", "Name", "Contact", "Reference", "Reason", "PriorVersionId", "RecordedAt", "RecordedByUserId"
) VALUES (
    md5('mt3y:supv3:1')::uuid, md5('mt3y:sup:1')::uuid, 3,
    'HTX Nông sản Hữu cơ Đà Lạt (Cập nhật giấy phép 2026)', 'secret-ncc01@rehearsal.local / 0909-111-001', 'NCC-DL-01-V3',
    'Cập nhật tên pháp lý theo giấy chứng nhận ATTP mới', md5('mt3y:supv2:1')::uuid, NOW(), md5('mt3y:user:kitchen')::uuid
);
"@
    Invoke-Psql $pgConnPerf $postCorrectionSql | Out-Null
    Start-Sleep -Milliseconds 1500
    $knownAtUtc = (Get-Date).ToUniversalTime().ToString('O')
    $recompBody = (@{
        expectedVersion = $r1Version
        approvedHash    = $r1ApprovedHash
        validAt         = '2026-10-31T23:59:59+07:00'
        knownAt         = $knownAtUtc
        reason          = 'Tính lại đối chiếu sau cập nhật dinh dưỡng trứng gà và tên pháp lý nhà cung cấp'
    } | ConvertTo-Json -Compress)
    $rRecomp = Invoke-TimedRequest $client 'POST' "$baseUrl/api/admin/reports/$r1Id/recomputations" $tokAdmin $recompBody
    if ($rRecomp.statusCode -ne 201) { throw "Recompute R1 failed: HTTP $($rRecomp.statusCode) $($rRecomp.bodyText)" }
    $a1Id = (Invoke-Psql $pgConnPerf "SELECT `"Id`" FROM `"MonthlyReportRecomputations`" WHERE `"MonthlyReportId`" = '$r1Id' ORDER BY `"RecomputedAt`" DESC LIMIT 1;").Trim()
    Write-Host "Recomputed artifact A1=$a1Id created"

    $pdfRecomputedPath = Join-Path $ArtifactDir 'sample-vn-recomputed.pdf'
    $rqRec = New-Object System.Net.Http.HttpRequestMessage('GET', "$baseUrl/api/reports/$r1Id/pdf?view=recomputed&artifactId=$a1Id")
    $rqRec.Headers.Authorization = New-Object System.Net.Http.Headers.AuthenticationHeaderValue('Bearer', $tokAdmin)
    $rsRec = $client.SendAsync($rqRec).GetAwaiter().GetResult()
    if ([int]$rsRec.StatusCode -ne 200) { throw "Recomputed PDF export failed: HTTP $([int]$rsRec.StatusCode)" }
    [IO.File]::WriteAllBytes($pdfRecomputedPath, $rsRec.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult())
    $rsRec.Dispose(); $rqRec.Dispose()
    $pdfRecomputedSha = Get-Sha256Hex ([IO.File]::ReadAllBytes($pdfRecomputedPath))

    # Capture table row counts & save clean baseline dump BEFORE Benchmark C writes
    Write-Host "=== [5/7] Recording dataset-3y-manifest.json and clean baseline dump ==="
    $baselineDumpPath = Join-Path $ArtifactDir 'perf-3y-baseline.dump'
    Invoke-Checked $pg.pg_dump @('--format=custom', '--no-owner', '--no-password', '--dbname', $pgConnPerf, '--file', $baselineDumpPath)

    $countTables = @(
        'AcademicYears','AspNetUsers','Classes','Students','Enrollments','ParentStudents','InspectorGrants',
        'Ingredients','IngredientVersions','Recipes','RecipeVersions','RecipeIngredients',
        'Suppliers','SupplierRevisions','IngredientSourceEntries','IngredientSourceEntryVersions',
        'MealDays','Menus','MenuVersions','MenuItems','MenuTransitions',
        'PortionSettlements','SettlementAcknowledgements','MealAbsences','MealRegistrations','MealCalendarAudits',
        'PortionAmendments','PortionAmendmentResolutions',
        'Servings','ServingVersions','ServedDishes','IngredientUses','SourceAllocations',
        'ServingPhotos','ServingPhotoReviews',
        'MonthlyReports','MonthlyReportDraftVersions','MonthlyReportApprovals','MonthlyReportRecomputations','MonthlyReportInspectorScopes'
    )
    $rowCounts = [ordered]@{}
    $totalRows = 0L
    foreach ($t in $countTables) {
        $c = [long](Invoke-Psql $pgConnPerf "SELECT count(*) FROM `"$t`";").Trim()
        $rowCounts[$t] = $c
        $totalRows += $c
    }
    $dbSizeBytes = [long](Invoke-Psql $pgConnPerf "SELECT pg_database_size('mealtrace_perf_3y');").Trim()
    $csInfo = Get-CimInstance Win32_ComputerSystem
    $cpuInfo = Get-CimInstance Win32_Processor
    $osInfo = Get-CimInstance Win32_OperatingSystem
    $dotnetVer = (& dotnet --version).Trim()

    $datasetManifest = [ordered]@{
        schemaVersion       = 'w06-06-rehearsal-v1'
        formalBm04Status    = 'NOT_RUN (ENGINEERING REHEARSAL ONLY)'
        generatedAtUtc      = (Get-Date).ToUniversalTime().ToString('O')
        baselineSha         = $gitSha
        environment         = [ordered]@{
            os              = "$($osInfo.Caption) $($osInfo.Version)"
            cpu             = "$($cpuInfo.Name.Trim()) ($($cpuInfo.NumberOfCores) cores / $($cpuInfo.NumberOfLogicalProcessors) logical)"
            ramGb           = [Math]::Round($csInfo.TotalPhysicalMemory / 1GB, 2)
            dotnetSdk       = $dotnetVer
            postgresVersion = $pgVersion
            isolationMode   = 'Ephemeral local initdb PostgreSQL 18 cluster on 127.0.0.1 random port (zero shared DB access)'
            migrationsCount = $migrationCount
        }
        generationParams    = [ordered]@{
            academicYears         = @('2024-2025', '2025-2026', '2026-2027')
            classesPerYear        = 10
            activeStudentsPerYear = 300
            distinctStudents      = 500
            schoolDaysPerYear     = 200
            mealsPerDay           = 3
            dishesPerServing      = 2
            usesPerDish           = 2
            allocationsPerUse     = 2
            concurrency           = 1
            warmupRequests        = $WarmupCount
            measuredRequests      = $MeasuredCount
        }
        databaseSizeBytes   = $dbSizeBytes
        totalCountedRows    = $totalRows
        tableRowCounts      = $rowCounts
        keyArtifacts        = [ordered]@{
            approvedReportId      = $r1Id
            approvedHash          = $r1ApprovedHash
            recomputedArtifactId  = $a1Id
            inspectorRedactedOk   = $true
            inspectorCacheControl = $inspCacheControl
            inspectorNoSniff      = $inspNoSniff
            pdfAsApprovedBytes    = (Get-Item $pdfAsApprovedPath).Length
            pdfAsApprovedSha256   = $pdfAsApprovedSha
            pdfRecomputedBytes    = (Get-Item $pdfRecomputedPath).Length
            pdfRecomputedSha256   = $pdfRecomputedSha
            approvedPhotoId       = $approvedPhotoId
            approvedPhotoSha256   = $preBackupPhotoSha
        }
    }
    $datasetManifest | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $ArtifactDir 'dataset-3y-manifest.json') -Encoding UTF8

    Write-Host "=== [6/7] Executing NFR-06 Performance Benchmark (Warmup=$WarmupCount, Measured=$MeasuredCount, Concurrency=1) ==="
    # Benchmark A: Class Register Read-only (GET /api/classes/{classAId}/students) <= 5000 ms
    $benchAWarmup = @()
    for ($i = 1; $i -le $WarmupCount; $i++) {
        $benchAWarmup += Invoke-TimedRequest $client 'GET' "$baseUrl/api/classes/$classAId/students" $tokTeacher
    }
    $benchASamples = @()
    for ($i = 1; $i -le $MeasuredCount; $i++) {
        $benchASamples += Invoke-TimedRequest $client 'GET' "$baseUrl/api/classes/$classAId/students" $tokTeacher
    }
    $statsA = Compute-Stats $benchASamples 200 5000.0
    Write-Host "Benchmark A (GET /api/classes/{id}/students): p50=$($statsA.p50Ms)ms p95=$($statsA.p95Ms)ms max=$($statsA.maxMs)ms failures=$($statsA.failureCount)"

    # Benchmark A2: Daily Meal Register Read-only (GET /api/meal-days/{dayId}/portions) <= 5000 ms
    $benchA2Warmup = @()
    for ($i = 1; $i -le $WarmupCount; $i++) {
        $benchA2Warmup += Invoke-TimedRequest $client 'GET' "$baseUrl/api/meal-days/$sampleMealDayId/portions" $tokTeacher
    }
    $benchA2Samples = @()
    for ($i = 1; $i -le $MeasuredCount; $i++) {
        $benchA2Samples += Invoke-TimedRequest $client 'GET' "$baseUrl/api/meal-days/$sampleMealDayId/portions" $tokTeacher
    }
    $statsA2 = Compute-Stats $benchA2Samples 200 5000.0
    Write-Host "Benchmark A2 (GET /api/meal-days/{id}/portions): p50=$($statsA2.p50Ms)ms p95=$($statsA2.p95Ms)ms max=$($statsA2.maxMs)ms failures=$($statsA2.failureCount)"

    # Benchmark B: Monthly Report Preview Read-only (POST /api/report-drafts/preview, 1 full month) <= 10000 ms
    $previewBody = (@{
        periodStart = '2026-09-01'
        periodEnd   = '2026-09-30'
        classIds    = @($classAId)
        mealTypes   = @('Breakfast', 'Lunch', 'Snack')
    } | ConvertTo-Json -Compress)
    $benchBWarmup = @()
    for ($i = 1; $i -le $WarmupCount; $i++) {
        $benchBWarmup += Invoke-TimedRequest $client 'POST' "$baseUrl/api/report-drafts/preview" $tokAdmin $previewBody
    }
    $benchBSamples = @()
    for ($i = 1; $i -le $MeasuredCount; $i++) {
        $benchBSamples += Invoke-TimedRequest $client 'POST' "$baseUrl/api/report-drafts/preview" $tokAdmin $previewBody
    }
    $statsB = Compute-Stats $benchBSamples 200 10000.0
    Write-Host "Benchmark B (POST /api/report-drafts/preview): p50=$($statsB.p50Ms)ms p95=$($statsB.p95Ms)ms max=$($statsB.maxMs)ms failures=$($statsB.failureCount)"

    # Benchmark C: Monthly Report Draft Create Write (POST /api/admin/reports/drafts, 201 Created, unique clientRequestId, disjoint 1-month scopes) <= 10000 ms
    # Build 33 disjoint (month, classId) scopes from actual 3-year dataset (3 warmup + 30 measured)
    $disjointScopesRaw = @(Invoke-Psql $pgConnPerf @"
        WITH months AS (
            SELECT DISTINCT
                "SchoolYear",
                date_trunc('month', "Date")::date AS m_start,
                (date_trunc('month', "Date") + INTERVAL '1 month - 1 day')::date AS m_end
            FROM "MealDays"
            WHERE NOT ("SchoolYear" = '2026-2027' AND extract(month FROM "Date") = 10)
        )
        SELECT m.m_start, m.m_end, c."Id"
        FROM months m
        JOIN "Classes" c ON c."SchoolYear" = m."SchoolYear"
        WHERE c."Name" <> 'Lớp Mầm 1'
        ORDER BY m.m_start, c."Name"
        LIMIT $($WarmupCount + $MeasuredCount);
"@) | Where-Object { $_ -ne '' }
    if ($disjointScopesRaw.Count -lt ($WarmupCount + $MeasuredCount)) {
        throw "Insufficient disjoint scopes for Benchmark C: got $($disjointScopesRaw.Count)."
    }

    $monthlyReportsBeforeC = [long](Invoke-Psql $pgConnPerf 'SELECT count(*) FROM "MonthlyReports";').Trim()
    $benchCWarmup = @()
    for ($i = 0; $i -lt $WarmupCount; $i++) {
        $sp = $disjointScopesRaw[$i].Split('|')
        $cBody = (@{
            periodStart = $sp[0]; periodEnd = $sp[1]; classIds = @($sp[2]); mealTypes = @('Breakfast', 'Lunch', 'Snack'); clientRequestId = [Guid]::NewGuid().ToString()
        } | ConvertTo-Json -Compress)
        $benchCWarmup += Invoke-TimedRequest $client 'POST' "$baseUrl/api/admin/reports/drafts" $tokAdmin $cBody
    }
    $benchCSamples = @()
    for ($i = $WarmupCount; $i -lt ($WarmupCount + $MeasuredCount); $i++) {
        $sp = $disjointScopesRaw[$i].Split('|')
        $reqUuid = [Guid]::NewGuid().ToString()
        $cBody = (@{
            periodStart = $sp[0]; periodEnd = $sp[1]; classIds = @($sp[2]); mealTypes = @('Breakfast', 'Lunch', 'Snack'); clientRequestId = $reqUuid
        } | ConvertTo-Json -Compress)
        $r = Invoke-TimedRequest $client 'POST' "$baseUrl/api/admin/reports/drafts" $tokAdmin $cBody
        $r['scope'] = "$($sp[0])..$($sp[1])/$($sp[2])"
        $r['clientRequestId'] = $reqUuid
        $benchCSamples += $r
    }
    $monthlyReportsAfterC = [long](Invoke-Psql $pgConnPerf 'SELECT count(*) FROM "MonthlyReports";').Trim()
    $statsC = Compute-Stats $benchCSamples 201 10000.0
    Write-Host "Benchmark C (POST /api/admin/reports/drafts): p50=$($statsC.p50Ms)ms p95=$($statsC.p95Ms)ms max=$($statsC.maxMs)ms failures=$($statsC.failureCount) rowGrowth=$($monthlyReportsAfterC - $monthlyReportsBeforeC)"

    $benchmarkReport = [ordered]@{
        schemaVersion    = 'w06-06-benchmark-v1'
        statusNotice     = 'ENGINEERING REHEARSAL ONLY — Proposed 30-request/p95 methodology still requires reviewer sign-off.'
        executedAtUtc    = (Get-Date).ToUniversalTime().ToString('O')
        baselineSha      = $gitSha
        methodology      = [ordered]@{
            concurrency         = 1
            warmupRequests      = $WarmupCount
            measuredRequests    = $MeasuredCount
            retriesAllowed      = 0
            writeStrategy       = 'Unique clientRequestId UUID per request across disjoint non-overlapping 1-month class scopes'
            monthlyReportsDelta = ($monthlyReportsAfterC - $monthlyReportsBeforeC)
        }
        environment      = $datasetManifest.environment
        datasetSummary   = [ordered]@{
            totalCountedRows  = $totalRows
            databaseSizeBytes = $dbSizeBytes
        }
        benchmarks       = [ordered]@{
            A_ClassRegisterReadOnly       = [ordered]@{ endpoint = "GET /api/classes/$classAId/students"; role = 'Teacher'; mode = 'READ_ONLY'; warmup = $benchAWarmup; measured = $statsA }
            A2_MealDayPortionsReadOnly    = [ordered]@{ endpoint = "GET /api/meal-days/$sampleMealDayId/portions"; role = 'Teacher'; mode = 'READ_ONLY'; warmup = $benchA2Warmup; measured = $statsA2 }
            B_MonthlyReportPreviewReadOnly = [ordered]@{ endpoint = 'POST /api/report-drafts/preview'; role = 'Admin'; mode = 'READ_ONLY'; scope = '2026-09-01..2026-09-30/ClassA'; warmup = $benchBWarmup; measured = $statsB }
            C_MonthlyReportDraftWrite     = [ordered]@{ endpoint = 'POST /api/admin/reports/drafts'; role = 'Admin'; mode = 'WRITE_UNIQUE_CLIENT_REQUEST_ID'; warmup = $benchCWarmup; measured = $statsC }
        }
    }
    $benchmarkReport | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $ArtifactDir 'w06-06-benchmark.json') -Encoding UTF8

    Write-Host "=== [7/7] Executing Consistent Quiesced Backup & Restore Rehearsal ==="
    Log-Restore "Step 1: Stopping primary MealTrace.Api host to establish write-quiesced recovery point."
    $stopPrimaryInfo = Stop-ApiHost $apiHandle
    $apiHandle = $null
    Log-Restore "Primary API host (PID $($stopPrimaryInfo.Pid)) stopped cleanly (Exited=$($stopPrimaryInfo.Exited), zero active writers)."

    $backupDump = Join-Path $ArtifactDir 'rehearsal-backup.dump'
    $backupPhotosZip = Join-Path $ArtifactDir 'rehearsal-photos-backup.zip'
    Assert-RunOwnedChildPath -TargetPath $backupDump -OwnedRoot $ArtifactDir -ExpectedRunId $runId -MustNotExist | Out-Null
    Assert-RunOwnedChildPath -TargetPath $backupPhotosZip -OwnedRoot $ArtifactDir -ExpectedRunId $runId -MustNotExist | Out-Null
    Assert-RunOwnedChildPath -TargetPath $photosPrimary -OwnedRoot $ArtifactDir -ExpectedRunId $runId -MustExist -CheckSubtreeReparsePoints | Out-Null
    Log-Restore "Step 2: Running pg_dump -Fc (mealtrace_perf_3y) AND Compress-Archive (photos-primary) together."
    Invoke-Checked $pg.pg_dump @('--format=custom', '--no-owner', '--no-password', '--dbname', $pgConnPerf, '--file', $backupDump)
    Compress-Archive -Path (Join-Path $photosPrimary '*') -DestinationPath $backupPhotosZip
    Log-Restore "Backup artifacts created: dump=$((Get-Item $backupDump).Length) bytes, photosZip=$((Get-Item $backupPhotosZip).Length) bytes."

    Log-Restore "Step 3: Restoring to DIFFERENT disposable database (mealtrace_restore_verify) and DIFFERENT photo root ($photosRestored)."
    Assert-RunOwnedChildPath -TargetPath $photosRestored -OwnedRoot $ArtifactDir -ExpectedRunId $runId -MustNotExist | Out-Null
    Invoke-Checked $pg.createdb @('-h', '127.0.0.1', '-p', "$pgPort", '-U', $pgUser, 'mealtrace_restore_verify')
    Invoke-Checked $pg.pg_restore @('-h', '127.0.0.1', '-p', "$pgPort", '-U', $pgUser, '-d', 'mealtrace_restore_verify', '--no-owner', $backupDump)
    Expand-Archive -Path $backupPhotosZip -DestinationPath $photosRestored
    Assert-RunOwnedChildPath -TargetPath $photosRestored -OwnedRoot $ArtifactDir -ExpectedRunId $runId -MustExist -CheckSubtreeReparsePoints | Out-Null
    Log-Restore "pg_restore and Expand-Archive completed cleanly."

    $pgConnRestore = "host=127.0.0.1 hostaddr=127.0.0.1 port=$pgPort dbname=mealtrace_restore_verify user=$pgUser"
    $npgsqlRestore = "Host=127.0.0.1;Port=$pgPort;Database=mealtrace_restore_verify;Username=$pgUser;Password=$pgPass;Ssl Mode=Disable"
    $restoredMigrationCount = [int](Invoke-Psql $pgConnRestore 'SELECT count(*) FROM "__EFMigrationsHistory";').Trim()
    $restoredApprovedHash = (Invoke-Psql $pgConnRestore "SELECT `"ApprovedHash`" FROM `"MonthlyReportApprovals`" WHERE `"MonthlyReportId`" = '$r1Id';").Trim()
    Log-Restore "Restored __EFMigrationsHistory count = $restoredMigrationCount (expected 31)."
    Log-Restore "Restored ApprovedHash = $restoredApprovedHash (matches pre-backup: $($restoredApprovedHash -eq $r1ApprovedHash))."

    $restoreApiPort = Get-FreeTcpPort
    $restoreBaseUrl = "http://127.0.0.1:$restoreApiPort"
    $restoreApiHandle = Start-ApiHost -ApiDll $apiDll -ApiPort $restoreApiPort -DbConn $npgsqlRestore -JwtKey $jwtKey -PhotoRoot $photosRestored `
        -StdoutLog (Join-Path $ArtifactDir 'api-restored-stdout.log') -StderrLog (Join-Path $ArtifactDir 'api-restored-stderr.log')
    Log-Restore "Disposable MealTrace.Api started against mealtrace_restore_verify + $photosRestored on port $restoreApiPort."

    $rTokAdmin   = Invoke-ApiLogin $client $restoreBaseUrl 'admin.a@rehearsal.mealtrace.local' $rehearsalPassword
    $rTokParentA = Invoke-ApiLogin $client $restoreBaseUrl 'parent.a@rehearsal.mealtrace.local' $rehearsalPassword
    $rTokParentX = Invoke-ApiLogin $client $restoreBaseUrl 'parent.x@rehearsal.mealtrace.local' $rehearsalPassword

    # Verify restored CSV, PDF (as-approved + recomputed)
    $rqCsv = New-Object System.Net.Http.HttpRequestMessage('GET', "$restoreBaseUrl/api/reports/$r1Id/csv?view=as-approved")
    $rqCsv.Headers.Authorization = New-Object System.Net.Http.Headers.AuthenticationHeaderValue('Bearer', $rTokAdmin)
    $rsCsv = $client.SendAsync($rqCsv).GetAwaiter().GetResult()
    $restoredCsvBytes = $rsCsv.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult()
    $restoredCsvStatus = [int]$rsCsv.StatusCode
    $restoredCsvSha = Get-Sha256Hex $restoredCsvBytes
    $rsCsv.Dispose(); $rqCsv.Dispose()

    $rPdfAsApp = Invoke-TimedRequest $client 'GET' "$restoreBaseUrl/api/reports/$r1Id/pdf?view=as-approved" $rTokAdmin
    $rPdfRecomp = Invoke-TimedRequest $client 'GET' "$restoreBaseUrl/api/reports/$r1Id/pdf?view=recomputed&artifactId=$a1Id" $rTokAdmin

    # Verify restored private photo access (Parent PA 200 + SHA match, Admin A 200 + SHA match, Parent PX 403, Anon 401, Pending/Rejected 403)
    $rqPA = New-Object System.Net.Http.HttpRequestMessage('GET', "$restoreBaseUrl/api/parent/students/$childCAId/photos/$approvedPhotoId/content")
    $rqPA.Headers.Authorization = New-Object System.Net.Http.Headers.AuthenticationHeaderValue('Bearer', $rTokParentA)
    $rsPA = $client.SendAsync($rqPA).GetAwaiter().GetResult()
    $restoredPhotoBytesPA = $rsPA.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult()
    $restoredPhotoStatusPA = [int]$rsPA.StatusCode
    $restoredPhotoShaPA = Get-Sha256Hex $restoredPhotoBytesPA
    $rsPA.Dispose(); $rqPA.Dispose()

    $rqAdm = New-Object System.Net.Http.HttpRequestMessage('GET', "$restoreBaseUrl/api/admin/photos/$approvedPhotoId/content")
    $rqAdm.Headers.Authorization = New-Object System.Net.Http.Headers.AuthenticationHeaderValue('Bearer', $rTokAdmin)
    $rsAdm = $client.SendAsync($rqAdm).GetAwaiter().GetResult()
    $restoredPhotoBytesAdm = $rsAdm.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult()
    $restoredPhotoStatusAdm = [int]$rsAdm.StatusCode
    $restoredPhotoShaAdm = Get-Sha256Hex $restoredPhotoBytesAdm
    $rsAdm.Dispose(); $rqAdm.Dispose()

    $rParentX = Invoke-TimedRequest $client 'GET' "$restoreBaseUrl/api/parent/students/$childCAId/photos/$approvedPhotoId/content" $rTokParentX
    $rAnon    = Invoke-TimedRequest $client 'GET' "$restoreBaseUrl/api/parent/students/$childCAId/photos/$approvedPhotoId/content" $null
    $rPending = Invoke-TimedRequest $client 'GET' "$restoreBaseUrl/api/parent/students/$childCAId/photos/$pendingPhotoId/content" $rTokParentA
    $rReject  = Invoke-TimedRequest $client 'GET' "$restoreBaseUrl/api/parent/students/$childCAId/photos/$rejectedPhotoId/content" $rTokParentA

    # Bidirectional orphan verification (DB -> disk AND disk -> DB)
    $dbObjectKeys = @(Invoke-Psql $pgConnRestore 'SELECT "ObjectKey" FROM "ServingPhotos" ORDER BY "ObjectKey";') | Where-Object { $_ -ne '' }
    $missingOnDisk = @()
    foreach ($k in $dbObjectKeys) {
        $fp = Join-Path $photosRestored ($k -replace '/', [IO.Path]::DirectorySeparatorChar)
        if (-not (Test-Path -LiteralPath $fp)) { $missingOnDisk += $k }
    }
    $diskFiles = @(Get-ChildItem -LiteralPath $photosRestored -Recurse -File | ForEach-Object {
        $_.FullName.Substring($photosRestored.Length + 1).Replace([IO.Path]::DirectorySeparatorChar, '/')
    })
    $orphanOnDisk = @($diskFiles | Where-Object { $dbObjectKeys -notcontains $_ })

    $restoreAssertions = [ordered]@{
        '01_migrationsCountEquals31'          = ($restoredMigrationCount -eq 31)
        '02_approvedHashMatchesPreBackup'     = ($restoredApprovedHash -eq $r1ApprovedHash)
        '03_csvExportStatus200'               = ($restoredCsvStatus -eq 200)
        '04_csvExportSha256MatchesPreBackup'  = ($restoredCsvSha -eq $preBackupCsvSha)
        '05_pdfAsApprovedStatus200'           = ($rPdfAsApp.statusCode -eq 200)
        '06_pdfRecomputedStatus200'           = ($rPdfRecomp.statusCode -eq 200)
        '07_parentPAApprovedPhotoStatus200'   = ($restoredPhotoStatusPA -eq 200)
        '08_parentPAApprovedPhotoSha256Match' = ($restoredPhotoShaPA -eq $preBackupPhotoSha)
        '09_adminAApprovedPhotoStatus200'     = ($restoredPhotoStatusAdm -eq 200)
        '10_adminAApprovedPhotoSha256Match'   = ($restoredPhotoShaAdm -eq $preBackupPhotoSha)
        '11_parentPXDeniedStatus403'          = ($rParentX.statusCode -eq 403)
        '12_anonymousDeniedStatus401'         = ($rAnon.statusCode -eq 401)
        '13_pendingPhotoDeniedParentStatus403'= ($rPending.statusCode -eq 403)
        '14_rejectedPhotoDeniedParentStatus403'= ($rReject.statusCode -eq 403)
        '15_dbRowsMissingOnDiskEquals0'       = ($missingOnDisk.Count -eq 0)
        '16_diskFilesMissingInDbEquals0'      = ($orphanOnDisk.Count -eq 0)
    }
    $passedAssertionCount = @($restoreAssertions.Values | Where-Object { $_ -eq $true }).Count
    $totalAssertionCount = $restoreAssertions.Count

    $restoreSummary = [ordered]@{
        restoredMigrationsCount   = $restoredMigrationCount
        migrationsPass            = ($restoredMigrationCount -eq 31)
        approvedHashMatch         = ($restoredApprovedHash -eq $r1ApprovedHash)
        csvExportStatus           = $restoredCsvStatus
        csvSha256Match            = ($restoredCsvSha -eq $preBackupCsvSha)
        pdfAsApprovedStatus       = $rPdfAsApp.statusCode
        pdfRecomputedStatus       = $rPdfRecomp.statusCode
        parentPAApprovedStatus    = $restoredPhotoStatusPA
        parentPAPhotoShaMatch     = ($restoredPhotoShaPA -eq $preBackupPhotoSha)
        adminAApprovedStatus      = $restoredPhotoStatusAdm
        adminAPhotoShaMatch       = ($restoredPhotoShaAdm -eq $preBackupPhotoSha)
        parentPXDeniedStatus      = $rParentX.statusCode
        anonymousDeniedStatus     = $rAnon.statusCode
        pendingDeniedParentStatus = $rPending.statusCode
        rejectedDeniedParentStatus= $rReject.statusCode
        dbPhotoRowCount           = $dbObjectKeys.Count
        diskPhotoFileCount        = $diskFiles.Count
        dbRowsMissingOnDiskCount  = $missingOnDisk.Count
        diskFilesMissingInDbCount = $orphanOnDisk.Count
        assertionCount            = $totalAssertionCount
        passedAssertionCount      = $passedAssertionCount
        assertions                = $restoreAssertions
        allChecksPassed           = ($passedAssertionCount -eq $totalAssertionCount)
    }

    Log-Restore "Post-restore verification summary: allChecksPassed=$($restoreSummary.allChecksPassed) ($passedAssertionCount/$totalAssertionCount assertions), dbPhotos=$($dbObjectKeys.Count), diskPhotos=$($diskFiles.Count), missingOnDisk=$($missingOnDisk.Count), orphanOnDisk=$($orphanOnDisk.Count)."
    Log-Restore "Step 4: Stopping restored API, dropping mealtrace_restore_verify, and removing $photosRestored."
    $stopRestoredInfo = Stop-ApiHost $restoreApiHandle
    $restoreApiHandle = $null
    Log-Restore "Restored API host (PID $($stopRestoredInfo.Pid)) stopped cleanly (Exited=$($stopRestoredInfo.Exited))."
    Invoke-Checked $pg.dropdb @('-h', '127.0.0.1', '-p', "$pgPort", '-U', $pgUser, 'mealtrace_restore_verify')
    Assert-RunOwnedChildPath -TargetPath $photosRestored -OwnedRoot $ArtifactDir -ExpectedRunId $runId -MustExist -CheckSubtreeReparsePoints | Out-Null
    Remove-Item -LiteralPath $photosRestored -Recurse -ErrorAction Stop
    Log-Restore "Cleanup completed."

    $restoreSummary | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $ArtifactDir 'w06-06-restore.json') -Encoding UTF8
    $restoreLog | Set-Content -LiteralPath (Join-Path $ArtifactDir 'w06-06-restore.log') -Encoding UTF8

    $client.Dispose()
    Write-Host "=== REHEARSAL COMPLETE. Artifacts saved to: $ArtifactDir ==="
    if (-not $restoreSummary.allChecksPassed) { throw "One or more post-restore checks failed ($passedAssertionCount/$totalAssertionCount)! See w06-06-restore.json." }
}
catch {
    $primaryError = $_
}
finally {
    if ($null -ne $apiHandle) {
        try { Stop-ApiHost $apiHandle | Out-Null } catch { $cleanupErrors.Add("Primary API stop failed: $($_.Exception.Message)") | Out-Null }
    }
    if ($null -ne $restoreApiHandle) {
        try { Stop-ApiHost $restoreApiHandle | Out-Null } catch { $cleanupErrors.Add("Restored API stop failed: $($_.Exception.Message)") | Out-Null }
    }
    if ($pgDataInitialized -or (Test-Path -LiteralPath $pgData)) {
        try {
            $stopRes = Stop-RunOwnedPgCluster -PgCtlExe $pg.pg_ctl -PgDataDir $pgData -OwnedRoot $ArtifactDir -ExpectedRunId $runId
            Write-Host "[Cleanup] PostgreSQL lifecycle: $($stopRes.Message)"
        }
        catch {
            $cleanupErrors.Add("PostgreSQL stop failed: $($_.Exception.Message)") | Out-Null
        }
    }
    if (Test-Path -LiteralPath $tmpSqlDir) {
        try {
            Assert-RunOwnedChildPath -TargetPath $tmpSqlDir -OwnedRoot $ArtifactDir -ExpectedRunId $runId -MustExist -CheckSubtreeReparsePoints | Out-Null
            Remove-Item -LiteralPath $tmpSqlDir -Recurse -ErrorAction Stop
        }
        catch {
            $cleanupErrors.Add("tmp-sql cleanup failed: $($_.Exception.Message)") | Out-Null
        }
    }
    $env:PGPASSWORD = $null
    $env:PGOPTIONS = $null
    $env:PGCLIENTENCODING = $null
    $env:ConnectionStrings__MealTrace = $null
    $env:Jwt__Key = $null
    $env:Jwt__Issuer = $null
    $env:Jwt__Audience = $null
    $env:ASPNETCORE_ENVIRONMENT = $null
}

if ($null -ne $primaryError -and $cleanupErrors.Count -gt 0) {
    $cleanMsg = ($cleanupErrors -join '; ')
    Write-Error "PRIMARY FAILURE: $($primaryError.Exception.Message)"
    Write-Error "CLEANUP FAILURE(S): $cleanMsg"
    throw "Rehearsal failed AND cleanup failed. Primary: $($primaryError.Exception.Message) | Cleanup: $cleanMsg"
}
if ($null -ne $primaryError) {
    throw $primaryError
}
if ($cleanupErrors.Count -gt 0) {
    $cleanMsg = ($cleanupErrors -join '; ')
    Write-Error "CLEANUP FAILURE(S): $cleanMsg"
    throw "Rehearsal completed primary steps but cleanup failed: $cleanMsg"
}
