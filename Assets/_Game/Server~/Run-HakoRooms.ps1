# 箱女游戏服务器：让每个房间一直开着（界面方案 10.9）。由计划任务“HakoOnna Rooms”在开机后以 SYSTEM 身份
# 运行，不需要手动运行。每个房间是一个 KaidanClub.exe 专用服务器（-batchmode -nographics -hakoMode dedicated），
# 游戏端口 7777、7778、7779，房间列表的查询端口是游戏端口 + 10。对局结束后房间会自己重新载入，不会退出；
# 万一退出（崩溃），几秒内重新开一个。日志在 C:\HakoServer\Logs：每个房间的 roomN.log（上一次的在
# roomN.prev.log），以及记录每个房间何时启动、何时退出的 rooms.log。
$Rooms = 3
$FirstPort = 7777

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$exe = Join-Path $root 'Game\KaidanClub.exe'
$logs = Join-Path $root 'Logs'
New-Item -ItemType Directory -Force -Path $logs | Out-Null
$journal = Join-Path $logs 'rooms.log'
$running = @{}

function Note([string]$text) {
    Add-Content -Path $journal -Encoding UTF8 -Value ((Get-Date -Format 'yyyy-MM-dd HH:mm:ss') + '  ' + $text)
}

while ($true) {
    for ($room = 1; $room -le $Rooms; $room++) {
        $port = $FirstPort + $room - 1
        $process = $running[$room]
        if ($process -and -not $process.HasExited) { continue }
        if ($process) { Note ("房间 {0} 已退出（代码 {1}），重新启动" -f $room, $process.ExitCode) }
        $log = Join-Path $logs "room$room.log"
        if (Test-Path $log) { Move-Item -Force $log (Join-Path $logs "room$room.prev.log") }
        $arguments = "-batchmode -nographics -hakoMode dedicated -hakoPort $port -logFile `"$log`""
        $process = Start-Process -FilePath $exe -ArgumentList $arguments -WorkingDirectory (Split-Path $exe) `
            -WindowStyle Hidden -PassThru
        $null = $process.Handle   # 留住句柄，退出后才读得到退出代码
        $running[$room] = $process
        Note ("房间 {0} 已启动：端口 {1}，进程 {2}" -f $room, $port, $process.Id)
    }
    Start-Sleep -Seconds 5
}
