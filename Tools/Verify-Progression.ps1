param([string]$OutputDirectory=('Logs\ProgressionReview-'+(Get-Date -Format 'yyyyMMdd-HHmmss')))
$ErrorActionPreference='Stop'
$astralProgressionRoot=Split-Path -Parent $PSScriptRoot
$astralProgressionExe=Join-Path $astralProgressionRoot 'Builds\Tower\Astral.exe'
$astralProgressionOutput=[IO.Path]::GetFullPath((Join-Path $astralProgressionRoot $OutputDirectory))
if (-not (Test-Path -LiteralPath $astralProgressionExe)) { throw 'Build the Windows prototype first.' }
if (Test-Path -LiteralPath (Join-Path $astralProgressionOutput 'host.txt')) { throw 'Choose a new output directory; existing reports are preserved.' }
New-Item -ItemType Directory -Path $astralProgressionOutput -Force | Out-Null
$astralProgressionProcesses=@()
foreach($astralProgressionRole in @('host','client')) {
    $astralProgressionStart=[Diagnostics.ProcessStartInfo]::new()
    $astralProgressionStart.FileName=$astralProgressionExe
    $astralProgressionStart.WorkingDirectory=$astralProgressionRoot
    $astralProgressionStart.UseShellExecute=$false
    $astralProgressionStart.WindowStyle=[Diagnostics.ProcessWindowStyle]::Hidden
    $astralProgressionStart.Arguments='-astral-progression-review '+$astralProgressionRole+' -astral-progression-output "'+$astralProgressionOutput+'" -logFile "'+(Join-Path $astralProgressionOutput ($astralProgressionRole+'-Player.log'))+'"'
    $astralProgressionProcesses+=[Diagnostics.Process]::Start($astralProgressionStart)
}
foreach($astralProgressionProcess in $astralProgressionProcesses) { $astralProgressionProcess.WaitForExit() }
Get-Content (Join-Path $astralProgressionOutput 'host.txt'),(Join-Path $astralProgressionOutput 'client.txt')
if($astralProgressionProcesses.Where({$_.ExitCode -ne 0}).Count -gt 0) { throw 'Progression host/client verification failed; see reports.' }
