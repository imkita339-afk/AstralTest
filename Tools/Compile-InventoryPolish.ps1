param([string]$OutputDirectory='Docs/Reports/2026-11-26-polish/InventoryChecks/Compile')
$ErrorActionPreference='Stop'
$astralInventoryRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
Set-Location -LiteralPath $astralInventoryRoot
$astralInventoryOutput=[IO.Path]::GetFullPath((Join-Path $astralInventoryRoot $OutputDirectory))
New-Item -ItemType Directory -Path $astralInventoryOutput -Force | Out-Null
$astralInventoryCompiler='E:/Unity/Hub/Editor/6000.3.29f1/Editor/Data/DotNetSdkRoslyn/csc.dll'
$astralInventoryRuntime='E:/Unity/Hub/Editor/6000.3.29f1/Editor/Data/NetCoreRuntime/dotnet.exe'
$astralInventoryCached=Join-Path $astralInventoryRoot 'Library/Bee/artifacts/1900b0aE.dag'
$astralInventorySummary=Join-Path $astralInventoryOutput 'compile-results.txt'
[IO.File]::WriteAllText($astralInventorySummary,"Independent Roslyn compile; Unity and NGO postprocessing not run.`n")
foreach($astralInventoryAssembly in @('Astral.Core','Astral.MenuKit','Astral.Runtime')) {
    $astralInventoryLines=Get-Content -LiteralPath (Join-Path $astralInventoryCached "$astralInventoryAssembly.rsp")
    $astralInventoryLines=@($astralInventoryLines | Where-Object { $_ -notmatch '^(-out:|-refout:|"Assets/|-analyzer:|/additionalfile:)' })
    $astralInventoryLines=@($astralInventoryLines | ForEach-Object {
        $_.Replace('Library/Bee/artifacts/1900b0aE.dag/Astral.Core.ref.dll',"$astralInventoryOutput/Astral.Core.dll").Replace('Library/Bee/artifacts/1900b0aE.dag/Astral.MenuKit.ref.dll',"$astralInventoryOutput/Astral.MenuKit.dll")
    })
    $astralInventorySource=switch($astralInventoryAssembly) {
        'Astral.Core' { 'Assets/Astral/Core' }
        'Astral.MenuKit' { 'Assets/Astral/UI/MenuKit' }
        'Astral.Runtime' { 'Assets/Astral/Runtime' }
    }
    $astralInventoryLines+='-out:"'+(Join-Path $astralInventoryOutput "$astralInventoryAssembly.dll")+'"'
    $astralInventoryLines+=Get-ChildItem -LiteralPath $astralInventorySource -Recurse -Filter '*.cs' | ForEach-Object { '"'+$_.FullName+'"' }
    $astralInventoryRsp=Join-Path $astralInventoryOutput "$astralInventoryAssembly.rsp"
    [IO.File]::WriteAllLines($astralInventoryRsp,$astralInventoryLines)
    $astralInventoryLog=& $astralInventoryRuntime $astralInventoryCompiler "@$astralInventoryRsp" 2>&1
    $astralInventoryResult=$LASTEXITCODE
    $astralInventoryLog | Set-Content -LiteralPath (Join-Path $astralInventoryOutput "$astralInventoryAssembly.log")
    Write-Output "$astralInventoryAssembly C# compiler exit: $astralInventoryResult"
    Add-Content -LiteralPath $astralInventorySummary -Value "$astralInventoryAssembly C# compiler exit: $astralInventoryResult"
    $astralInventoryLog | Write-Output
    if($astralInventoryResult -ne 0) { exit $astralInventoryResult }
}
Write-Output 'Independent C# compilation only. Unity import and NGO postprocessing were not run.'
