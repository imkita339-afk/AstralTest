param([string]$OutputFile='Logs/VisualReworkReview/VisualHooks.json')
$ErrorActionPreference='Stop'
$visualRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$visualBefore=Join-Path $visualRoot 'Docs/Reports/2026-11-24/VisualReworkChecks'
$visualResults=@()
foreach($visualName in @('AstralPlayer.cs','AstralPlayer.Gravihammer.cs','AstralPlayer.Boomerang.cs')) {
    $visualExpected=[IO.File]::ReadAllText((Join-Path $visualBefore ($visualName+'.before.txt'))).Replace("`r`n","`n")
    if($visualName -eq 'AstralPlayer.Gravihammer.cs') { $visualExpected=$visualExpected.Replace('GravihammerImpact.Create(point,radius,type,','AstralWeaponVfx.Impact(point,radius,type,') }
    $visualActual=[IO.File]::ReadAllText((Join-Path $visualRoot ('Assets/Astral/Runtime/Gameplay/'+$visualName))).Replace("`r`n","`n")
    $visualResults+=@{file=$visualName;pass=$visualActual -ceq $visualExpected;allowedChange=if($visualName -eq 'AstralPlayer.Gravihammer.cs') {'Impact presentation API only'} else {'none'}}
}
$visualRun1=Join-Path $visualRoot 'Logs/VisualReworkReview/Run1/readiness.json'
if(Test-Path -LiteralPath $visualRun1) {
    $visualOriginalInputs=Get-Content -LiteralPath $visualRun1 -Raw | ConvertFrom-Json
    foreach($visualEntry in $visualOriginalInputs.inputs | Where-Object { $_.file -match '^Assets/Astral/(Core/|Runtime/(Gameplay/|World/)|UI/MenuKit/).*\.cs$' }) {
        $visualPath=Join-Path $visualRoot $visualEntry.file
        $visualHash=if(Test-Path -LiteralPath $visualPath) {(Get-FileHash -LiteralPath $visualPath -Algorithm SHA256).Hash.ToLowerInvariant()} else {'missing'}
        $visualResults+=@{file=$visualEntry.file;pass=$visualHash -eq $visualEntry.sha256;allowedChange='none; Core, gameplay/AI, world and MenuKit preserved from Run1'}
    }
}
$visualOutput=Join-Path $visualRoot $OutputFile
New-Item -ItemType Directory -Path (Split-Path -Parent $visualOutput) -Force | Out-Null
$visualResults | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $visualOutput -Encoding utf8
if(@($visualResults | Where-Object {-not $_.pass}).Count -gt 0) { $visualResults | Format-Table;throw 'Unexpected shared combat source difference; inspect before building.' }
Write-Output ('PASS: '+$visualResults.Count+' preserved logic/hook checks; only the approved impact presentation call differs from the pre-rework combat snapshot.')
