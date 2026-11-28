$ErrorActionPreference='Stop'
$project=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
Set-Location -LiteralPath $project
$output=Join-Path $project 'Logs/WorldPolish-2026-11-26/Compile'
New-Item -ItemType Directory -Force -Path $output | Out-Null
$compiler='E:/Unity/Hub/Editor/6000.3.29f1/Editor/Data/DotNetSdkRoslyn/csc.dll'
$runtime='E:/Unity/Hub/Editor/6000.3.29f1/Editor/Data/NetCoreRuntime/dotnet.exe'
$cached=Join-Path $project 'Library/Bee/artifacts/1900b0aE.dag'
foreach($assembly in @('Astral.Core','Astral.Runtime')) {
    $lines=Get-Content -LiteralPath (Join-Path $cached "$assembly.rsp")
    $lines=@($lines | Where-Object { $_ -notmatch '^(-out:|-refout:|"Assets/|-analyzer:|/additionalfile:)' })
    $lines=@($lines | ForEach-Object { $_.Replace('Library/Bee/artifacts/1900b0aE.dag/Astral.Core.ref.dll',"$output/Astral.Core.dll") })
    $sourceRoot=if($assembly -eq 'Astral.Core'){'Assets/Astral/Core'}else{'Assets/Astral/Runtime'}
    $lines+='-out:"'+(Join-Path $output "$assembly.dll")+'"'
    $lines+=Get-ChildItem -LiteralPath $sourceRoot -Recurse -Filter '*.cs' | ForEach-Object { '"'+$_.FullName+'"' }
    $rsp=Join-Path $output "$assembly.rsp";[IO.File]::WriteAllLines($rsp,$lines)
    $log=& $runtime $compiler "@$rsp" 2>&1;$code=$LASTEXITCODE
    [IO.File]::WriteAllText((Join-Path $output "$assembly.log"),"Compiler exit: $code`n"+(($log | ForEach-Object {$_.ToString()}) -join "`n"))
    Write-Output "$assembly compile exit: $code";$log | Write-Output
    if($code -ne 0){exit $code}
}
$lines=Get-Content -LiteralPath (Join-Path $cached 'Astral.Editor.rsp')
$lines=@($lines | Where-Object { $_ -notmatch '^(-out:|-refout:|"Assets/|-analyzer:|/additionalfile:)' })
$lines=@($lines | ForEach-Object { $_.Replace('Library/Bee/artifacts/1900b0aE.dag/Astral.Core.ref.dll',"$output/Astral.Core.dll").Replace('Library/Bee/artifacts/1900b0aE.dag/Astral.Runtime.ref.dll',"$output/Astral.Runtime.dll") })
$lines+='-out:"'+(Join-Path $output 'WorldPolish.EditorChecks.dll')+'"'
foreach($name in @('WorldPolishAssets.cs','WorldPolishVerification.cs')) { $lines+='"Assets/Astral/Editor/'+$name+'"' }
$rsp=Join-Path $output 'WorldPolish.EditorChecks.rsp';[IO.File]::WriteAllLines($rsp,$lines)
$log=& $runtime $compiler "@$rsp" 2>&1;$code=$LASTEXITCODE
[IO.File]::WriteAllText((Join-Path $output 'WorldPolish.EditorChecks.log'),"Compiler exit: $code`n"+(($log | ForEach-Object {$_.ToString()}) -join "`n"))
Write-Output "WORLD editor checks compile exit: $code";$log | Write-Output;exit $code
