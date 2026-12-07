#Requires -Version 7.2
param(
    [Parameter(Mandatory)][string]$Player,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [switch]$CheckDesktopPipe
)
$ErrorActionPreference = 'Stop'
$directory = (New-Item -ItemType Directory -Force -Path $OutputDirectory).FullName
$exe = (Resolve-Path -LiteralPath $Player).Path
# A dedicated endpoint keeps the test independent of any desktop Discord session.
$security = [IO.Pipes.PipeSecurity]::new()
$userSid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
# The native transport requests read/write access to the test pipe.
$security.SetSecurityDescriptorSddlForm("D:P(A;;GA;;;$userSid)")
$server = [IO.Pipes.NamedPipeServerStreamAcl]::Create('discord-ipc-9', 'InOut', 1, 'Message', 'Asynchronous', 8192, 8192, $security)
$appId = '100000000000000001'
$activity = [Collections.Generic.List[object]]::new()

function Read-PipeBytes([int]$count) {
    $bytes = [byte[]]::new($count)
    $offset = 0
    while ($offset -lt $count) {
        $read = $server.ReadAsync($bytes, $offset, $count - $offset).WaitAsync([TimeSpan]::FromSeconds(60)).GetAwaiter().GetResult()
        if ($read -eq 0) { throw [IO.EndOfStreamException]::new() }
        $offset += $read
    }
    return ,$bytes
}
function Send-Frame([int]$op, $payload) {
    $body = [Text.Encoding]::UTF8.GetBytes(($payload | ConvertTo-Json -Compress -Depth 8))
    [byte[]]$frame = [BitConverter]::GetBytes($op) + [BitConverter]::GetBytes($body.Length) + $body
    $server.Write($frame, 0, $frame.Length)
}

$start = [Diagnostics.ProcessStartInfo]::new($exe)
$start.UseShellExecute = $false
$start.WindowStyle = [Diagnostics.ProcessWindowStyle]::Hidden
$start.Environment['ASTRAL_DISCORD_APPLICATION_ID'] = $appId
foreach ($argValue in @('-astralDiscordPipe','9','-astral-flow-review',$directory,'-astral-flow-solo',
        '-force-d3d11','-screen-fullscreen','0','-screen-width','1280','-screen-height','720')) {
    $start.ArgumentList.Add($argValue)
}
if ($CheckDesktopPipe) { $start.ArgumentList.Add('-astral-check-desktop-ipc') }
try {
    $game = [Diagnostics.Process]::Start($start)
    $null = $server.WaitForConnectionAsync().WaitAsync([TimeSpan]::FromSeconds(40)).GetAwaiter().GetResult()
    while ($true) {
        try { $header = Read-PipeBytes 8 } catch [IO.EndOfStreamException] { break }
        $op = [BitConverter]::ToInt32($header, 0)
        $size = [BitConverter]::ToInt32($header, 4)
        if ($size -lt 0 -or $size -gt 65536) { throw "Unexpected IPC frame size $size" }
        $packet = [Text.Encoding]::UTF8.GetString((Read-PipeBytes $size)) | ConvertFrom-Json
        if ($op -eq 0) {
            if ($packet.client_id -ne $appId -or $packet.v -ne 1) { throw 'Incorrect Discord handshake' }
            Send-Frame 1 @{cmd='DISPATCH';evt='READY';data=@{v=1;config=@{environment='production';cdn_host='cdn.discordapp.com'};
                user=@{id='100000000000000002';username='fixture';discriminator='0000'}}}
        } elseif ($op -eq 1 -and $packet.cmd -eq 'SET_ACTIVITY') {
            $current = $packet.args.activity
            $activity.Add($current)
            Add-Content -LiteralPath (Join-Path $directory 'activity.jsonl') -Value ($packet | ConvertTo-Json -Compress -Depth 8)
            if ($null -eq $current) { break }
            Send-Frame 1 @{cmd='SET_ACTIVITY';nonce=$packet.nonce;data=$current}
        } elseif ($op -eq 3) { Send-Frame 4 $packet }
        elseif ($op -eq 2) { break }
    }
    $server.Dispose()
    if (!$game.WaitForExit(60000) -or $game.ExitCode -ne 0) { throw 'The solo flow did not finish normally' }
    $published = @($activity | Where-Object { $null -ne $_ })
    if ('Главное меню' -notin $published.details -or !($published.details -match 'этаж') -or !($published.state -match 'Пауза.*Соло')) {
        throw 'Missing menu, floor or solo pause activity'
    }
    $times = @($published | ForEach-Object { $_.timestamps.start } | Sort-Object -Unique)
    $age = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds() - $times[0]
    if ($times.Count -ne 1 -or $age -lt 0 -or $age -gt 300000 -or $null -ne $activity[-1]) { throw 'Elapsed timestamp or clearing activity failed' }
    "PASS Discord handshake, menu, live floor, solo pause, stable timer and clear ($($activity.Count) commands)"
}
finally {
    $server.Dispose()
    if ($game -and !$game.HasExited) { $game.Kill() }
}
