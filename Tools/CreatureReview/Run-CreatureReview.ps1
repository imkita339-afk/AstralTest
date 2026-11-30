param([string]$Editor='E:/Unity/Hub/Editor/6000.3.29f1/Editor/Unity.exe')
# Plays the authored creatures (Mycelium Wyrm, Infected Beetle, Drill Worm) and their blood in an
# isolated copy of the project, then the worm movement review. Screenshots and reports land in
# Logs/CreatureReview. The Library is copied too, so the copy does not reimport every asset.
$ErrorActionPreference='Stop'
$source=(Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$output=Join-Path $source 'Logs/CreatureReview'
$project=Join-Path $output Project
foreach($part in 'Assets','Packages','ProjectSettings','Library') {
    & robocopy (Join-Path $source $part) (Join-Path $project $part) /E /R:1 /W:1 /NFL /NDL /NJH /NJS /NP /XD (Join-Path $source 'Library/Bee/artifacts/WinPlayerBuildProgram') | Out-Null
    if($LASTEXITCODE -ge 8) { throw "Could not copy $part to $project" }
}
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'CreaturePlaytest.cs') -Destination (Join-Path $project 'Assets/Astral/Editor/CreaturePlaytest.cs')
Copy-Item -LiteralPath (Join-Path $source 'Tools/WormReview/WormPlaytest.cs') -Destination (Join-Path $project 'Assets/Astral/Editor/WormPlaytest.cs')
foreach($test in 'CreaturePlaytest','WormPlaytest') {
    $argsList=@('-batchmode','-force-d3d11','-job-worker-count','2','-projectPath',('"{0}"' -f $project),
        '-executeMethod',"Astral.Editor.$test.Run",'-logFile',('"{0}"' -f (Join-Path $output "$test.log")))
    $process=Start-Process $Editor -ArgumentList $argsList -WindowStyle Hidden -Wait -PassThru
    $report=Join-Path $output ($(if($test -eq 'CreaturePlaytest') { 'creature-report.txt' } else { 'report.txt' }))
    Write-Output "== $test (exit $($process.ExitCode))"
    if(Test-Path -LiteralPath $report) { Get-Content -LiteralPath $report }
    if($process.ExitCode -ne 0) { throw "$test failed. See $output/$test.log" }
}
