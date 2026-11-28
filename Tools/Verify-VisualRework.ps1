param([string]$OutputDirectory='Logs/VisualReworkReview/Run1',[ValidateSet('all','models','world','enemy-motion','vfx','weapon-motion')][string]$Mode='all',[switch]$SkipBuild)
$ErrorActionPreference='Stop'
$visualRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$visualOutput=[IO.Path]::GetFullPath((Join-Path $visualRoot $OutputDirectory))
$visualExe=Join-Path $visualRoot 'Builds/VisualRework-2026-11-24/Astral.exe'
$visualReady=Join-Path $visualRoot 'Docs/Reports/2026-11-24/VisualReworkChecks/readiness.json'
if(-not (Test-Path -LiteralPath $visualReady)) { throw 'Three new reports have not been reviewed and frozen by the integrator; no build/import is started.' }
$visualInputs=Get-Content -LiteralPath $visualReady -Raw | ConvertFrom-Json
if(-not $visualInputs.ready -or $visualInputs.reports.Count -ne 3) { throw 'Visual rework readiness is incomplete.' }
foreach($visualInput in $visualInputs.reports) {
    $visualReport=Join-Path $visualRoot $visualInput.snapshot
    if(-not (Test-Path -LiteralPath $visualReport) -or (Get-FileHash -LiteralPath $visualReport -Algorithm SHA256).Hash.ToLowerInvariant() -ne $visualInput.sha256) { throw "Missing frozen owner readiness snapshot: $visualReport" }
}
if($visualInputs.inputs.Count -lt 20) { throw 'Missing real package/code input manifest.' }
foreach($visualInput in $visualInputs.inputs) {
    if($SkipBuild -and $visualInput.beforeImportOnly) { continue }
    $visualPath=Join-Path $visualRoot $visualInput.file
    if(-not (Test-Path -LiteralPath $visualPath) -or (Get-FileHash -LiteralPath $visualPath -Algorithm SHA256).Hash.ToLowerInvariant() -ne $visualInput.sha256) { throw "A frozen game input changed: $visualPath" }
}
if(Test-Path -LiteralPath $visualOutput) { throw 'Choose a fresh output directory; previous evidence is preserved.' }
New-Item -ItemType Directory -Path $visualOutput | Out-Null
& (Join-Path $PSScriptRoot 'Check-VisualReworkBaseline.ps1') -OutputFile (Join-Path $OutputDirectory 'PreservedBaseline-before.json')
& (Join-Path $PSScriptRoot 'Check-VisualReworkHooks.ps1') -OutputFile (Join-Path $OutputDirectory 'VisualHooks-before.json')
function Start-VisualProcess([string]$visualFile,[string]$visualArguments) {
    $visualStart=[Diagnostics.ProcessStartInfo]::new()
    $visualStart.FileName=$visualFile;$visualStart.WorkingDirectory=$visualRoot;$visualStart.UseShellExecute=$false
    $visualStart.WindowStyle=[Diagnostics.ProcessWindowStyle]::Hidden;$visualStart.Arguments=$visualArguments
    return [Diagnostics.Process]::Start($visualStart)
}
if(-not $SkipBuild) {
    $visualEditor='E:/Unity/Hub/Editor/6000.3.29f1/Editor/Unity.exe'
    $visualBuild=Start-VisualProcess $visualEditor ('-batchmode -nographics -projectPath "'+$visualRoot+'" -executeMethod Astral.Editor.VisualReworkBuild.Build -astralBuildPath "'+$visualExe+'" -quit -logFile "'+(Join-Path $visualOutput 'Build.log')+'"')
    $visualBuild.WaitForExit();if($visualBuild.ExitCode -ne 0) { throw 'Visual rework build failed; inspect Build.log.' }
}
if(-not (Test-Path -LiteralPath $visualExe)) { throw 'The new VisualRework executable does not exist.' }
& (Join-Path $PSScriptRoot 'Check-VisualReworkBaseline.ps1') -OutputFile (Join-Path $OutputDirectory 'PreservedBaseline-after.json')
& (Join-Path $PSScriptRoot 'Check-VisualReworkHooks.ps1') -OutputFile (Join-Path $OutputDirectory 'VisualHooks-after.json')
$visualReview=Start-VisualProcess $visualExe ('-astral-visual-rework-review "'+$visualOutput+'" -astral-visual-rework-mode '+$Mode+' -screen-width 1438 -screen-height 898 -screen-fullscreen 0 -logFile "'+(Join-Path $visualOutput 'Player.log')+'"')
$visualReview.WaitForExit()
if($visualReview.ExitCode -ne 0) { throw 'Visual evidence run failed; inspect verification.txt and Player.log.' }
$visualResult=Get-Content -LiteralPath (Join-Path $visualOutput 'verification.txt') -Raw
if($visualResult -notmatch 'RESULT 0 / checks') { throw 'The opt-in visual scenario did not complete.' }
Write-Output 'Visual evidence rendered. Technical completion is not artistic approval; inspect the actual images and sequences against concepts.'
