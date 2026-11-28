param([Parameter(Mandatory=$true)][ValidatePattern('^[A-Za-z0-9-]+$')][string]$Revision)
$ErrorActionPreference='Stop'
$visualRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
Push-Location -LiteralPath $visualRoot
try {
    $visualChecks='Docs/Reports/2026-11-24/VisualReworkChecks'
    $visualSnapshotDirectory=$visualChecks+'/Readiness-'+$Revision
    if(Test-Path -LiteralPath $visualSnapshotDirectory) { throw 'Choose a new readiness revision; preserve the previous snapshots.' }
    # The integrator reads the complete contracts before invoking this. This guard only prevents an accidental early launch.
    foreach($visualName in @('enemies','props','vfx')) {
        $visualHeader=(Get-Content -LiteralPath ('Docs/Reports/2026-11-24/'+$visualName+'-rework.md') -TotalCount 5) -join "`n"
        if($visualHeader -notmatch 'READY_FOR_INTEGRATION|Статус: \*\*READY') { throw "The reviewed owner package is not READY: $visualName" }
    }
    New-Item -ItemType Directory -Path $visualSnapshotDirectory | Out-Null
    $visualReviewed=@()
    foreach($visualName in @('enemies','props','vfx')) {
        $visualFile='Docs/Reports/2026-11-24/'+$visualName+'-rework.md'
        $visualSnapshot=$visualSnapshotDirectory+'/'+$visualName+'-rework.md'
        [IO.File]::WriteAllBytes((Join-Path $visualRoot $visualSnapshot),[IO.File]::ReadAllBytes((Join-Path $visualRoot $visualFile)))
        $visualReviewed+=@{file=$visualFile;snapshot=$visualSnapshot;sha256=(Get-FileHash -LiteralPath $visualSnapshot -Algorithm SHA256).Hash.ToLowerInvariant()}
    }
    $visualFiles=@(rg --files Assets/Astral/Core Assets/Astral/Runtime Assets/Astral/UI/MenuKit Assets/Astral/Resources Assets/Astral/Art/Enemies/Cemetery/v2 Assets/Astral/Art/Environment/Props-v2 Assets/Astral/Editor)
    $visualFiles+='Assets/Astral/Content/Environment.asset'
    $visualFrozen=@(foreach($visualFile in ($visualFiles | Sort-Object -Unique)) {
        @{file=$visualFile.Replace('\','/');sha256=(Get-FileHash -LiteralPath $visualFile -Algorithm SHA256).Hash.ToLowerInvariant();beforeImportOnly=[IO.Path]::GetExtension($visualFile) -in @('.meta','.asset','.mat','.prefab')}
    })
    @{ready=$true;revision=$Revision;reviewedUtc=[DateTime]::UtcNow.ToString('o');reports=$visualReviewed;inputs=$visualFrozen;
        note='Reviewed READY snapshots and real game inputs. Later Docs additions are allowed; native YAML may be reserialized and must then pass actual importer/baseline checks.'} |
        ConvertTo-Json -Depth 6 | Set-Content -LiteralPath ($visualChecks+'/readiness.json') -Encoding utf8
    Write-Output ('Frozen '+$visualFrozen.Count+' real game inputs and3 reviewed READY snapshots: '+$Revision)
}
finally { Pop-Location }
