param([string[]]$Reviews=@('vfx','menu','motion','tower','progression'),[string]$OutputDirectory='Logs/CombatReworkReview/Integrated1',[string]$Executable='Builds/CombatRework-2026-11-24/Astral.exe')
$ErrorActionPreference='Stop'
$reviewRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$reviewExe=[IO.Path]::GetFullPath((Join-Path $reviewRoot $Executable))
if(-not (Test-Path -LiteralPath $reviewExe)) { throw "Review executable does not exist: $reviewExe" }
$reviewOutput=[IO.Path]::GetFullPath((Join-Path $reviewRoot $OutputDirectory))
New-Item -ItemType Directory -Force -Path $reviewOutput | Out-Null
function Start-Review([string]$reviewArgs,[string]$reviewLog) {
    $reviewStart=[Diagnostics.ProcessStartInfo]::new()
    $reviewStart.FileName=$reviewExe;$reviewStart.WorkingDirectory=$reviewRoot;$reviewStart.UseShellExecute=$false
    $reviewStart.WindowStyle=[Diagnostics.ProcessWindowStyle]::Hidden
    $reviewStart.Arguments=$reviewArgs+' -screen-width 1438 -screen-height 898 -screen-fullscreen 0 -logFile "'+$reviewLog+'"'
    return [Diagnostics.Process]::Start($reviewStart)
}
foreach($review in $Reviews) {
    $reviewDir=Join-Path $reviewOutput $review
    if(Test-Path -LiteralPath $reviewDir) { throw "Use a fresh review directory: $reviewDir" }
    New-Item -ItemType Directory -Path $reviewDir | Out-Null
    switch($review) {
        'vfx' {
            $reviewProcess=Start-Review ('-astral-planet-vfx-review "'+$reviewDir+'"') (Join-Path $reviewDir 'Player.log')
            $reviewProcess.WaitForExit();if($reviewProcess.ExitCode -ne 0) { throw 'VFX review failed' }
        }
        'menu' {
            $reviewProcess=Start-Review ('-astral-menu-review "'+$reviewDir+'"') (Join-Path $reviewDir 'Player.log')
            $reviewProcess.WaitForExit();if($reviewProcess.ExitCode -ne 0) { throw 'Menu review failed' }
        }
        'motion' {
            $reviewProcess=Start-Review ('-astral-menu-motion-review "'+$reviewDir+'"') (Join-Path $reviewDir 'Player.log')
            $reviewDeadline=[DateTime]::UtcNow.AddSeconds(120);$reviewDone=$false
            while(-not $reviewProcess.HasExited -and [DateTime]::UtcNow -lt $reviewDeadline) {
                $reviewText=Get-Content -LiteralPath (Join-Path $reviewDir 'motion-verification.txt') -Raw -ErrorAction SilentlyContinue
                if($reviewText -match 'FAIL ') { $reviewProcess.Kill();throw 'Menu motion review failed' }
                if($reviewText -match 'COMPLETE') { $reviewDone=$true;break }
                Start-Sleep -Milliseconds 250
            }
            if(-not $reviewProcess.HasExited) { [void]$reviewProcess.CloseMainWindow();if(-not $reviewProcess.WaitForExit(3000)) { $reviewProcess.Kill() } }
            if(-not $reviewDone) { throw 'Menu motion review did not complete' }
        }
        'tower' {
            $reviewHost=Start-Review ('-astral-tower-review "'+$reviewDir+'"') (Join-Path $reviewDir 'Host-Player.log')
            $reviewClient=Start-Review ('-astral-tower-review "'+$reviewDir+'" -astral-tower-client') (Join-Path $reviewDir 'Client-Player.log')
            $reviewHost.WaitForExit();$reviewClient.WaitForExit()
            if($reviewHost.ExitCode -ne 0 -or $reviewClient.ExitCode -ne 0) { throw 'Tower host/client review failed' }
        }
        'progression' {
            $reviewHost=Start-Review ('-astral-progression-review host -astral-progression-output "'+$reviewDir+'"') (Join-Path $reviewDir 'host-Player.log')
            $reviewClient=Start-Review ('-astral-progression-review client -astral-progression-output "'+$reviewDir+'"') (Join-Path $reviewDir 'client-Player.log')
            $reviewHost.WaitForExit();$reviewClient.WaitForExit()
            if($reviewHost.ExitCode -ne 0 -or $reviewClient.ExitCode -ne 0) { throw 'Progression host/client review failed' }
        }
    }
    Write-Output "PASS $review"
}
