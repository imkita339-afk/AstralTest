param([string]$Editor='E:/Unity/Hub/Editor/6000.3.29f1/Editor/Unity.exe')
$ErrorActionPreference='Stop'
$source=(Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$output=Join-Path $source 'Logs/WormReview'
$project=Join-Path $output Project
foreach($part in 'Assets','Packages','ProjectSettings','Library/PackageCache') {
    & robocopy (Join-Path $source $part) (Join-Path $project $part) /E /R:1 /W:1 /NFL /NDL /NJH /NJS /NP | Out-Null
    if($LASTEXITCODE -ge 8) { throw "Could not copy $part to $project" }
}
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'WormPlaytest.cs') -Destination (Join-Path $project 'Assets/Astral/Editor/WormPlaytest.cs')
$argsList=@('-batchmode','-force-d3d11','-job-worker-count','2','-projectPath',('"{0}"' -f $project),
    '-executeMethod','Astral.Editor.WormPlaytest.Run','-logFile',('"{0}"' -f (Join-Path $output 'play.log')))
$process=Start-Process $Editor -ArgumentList $argsList -WindowStyle Hidden -Wait -PassThru
if($process.ExitCode -ne 0) { throw "Unity worm review failed. See $output/play.log" }
$report=Get-Content -LiteralPath (Join-Path $output 'report.txt')
if($report[-1] -ne 'PASS') { throw "Incomplete worm review. See $output/report.txt" }
$report
