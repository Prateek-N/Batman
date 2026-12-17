# Fetch only at build time. Verify the cached archives and the extracted DLLs/model.
$ErrorActionPreference = 'Stop'
$outDir = Join-Path (Split-Path -Parent $PSScriptRoot) 'out'
$cache = Join-Path $outDir 'voice-cache'
$assets = Join-Path $outDir 'kokoro'
New-Item -ItemType Directory -Force -Path $cache,$assets | Out-Null

function Test-VoiceFile($path, $digest) {
    (Test-Path -LiteralPath $path -PathType Leaf) -and ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -eq $digest)
}
function Install-VoiceFiles($name, $url, $digest, $prefix, $destination, $files) {
    $missing = @($files.Keys | Where-Object { !(Test-VoiceFile (Join-Path $destination $_) $files[$_]) })
    if (!$missing.Count) { return }
    $archive = Join-Path $cache $name
    if (!(Test-VoiceFile $archive $digest)) {
        Write-Host "Downloading $name"
        & curl.exe --fail --silent --show-error --location --retry 3 --output "$archive.tmp" $url
        if ($LASTEXITCODE -ne 0 -or !(Test-VoiceFile "$archive.tmp" $digest)) { throw "Could not verify $name" }
        Move-Item -LiteralPath "$archive.tmp" -Destination $archive -Force
    }
    $entries = @($missing | ForEach-Object { "$prefix/$_" })
    $depth = $prefix.Split('/').Count
    & tar.exe -xf $archive -C $destination --strip-components $depth @entries
    if ($LASTEXITCODE -ne 0) { throw "Cannot extract $name" }
    foreach ($file in $missing) {
        if (!(Test-VoiceFile (Join-Path $destination $file) $files[$file])) { throw "Invalid voice file $file" }
    }
}

$release = 'https://github.com/k2-fsa/sherpa-onnx/releases/download'
$runtime = 'sherpa-onnx-v2.0.4-win-x64-shared-MT-Release-lib'
$net = 'https://api.nuget.org/v3-flatcontainer/org.k2fsa.sherpa.onnx/2.0.4/org.k2fsa.sherpa.onnx.2.0.4.nupkg'
Install-VoiceFiles 'sherpa.zip' $net '899D99B2D6DAC47490771872C9317238077FD2A931B2DF705D82620EE820687D' 'lib/net45' $outDir @{
    'sherpa-onnx.dll' = '07D1ECB38C5FD1FE066F6070D3436007B2704167B766D1231BF7F52F6999946B'
}
Install-VoiceFiles 'runtime.tar.bz2' "$release/v2.0.4/$runtime.tar.bz2" '895A0160132486804490370626028FC97EAC9C2FA3FCF6284B838EBBE4D15050' "$runtime/lib" $outDir @{
    'onnxruntime.dll' = '7F66F939A881BAF4F46A2216496798EDF4A1429878B646D12674AA62F27D8A25'
    'onnxruntime_providers_shared.dll' = '551D0E1FE4C227D8542314BA718D52F4379E0C7BFE729A37C59833A884E27B4D'
    'sherpa-onnx-c-api.dll' = '31E8F5556639C8688DEE865499F7684F40751BF4B7FFBC506BFDD5D1181991E4'
}
$model = 'kokoro-int8-multi-lang-v1_0'
Install-VoiceFiles 'kokoro.tar.bz2' "$release/tts-models/$model.tar.bz2" '72C347230107EF8A31098EC4D468A605244BEEF5F1ED00DB97EFA13518800653' $model $assets @{
    'LICENSE' = 'CFC7749B96F63BD31C3C42B5C471BF756814053E847C10F3EB003417BC523D30'
    'lexicon-us-en.txt' = '7DAAAB53A181BE9885B853A8582BF1838186317E5DADACBCEF9C426D6FA0DA14'
    'model.int8.onnx' = '75635EA3B85A32D00094DCDD61A258ABA87C160F7C264C304A7B3AE9D734195E'
    'tokens.txt' = '6EBB6BB288F20F3AE8D004D3C2CA27697DA27C037D75E81A60E2A6A663F95425'
    'voices.bin' = '1C5A5B983D3D50D8586D437A51F3FAA2DA7919CE76A013C081E65671A3447C29'
}
