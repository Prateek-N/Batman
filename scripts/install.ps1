[CmdletBinding()]
param([string]$Destination = (Join-Path $env:LOCALAPPDATA 'Programs\Batman'))
$ErrorActionPreference = 'Stop'
$source = $PSScriptRoot
if (!(Test-Path -LiteralPath (Join-Path $source 'Batman.exe'))) {
    $source = Join-Path (Split-Path -Parent $PSScriptRoot) 'out'
}
$files = @('Batman.exe','batman-cli.exe','onnxruntime.dll','onnxruntime_providers_shared.dll',
    'sherpa-onnx.dll','sherpa-onnx-c-api.dll','VOICE-NOTICES.md','kokoro\LICENSE','kokoro\lexicon-us-en.txt',
    'kokoro\lexicon-batman.txt','kokoro\model.int8.onnx','kokoro\tokens.txt','kokoro\voices.bin')
foreach ($name in $files) {
    if (!(Test-Path -PathType Leaf -LiteralPath (Join-Path $source $name))) {
        throw 'Build the app or extract the complete Windows archive before installing.'
    }
}
New-Item -ItemType Directory -Force -Path (Join-Path $Destination 'kokoro') | Out-Null
foreach ($name in $files) {
    Copy-Item -LiteralPath (Join-Path $source $name) -Destination (Join-Path $Destination $name) -Force
}
$programs = [Environment]::GetFolderPath('Programs')
$shell = New-Object -ComObject WScript.Shell
$link = $shell.CreateShortcut((Join-Path $programs 'Batman.lnk'))
$link.TargetPath = Join-Path $Destination 'Batman.exe'
$link.WorkingDirectory = $Destination
$link.Description = 'Batman desktop assistant'
$link.Save()
Write-Host "Installed Batman in $Destination. Open Batman from Start."
