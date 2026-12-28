<#
.SYNOPSIS
    Khoi tao hoac reset du lieu demo local toan trinh WF-01..WF-06 (Chi chay tren PostgreSQL local co ten DB chua 'demo' hoac 'local').
.EXAMPLE
    .\be\scripts\wf0304-demo\run-demo-seed.ps1
.EXAMPLE
    .\be\scripts\wf0304-demo\run-demo-seed.ps1 -Reset
#>
[CmdletBinding()]
param(
    [Alias('Host')]
    [string]$DbHost = '127.0.0.1',
    [int]$Port = 5432,
    [string]$Database = 'mealtrace_wf0304_demo',
    [string]$Username = 'postgres',
    [string]$Password = '',
    [string]$DemoPassword = $env:Seed__DemoPassword,
    [string]$DemoPhotosDir = $env:Seed__DemoPhotosDir,
    [string]$PostgresBin = '',
    [switch]$Reset,
    [string]$ConfirmResetDatabase = ''
)

$ErrorActionPreference = 'Stop'
$DefaultDemoDatabase = 'mealtrace_wf0304_demo'

$normalizedHost = if ($null -eq $DbHost) { '' } else { $DbHost.Trim() }
$allowedHosts = @('localhost', '127.0.0.1', '::1')
if (-not ($allowedHosts -contains $normalizedHost.ToLowerInvariant())) {
    throw "Tu choi chay seed demo vi Host '$DbHost' khong phai loopback local (chi cho phep: localhost, 127.0.0.1, ::1)."
}

if ($Port -lt 1 -or $Port -gt 65535) {
    throw "Port '$Port' khong hop le."
}

$normalizedDatabase = if ($null -eq $Database) { '' } else { $Database.Trim() }
if ([string]::IsNullOrWhiteSpace($normalizedDatabase) -or
    ($normalizedDatabase -notmatch '^[A-Za-z0-9_]+$') -or
    ($normalizedDatabase -notmatch '(?i)(demo|local)')) {
    throw "Tu choi chay seed demo tren Database '$Database'. Ten Database phai chi gom [A-Za-z0-9_] va chua 'demo' hoac 'local'."
}

if ([string]::IsNullOrWhiteSpace($Username)) {
    throw 'Username PostgreSQL khong duoc de trong.'
}

if ([string]::IsNullOrWhiteSpace($DemoPassword) -and
    [Environment]::UserInteractive -and
    -not [Console]::IsInputRedirected) {
    $secretInput = Read-Host 'Nhap mat khau tai khoan demo local (>= 8 ky tu, du quy tac Identity)' -AsSecureString
    try {
        $DemoPassword = [System.Net.NetworkCredential]::new('', $secretInput).Password
    }
    finally {
        $secretInput.Dispose()
    }
}

if ([string]::IsNullOrWhiteSpace($DemoPassword) -or $DemoPassword.Length -lt 8) {
    throw 'DemoPassword phai co it nhat 8 ky tu va dap ung quy tac mat khau Identity (truyen qua -DemoPassword, bien moi truong Seed__DemoPassword, hoac nhap tuong tac).'
}

if ($Reset -and ($normalizedDatabase -cne $DefaultDemoDatabase)) {
    $hasExplicitConfirm = $PSBoundParameters.ContainsKey('ConfirmResetDatabase') -or -not [string]::IsNullOrEmpty($ConfirmResetDatabase)
    if ($hasExplicitConfirm) {
        if ($ConfirmResetDatabase -cne $normalizedDatabase) {
            throw "Tu choi reset: -ConfirmResetDatabase '$ConfirmResetDatabase' khong khop chinh xac voi Database '$normalizedDatabase'."
        }
    }
    elseif ([Environment]::UserInteractive -and -not [Console]::IsInputRedirected) {
        Write-Warning "CANH BAO: -Reset se thuc hien DROP DATABASE va xoa toan bo du lieu cua '$normalizedDatabase' (khac DB mac dinh '$DefaultDemoDatabase')."
        $typedDatabase = Read-Host "Nhap chinh xac ten database '$normalizedDatabase' de xac nhan reset"
        if ($typedDatabase -cne $normalizedDatabase) {
            throw "Huy thao tac reset vi ten xac nhan khong khop chinh xac '$normalizedDatabase'."
        }
    }
    else {
        throw "Tu choi reset database '$normalizedDatabase' trong moi truong khong tuong tac (mac dinh chi reset truc tiep '$DefaultDemoDatabase'). Truyen them -ConfirmResetDatabase `"$normalizedDatabase`" de xac nhan."
    }
}

function Show-DemoTimeWindowNotice {
    $vnNow = [DateTimeOffset]::UtcNow.ToOffset([TimeSpan]::FromHours(7))
    $vnText = $vnNow.ToString('yyyy-MM-dd HH:mm:ss')
    if ($vnNow.Hour -lt 8) {
        Write-Host "[CANH BAO GIO DEMO] Hien tai la $vnText UTC+7 (< 08:00). Cac su kien seeded trong ngay (06:10-07:30 UTC+7, chot trua/xe 07:00) nam sau thoi diem hien tai; khung gio demo ly tuong la 08:00-20:59 UTC+7."
    }
    elseif ($vnNow.Hour -ge 21) {
        Write-Host "[CANH BAO GIO DEMO] Hien tai la $vnText UTC+7 (>= 21:00). Bua sang ngay mai (tomorrow Breakfast) da qua gio chot 21:00 UTC+7 hom nay: MealSettlementWorker khi chay API se tu chot tomorrow Breakfast; don bao vang [today, tomorrow] cua ph.khang se chia 4 tre / 2 dung han, con don [today, today+3] cua ph.chi khi sua/huy se giu nguyen suat tomorrow Breakfast."
    }
    else {
        Write-Host "[KHUNG GIO DEMO] Hien tai la $vnText UTC+7 - dang trong khung gio vang demo (08:00-20:59 UTC+7; khuyen nghi 08:00-20:30 UTC+7)."
    }
}

function Find-PsqlInBinDirectory {
    param([string]$BinDirectory)

    if ([string]::IsNullOrWhiteSpace($BinDirectory)) {
        return $null
    }

    foreach ($exeName in @('psql.exe', 'psql')) {
        $candidate = Join-Path $BinDirectory $exeName
        if (Test-Path -LiteralPath $candidate) {
            return (Resolve-Path -LiteralPath $candidate).Path
        }
    }

    return $null
}

function Find-PsqlInProgramFiles {
    foreach ($root in @($env:ProgramFiles, ${env:ProgramFiles(x86)})) {
        if ([string]::IsNullOrWhiteSpace($root)) { continue }
        $pgRoot = Join-Path $root 'PostgreSQL'
        if (-not (Test-Path -LiteralPath $pgRoot)) { continue }

        $found = Get-ChildItem -LiteralPath $pgRoot -Directory -ErrorAction SilentlyContinue |
            Sort-Object Name -Descending |
            ForEach-Object { Join-Path $_.FullName 'bin\psql.exe' } |
            Where-Object { Test-Path -LiteralPath $_ } |
            Select-Object -First 1
        if ($found) {
            return $found
        }
    }

    return $null
}

function Find-PsqlFromWindowsService {
    try {
        $pgServices = Get-CimInstance Win32_Service -Filter "Name LIKE 'postgresql%'" -ErrorAction SilentlyContinue
        foreach ($svc in $pgServices) {
            if ($svc.PathName -notmatch '"?([^"]+\\pg_ctl\.exe)"?') { continue }

            $binDir = Split-Path -Parent $Matches[1]
            $resolved = Find-PsqlInBinDirectory -BinDirectory $binDir
            if ($resolved) {
                return $resolved
            }
        }
    }
    catch {
        Write-Verbose "Bo qua loi truy van dich vu Win32_Service khi tim psql: $($_.Exception.Message)"
    }

    return $null
}

function Resolve-PsqlPath {
    param([string]$ExplicitBin)

    if (-not [string]::IsNullOrWhiteSpace($ExplicitBin)) {
        $explicitResolved = Find-PsqlInBinDirectory -BinDirectory $ExplicitBin
        if (-not $explicitResolved) {
            throw "Khong tim thay psql trong PostgresBin '$ExplicitBin'."
        }
        return $explicitResolved
    }

    $fromPgBin = Find-PsqlInBinDirectory -BinDirectory $env:PG_BIN
    if ($fromPgBin) { return $fromPgBin }

    $cmd = Get-Command psql -CommandType Application -ErrorAction SilentlyContinue
    if ($null -ne $cmd) { return $cmd.Source }

    $fromProgramFiles = Find-PsqlInProgramFiles
    if ($fromProgramFiles) { return $fromProgramFiles }

    return Find-PsqlFromWindowsService
}

function Invoke-Checked {
    param(
        [Parameter(Mandatory)][string]$Program,
        [Parameter(Mandatory)][string[]]$Arguments
    )

    $previousPreference = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        & $Program @Arguments
    }
    finally {
        $ErrorActionPreference = $previousPreference
    }
    if ($LASTEXITCODE -ne 0) {
        throw "$([IO.Path]::GetFileName($Program)) ket thuc voi ma loi $LASTEXITCODE."
    }
}

$repoRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../../..')).Path
$solutionPath = Join-Path $repoRoot 'be/MealTrace.sln'
$infraProject = Join-Path $repoRoot 'be/src/MealTrace.Infrastructure'
$apiProject = Join-Path $repoRoot 'be/src/MealTrace.Api'
$apiCsproj = Join-Path $apiProject 'MealTrace.Api.csproj'

$builder = New-Object System.Data.Common.DbConnectionStringBuilder
$builder['Host'] = $normalizedHost
$builder['Port'] = $Port
$builder['Database'] = $normalizedDatabase
$builder['Username'] = $Username
$builder['Pooling'] = 'false'
if (-not [string]::IsNullOrWhiteSpace($Password)) {
    $builder['Password'] = $Password
}
elseif (-not [string]::IsNullOrWhiteSpace($env:PGPASSWORD)) {
    $builder['Password'] = $env:PGPASSWORD
}
$connectionString = $builder.ConnectionString

$rngBytes = New-Object byte[] 64
$rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
try { $rng.GetBytes($rngBytes) } finally { $rng.Dispose() }
$ephemeralJwtKey = [Convert]::ToBase64String($rngBytes)

$envNames = @(
    'ASPNETCORE_ENVIRONMENT',
    'DOTNET_ENVIRONMENT',
    'Seed__Enabled',
    'Seed__DemoPassword',
    'Seed__DemoPhotosDir',
    'ConnectionStrings__MealTrace',
    'Jwt__Key',
    'Jwt__Issuer',
    'Jwt__Audience',
    'PGPASSWORD'
)
$previousEnv = @{}
foreach ($name in $envNames) {
    $previousEnv[$name] = [Environment]::GetEnvironmentVariable($name, 'Process')
}

Push-Location -LiteralPath $repoRoot
try {
    [Environment]::SetEnvironmentVariable('ASPNETCORE_ENVIRONMENT', 'Development', 'Process')
    [Environment]::SetEnvironmentVariable('DOTNET_ENVIRONMENT', 'Development', 'Process')
    [Environment]::SetEnvironmentVariable('Seed__Enabled', 'false', 'Process')
    [Environment]::SetEnvironmentVariable('Seed__DemoPassword', $DemoPassword, 'Process')
    if (-not [string]::IsNullOrWhiteSpace($DemoPhotosDir)) {
        [Environment]::SetEnvironmentVariable('Seed__DemoPhotosDir', $DemoPhotosDir, 'Process')
    }
    else {
        [Environment]::SetEnvironmentVariable('Seed__DemoPhotosDir', $null, 'Process')
    }
    [Environment]::SetEnvironmentVariable('ConnectionStrings__MealTrace', $connectionString, 'Process')
    [Environment]::SetEnvironmentVariable('Jwt__Key', $ephemeralJwtKey, 'Process')
    [Environment]::SetEnvironmentVariable('Jwt__Issuer', 'MealTrace.LocalDemo', 'Process')
    [Environment]::SetEnvironmentVariable('Jwt__Audience', 'MealTrace.LocalDemo', 'Process')
    if (-not [string]::IsNullOrWhiteSpace($Password)) {
        [Environment]::SetEnvironmentVariable('PGPASSWORD', $Password, 'Process')
    }

    Show-DemoTimeWindowNotice

    if ($Reset) {
        $psqlPath = Resolve-PsqlPath -ExplicitBin $PostgresBin
        if (-not $psqlPath) {
            throw "Khong tim thay psql de thuc hien -Reset. Hay truyen -PostgresBin <thu-muc-bin-postgres> hoac them psql vao PATH."
        }

        $pgHostArg = if ($normalizedHost -eq '::1') { '::1' } else { $normalizedHost }
        Write-Host "[1/4] Resetting local demo database '$normalizedDatabase' on ${normalizedHost}:${Port}..."
        $terminateSql = "SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = '$normalizedDatabase' AND pid <> pg_backend_pid();"
        Invoke-Checked $psqlPath @('-X', '-w', '-v', 'ON_ERROR_STOP=1', '-h', $pgHostArg, '-p', "$Port", '-U', $Username, '-d', 'postgres', '-c', $terminateSql)
        Invoke-Checked $psqlPath @('-X', '-w', '-v', 'ON_ERROR_STOP=1', '-h', $pgHostArg, '-p', "$Port", '-U', $Username, '-d', 'postgres', '-c', "DROP DATABASE IF EXISTS `"$normalizedDatabase`";")
        Invoke-Checked $psqlPath @('-X', '-w', '-v', 'ON_ERROR_STOP=1', '-h', $pgHostArg, '-p', "$Port", '-U', $Username, '-d', 'postgres', '-c', "CREATE DATABASE `"$normalizedDatabase`" ENCODING 'UTF8';")
    }
    else {
        Write-Host "[1/4] Keeping existing local demo database '$normalizedDatabase' (idempotent seed)..."
    }

    Write-Host '[2/4] Building MealTrace backend (Release)...'
    Invoke-Checked 'dotnet' @('tool', 'restore')
    Invoke-Checked 'dotnet' @('build', $solutionPath, '-c', 'Release', '-m:1', '-p:UseSharedCompilation=false')

    Write-Host "[3/4] Applying EF Core migrations to '$normalizedDatabase'..."
    Invoke-Checked 'dotnet' @('ef', 'database', 'update', '--project', $infraProject, '--startup-project', $apiProject, '--configuration', 'Release', '--no-build')

    Write-Host '[4/4] Running full WF-01..WF-06 demo seeder (--seed-wf0304-demo)...'
    $previousSeedPreference = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $seedOutput = & dotnet run --project $apiCsproj --configuration Release --no-build --no-launch-profile -- --seed-wf0304-demo
    }
    finally {
        $ErrorActionPreference = $previousSeedPreference
    }
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet run ket thuc voi ma loi $LASTEXITCODE."
    }

    $summaryData = $null
    foreach ($line in $seedOutput) {
        if ($line -match '^WF0304_DEMO_SUMMARY=(.+)$') {
            $summaryData = $Matches[1] | ConvertFrom-Json
        }
        else {
            Write-Host $line
        }
    }

    Write-Host ''
    Write-Host '=== HOAN TAT SEED DU LIEU DEMO TOAN TRINH WF-01..WF-06 ==='
    Write-Host "PostgreSQL target : Host=$normalizedHost;Port=$Port;Database=$normalizedDatabase;Username=$Username"
    Write-Host 'Accounts (dung chung mat khau demo da nhap):'
    Write-Host '  - ADMIN         : admin.wf0304@demo.mealtrace.local  (0911000001 - Nguyen Minh Quan)'
    Write-Host '  - TEACHER Mam 1 : gv.mam@demo.mealtrace.local        (0911000002 - Tran Thi Thu Ha)'
    Write-Host '  - TEACHER Choi 1: gv.choi@demo.mealtrace.local       (0911000003 - Le Thi Ngoc Lan)'
    Write-Host '  - TEACHER La 1  : gv.la@demo.mealtrace.local         (0911000004 - Pham Thi Thanh Tam)'
    Write-Host '  - KITCHEN_STAFF : bep.wf0304@demo.mealtrace.local    (0911000005 - Vu Thi Hong Hanh)'
    Write-Host '  - INSPECTOR     : thanhtra@demo.mealtrace.local      (0911000006 - Doan Thanh Tra So GD | 0 roles + InspectorGrant)'
    Write-Host '  - PARENT (HM201): ph.an@demo.mealtrace.local         (0911000011 - Nguyen Van Hung)'
    Write-Host '  - PARENT (HM202): ph.linh@demo.mealtrace.local       (0911000012 - Le Thi Mai Anh)'
    Write-Host '  - PARENT (2 con): ph.khang@demo.mealtrace.local      (0911000013 - Pham Quoc Dung: HD-201 & SC-201)'
    Write-Host '  - PARENT (HM203): ph.chi@demo.mealtrace.local        (0911000014 - Hoang Thi Thanh Van)'
    Write-Host '  - PARENT (moi)  : ph.moi@demo.mealtrace.local        (0911000015 - Tran Van Binh | 2 PENDING link requests)'

    if ($null -ne $summaryData) {
        Write-Host ''
        Write-Host "School Year : $($summaryData.schoolYear) | Today (UTC+7): $($summaryData.today)"
        Write-Host 'Classes:'
        Write-Host "  - Mam 1 - Hoa Mai      : $($summaryData.classes.mam1Id) (22 tre: HM-201..HM-222)"
        Write-Host "  - Choi 1 - Huong Duong : $($summaryData.classes.choi1Id) (24 tre: HD-201..HD-224)"
        Write-Host "  - La 1 - Son Ca        : $($summaryData.classes.la1Id) (21 tre: SC-201..SC-221)"
        Write-Host 'Today Sessions:'
        Write-Host "  - Breakfast : $($summaryData.todayMealDays.breakfastId) (Can xac nhan lai: T1 -> T2, Mam 1 locked, La 1 served 20/19, Choi 1 1 PENDING)"
        Write-Host "  - Lunch     : $($summaryData.todayMealDays.lunchId) (Acknowledged 20/20/20, sach cho demo WF-05)"
        Write-Host "  - Snack     : $($summaryData.todayMealDays.snackId) (Acknowledged 20/20/20, 2 PENDING tren La 1 cho demo doi 1 trong 2)"
        Write-Host "FoodSamples (Yesterday Lunch) : $($summaryData.sampleCodes -join ', ')"
        Write-Host 'MonthlyReports (WF-06):'
        Write-Host "  - La 1 APPROVED (30 ngay)   : $($summaryData.reports.la1ApprovedReportId)"
        Write-Host "  - La 1 RECOMPUTED Artifact  : $($summaryData.reports.la1RecomputedArtifactId)"
        Write-Host "  - Choi 1 DRAFT (INCOMPLETE) : $($summaryData.reports.choi1IncompleteDraftId)"
        Write-Host '  - Mam 1 (30 ngay du)        : Chua tao bao cao (san sang tao moi tu dau)'
        if ($null -ne $summaryData.photos) {
            Write-Host 'Evidence Photos:'
            if ($summaryData.photos.presentationReady) {
                Write-Host "  - Status : PRESENTATION READY (dir=$($summaryData.photos.directory))"
            }
            else {
                Write-Host "  - Status : FALLBACK 1x1 (KHONG DAT CHUAN TRINH DIEN; missingSlots=$($summaryData.photos.missingSlots -join ', '))"
                Write-Warning 'DB hien dung/giu anh fallback 1x1. De trinh dien hoi dong, dat 3 anh that (.png/.jpg/.jpeg) khac nhau (food-samples/sample-active.*, food-samples/sample-disposed.*, serving-photos/serving-tray.*) va chay lai voi -Reset -DemoPhotosDir <thu-muc>.'
            }
        }
    }

    Write-Host ''
    Show-DemoTimeWindowNotice
    Write-Host 'De reset sach du lieu va demo lai tu dau, chay:'
    if ($normalizedDatabase -ceq $DefaultDemoDatabase) {
        Write-Host "  .\be\scripts\wf0304-demo\run-demo-seed.ps1 -DbHost $normalizedHost -Port $Port -Database $normalizedDatabase -Username $Username -Reset"
    }
    else {
        Write-Host "  .\be\scripts\wf0304-demo\run-demo-seed.ps1 -DbHost $normalizedHost -Port $Port -Database $normalizedDatabase -Username $Username -Reset -ConfirmResetDatabase `"$normalizedDatabase`""
    }
}
finally {
    Pop-Location
    foreach ($name in $envNames) {
        [Environment]::SetEnvironmentVariable($name, $previousEnv[$name], 'Process')
    }
}
