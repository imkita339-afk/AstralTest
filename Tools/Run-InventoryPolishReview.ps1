param(
    [string]$BuildPath='Builds/Polish-2026-11-26/Astral.exe',
    [string]$OutputDirectory=('Logs/InventoryPolishReview-'+(Get-Date -Format 'yyyyMMdd-HHmmss')),
    [int]$Port=7871
)
$ErrorActionPreference='Stop'
$astralInventoryRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$astralInventoryExe=[IO.Path]::GetFullPath((Join-Path $astralInventoryRoot $BuildPath))
$astralInventoryOutput=[IO.Path]::GetFullPath((Join-Path $astralInventoryRoot $OutputDirectory))
if(-not (Test-Path -LiteralPath $astralInventoryExe)) { throw 'Build the integrated development player first.' }
if(Test-Path -LiteralPath $astralInventoryOutput) { throw 'Use a fresh output directory; existing evidence is preserved.' }
if($Port -lt 1024 -or $Port -gt 65535) { throw 'Choose an unused developer port between 1024 and 65535.' }
New-Item -ItemType Directory -Path $astralInventoryOutput -Force | Out-Null
$astralInventoryProcesses=@()
foreach($astralInventoryRole in @('host','client')) {
    $astralInventoryStart=[Diagnostics.ProcessStartInfo]::new()
    $astralInventoryStart.FileName=$astralInventoryExe
    $astralInventoryStart.WorkingDirectory=$astralInventoryRoot
    $astralInventoryStart.UseShellExecute=$false
    $astralInventoryStart.WindowStyle=[Diagnostics.ProcessWindowStyle]::Hidden
    $astralInventoryStart.Arguments='-astral-inventory-polish-review '+$astralInventoryRole+' -astral-inventory-polish-output "'+$astralInventoryOutput+'" -astral-inventory-polish-port '+$Port+' -logFile "'+(Join-Path $astralInventoryOutput ($astralInventoryRole+'-Player.log'))+'"'
    $astralInventoryProcess=[Diagnostics.Process]::Start($astralInventoryStart)
    $astralInventoryProcesses+=$astralInventoryProcess
    Add-Content -LiteralPath (Join-Path $astralInventoryOutput 'processes.txt') -Value ($astralInventoryRole+' pid '+$astralInventoryProcess.Id)
}
foreach($astralInventoryProcess in $astralInventoryProcesses) {
    if(-not $astralInventoryProcess.WaitForExit(240000)) { throw ('Review timeout; inspect its own recorded processes in '+$astralInventoryOutput) }
}
foreach($astralInventoryRole in @('host','client')) { Get-Content -LiteralPath (Join-Path $astralInventoryOutput "$astralInventoryRole/checks.txt") }
if($astralInventoryProcesses.Where({$_.ExitCode -ne 0}).Count -gt 0) { throw 'Inventory host/client review failed; preserve logs and state CSV.' }
