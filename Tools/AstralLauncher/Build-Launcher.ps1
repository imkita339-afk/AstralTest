param([string]$OutputDirectory = 'Builds/AstralTest-Release')

$ErrorActionPreference = 'Stop'
$astralRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../..')).Path
$astralOutput = if ([IO.Path]::IsPathRooted($OutputDirectory)) { $OutputDirectory } else { Join-Path $astralRoot $OutputDirectory }
$astralOutput = [IO.Path]::GetFullPath($astralOutput)
New-Item -ItemType Directory -Path $astralOutput -Force | Out-Null
$astralFramework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$astralCompiler = Join-Path $astralFramework 'csc.exe'
$astralFont = Join-Path $astralRoot 'Assets/Astral/Art/UI/Menus-v1/Fonts/Lora-SemiBold.ttf'
$astralLicense = Join-Path $astralRoot 'Assets/Astral/Art/UI/Menus-v1/Fonts/Lora-OFL.txt'
$astralBodyFonts = @('Regular', 'Medium', 'SemiBold') | ForEach-Object { Join-Path $astralRoot "Assets/Astral/Art/UI/Menus-v1/Fonts/GolosText-$_.ttf" }
$astralBodyLicense = Join-Path $astralRoot 'Assets/Astral/Art/UI/Menus-v1/Fonts/GolosText-OFL.txt'
$astralCover = Join-Path $PSScriptRoot 'astral-launcher-cover.jpg'
$astralAtlas = Join-Path $astralRoot 'Assets/Astral/Resources/UI/nebula-atlas-v2.png'
$astralExecutable = Join-Path $astralOutput 'AstralLauncher.exe'
$astralManifest = Join-Path $PSScriptRoot 'launcher.manifest'
$astralSources = @('Launcher.cs', 'LauncherView.cs', 'LauncherUpdate.cs', 'GameUpdate.cs', 'InstallLocation.cs', 'WindowFrame.cs') | ForEach-Object { Join-Path $PSScriptRoot $_ }
$astralReferences = @('System.Net.Http','System.Web.Extensions','System.IO.Compression','System.IO.Compression.FileSystem','System.Windows.Forms','System.Xaml') |
    ForEach-Object { '/reference:' + (Join-Path $astralFramework ($_ + '.dll')) }
$astralWpf = @('WindowsBase','PresentationCore','PresentationFramework','UIAutomationTypes') |
    ForEach-Object { '/reference:' + (Join-Path $astralFramework ('WPF/' + $_ + '.dll')) }

$astralFontResources = Join-Path $astralOutput 'AstralLauncher.g.resources'
$astralResources = [Resources.ResourceWriter]::new($astralFontResources)
try {
    $astralResources.AddResource('fonts/lora-semibold.ttf', [IO.File]::OpenRead($astralFont), $true)
    foreach ($astralBodyFont in $astralBodyFonts) {
        $astralResources.AddResource('fonts/' + [IO.Path]::GetFileName($astralBodyFont).ToLowerInvariant(), [IO.File]::OpenRead($astralBodyFont), $true)
    }
}
finally { $astralResources.Dispose() }

& $astralCompiler /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 @astralReferences @astralWpf `
    "/out:$astralExecutable" "/win32manifest:$astralManifest" `
    "/resource:$astralCover,Astral.Cover" "/resource:$astralAtlas,Astral.TooltipAtlas" `
    "/resource:$astralFontResources,AstralLauncher.g.resources" "/resource:$astralLicense,Astral.Lora.OFL" "/resource:$astralBodyLicense,Astral.GolosText.OFL" `
    @astralSources
if ($LASTEXITCODE -ne 0) { throw "Launcher compilation failed ($LASTEXITCODE)." }
Get-Item -LiteralPath $astralExecutable
