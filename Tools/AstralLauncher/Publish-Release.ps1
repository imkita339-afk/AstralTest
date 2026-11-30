param(
    [Parameter(Mandatory = $true)][string]$Tag,
    [Parameter(Mandatory = $true)][string]$NotesFile,
    [string]$Title,
    [string]$GameBuild,
    [string]$Launcher,
    [switch]$Publish
)

# Publishes one AstralTest release. A game build (folder with Astral.exe) is
# packed into Astral-Windows-x64.zip and released as a pre-release; a tag of
# the form launcher-v<version> with only -Launcher becomes the Latest release
# so the permanent AstralLauncher.exe link points to it.

$ErrorActionPreference = 'Stop'
$env:GIT_TERMINAL_PROMPT = '0'
$env:GCM_INTERACTIVE = 'never'
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem

$isLauncher = $Tag -like 'launcher-v*'
if ($isLauncher -and $GameBuild) { throw 'Launcher releases carry only AstralLauncher.exe.' }
if (-not $isLauncher -and -not $GameBuild) { throw 'Game releases need -GameBuild.' }
if (-not $Title) { $Title = if ($isLauncher) { 'Astral Launcher ' + $Tag.Substring(10) } else { "Astral $Tag" } }

$staging = Join-Path ([IO.Path]::GetTempPath()) ('astral-release-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $staging | Out-Null
$files = @()
try {
    if ($GameBuild) {
        $gameRoot = (Resolve-Path -LiteralPath $GameBuild).Path
        foreach ($required in 'Astral.exe', 'UnityPlayer.dll', 'Astral_Data', 'MonoBleedingEdge') {
            if (-not (Test-Path -LiteralPath (Join-Path $gameRoot $required))) { throw "Game build is missing $required." }
        }
        $archive = Join-Path $staging 'Astral-Windows-x64.zip'
        $zip = [IO.Compression.ZipFile]::Open($archive, 'Create')
        try {
            Get-ChildItem -LiteralPath $gameRoot -Recurse -File | ForEach-Object {
                $relative = $_.FullName.Substring($gameRoot.Length).TrimStart('\', '/') -replace '\\', '/'
                if ($relative -match '(^|/)[^/]*DoNotShip(/|$)') { return }
                [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $_.FullName, $relative, 'Optimal') | Out-Null
            }
        }
        finally { $zip.Dispose() }
        $files += $archive
    }
    if ($Launcher) {
        $launcherCopy = Join-Path $staging 'AstralLauncher.exe'
        Copy-Item -LiteralPath $Launcher -Destination $launcherCopy
        $files += $launcherCopy
    }

    # Windows PowerShell 5.1 mangles text piped to native commands, so feed
    # git credential fill through a process with an explicit UTF-8 stdin.
    $git = New-Object Diagnostics.ProcessStartInfo 'git', 'credential fill'
    $git.UseShellExecute = $false
    $git.RedirectStandardInput = $true
    $git.RedirectStandardOutput = $true
    $git.StandardOutputEncoding = [Text.Encoding]::UTF8
    $helper = [Diagnostics.Process]::Start($git)
    $stdin = New-Object IO.StreamWriter($helper.StandardInput.BaseStream, (New-Object Text.UTF8Encoding $false))
    $lf = [string][char]10
    $stdin.Write('protocol=https' + $lf + 'host=github.com' + $lf + $lf)
    $stdin.Close()
    $credential = $helper.StandardOutput.ReadToEnd() -split $lf
    $helper.WaitForExit()
    $token = ($credential | Where-Object { $_ -like 'password=*' } | Select-Object -First 1) -replace '^password=', ''
    if (-not $token) { throw 'No GitHub credential found.' }
    $headers = @{ Authorization = "Bearer $token"; Accept = 'application/vnd.github+json'; 'X-GitHub-Api-Version' = '2022-11-28' }
    $api = 'https://api.github.com/repos/imkita339-afk/AstralTest'

    $release = @(Invoke-RestMethod -Uri "$api/releases?per_page=100" -Headers $headers) | Where-Object tag_name -EQ $Tag | Select-Object -First 1
    if (-not $release) {
        $notes = [IO.File]::ReadAllText((Resolve-Path -LiteralPath $NotesFile).Path, [Text.Encoding]::UTF8)
        $body = @{ tag_name = $Tag; target_commitish = 'main'; name = $Title; body = $notes; draft = $true; prerelease = (-not $isLauncher); make_latest = 'false' } | ConvertTo-Json -Compress
        $release = Invoke-RestMethod -Method Post -Uri "$api/releases" -Headers $headers -ContentType 'application/json; charset=utf-8' -Body ([Text.Encoding]::UTF8.GetBytes($body))
    }

    foreach ($path in $files) {
        $name = [IO.Path]::GetFileName($path)
        $digest = 'sha256:' + (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
        $asset = $release.assets | Where-Object name -EQ $name
        if (-not $asset) {
            if (-not $release.draft) { throw "An asset is missing from the published release: $name." }
            $upload = ($release.upload_url -replace '\{.*\}$', '') + '?name=' + [Uri]::EscapeDataString($name)
            $type = if ($name.EndsWith('.zip')) { 'application/zip' } else { 'application/octet-stream' }
            $asset = Invoke-RestMethod -Method Post -Uri $upload -Headers $headers -InFile $path -ContentType $type -TimeoutSec 1800
        }
        if ($asset.digest -ne $digest -or $asset.state -ne 'uploaded' -or $asset.size -ne (Get-Item -LiteralPath $path).Length) {
            throw "GitHub returned unexpected asset metadata for $name."
        }
        Write-Output "$name uploaded and verified ($($asset.size) bytes)."
    }

    if ($Publish -and $release.draft) {
        $body = @{ draft = $false; prerelease = (-not $isLauncher); make_latest = $(if ($isLauncher) { 'true' } else { 'false' }) } | ConvertTo-Json -Compress
        $release = Invoke-RestMethod -Method Patch -Uri "$api/releases/$($release.id)" -Headers $headers -ContentType 'application/json' -Body $body
    }
    Write-Output "Draft: $($release.draft) / URL: $($release.html_url)"
}
finally {
    Remove-Item -LiteralPath $staging -Recurse -Force -ErrorAction SilentlyContinue
}
