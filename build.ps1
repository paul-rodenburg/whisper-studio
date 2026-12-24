param(
    [ValidatePattern('^\d+\.\d+\.\d+(\.\d+)?$')]
    [string]$Version = '1.0.0',
    [string]$InnoSetupPath
)

$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    # Locate Inno Setup 6 (or an explicitly supplied ISCC.exe).
    if (!$InnoSetupPath) {
        $command = Get-Command ISCC.exe -ErrorAction SilentlyContinue
        if ($command) { $InnoSetupPath = $command.Source }
        else {
            foreach ($root in @(${env:ProgramFiles(x86)}, $env:ProgramFiles, (Join-Path $env:LOCALAPPDATA 'Programs'))) {
                if (!$root) { continue }
                $candidate = Join-Path $root 'Inno Setup 6\ISCC.exe'
                if (Test-Path -LiteralPath $candidate) { $InnoSetupPath = $candidate; break }
            }
        }
    }
    if (!$InnoSetupPath -or !(Test-Path -LiteralPath $InnoSetupPath -PathType Leaf)) {
        throw 'Inno Setup 6 not found. Install it with: winget install --id JRSoftware.InnoSetup -e'
    }
    $InnoSetupPath = (Resolve-Path -LiteralPath $InnoSetupPath).Path

    $artifacts = Join-Path $PSScriptRoot 'artifacts'
    $output = Join-Path $artifacts 'WhisperStudio'
    $release = Join-Path $artifacts 'release'
    New-Item -ItemType Directory -Force -Path $release | Out-Null

    # Publish into a fresh directory so obsolete binaries are not shipped.
    if (Test-Path -LiteralPath $output) { Remove-Item -LiteralPath $output -Recurse -Force }
    dotnet publish Studio/Studio.csproj -c Release -r win-x64 -p:Platform=x64 --self-contained true -o artifacts/WhisperStudio
    if ($LASTEXITCODE -ne 0) { throw 'Publishing Whisper Studio failed.' }
    foreach ($file in 'WhisperStudio.exe','App.xbf','MainWindow.xbf','ModelRow.xbf','WhisperStudio.pri',
        'runtimes/vulkan/win-x64/whisper.dll','runtimes/parakeet/vulkan/win-x64/parakeet.dll',
        'cohere-speech.dll','ggml.dll','ggml-base.dll','ggml-vulkan.dll','ggml-cpu-x64.dll') {
        if (!(Test-Path -LiteralPath (Join-Path $output $file))) { throw "Missing $file" }
    }

    $base = "WhisperStudio-$Version"
    $zip = Join-Path $release "$base-Portable-x64.zip"
    $setup = Join-Path $release "$base-Setup-x64.exe"
    $iss = Join-Path $artifacts 'WhisperStudio.iss'
    $icon = Join-Path $PSScriptRoot 'Studio\Studio.ico'
    $iconLine = ''
    if (Test-Path -LiteralPath $icon) { $iconLine = "SetupIconFile=$icon" }

    # Generate a traditional installer; no MSIX or signing certificate required.
    @"
[Setup]
AppId=WhisperStudio.PaulRodenburg
AppName=Whisper Studio
AppVersion=$Version
DefaultDirName={autopf}\Whisper Studio
DefaultGroupName=Whisper Studio
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=$release
OutputBaseFilename=$base-Setup-x64
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
UninstallDisplayIcon={app}\WhisperStudio.exe
$iconLine

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; Flags: unchecked

[Files]
Source: "$output\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\Whisper Studio"; Filename: "{app}\WhisperStudio.exe"
Name: "{autodesktop}\Whisper Studio"; Filename: "{app}\WhisperStudio.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\WhisperStudio.exe"; Description: "Launch Whisper Studio"; Flags: nowait postinstall skipifsilent
"@ | Set-Content -LiteralPath $iss -Encoding UTF8

    if (Test-Path -LiteralPath $setup) { Remove-Item -LiteralPath $setup -Force }
    & $InnoSetupPath $iss
    if ($LASTEXITCODE -ne 0 -or !(Test-Path -LiteralPath $setup)) { throw 'Installer build failed.' }

    # ZIP the complete published application, including native DLLs and subdirectories.
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip -Force }
    [System.IO.Compression.ZipFile]::CreateFromDirectory($output, $zip, [System.IO.Compression.CompressionLevel]::Optimal, $true)

    Write-Output "Setup:    $setup"
    Write-Output "Portable: $zip"
    Write-Output "Ready at $output\WhisperStudio.exe"
}
finally {
    Pop-Location
}
