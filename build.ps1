param(
    [ValidatePattern('^\d+\.\d+\.\d+(-[A-Za-z0-9.-]+)?$')]
    [string]$Version = '1.2.0'
)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $root = Join-Path $PSScriptRoot 'artifacts'
    $tools = Join-Path $root 'vpk-tools'
    $vpk = Join-Path $tools 'vpk.exe'
    if (!(Test-Path -LiteralPath $vpk)) {
        dotnet tool install vpk --version 1.2.161 --tool-path $tools
        if ($LASTEXITCODE -ne 0) { throw 'Velopack installation failed.' }
    }
    $stage = Join-Path $root ("publish-" + $Version + "-" + [Guid]::NewGuid().ToString('N'))
    $releaseRoot = Join-Path $root 'release'
    $release = Join-Path $releaseRoot $Version
    dotnet publish Studio/Studio.csproj -c Release -r win-x64 -p:Platform=x64 "-p:Version=$Version" --self-contained true -o $stage
    if ($LASTEXITCODE -ne 0) { throw 'Publish failed.' }
    foreach ($file in 'WhisperStudio.exe','MainWindow.xbf','WhisperStudio.pri','ffmpeg.exe','ffprobe.exe','FFmpeg-LICENSE.txt','ReleaseNotes.md','cohere-speech.dll','NAudio.Wasapi.dll') {
        if (!(Test-Path -LiteralPath (Join-Path $stage $file))) { throw "Missing $file" }
    }
    foreach ($directory in $root, $releaseRoot, $release) {
        if (Test-Path -LiteralPath $directory) {
            $item = Get-Item -LiteralPath $directory -Force
            if (!$item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                throw "Expected a regular directory at $directory"
            }
        }
    }
    if (Test-Path -LiteralPath $release) {
        $resolvedRelease = (Resolve-Path -LiteralPath $release).ProviderPath
        $expectedRelease = [IO.Path]::GetFullPath([IO.Path]::Combine($PSScriptRoot, 'artifacts', 'release', $Version))
        if ($resolvedRelease -ne $expectedRelease) { throw "Unexpected release path $resolvedRelease" }
        Remove-Item -LiteralPath $resolvedRelease -Recurse -Force
    }
    New-Item -ItemType Directory -Force -Path $release | Out-Null
    & $vpk pack --runtime win-x64 --packId WhisperStudio --packTitle 'Whisper Studio' --packAuthors 'Paul Rodenburg' --packVersion $Version --packDir $stage --mainExe WhisperStudio.exe --icon Studio/Studio.ico --releaseNotes Studio/ReleaseNotes.md --outputDir $release
    if ($LASTEXITCODE -ne 0) { throw 'Velopack packaging failed.' }
    $setup = Join-Path $release 'WhisperStudio-win-Setup.exe'
    $portable = Join-Path $release 'WhisperStudio-win-Portable.zip'
    foreach ($package in $setup, $portable) {
        if (!(Test-Path -LiteralPath $package -PathType Leaf)) { throw "Missing $package" }
    }
    Write-Output "Setup: $setup"
    Write-Output "Portable: $portable"
    Write-Output "Release assets: $release"
    Write-Output "Published files: $stage"
}
finally {
    Pop-Location
}
