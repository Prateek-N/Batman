[CmdletBinding()]
param([switch]$Test)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$outDir = Join-Path $root 'out'
New-Item -ItemType Directory -Force -Path $outDir | Out-Null
& (Join-Path $PSScriptRoot 'voice.ps1')
Copy-Item -LiteralPath (Join-Path $root 'src\lexicon-batman.txt') -Destination (Join-Path $outDir 'kokoro') -Force
Copy-Item -LiteralPath (Join-Path $root 'VOICE-NOTICES.md') -Destination $outDir -Force
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
Add-Type -AssemblyName System.Speech
$speech = [System.Speech.Recognition.SpeechRecognitionEngine].Assembly.Location
$refs = @('System.dll','System.Core.dll','System.Windows.Forms.dll','System.Drawing.dll',
    'System.Net.Http.dll','System.Web.Extensions.dll','System.Security.dll', $speech, (Join-Path $outDir 'sherpa-onnx.dll'))
$refs += @('UIAutomationClient.dll','UIAutomationTypes.dll','WindowsBase.dll') |
    ForEach-Object { Join-Path (Join-Path $framework 'WPF') $_ }
$flags = @('/nologo','/platform:x64','/optimize+','/warnaserror+','/utf8output','/codepage:65001')
$flags += $refs | ForEach-Object { "/reference:$_" }
$sources = @(Get-ChildItem (Join-Path $root 'src') -Filter '*.cs' | ForEach-Object FullName)
function Build-Target($name, $entry, $kind, $files) {
    $dest = Join-Path $outDir $name
    & $compiler @flags "/main:$entry" "/target:$kind" "/out:$dest" @files
    if ($LASTEXITCODE -ne 0) { throw "Build failed for $name" }
    Write-Host "Built $dest"
}
Build-Target 'Batman.exe' 'Batman.Program' 'winexe' $sources
Build-Target 'batman-cli.exe' 'Batman.Cli' 'exe' $sources
if ($Test) {
    $fixtures = @(Get-ChildItem (Join-Path $root 'tests') -Filter '*.cs' | ForEach-Object FullName)
    Build-Target 'Batman.Tests.exe' 'Batman.Tests' 'exe' ($sources + $fixtures)
    & (Join-Path $outDir 'Batman.Tests.exe')
    if ($LASTEXITCODE -ne 0) { throw 'Test suite failed' }
}
