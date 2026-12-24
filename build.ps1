$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    dotnet publish Studio/Studio.csproj -c Release -r win-x64 -p:Platform=x64 --self-contained true -o artifacts/WhisperStudio
    if ($LASTEXITCODE -ne 0) { throw 'Publishing Whisper Studio failed.' }
    $output = Join-Path $PSScriptRoot 'artifacts/WhisperStudio'
    foreach ($file in 'WhisperStudio.exe','App.xbf','MainWindow.xbf','ModelRow.xbf','WhisperStudio.pri',
        'runtimes/vulkan/win-x64/whisper.dll','runtimes/parakeet/vulkan/win-x64/parakeet.dll',
        'cohere-speech.dll','ggml.dll','ggml-base.dll','ggml-vulkan.dll','ggml-cpu-x64.dll') {
        if (!(Test-Path -LiteralPath (Join-Path $output $file))) { throw "Missing $file" }
    }
    Write-Output "Ready at $output\WhisperStudio.exe"
}
finally {
    Pop-Location
}
