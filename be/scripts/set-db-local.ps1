$ErrorActionPreference = 'Stop'
$localPath = Join-Path $PSScriptRoot '..\src\MealTrace.Api\appsettings.Development.local.json'
$project = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\src\MealTrace.Api\MealTrace.Api.csproj')).Path
$id = ([xml](Get-Content -LiteralPath $project -Raw)).Project.PropertyGroup.UserSecretsId
$folder = Join-Path $env:APPDATA "Microsoft\UserSecrets\$id"
$path = Join-Path $folder 'secrets.json'

Write-Output 'Enter the PostgreSQL connection string for database mealtrace. Input is hidden.'
Write-Output 'Example: Host=localhost;Port=5432;Database=mealtrace;Username=postgres;Password=...'
$secure = Read-Host -AsSecureString 'Connection string'
$pointer = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
try {
    $value = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($pointer)
    if ([string]::IsNullOrWhiteSpace($value)) { throw 'Connection string cannot be empty.' }
    if (-not (Test-Path -LiteralPath $folder)) { New-Item -ItemType Directory -Path $folder | Out-Null }
    $secrets = if (Test-Path -LiteralPath $path) { Get-Content -LiteralPath $path -Raw | ConvertFrom-Json } else { [pscustomobject]@{} }
    $secrets | Add-Member -NotePropertyName 'ConnectionStrings:MealTrace' -NotePropertyValue $value -Force
    $secrets | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $path -Encoding utf8
    $saved = (Get-Content -LiteralPath $path -Raw | ConvertFrom-Json).PSObject.Properties['ConnectionStrings:MealTrace'].Value
    if ($saved -ne $value) { throw 'Connection string could not be verified after saving.' }

    $localConfig = if (Test-Path -LiteralPath $localPath) { Get-Content -LiteralPath $localPath -Raw | ConvertFrom-Json } else { [pscustomobject]@{} }
    if ($null -eq $localConfig.PSObject.Properties['ConnectionStrings']) {
        $localConfig | Add-Member -NotePropertyName 'ConnectionStrings' -NotePropertyValue ([pscustomobject]@{})
    }
    $localConfig.ConnectionStrings | Add-Member -NotePropertyName 'MealTrace' -NotePropertyValue $value -Force
    $localJson = $localConfig | ConvertTo-Json -Depth 20
    [System.IO.File]::WriteAllText($localPath, $localJson, (New-Object System.Text.UTF8Encoding($false)))
    $localSaved = (Get-Content -LiteralPath $localPath -Raw | ConvertFrom-Json).ConnectionStrings.MealTrace
    if ($localSaved -ne $value) { throw 'Local connection could not be verified after saving.' }
    Write-Output 'Local database connection saved to User Secrets and the ignored local config used by baseline tooling.'
}
finally {
    [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($pointer)
}
