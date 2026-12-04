# 箱女游戏服务器：安装或更新（界面方案 10.9）。由“安装或更新.cmd”以管理员身份运行。
#  1. 停下正在运行的房间
#  2. 把这个包里的游戏复制到 C:\HakoServer\Game（旧版本整个换掉）
#  3. Windows 防火墙放行 UDP 7777-7799
#  4. 计划任务“HakoOnna Rooms”：开机后以 SYSTEM 身份运行 Run-HakoRooms.ps1，让每个房间一直开着
#  5. 启动房间，并逐个询问它们是否已在应答
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = 'C:\HakoServer'
$game = Join-Path $root 'Game'
$taskName = 'HakoOnna Rooms'
$ruleName = 'HakoOnna Rooms (UDP 7777-7799)'
$rooms = 3            # 与 Run-HakoRooms.ps1 一致
$firstPort = 7777
$statusOffset = 10    # 房间列表的查询端口 = 游戏端口 + 10（RoomStatus.StatusOffset）
# 正式版的 exe 叫 KaidanClub.exe（2026-12-04 改名）；早先的测试包叫 HakoOnna.exe，更新时两种都要停下
$exeName = 'KaidanClub.exe'
$roomProcesses = @('KaidanClub', 'HakoOnna')

function Say([string]$text) { Write-Host $text -ForegroundColor Cyan }

if (-not (Test-Path (Join-Path $here "Game\$exeName"))) {
    throw ('没有找到 Game\' + $exeName + '。请先把 zip 全部解压，再双击解压出来的“安装或更新.cmd”。')
}
$version = (Get-Content -Raw -Encoding UTF8 (Join-Path $here 'version.txt')).Trim()
Say "箱女游戏服务器：安装版本 $version"

Say '1/5 停止正在运行的房间'
if (Get-ScheduledTask -TaskName $taskName -ErrorAction SilentlyContinue) {
    Stop-ScheduledTask -TaskName $taskName
}
Get-Process -Name $roomProcesses -ErrorAction SilentlyContinue |
    Where-Object { $_.Path -and $_.Path.StartsWith($root, [StringComparison]::OrdinalIgnoreCase) } |
    Stop-Process -Force
Start-Sleep -Seconds 2

Say "2/5 复制游戏到 $game"
New-Item -ItemType Directory -Force -Path $root | Out-Null
for ($try = 1; Test-Path $game; $try++) {
    try { Remove-Item -Recurse -Force $game }
    catch {
        if ($try -ge 10) { throw }
        Start-Sleep -Seconds 2   # 房间进程还没完全退出
    }
}
Copy-Item -Recurse -Path (Join-Path $here 'Game') -Destination $game
Copy-Item -Force -Path (Join-Path $here 'Run-HakoRooms.ps1') -Destination $root
Copy-Item -Force -Path (Join-Path $here 'version.txt') -Destination $root

Say '3/5 Windows 防火墙放行 UDP 7777-7799'
if (-not (Get-NetFirewallRule -DisplayName $ruleName -ErrorAction SilentlyContinue)) {
    New-NetFirewallRule -DisplayName $ruleName -Direction Inbound -Protocol UDP -LocalPort '7777-7799' `
        -Action Allow -Profile Any | Out-Null
}

Say "4/5 设置开机自动运行（计划任务“$taskName”）"
$action = New-ScheduledTaskAction -Execute 'powershell.exe' -WorkingDirectory $root `
    -Argument "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$root\Run-HakoRooms.ps1`""
$trigger = New-ScheduledTaskTrigger -AtStartup
$principal = New-ScheduledTaskPrincipal -UserId 'SYSTEM' -LogonType ServiceAccount -RunLevel Highest
$settings = New-ScheduledTaskSettingsSet -ExecutionTimeLimit ([TimeSpan]::Zero) -RestartCount 999 `
    -RestartInterval (New-TimeSpan -Minutes 1) -StartWhenAvailable -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries
Register-ScheduledTask -TaskName $taskName -Action $action -Trigger $trigger -Principal $principal `
    -Settings $settings -Force | Out-Null

Say '5/5 启动房间（每个房间载入约需半分钟）'
Start-ScheduledTask -TaskName $taskName

# 和游戏菜单一样询问一个房间（RoomStatus：128 字节的查询，回答里有人数、版本和房主）。
function Ask-Room([int]$port) {
    $udp = New-Object System.Net.Sockets.UdpClient
    try {
        $udp.Client.ReceiveTimeout = 1000
        $request = New-Object byte[] 128
        [Text.Encoding]::ASCII.GetBytes('HKRS').CopyTo($request, 0)
        $request[4] = 1                                  # 格式
        $request[5] = 1                                  # 查询
        [BitConverter]::GetBytes([uint32]4242).CopyTo($request, 6)
        [void]$udp.Send($request, $request.Length, '127.0.0.1', $port)
        $from = New-Object System.Net.IPEndPoint ([Net.IPAddress]::Any, 0)
        $reply = $udp.Receive([ref]$from)
        if ($reply.Length -lt 12 -or $reply[5] -ne 3) { return $null }
        $reader = New-Object IO.BinaryReader ((New-Object IO.MemoryStream ($reply, 10, ($reply.Length - 10))), [Text.Encoding]::UTF8)
        $flags = $reader.ReadByte()
        return [pscustomobject]@{ Players = $reader.ReadByte(); Started = ($flags -band 1) -ne 0; Version = $reader.ReadString() }
    }
    catch { return $null }
    finally { $udp.Close() }
}

$deadline = (Get-Date).AddSeconds(150)
$answers = @{}
while ($answers.Count -lt $rooms -and (Get-Date) -lt $deadline) {
    Start-Sleep -Seconds 3
    for ($i = 0; $i -lt $rooms; $i++) {
        if (-not $answers.ContainsKey($i)) {
            $answer = Ask-Room ($firstPort + $i + $statusOffset)
            if ($answer) { $answers[$i] = $answer }
        }
    }
}
Write-Host ''
for ($i = 0; $i -lt $rooms; $i++) {
    $port = $firstPort + $i
    if ($answers.ContainsKey($i)) {
        $answer = $answers[$i]
        $state = if ($answer.Started) { '对局中' } else { '等待中' }
        Write-Host ("房间 {0}：端口 {1}，版本 {2}，{3} 人，{4}" -f ($i + 1), $port, $answer.Version, $answer.Players, $state) -ForegroundColor Green
    }
    else {
        Write-Host ("房间 {0}：端口 {1} 没有应答。请查看 {2}\Logs\room{0}.log" -f ($i + 1), $port, $root) -ForegroundColor Yellow
    }
}
Write-Host ''
if ($answers.Count -eq $rooms) {
    Say '已启动。以后服务器开机会自动开房间。'
    Say '提醒：阿里云安全组需要放行 UDP 7777/7799，外面的玩家才能看到这些房间。'
}
