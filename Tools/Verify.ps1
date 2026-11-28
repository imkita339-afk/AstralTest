param()
$ErrorActionPreference = 'Stop'
$astralProjectRoot = Split-Path -Parent $PSScriptRoot
$astralDotnet = Join-Path $env:ProgramFiles 'dotnet\dotnet.exe'
if (-not (Test-Path -LiteralPath $astralDotnet)) {
    $astralDotnet = (Get-Command dotnet -ErrorAction Stop).Source
}
& $astralDotnet run --project (Join-Path $astralProjectRoot 'Tests\Astral.Core.Tests.csproj')
if ($LASTEXITCODE -ne 0) { throw "Astral core verification failed ($LASTEXITCODE)." }
Write-Host 'Core verified. Unity import, Play mode and a two-process multiplayer test are still required.'
