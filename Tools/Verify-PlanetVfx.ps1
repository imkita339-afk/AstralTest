param([string]$OutputDirectory = 'Docs/Reports/2026-11-24/VfxChecks')
$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
Push-Location -LiteralPath $projectRoot
try {
    # Read Unity's existing compiler settings. This does not start Unity or touch its cache.
    $template = 'Library/Bee/artifacts/1900b0aPDevDbg.dag/Astral.Runtime.rsp'
    if (-not (Test-Path -LiteralPath $template)) { throw 'Existing player compiler response file not found.' }
    New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null
    $outputRoot = (Resolve-Path -LiteralPath $OutputDirectory).Path
    $responsePath = Join-Path $outputRoot 'PlanetVfx.compile.rsp'
    $assemblyPath = Join-Path $outputRoot 'Astral.VfxSourceCheck.dll'
    $arguments = Get-Content -LiteralPath $template | Where-Object {
        $_ -notmatch '^(-out:|-refout:|-analyzer:|/additionalfile:)' -and
        $_ -notmatch '^-r:.*Astral\.(Core|MenuKit)\.' -and
        $_ -notmatch '^"Assets/.*\.cs"$'
    }
    $arguments += '-out:"' + $assemblyPath + '"'
    # Compile current shared sources together so another chat's new Core/MenuKit API is visible.
    $sourceRoots = @('Assets/Astral/Core','Assets/Astral/Runtime','Assets/Astral/UI/MenuKit')
    foreach ($sourceRoot in $sourceRoots) {
        $arguments += Get-ChildItem -LiteralPath $sourceRoot -Filter '*.cs' -Recurse | ForEach-Object { '"' + $_.FullName + '"' }
    }
    Set-Content -LiteralPath $responsePath -Value $arguments -Encoding utf8
    $compiler = 'E:/Unity/Hub/Editor/6000.3.29f1/Editor/Data/DotNetSdkRoslyn/csc.dll'
    & dotnet $compiler ('@' + $responsePath) 2>&1 | Tee-Object -FilePath (Join-Path $outputRoot 'compile.log')
    if ($LASTEXITCODE -ne 0) { throw "C# source check failed ($LASTEXITCODE)." }
    'PASS: current C# sources compile. Unity IL postprocessing, shader import and playmode remain with the integration chat.'
}
finally { Pop-Location }
