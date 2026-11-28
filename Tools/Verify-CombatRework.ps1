param([string]$OutputDirectory='Logs/CombatReworkReview/Run1',[switch]$SkipBuild,[string]$Executable='Builds/CombatRework-2026-11-24/Astral.exe',[switch]$Motion)
$ErrorActionPreference='Stop'
$combatRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$combatOutput=[IO.Path]::GetFullPath((Join-Path $combatRoot $OutputDirectory))
$combatExe=[IO.Path]::GetFullPath((Join-Path $combatRoot $Executable))
if(Test-Path -LiteralPath (Join-Path $combatOutput 'host.txt')) { throw 'Choose a new review directory; previous reports are preserved.' }
New-Item -ItemType Directory -Path $combatOutput -Force | Out-Null
if(-not $SkipBuild) {
    $combatBuild=Start-Process -FilePath 'E:/Unity/Hub/Editor/6000.3.29f1/Editor/Unity.exe' -ArgumentList @('-batchmode','-nographics','-projectPath',('"'+$combatRoot+'"'),'-executeMethod','Astral.Editor.CombatReworkVerification.Build','-astralBuildPath',('"'+$Executable+'"'),'-quit','-logFile',('"'+(Join-Path $combatOutput 'Build.log')+'"')) -WindowStyle Hidden -PassThru
    $combatBuild.WaitForExit()
    if($combatBuild.ExitCode -ne 0) { throw "Build failed: $($combatBuild.ExitCode). See Build.log." }
}
$combatProcesses=@()
foreach($combatRole in @('host','client')) {
    $combatStart=[Diagnostics.ProcessStartInfo]::new()
    $combatStart.FileName=$combatExe;$combatStart.WorkingDirectory=$combatRoot;$combatStart.UseShellExecute=$false
    $combatStart.WindowStyle=[Diagnostics.ProcessWindowStyle]::Hidden
    $combatStart.Arguments=@('-astral-hammer-review',$combatRole,'-astral-hammer-output',('"'+$combatOutput+'"'),'-screen-width','1438','-screen-height','898','-screen-fullscreen','0','-logFile',('"'+(Join-Path $combatOutput ($combatRole+'-Player.log'))+'"')) -join ' '
    if($Motion) { $combatStart.Arguments+=' -astral-hammer-motion' }
    $combatProcesses+=[Diagnostics.Process]::Start($combatStart)
}
$combatProcesses | Select-Object Id,ProcessName
foreach($combatProcess in $combatProcesses) { $combatProcess.WaitForExit() }
Get-Content (Join-Path $combatOutput 'host.txt'),(Join-Path $combatOutput 'client.txt')
if($combatProcesses.Where({$_.ExitCode -ne 0}).Count -gt 0) { throw 'Combat integration review failed. See host.txt and client.txt.' }
