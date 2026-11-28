param([string]$OutputDirectory='Logs/PolishReview/Hammer1')
$ErrorActionPreference='Stop'
$astralHammerRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$astralHammerExe=Join-Path $astralHammerRoot 'Builds/Polish-2026-11-26/Astral.exe'
$astralHammerManifest=Join-Path $astralHammerRoot 'Builds/Polish-2026-11-26/Polish-manifest.json'
$astralHammerOutput=[IO.Path]::GetFullPath((Join-Path $astralHammerRoot $OutputDirectory))
if(-not (Test-Path -LiteralPath $astralHammerManifest)) { throw 'Build all five integrated polish packages first.' }
$astralHammerBuild=Get-Content -LiteralPath $astralHammerManifest -Raw | ConvertFrom-Json
if((Get-FileHash -LiteralPath $astralHammerExe -Algorithm SHA256).Hash.ToLowerInvariant() -ne $astralHammerBuild.executableSha256 -or
   (Get-FileHash -LiteralPath (Join-Path $astralHammerRoot 'Builds/Polish-2026-11-26/Astral_Data/Managed/Astral.Runtime.dll') -Algorithm SHA256).Hash.ToLowerInvariant() -ne $astralHammerBuild.runtimeSha256) {
    throw 'The integrated player does not match its build manifest.'
}
if(Test-Path -LiteralPath $astralHammerOutput) { throw 'Choose a fresh output directory; previous evidence is preserved.' }
New-Item -ItemType Directory -Path $astralHammerOutput | Out-Null
$astralHammerStart=[Diagnostics.ProcessStartInfo]::new()
$astralHammerStart.FileName=$astralHammerExe;$astralHammerStart.WorkingDirectory=$astralHammerRoot
$astralHammerStart.UseShellExecute=$false;$astralHammerStart.WindowStyle=[Diagnostics.ProcessWindowStyle]::Hidden
$astralHammerStart.Arguments='-astral-visual-rework-review "'+$astralHammerOutput+'" -astral-visual-rework-mode hammer-polish -screen-width 1438 -screen-height 898 -screen-fullscreen 0 -logFile "'+(Join-Path $astralHammerOutput 'Player.log')+'"'
$astralHammerProcess=[Diagnostics.Process]::Start($astralHammerStart)
('player pid '+$astralHammerProcess.Id) | Set-Content -LiteralPath (Join-Path $astralHammerOutput 'processes.txt')
Write-Output ('Started opt-in actual hammer capture pid '+$astralHammerProcess.Id)
$astralHammerProcess.WaitForExit()
('exit '+$astralHammerProcess.ExitCode) | Add-Content -LiteralPath (Join-Path $astralHammerOutput 'processes.txt')
if($astralHammerProcess.ExitCode -ne 0) { throw 'Actual hammer pose/contact review failed; inspect verification.txt and contact.csv.' }
$astralHammerResult=Get-Content -LiteralPath (Join-Path $astralHammerOutput 'verification.txt') -Raw
if($astralHammerResult -notmatch 'RESULT 0 / checks') { throw 'Actual hammer capture did not complete.' }
Write-Output $astralHammerResult
Write-Output 'Actual rig contact checks complete. Inspect the rendered pair for readable face contact and weight; this does not declare user artistic approval.'
