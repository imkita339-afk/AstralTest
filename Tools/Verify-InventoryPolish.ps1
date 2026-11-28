param([string]$OutputDirectory='Docs/Reports/2026-11-26-polish/InventoryChecks')
$ErrorActionPreference='Stop'
$astralInventoryRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$astralInventoryOutput=[IO.Path]::GetFullPath((Join-Path $astralInventoryRoot $OutputDirectory))
New-Item -ItemType Directory -Path $astralInventoryOutput -Force | Out-Null
$astralInventoryOldTrace=$env:ASTRAL_INVENTORY_TRACE
try {
    $env:ASTRAL_INVENTORY_TRACE=Join-Path $astralInventoryOutput 'model-state.csv'
    $astralInventoryDotnet=Join-Path $env:ProgramFiles 'dotnet/dotnet.exe'
    & $astralInventoryDotnet run --project (Join-Path $astralInventoryRoot 'Tests/Astral.Core.Tests.csproj') 2>&1 | Tee-Object -FilePath (Join-Path $astralInventoryOutput 'core-checks.log')
    if($LASTEXITCODE -ne 0) { throw "Inventory/core verification failed ($LASTEXITCODE)." }
} finally { $env:ASTRAL_INVENTORY_TRACE=$astralInventoryOldTrace }
Write-Output 'Model verification only: Unity input, NGO weaving and two-process play remain integration checks.'
