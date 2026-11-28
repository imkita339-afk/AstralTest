param([string]$EditorPath)
$ErrorActionPreference = 'Stop'
$astralProjectRoot = Split-Path -Parent $PSScriptRoot
if (-not $EditorPath) {
    $astralEditorRoots = @((Join-Path $env:ProgramFiles 'Unity\Hub\Editor'))
    $astralHubInstallPath = Join-Path $env:APPDATA 'UnityHub\secondaryInstallPath.json'
    if (Test-Path -LiteralPath $astralHubInstallPath) {
        $astralCustomRoot = Get-Content -LiteralPath $astralHubInstallPath -Raw | ConvertFrom-Json
        if ($astralCustomRoot -is [string]) { $astralEditorRoots += $astralCustomRoot }
    }
    $EditorPath = $astralEditorRoots | Select-Object -Unique | ForEach-Object {
        if (-not (Test-Path -LiteralPath $_ -PathType Container)) { return }
        Get-ChildItem -LiteralPath $_ -Directory |
            Where-Object { $_.Name -like '6000.3.*' } |
            Sort-Object LastWriteTime -Descending |
            ForEach-Object { Join-Path $_.FullName 'Editor\Unity.exe' } |
            Where-Object { Test-Path -LiteralPath $_ } |
            Select-Object -First 1
    } | Select-Object -First 1
}
if (-not $EditorPath -or -not (Test-Path -LiteralPath $EditorPath -PathType Leaf)) {
    throw 'Unity Editor not found. Install Unity 6.3 LTS in Unity Hub, or pass -EditorPath with the full path to Unity.exe.'
}
& $EditorPath -projectPath $astralProjectRoot
