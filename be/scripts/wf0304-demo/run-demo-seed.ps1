<#
.SYNOPSIS
    Khoi tao hoac reset du lieu demo local cho WF-03, WF-04 va Serving (Chi chay tren PostgreSQL local co ten DB chua 'demo' hoac 'local').
.EXAMPLE
    .\be\scripts\wf0304-demo\run-demo-seed.ps1 -Password "your-local-pg-password"
.EXAMPLE
    .\be\scripts\wf0304-demo\run-demo-seed.ps1 -Password "your-local-pg-password" -Reset
#>
[CmdletBinding()]
param(
    [Alias('Host')]
    [string]$DbHost = '127.0.0.1',
    [int]$Port = 5432,
    [string]$Database = 'mealtrace_wf0304_demo',
    [string]$Username = 'postgres',
    [string]$Password = '',
    [string]$DemoPassword = 'MealTraceDemo!2026',
    [string]$PostgresBin = '',
    [switch]$Reset
)

$ErrorActionPreference = 'Stop'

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

if ([string]::IsNullOrWhiteSpace($DemoPassword) -or $DemoPassword.Length -lt 8) {
    throw 'DemoPassword phai co it nhat 8 ky tu va dap ung quy tac mat khau Identity.'
}

function Resolve-PsqlPath {
    param([string]$ExplicitBin)

    $candidates = New-Object System.Collections.Generic.List[string]
    if (-not [string]::IsNullOrWhiteSpace($ExplicitBin)) {
        $candidates.Add((Join-Path $ExplicitBin 'psql.exe'))
        $candidates.Add((Join-Path $ExplicitBin 'psql'))
    }
    elseif (-not [string]::IsNullOrWhiteSpace($env:PG_BIN)) {
        $candidates.Add((Join-Path $env:PG_BIN 'psql.exe'))
        $candidates.Add((Join-Path $env:PG_BIN 'psql'))
    }

    foreach ($candidate in $candidates) {
        if (Test-Path -LiteralPath $candidate) {
            return (Resolve-Path -LiteralPath $candidate).Path
        }
    }

    if (-not [string]::IsNullOrWhiteSpace($ExplicitBin)) {
        throw "Khong tim thay psql trong PostgresBin '$ExplicitBin'."
    }

    $cmd = Get-Command psql -CommandType Application -ErrorAction SilentlyContinue
    if ($null -ne $cmd) {
        return $cmd.Source
    }

    foreach ($root in @($env:ProgramFiles, ${env:ProgramFiles(x86)})) {
        if ([string]::IsNullOrWhiteSpace($root)) { continue }
        $pgRoot = Join-Path $root 'PostgreSQL'
        if (Test-Path -LiteralPath $pgRoot) {
            $found = Get-ChildItem -LiteralPath $pgRoot -Directory -ErrorAction SilentlyContinue |
                Sort-Object Name -Descending |
                ForEach-Object { Join-Path $_.FullName 'bin\psql.exe' } |
                Where-Object { Test-Path -LiteralPath $_ } |
                Select-Object -First 1
            if ($found) { return $found }
        }
    }

    try {
        $pgServices = Get-CimInstance Win32_Service -Filter "Name LIKE 'postgresql%'" -ErrorAction SilentlyContinue
        foreach ($svc in $pgServices) {
            if ($svc.PathName -match '"?([^"]+\\pg_ctl\.exe)"?') {
                $binDir = Split-Path -Parent $Matches[1]
                $psqlCandidate = Join-Path $binDir 'psql.exe'
                if (Test-Path -LiteralPath $psqlCandidate) {
                    return $psqlCandidate
                }
            }
        }
    }
    catch {
        # Ignore CIM query failures on restricted shells or non-Windows hosts
    }

    return $null
}

function Invoke-Checked {
    param(
        [Parameter(Mandatory)][string]$Program,
        [Parameter(Mandatory)][string[]]$Arguments
    )

    & $Program @Arguments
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
    [Environment]::SetEnvironmentVariable('ConnectionStrings__MealTrace', $connectionString, 'Process')
    [Environment]::SetEnvironmentVariable('Jwt__Key', $ephemeralJwtKey, 'Process')
    [Environment]::SetEnvironmentVariable('Jwt__Issuer', 'MealTrace.LocalDemo', 'Process')
    [Environment]::SetEnvironmentVariable('Jwt__Audience', 'MealTrace.LocalDemo', 'Process')
    if (-not [string]::IsNullOrWhiteSpace($Password)) {
        [Environment]::SetEnvironmentVariable('PGPASSWORD', $Password, 'Process')
    }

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

    Write-Host '[4/4] Running WF-03/04 & Serving demo seeder (--seed-wf0304-demo)...'
    Invoke-Checked 'dotnet' @('run', '--project', $apiCsproj, '--configuration', 'Release', '--no-build', '--no-launch-profile', '--', '--seed-wf0304-demo')

    Write-Host ''
    Write-Host '=== HOAN TAT SEED DU LIEU DEMO WF-03/04 & SERVING ==='
    Write-Host "PostgreSQL target : Host=$normalizedHost;Port=$Port;Database=$normalizedDatabase;Username=$Username"
    Write-Host "Demo password     : $DemoPassword"
    Write-Host 'Accounts:'
    Write-Host '  - ADMIN         : admin.wf0304@demo.mealtrace.local  (0911000001 - Nguyen Minh Quan)'
    Write-Host '  - TEACHER Mam 1 : gv.mam@demo.mealtrace.local        (0911000002 - Tran Thi Thu Ha)'
    Write-Host '  - TEACHER Choi 1: gv.choi@demo.mealtrace.local       (0911000003 - Le Thi Ngoc Lan)'
    Write-Host '  - TEACHER La 1  : gv.la@demo.mealtrace.local         (0911000004 - Pham Thi Thanh Tam)'
    Write-Host '  - KITCHEN_STAFF : bep.wf0304@demo.mealtrace.local    (0911000005 - Vu Thi Hong Hanh)'
    Write-Host '  - PARENT (HM201): ph.an@demo.mealtrace.local         (0911000011 - Nguyen Van Hung)'
    Write-Host '  - PARENT (HM202): ph.linh@demo.mealtrace.local       (0911000012 - Le Thi Mai Anh)'
    Write-Host '  - PARENT (2 con): ph.khang@demo.mealtrace.local      (0911000013 - Pham Quoc Dung: HD-201 & SC-201)'
    Write-Host '  - PARENT (HM203): ph.chi@demo.mealtrace.local        (0911000014 - Hoang Thi Thanh Van)'
    Write-Host ''
    Write-Host "De reset sach du lieu va demo lai tu dau, chay:"
    Write-Host "  .\be\scripts\wf0304-demo\run-demo-seed.ps1 -DbHost $normalizedHost -Port $Port -Database $normalizedDatabase -Username $Username -Reset"
}
finally {
    Pop-Location
    foreach ($name in $envNames) {
        [Environment]::SetEnvironmentVariable($name, $previousEnv[$name], 'Process')
    }
}
