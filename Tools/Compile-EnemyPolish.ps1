$ErrorActionPreference = 'Stop'
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
Set-Location -LiteralPath $project
$output = Join-Path $project 'Logs/EnemyPolish/Continuation-2026-11-27/Compile'
New-Item -ItemType Directory -Force -Path $output | Out-Null
$compiler = 'E:/Unity/Hub/Editor/6000.3.29f1/Editor/Data/DotNetSdkRoslyn/csc.dll'
$dotnet = 'E:/Unity/Hub/Editor/6000.3.29f1/Editor/Data/NetCoreRuntime/dotnet.exe'
$cached = Join-Path $project 'Library/Bee/artifacts/1900b0aE.dag'
foreach ($assembly in @('Astral.Core', 'Astral.MenuKit', 'Astral.Runtime', 'Astral.Editor')) {
    $lines = Get-Content -LiteralPath (Join-Path $cached "$assembly.rsp")
    $lines = @($lines | Where-Object { $_ -notmatch '^(-out:|-refout:|"Assets/|-analyzer:|/additionalfile:)' })
    $lines = @($lines | ForEach-Object {
        $_.Replace('Library/Bee/artifacts/1900b0aE.dag/Astral.Core.ref.dll', "$output/Astral.Core.dll").Replace('Library/Bee/artifacts/1900b0aE.dag/Astral.MenuKit.ref.dll', "$output/Astral.MenuKit.dll").Replace('Library/Bee/artifacts/1900b0aE.dag/Astral.Runtime.ref.dll', "$output/Astral.Runtime.dll")
    })
    $sourceRoot = switch ($assembly) {
        'Astral.Core' { 'Assets/Astral/Core' }
        'Astral.MenuKit' { 'Assets/Astral/UI/MenuKit' }
        'Astral.Runtime' { 'Assets/Astral/Runtime' }
        'Astral.Editor' { 'Assets/Astral/Editor' }
    }
    $lines += '-out:"' + (Join-Path $output "$assembly.dll") + '"'
    $lines += Get-ChildItem -LiteralPath $sourceRoot -Recurse -Filter '*.cs' | Where-Object { $assembly -ne 'Astral.Editor' -or $_.FullName -notmatch '[\\/]Editor[\\/]MenuKit[\\/]' } | ForEach-Object { '"' + $_.FullName + '"' }
    $rsp = Join-Path $output "$assembly.rsp"
    [IO.File]::WriteAllLines($rsp, $lines)
    $log = & $dotnet $compiler "@$rsp" 2>&1
    $result = $LASTEXITCODE
    $log | Set-Content -LiteralPath (Join-Path $output "$assembly.log")
    Write-Output "$assembly compiler exit: $result"
    $log | Write-Output
    if ($result -ne 0) { exit $result }
}

