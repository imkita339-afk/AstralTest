param([string]$OutputDirectory = 'Docs/Reports/2026-11-26-polish/PlanetsChecks/Assemblies')
$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
Push-Location -LiteralPath $projectRoot
try {
    # Reuse the installed Unity .NET profile without starting Unity or changing Bee.
    $templateRoot = 'Library/Bee/artifacts/1900b0aPDevDbg.dag'
    $compiler = 'E:/Unity/Hub/Editor/6000.3.29f1/Editor/Data/DotNetSdkRoslyn/csc.dll'
    New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null
    $outputRoot = (Resolve-Path -LiteralPath $OutputDirectory).Path
    $assemblies = [ordered]@{
        'Astral.Core' = 'Assets/Astral/Core'
        'Astral.MenuKit' = 'Assets/Astral/UI/MenuKit'
        'Astral.Runtime' = 'Assets/Astral/Runtime'
    }
    foreach ($assembly in $assemblies.Keys) {
        $template = Join-Path $templateRoot ($assembly + '.rsp')
        if (-not (Test-Path -LiteralPath $template)) { throw "Missing existing compiler profile: $template" }
        $arguments = Get-Content -LiteralPath $template | Where-Object {
            $_ -notmatch '^(-out:|-refout:|-analyzer:|/additionalfile:)' -and
            $_ -notmatch '^"Assets/.*\.cs"$'
        }
        $arguments = $arguments | ForEach-Object {
            if ($_ -match '^-r:.*Astral\.(Core|MenuKit)\.ref\.dll"$') {
                '-r:"' + (Join-Path $outputRoot ('Astral.' + $Matches[1] + '.dll')) + '"'
            } else { $_ }
        }
        $arguments += '-out:"' + (Join-Path $outputRoot ($assembly + '.dll')) + '"'
        $arguments += Get-ChildItem -LiteralPath $assemblies[$assembly] -Filter '*.cs' -Recurse | ForEach-Object { '"' + $_.FullName + '"' }
        $responsePath = Join-Path $outputRoot ($assembly + '.rsp')
        Set-Content -LiteralPath $responsePath -Value $arguments -Encoding utf8
        & dotnet $compiler ('@' + $responsePath) 2>&1 | Tee-Object -FilePath (Join-Path $outputRoot ($assembly + '.log'))
        if ($LASTEXITCODE -ne 0) { throw "$assembly source compilation failed ($LASTEXITCODE)." }
        "PASS: $assembly compiled against the existing Unity .NET profile."
    }
    'Unity import, NGO postprocessing and GPU playback remain with the sole integration chat.'
}
finally { Pop-Location }
