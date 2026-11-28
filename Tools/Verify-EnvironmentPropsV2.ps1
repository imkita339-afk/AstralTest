$ErrorActionPreference = 'Stop'
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
Set-Location -LiteralPath $project
$output = Join-Path $project 'Logs/EnvironmentPropsV2/Compile'
New-Item -ItemType Directory -Force -Path $output | Out-Null
& python 'Tools/Blender/verify_environment_props_v2.py' --require-bound
if ($LASTEXITCODE -ne 0) { throw 'Native environment package verification failed.' }

# Compile this importer alone against the installed Unity editor references.
# This does not start Unity, import the project, or compile another owner's sources.
$compiler = 'E:/Unity/Hub/Editor/6000.3.29f1/Editor/Data/DotNetSdkRoslyn/csc.dll'
$dotnet = 'E:/Unity/Hub/Editor/6000.3.29f1/Editor/Data/NetCoreRuntime/dotnet.exe'
$cached = Join-Path $project 'Library/Bee/artifacts/1900b0aE.dag/Astral.Editor.rsp'
if (!(Test-Path -LiteralPath $cached)) { throw 'Installed editor reference response file missing; ask integrator to compile importer.' }
$lines = Get-Content -LiteralPath $cached
$lines = @($lines | Where-Object { $_ -notmatch '^(-out:|-refout:|"Assets/|-analyzer:|/additionalfile:)' })
$lines += '-out:"' + (Join-Path $output 'EnvironmentPropsV2Importer.dll') + '"'
$lines += '"Assets/Astral/Editor/EnvironmentPropsV2Importer.cs"'
$rsp = Join-Path $output 'EnvironmentPropsV2Importer.rsp'
[IO.File]::WriteAllLines($rsp, $lines)
$log = & $dotnet $compiler "@$rsp" 2>&1
$result = $LASTEXITCODE
$record = "EnvironmentPropsV2Importer compiler exit: $result`n" + (($log | ForEach-Object { $_.ToString() }) -join "`n")
[IO.File]::WriteAllText((Join-Path $output 'EnvironmentPropsV2Importer.log'), $record)
$log | Write-Output
Write-Output "EnvironmentPropsV2Importer compiler exit: $result"
if ($result -ne 0) { exit $result }
