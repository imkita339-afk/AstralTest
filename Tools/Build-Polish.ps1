param(
    [Parameter(Mandatory=$true)][ValidatePattern('^[A-Za-z0-9-]+$')][string]$Revision,
    [string]$OutputDirectory='Logs/PolishReview/Build1'
)
$ErrorActionPreference='Stop'
$astralPolishRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
Push-Location -LiteralPath $astralPolishRoot
try {
    $astralPolishChecks='Docs/Reports/2026-11-26-polish/checks'
    $astralPolishSnapshot=$astralPolishChecks+'/Readiness-'+$Revision
    $astralPolishOutput=[IO.Path]::GetFullPath((Join-Path $astralPolishRoot $OutputDirectory))
    if(Test-Path -LiteralPath $astralPolishSnapshot) { throw 'Choose a new readiness revision; previous evidence is preserved.' }
    if(Test-Path -LiteralPath $astralPolishOutput) { throw 'Choose a fresh build log directory.' }
    foreach($astralPolishOwner in @('planets','enemies','world','interface','inventory')) {
        $astralPolishHeader=(Get-Content -LiteralPath ("Docs/Reports/2026-11-26-polish/$astralPolishOwner.md") -TotalCount 5) -join "`n"
        if($astralPolishHeader -notmatch 'READY_FOR_INTEGRATION') { throw "Owner package is not READY_FOR_INTEGRATION: $astralPolishOwner" }
    }
    function Test-PolishProtected([string]$astralPolishWhen) {
        $astralPolishBaseline=Get-Content -LiteralPath ($astralPolishChecks+'/combat-baseline.json') -Raw | ConvertFrom-Json
        $astralPolishQueryProof=Get-Content -LiteralPath ($astralPolishChecks+'/SlimeBodyHooks/authorized-query-hashes.json') -Raw | ConvertFrom-Json
        $astralPolishQueryCount=0
        foreach($astralPolishProtected in $astralPolishBaseline.files) {
            $astralPolishActual=(Get-FileHash -LiteralPath $astralPolishProtected.file -Algorithm SHA256).Hash.ToLowerInvariant()
            if($astralPolishActual -ne $astralPolishProtected.sha256) {
                # The new three-body slime requires player hit queries in these two
                # partials. Preserve the original baseline and allow only the exact
                # reviewed delta, never a blanket rebaseline of hammer gameplay.
                $astralPolishAllowed=@($astralPolishQueryProof.files | Where-Object {
                    $_.file -eq $astralPolishProtected.file -and $_.beforeSha256 -eq $astralPolishProtected.sha256 -and $_.afterSha256 -eq $astralPolishActual
                })
                if($astralPolishProtected.file -notin @('Assets/Astral/Runtime/Gameplay/AstralPlayer.Gravihammer.cs','Assets/Astral/Runtime/Gameplay/AstralPlayer.Boomerang.cs') -or
                   $astralPolishAllowed.Count -ne 1 -or (Get-FileHash -LiteralPath $astralPolishAllowed[0].beforeSnapshot -Algorithm SHA256).Hash.ToLowerInvariant() -ne $astralPolishProtected.sha256) {
                    throw ('Protected hammer rules/model or old Run5 changed '+$astralPolishWhen+': '+$astralPolishProtected.file)
                }
                $astralPolishQueryCount++
            }
        }
        Write-Output ("Protected fingerprints PASS $astralPolishWhen / $($astralPolishBaseline.files.Count-$astralPolishQueryCount) exact / $astralPolishQueryCount reviewed distributed-body query deltas")
    }
    Test-PolishProtected 'before import'
    foreach($astralPolishMeta in (Get-ChildItem -LiteralPath 'Assets/Astral' -Recurse -Filter '*.meta')) {
        $astralPolishGuid=[regex]::Match([IO.File]::ReadAllText($astralPolishMeta.FullName),'(?m)^guid:\s*([^\r\n]+)').Groups[1].Value.Trim()
        if($astralPolishGuid -notmatch '^[0-9a-fA-F]{32}$') { throw ('Unity would ignore an asset with malformed meta GUID: '+$astralPolishMeta.FullName) }
    }
    $astralPolishPackageFiles=@(
        'Docs/Reports/2026-11-26-polish/PlanetsChecks/runtime-manifest.json',
        'Docs/Reports/2026-11-26-polish/EnemyChecks/game-package-sha256.json',
        'Docs/Reports/2026-11-26-polish/world-package-manifest.json',
        'Docs/Reports/2026-11-26-polish/interface-runtime-manifest.json',
        'Docs/Reports/2026-11-26-polish/InventoryChecks/source-manifest.json'
    )
    $astralEnemyReady=Get-Content -LiteralPath 'Docs/Reports/2026-11-26-polish/EnemyChecks/ready.json' -Raw | ConvertFrom-Json
    if($astralEnemyReady.status -ne 'READY_FOR_INTEGRATION' -or -not $astralEnemyReady.runtime_frozen -or
       (Get-FileHash -LiteralPath $astralPolishPackageFiles[1] -Algorithm SHA256).Hash.ToLowerInvariant() -ne $astralEnemyReady.manifest_sha256) {
        throw 'Enemy ready revision does not match its current frozen game manifest.'
    }
    $astralPolishPriorBuild=$null;$astralPolishPriorReady=$null;$astralPolishSerialization=@()
    if(Test-Path -LiteralPath 'Builds/Polish-2026-11-26/Polish-manifest.json') {
        $astralPolishPriorBuild=Get-Content -LiteralPath 'Builds/Polish-2026-11-26/Polish-manifest.json' -Raw | ConvertFrom-Json
        $astralPolishPriorReadiness=Join-Path (Split-Path -Parent $astralPolishPriorBuild.reviewedReports[0].snapshot) 'readiness.json'
        if((Test-Path -LiteralPath $astralPolishPriorReadiness) -and (Get-FileHash -LiteralPath $astralPolishPriorReadiness -Algorithm SHA256).Hash -eq $astralPolishPriorBuild.readinessSha256) {
            $astralPolishPriorReady=Get-Content -LiteralPath $astralPolishPriorReadiness -Raw | ConvertFrom-Json
        }
    }
    foreach($astralPolishPackageFile in $astralPolishPackageFiles) {
        $astralPolishPackage=Get-Content -LiteralPath $astralPolishPackageFile -Raw | ConvertFrom-Json
        $astralPolishEntries=if($astralPolishPackage -is [array]) { $astralPolishPackage } elseif($astralPolishPackage.files -is [array]) { $astralPolishPackage.files } else {
            $astralPolishDictionary=if($astralPolishPackage.files) {$astralPolishPackage.files} else {$astralPolishPackage}
            $astralPolishDictionary.PSObject.Properties | ForEach-Object { @{path=$_.Name;sha256=$_.Value} }
        }
        foreach($astralPolishEntry in $astralPolishEntries) {
            $astralPolishEntryHash=(Get-FileHash -LiteralPath $astralPolishEntry.path -Algorithm SHA256).Hash
            if($astralPolishEntryHash -ne $astralPolishEntry.sha256) {
                # A successful Unity save/reimport may canonicalize native YAML. Accept
                # only that exact previously validated value, from the SAME owner package.
                # Code, shaders, images and arbitrary later native edits never get this exception.
                $astralPolishPriorPackage=@($astralPolishPriorReady.packages | Where-Object { $_.file -eq $astralPolishPackageFile })
                $astralPolishPriorInput=@($astralPolishPriorBuild.importedInputs | Where-Object { $_.file -eq $astralPolishEntry.path.Replace('\','/') })
                if($astralPolishPriorReady -and [IO.Path]::GetExtension($astralPolishEntry.path) -in @('.meta','.asset','.mat','.prefab','.unity') -and
                   $astralPolishPriorPackage.Count -eq 1 -and $astralPolishPriorPackage[0].sha256 -eq (Get-FileHash -LiteralPath $astralPolishPackageFile -Algorithm SHA256).Hash -and
                   $astralPolishPriorInput.Count -eq 1 -and $astralPolishPriorInput[0].beforeImportOnly -and $astralPolishPriorInput[0].sha256 -eq $astralPolishEntryHash) {
                    $astralPolishSerialization+=@{file=$astralPolishEntry.path;sha256=$astralPolishEntryHash.ToLowerInvariant();reason='Exact native YAML value recorded after successful Unity owner validation/build'}
                    Write-Output ('Verified prior Unity serialization: '+$astralPolishEntry.path)
                }
                else { throw ('Frozen owner package differs from its manifest: '+$astralPolishEntry.path) }
            }
        }
        Write-Output ('Reviewed owner fingerprints PASS: '+$astralPolishPackageFile)
    }
    New-Item -ItemType Directory -Path $astralPolishSnapshot,$astralPolishOutput | Out-Null
    $astralPolishReports=@(foreach($astralPolishOwner in @('planets','enemies','world','interface','inventory')) {
        $astralPolishFile="Docs/Reports/2026-11-26-polish/$astralPolishOwner.md"
        $astralPolishCopy="$astralPolishSnapshot/$astralPolishOwner.md"
        [IO.File]::WriteAllBytes((Join-Path $astralPolishRoot $astralPolishCopy),[IO.File]::ReadAllBytes((Join-Path $astralPolishRoot $astralPolishFile)))
        @{file=$astralPolishFile;snapshot=$astralPolishCopy;sha256=(Get-FileHash -LiteralPath $astralPolishCopy -Algorithm SHA256).Hash.ToLowerInvariant()}
    })
    $astralPolishPackages=@(foreach($astralPolishPackageFile in $astralPolishPackageFiles) {
        $astralPolishPackageCopy=Join-Path $astralPolishSnapshot ([IO.Path]::GetFileName($astralPolishPackageFile))
        Copy-Item -LiteralPath $astralPolishPackageFile -Destination $astralPolishPackageCopy
        @{file=$astralPolishPackageFile;snapshot=$astralPolishPackageCopy;sha256=(Get-FileHash -LiteralPath $astralPolishPackageCopy -Algorithm SHA256).Hash.ToLowerInvariant()}
    })
    Copy-Item -LiteralPath 'Docs/Reports/2026-11-26-polish/EnemyChecks/ready.json' -Destination (Join-Path $astralPolishSnapshot 'enemy-ready.json')
    Copy-Item -LiteralPath ($astralPolishChecks+'/SlimeBodyHooks/authorized-query-hashes.json') -Destination (Join-Path $astralPolishSnapshot 'authorized-query-hashes.json')
    $astralPolishFiles=@(rg --files Assets/Astral ProjectSettings Packages)
    if($LASTEXITCODE -ne 0) { throw 'Cannot inventory the frozen game files.' }
    $astralPolishInputs=@(foreach($astralPolishFile in ($astralPolishFiles | Sort-Object -Unique)) {
        @{file=$astralPolishFile.Replace('\','/');sha256=(Get-FileHash -LiteralPath $astralPolishFile -Algorithm SHA256).Hash.ToLowerInvariant();
          beforeImportOnly=[IO.Path]::GetExtension($astralPolishFile) -in @('.meta','.asset','.mat','.prefab','.unity')}
    })
    $astralPolishReadiness="$astralPolishSnapshot/readiness.json"
    @{ready=$true;revision=$Revision;enemyRevision=$astralEnemyReady.revision;reviewedUtc=[DateTime]::UtcNow.ToString('o');reports=$astralPolishReports;packages=$astralPolishPackages;nativeSerialization=$astralPolishSerialization;inputs=$astralPolishInputs;
      note='All five owner packages explicitly READY. Later Docs additions are allowed; native serialization is verified by owner installers/validators and post-import hashes.'} |
        ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $astralPolishReadiness -Encoding utf8
    $astralPolishStart=[Diagnostics.ProcessStartInfo]::new()
    $astralPolishStart.FileName='E:/Unity/Hub/Editor/6000.3.29f1/Editor/Unity.exe'
    $astralPolishStart.WorkingDirectory=$astralPolishRoot;$astralPolishStart.UseShellExecute=$false
    $astralPolishStart.WindowStyle=[Diagnostics.ProcessWindowStyle]::Hidden
    $astralPolishStart.Arguments='-batchmode -nographics -projectPath "'+$astralPolishRoot+'" -executeMethod Astral.Editor.PolishBuild.Build -astralBuildPath "'+(Join-Path $astralPolishRoot 'Builds/Polish-2026-11-26/Astral.exe')+'" -astralPolishReadiness "'+$astralPolishReadiness+'" -quit -logFile "'+(Join-Path $astralPolishOutput 'Build.log')+'"'
    $astralPolishProcess=[Diagnostics.Process]::Start($astralPolishStart)
    ('Unity pid '+$astralPolishProcess.Id) | Set-Content -LiteralPath (Join-Path $astralPolishOutput 'processes.txt')
    Write-Output ('Started sole integration Unity pid '+$astralPolishProcess.Id)
    $astralPolishProcess.WaitForExit()
    ('exit '+$astralPolishProcess.ExitCode) | Add-Content -LiteralPath (Join-Path $astralPolishOutput 'processes.txt')
    if($astralPolishProcess.ExitCode -ne 0) { throw ('Polish import/build failed: '+$astralPolishProcess.ExitCode+'; inspect Build.log.') }
    Test-PolishProtected 'after build'
    Write-Output 'New Polish development player built. Actual GPU, host/client and rendered motion review remain required.'
}
finally { Pop-Location }
