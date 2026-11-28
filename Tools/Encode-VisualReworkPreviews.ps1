param([Parameter(Mandatory=$true)][string]$InputDirectory,[string]$Encoder='C:/Users/Averno/AppData/Local/Microsoft/WinGet/Packages/Gyan.FFmpeg_Microsoft.Winget.Source_8wekyb3d8bbwe/ffmpeg-8.0.1-full_build/bin/ffmpeg.exe')
$ErrorActionPreference='Stop'
$previewRoot=[IO.Path]::GetFullPath($InputDirectory)
if(-not (Test-Path -LiteralPath $previewRoot)) { throw 'Capture directory does not exist.' }
if(-not (Test-Path -LiteralPath $Encoder)) { throw 'Pass an installed ffmpeg encoder path.' }
$previewManifest=@()
foreach($previewCsv in Get-ChildItem -LiteralPath $previewRoot -Recurse -Filter 'frames.csv') {
    $previewRows=@(Import-Csv -LiteralPath $previewCsv.FullName)
    if($previewRows.Count -lt 2) { throw "Not enough actual frames: $($previewCsv.FullName)" }
    $previewFolder=$previewCsv.Directory.FullName
    $previewLines=[Collections.Generic.List[string]]::new()
    for($previewIndex=0;$previewIndex -lt $previewRows.Count;$previewIndex++) {
        $previewRow=$previewRows[$previewIndex]
        $previewPng=Join-Path $previewFolder ('frame-'+([int]$previewRow.frame).ToString('D4')+'.png')
        if(-not (Test-Path -LiteralPath $previewPng)) { throw "Scheduled capture did not reach disk: $previewPng" }
        # ffconcat escaping is independent of PowerShell command parsing.
        $previewEscaped=$previewPng.Replace('\','/').Replace("'","'\''")
        $previewLines.Add("file '$previewEscaped'")
        $previewDelta=if($previewIndex+1 -lt $previewRows.Count) {
            [double]::Parse($previewRows[$previewIndex+1].seconds,[Globalization.CultureInfo]::InvariantCulture)-[double]::Parse($previewRow.seconds,[Globalization.CultureInfo]::InvariantCulture)
        } else { 1.0/15 }
        $previewLines.Add('duration '+([Math]::Max(.001,$previewDelta)).ToString('0.000000',[Globalization.CultureInfo]::InvariantCulture))
    }
    $previewLines.Add($previewLines[$previewLines.Count-2])
    $previewList=Join-Path $previewFolder 'frames.ffconcat'
    [IO.File]::WriteAllLines($previewList,$previewLines,[Text.UTF8Encoding]::new($false))
    $previewVideo=$previewFolder+'.mp4'
    if(Test-Path -LiteralPath $previewVideo) { throw "Preserve the existing preview: $previewVideo" }
    & $Encoder -hide_banner -loglevel warning -f concat -safe 0 -i $previewList -fps_mode vfr -c:v libx264 -crf 18 -pix_fmt yuv420p -movflags +faststart $previewVideo
    if($LASTEXITCODE -ne 0) { throw "Encoding failed: $previewVideo" }
    $previewManifest+=@{video=$previewVideo;sourceFrames=$previewRows.Count;timing=$previewCsv.FullName;duration=[double]::Parse($previewRows[-1].seconds,[Globalization.CultureInfo]::InvariantCulture);note='Actual Unity frames; frame durations follow the recorded capture times.'}
    Write-Output "Encoded actual Unity sequence: $previewVideo"
}
$previewManifest | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $previewRoot 'VideoManifest.json') -Encoding utf8
if($previewManifest.Count -eq 0) { throw 'No frames.csv sequences found; no preview was fabricated.' }
