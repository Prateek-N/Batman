[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
& (Join-Path $PSScriptRoot 'build.ps1') -Test
$outDir = Join-Path $root 'out'
$archive = Join-Path $outDir 'Batman-windows-x64.zip'
$files = @((Join-Path $outDir 'Batman.exe'), (Join-Path $outDir 'batman-cli.exe'),
    (Join-Path $root 'README.md'), (Join-Path $root 'STATUS.md'), (Join-Path $PSScriptRoot 'install.ps1'))
Compress-Archive -LiteralPath $files -DestinationPath $archive -Force
$digest = (Get-FileHash -Algorithm SHA256 -LiteralPath $archive).Hash.ToLowerInvariant()
Set-Content -Encoding Ascii -LiteralPath "$archive.sha256" -Value "$digest  Batman-windows-x64.zip"
Write-Host "Packaged $archive"
