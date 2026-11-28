param([string]$OutputDirectory='Logs\GravihammerReview',[switch]$SkipBuild)
$ErrorActionPreference='Stop'
$hammerRoot=Split-Path -Parent $PSScriptRoot
$hammerExe=Join-Path $hammerRoot 'Builds\Tower\Astral.exe'
$hammerOutput=[IO.Path]::GetFullPath((Join-Path $hammerRoot $OutputDirectory))
if (Test-Path -LiteralPath (Join-Path $hammerOutput 'host.txt')) { throw 'Choose a new output directory for this review; previous reports are preserved.' }
New-Item -ItemType Directory -Path $hammerOutput -Force | Out-Null
if (-not $SkipBuild) {
    $hammerBuild=Start-Process -FilePath 'E:\Unity\Hub\Editor\6000.3.29f1\Editor\Unity.exe' -ArgumentList @('-batchmode','-nographics','-projectPath',('"'+$hammerRoot+'"'),'-executeMethod','Astral.Editor.PrototypeSetup.BuildWindows','-astralBuildPath','Builds/Tower/Astral.exe','-quit','-logFile',('"'+(Join-Path $hammerOutput 'Build.log')+'"')) -WindowStyle Hidden -Wait -PassThru
    if ($hammerBuild.ExitCode -ne 0) { throw "Build failed: $($hammerBuild.ExitCode). See Build.log." }
}
$hammerProcesses=@()
foreach ($hammerRole in @('host','client')) {
    # These interactive game windows must be visible for Unity's actual GPU/GUI captures.
    # Launch our locally compiled binary directly, without ShellExecute's file-open UI.
    $hammerStart=[Diagnostics.ProcessStartInfo]::new()
    $hammerStart.FileName=$hammerExe
    $hammerStart.WorkingDirectory=$hammerRoot
    $hammerStart.UseShellExecute=$false
    $hammerStart.WindowStyle=[Diagnostics.ProcessWindowStyle]::Normal
    $hammerStart.Arguments=@('-astral-hammer-review',$hammerRole,'-astral-hammer-output',('"'+$hammerOutput+'"'),'-screen-width','1440','-screen-height','900','-logFile',('"'+(Join-Path $hammerOutput ($hammerRole+'-Player.log'))+'"')) -join ' '
    $hammerProcesses+=[Diagnostics.Process]::Start($hammerStart)
}
$hammerProcesses | ForEach-Object { $_.Id }
foreach ($hammerProcess in $hammerProcesses) { $hammerProcess.WaitForExit() }
Get-Content (Join-Path $hammerOutput 'host.txt'),(Join-Path $hammerOutput 'client.txt')
if ($hammerProcesses.Where({$_.ExitCode -ne 0}).Count -gt 0) { throw 'Gravihammer integration review failed. See host.txt and client.txt.' }
