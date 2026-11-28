param([string]$OutputFile='Logs/VisualReworkReview/PreservedBaseline.json')
$ErrorActionPreference='Stop'
$visualRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$visualBaseline=Get-Content -LiteralPath (Join-Path $visualRoot 'Docs/Reports/2026-11-24/VisualReworkChecks/baseline.json') -Raw | ConvertFrom-Json
$visualResults=@()
foreach($visualEntry in $visualBaseline.files) {
    $visualPath=Join-Path $visualRoot $visualEntry.file
    $visualActual=if(Test-Path -LiteralPath $visualPath) {(Get-FileHash -LiteralPath $visualPath -Algorithm SHA256).Hash.ToLowerInvariant()} else {'missing'}
    $visualResults+=@{kind='preserved source or reference';file=$visualEntry.file;pass=$visualActual -eq $visualEntry.sha256;expected=$visualEntry.sha256;actual=$visualActual}
}
$visualLibrary=Get-Content -LiteralPath (Join-Path $visualRoot 'Assets/Astral/Content/Environment.asset') -Raw
foreach($visualEntry in $visualBaseline.colliders) {
    $visualMatch=[regex]::Match($visualLibrary,('- Id: '+[regex]::Escape($visualEntry.id)+'\r?\n.*?ColliderSize: \{x: ([^,]+), y: ([^,]+), z: ([^}]+)\}'),[Text.RegularExpressions.RegexOptions]::Singleline)
    $visualPass=$visualMatch.Success
    if($visualPass) {
        for($axis=0;$axis -lt 3;$axis++) {
            $visualExpected=@($visualEntry.x,$visualEntry.y,$visualEntry.z)[$axis]
            $visualValue=[float]::Parse($visualMatch.Groups[$axis+1].Value,[Globalization.CultureInfo]::InvariantCulture)
            $visualPass=$visualPass -and [Math]::Abs($visualValue-$visualExpected) -lt .00001
        }
    }
    $visualResults+=@{kind='collider footprint';file=$visualEntry.id;pass=$visualPass}
}
$visualOutput=Join-Path $visualRoot $OutputFile
New-Item -ItemType Directory -Path (Split-Path -Parent $visualOutput) -Force | Out-Null
$visualResults | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $visualOutput -Encoding utf8
$visualFailed=@($visualResults | Where-Object {-not $_.pass})
if($visualFailed.Count -gt 0) { $visualFailed | Format-List;throw 'Preserved baseline changed; inspect the differences before building.' }
Write-Output "PASS: $($visualResults.Count) preserved source/reference/collider checks."
