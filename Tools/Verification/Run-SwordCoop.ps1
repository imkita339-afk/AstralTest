param(
    [switch]$SkipBuild,
    [string]$Editor='E:/Unity/Hub/Editor/6000.3.29f1/Editor/Unity.exe',
    [string]$PlayerPath='Builds/OneHandedSword/Astral.exe'
)
$ErrorActionPreference='Stop'
$projectRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$reviewProject=Join-Path $projectRoot 'Library/SwordCoopProject'
$playerPath=[IO.Path]::GetFullPath($PlayerPath,$projectRoot)
$output=Join-Path $projectRoot ('Logs/SwordCoop/'+(Get-Date -Format 'yyyyMMdd-HHmmss'))
New-Item -ItemType Directory -Force -Path $output | Out-Null

function Copy-ProjectTree($source,$target) {
    & robocopy $source $target /E /R:1 /W:1 /NFL /NDL /NJH /NJS /NP | Out-Null
    if($LASTEXITCODE -ge 8) { throw "Could not copy $source to the isolated review project" }
}
function Start-ReviewProcess($file,$arguments) {
    $start=[Diagnostics.ProcessStartInfo]::new()
    $start.FileName=$file
    $start.Arguments=$arguments -join ' '
    $start.WorkingDirectory=$projectRoot
    $start.UseShellExecute=$false
    $start.WindowStyle=[Diagnostics.ProcessWindowStyle]::Hidden
    return [Diagnostics.Process]::Start($start)
}
if(!$SkipBuild) {
    foreach($part in 'Assets','Packages','ProjectSettings') {
        Copy-ProjectTree (Join-Path $projectRoot $part) (Join-Path $reviewProject $part)
    }
    Copy-ProjectTree (Join-Path $projectRoot 'Library/PackageCache') (Join-Path $reviewProject 'Library/PackageCache')
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'SwordCoopPlaytest.cs') -Destination (Join-Path $reviewProject 'Assets/Astral/Runtime/SwordCoopPlaytest.cs')
    $build=Start-ReviewProcess $Editor @('-batchmode','-nographics','-job-worker-count','2','-projectPath',('"{0}"' -f $reviewProject),'-executeMethod','Astral.Editor.PrototypeSetup.BuildWindows','-astralBuildPath',('"{0}"' -f $playerPath),'-quit','-logFile',('"{0}/build.log"' -f $output))
    Write-Output "Building test player (PID $($build.Id)) in $output"
    $build.WaitForExit()
    if($build.ExitCode -ne 0) { throw "Unity build failed. $output/build.log" }
}
$processes=@()
try {
    foreach($role in 'host','client') {
        $processes+=Start-ReviewProcess $playerPath @('-check-sword',$role,('"{0}"' -f $output),'-job-worker-count','2','-screen-fullscreen','0','-screen-width','800','-screen-height','500','-logFile',('"{0}/{1}.log"' -f $output,$role))
        Write-Output "Started $role (PID $($processes[-1].Id))"
    }
    foreach($p in $processes) {
        if(!$p.WaitForExit(330000) -or $p.ExitCode -ne 0) { throw "Sword co-op playtest failed. $output" }
    }
    foreach($role in 'host','client') {
        $report=Get-Content -LiteralPath (Join-Path $output ($role+'.txt'))
        if($report[-1] -notmatch '^PASS ') { throw "Incomplete $role report in $output" }
        Write-Output "$role $($report[-1])"
    }
    Write-Output $output
}
finally {
    foreach($p in $processes) {if(!$p.HasExited) { $p.Kill();$p.WaitForExit() }}
}
