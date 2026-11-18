$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:ASPNETCORE_URLS = 'http://localhost:5080'
if (-not $env:ADMIN_EMAIL) { $env:ADMIN_EMAIL = Read-Host 'Owner email (created only on first setup)' }
if (-not $env:ADMIN_PASSWORD) {
    $secret = Read-Host 'Owner password (10+ characters, letter and number)' -AsSecureString
    $env:ADMIN_PASSWORD = [System.Net.NetworkCredential]::new('', $secret).Password
}
Write-Host 'Open http://localhost:5080 after the server starts. Press Ctrl+C to stop.'
try { dotnet run --project Gellez.csproj } finally { Remove-Item Env:ADMIN_PASSWORD -ErrorAction SilentlyContinue }
