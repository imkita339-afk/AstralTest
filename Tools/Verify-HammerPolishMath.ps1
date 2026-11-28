param([string]$OutputDirectory='Logs/PolishReview/Preparation/HammerMath1')
$ErrorActionPreference='Stop'
$polishRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
Push-Location -LiteralPath $polishRoot
try {
    if(Test-Path -LiteralPath $OutputDirectory) { throw 'Choose a fresh independent-check output.' }
    New-Item -ItemType Directory -Path $OutputDirectory | Out-Null
    $polishOutput=[IO.Path]::GetFullPath((Join-Path $polishRoot $OutputDirectory))
    $polishTemplate='Library/Bee/artifacts/1900b0aPDevDbg.dag/Astral.Runtime.rsp'
    $polishArguments=@(Get-Content -LiteralPath $polishTemplate | Where-Object { $_ -notmatch '^(-out:|-refout:|-analyzer:|-target:|/additionalfile:)' -and $_ -notmatch '^"Assets/.*\.cs"$' })
    $polishArguments+='-target:exe'
    $polishArguments+='-out:"'+(Join-Path $polishOutput 'HammerPolishProbe.dll')+'"'
    $polishArguments+='"Assets/Astral/Runtime/Presentation/HammerLightMotion.cs"'
    $polishArguments+='"Tools/Checks/HammerPolishProbe.cs"'
    $polishResponse=Join-Path $polishOutput 'compile.rsp'
    $polishArguments | Set-Content -LiteralPath $polishResponse -Encoding utf8
    & dotnet 'E:/Unity/Hub/Editor/6000.3.29f1/Editor/Data/DotNetSdkRoslyn/csc.dll' ('@'+$polishResponse) 2>&1 | Tee-Object -FilePath (Join-Path $polishOutput 'compile.log')
    if($LASTEXITCODE -ne 0) { throw 'Independent trajectory source check failed.' }
    foreach($polishAssembly in @('UnityEngine.CoreModule.dll','UnityEngine.SharedInternalsModule.dll')) {
        Copy-Item -LiteralPath ('E:/Unity/Hub/Editor/6000.3.29f1/Editor/Data/Managed/UnityEngine/'+$polishAssembly) -Destination $polishOutput
    }
    '{"runtimeOptions":{"tfm":"net8.0","framework":{"name":"Microsoft.NETCore.App","version":"8.0.0"}}}' | Set-Content -LiteralPath (Join-Path $polishOutput 'HammerPolishProbe.runtimeconfig.json') -Encoding utf8
    & dotnet (Join-Path $polishOutput 'HammerPolishProbe.dll') $polishOutput
    if($LASTEXITCODE -ne 0) { throw 'Independent trajectory requirement check failed.' }
}
finally { Pop-Location }
