$ErrorActionPreference = 'Stop'
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
Set-Location -LiteralPath $project
$output = Join-Path $project 'Logs/EnemyPolish/Continuation-2026-11-27/Numerics'
New-Item -ItemType Directory -Force -Path $output | Out-Null
$unity = 'E:/Unity/Hub/Editor/6000.3.29f1/Editor/Data'
$compiler = Join-Path $unity 'DotNetSdkRoslyn/csc.dll'
$dotnet = Join-Path $unity 'NetCoreRuntime/dotnet.exe'
$mono = Join-Path $unity 'MonoBleedingEdge/bin/mono.exe'
$framework = Join-Path $unity 'MonoBleedingEdge/lib/mono/4.5'
$exe = Join-Path $output 'CemeteryNumerics.exe'
$arguments = @('/nologo', '/noconfig', '/nostdlib+', '/optimize+', '/target:exe', ('/out:'+$exe))
foreach ($assembly in @('mscorlib','System','System.Core')) { $arguments += '/reference:'+(Join-Path $framework ($assembly+'.dll')) }
$arguments += @('Tools/Verification/EnemyPolish/UnityMath.cs','Tools/Verification/EnemyPolish/Numerics.cs','Assets/Astral/Runtime/Presentation/CohesiveSlimeField.cs','Assets/Astral/Runtime/Gameplay/CemeteryProjectileMath.cs')
& $dotnet $compiler $arguments
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
& $mono $exe (Join-Path $project 'Docs/Reports/2026-11-26-polish/EnemyChecks/Continuation-2026-11-27') 'continuation'
exit $LASTEXITCODE
