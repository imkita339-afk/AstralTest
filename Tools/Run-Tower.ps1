param(
    [ValidateSet('Random','Cemetery','Mycelium','WasteChute')][string]$Biome='Random',
    [Nullable[int]]$Seed=$null
)
$ErrorActionPreference='Stop'
$astralTowerRoot=Split-Path -Parent $PSScriptRoot
$astralTowerExe=Join-Path $astralTowerRoot 'Builds\Tower\Astral.exe'
if (-not (Test-Path -LiteralPath $astralTowerExe)) { throw 'Builds/Tower/Astral.exe is missing. Build the Windows prototype first.' }
$astralTowerArguments=@()
if ($null -ne $Seed) { $astralTowerArguments+=@('-astralSeed',"$Seed") }
if ($Biome -ne 'Random') {
    $astralTowerBiomeIds=@{Cemetery=0;Mycelium=1;WasteChute=2}
    $astralTowerArguments+=@('-astralBiome',"$($astralTowerBiomeIds[$Biome])")
}
& $astralTowerExe @astralTowerArguments
