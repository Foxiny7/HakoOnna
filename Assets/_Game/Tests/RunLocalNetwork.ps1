param(
    [Parameter(Mandatory = $true)]
    [ValidateSet('host','server')]
    [string]$Mode,
    [switch]$Containers,
    [switch]$Ground,
    [switch]$Hider,
    # Explorer models in play: both peers render, the client films the host's model (moving, then searching and
    # picking up), the host films its first person.
    [switch]$Look,
    # Death and spectating: two explorers are taken one after the other at the Genkan shoe cabinet (a ghost only in
    # the rules); the first must watch the second, hear what the second hears and see the second taken.
    [switch]$Spectate,
    # Explorer map and crouch, on top of the plain movement check: the client opens the map, walks, crouches, jumps
    # and runs with it open, then closes it with Esc and Tab; both peers must see the crouch, the stand and the
    # quiet crouch footstep, and the host must not show the map.
    [switch]$Map
)
$ErrorActionPreference = 'Stop'
if ($Look -and $Mode -ne 'host') { throw '-Look needs -Mode host (a dedicated server draws no models).' }
if ($Map -and $Mode -ne 'host') {
    throw '-Map needs -Mode host (footsteps go to clients and the host only, so a dedicated server never hears the quiet crouch step).'
}
if ($Map -and ($Containers -or $Ground -or $Hider -or $Look -or $Spectate)) { throw '-Map runs on its own.' }
$project = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../../..')).ProviderPath
$executable = Join-Path $project 'Builds/PhaseOne/HakoOnna.exe'
$runDirectory = Join-Path (Join-Path $project 'Logs') ('network-' + $Mode + '-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
New-Item -ItemType Directory -Path $runDirectory | Out-Null
$processes = @()
$reports = @()
function Start-Peer([string]$Role, [int]$Index) {
    $report = Join-Path $runDirectory ($Role + $Index + '.json')
    $log = Join-Path $runDirectory ($Role + $Index + '.log')
    $arguments = @('-batchmode', '-hakoMode', $Role,
        '-hakoSmoke', ('"{0}"' -f $report), '-hakoSmokePlayers', '2',
        '-logFile', ('"{0}"' -f $log))
    if ($Look) { $arguments += '-hakoLookSmoke' } else { $arguments += '-nographics' }
    if ($Hider) {
        $arguments += '-hakoHiderSmoke'
        if ($Role -eq 'host' -or ($Mode -eq 'server' -and $Index -eq 1)) {
            $arguments += @('-hakoRole','hider')
        }
    }
    if ($Ground) { $arguments += '-hakoGroundSmoke' }
    if ($Containers) { $arguments += '-hakoContainerSmoke' }
    if ($Spectate) { $arguments += '-hakoSpectateSmoke' }
    if ($Map) { $arguments += '-hakoMapSmoke' }
    $process = Start-Process -FilePath $executable -ArgumentList $arguments -WindowStyle Hidden -PassThru
    return [pscustomobject]@{ Process = $process; Report = $report; Role = $Role }
}
try {
    $peers = @(Start-Peer $Mode 0)
    Start-Sleep -Seconds 3
    $peers += Start-Peer 'client' 1
    if ($Mode -eq 'server') { $peers += Start-Peer 'client' 2 }
    $processes = @($peers | ForEach-Object Process)
    $deadline = (Get-Date).AddSeconds($(if ($Look) { 140 } else { 70 }))
    do {
        $complete = @($peers | Where-Object { Test-Path -LiteralPath $_.Report }).Count -eq $peers.Count
        if (!$complete) { Start-Sleep -Seconds 1 }
    } until ($complete -or (Get-Date) -gt $deadline)
    if (!$complete) { throw "Peers did not produce all reports. Logs: $runDirectory" }
    foreach ($peer in $peers) {
        $report = Get-Content -Raw -LiteralPath $peer.Report | ConvertFrom-Json
        if ($report.errors.Count -ne 0) { throw ($report.errors -join [Environment]::NewLine) }
        if ($Hider) {
            if ($report.peakPlayers -ne 1) { throw "Expected one explorer. See $($peer.Report)" }
            $reports += $report
            continue
        }
        if ($Spectate) {
            if ($report.peakPlayers -ne 2) { throw "$($peer.Role): expected two explorers. See $($peer.Report)" }
            $reports += $report
            continue
        }
        if ($report.peakPlayers -ne 2) { throw "$($peer.Role): expected two players." }
        if ($Ground) {
            if ($report.groundCount -ne 1 -or ($report.client -and
                (!$report.keptFull -or !$report.swapped -or !$report.contested))) {
                throw "Ground exchange failed on $($peer.Role). See $($peer.Report)"
            }
        } elseif ($Containers) {
            if (!$report.sawOpen -or !$report.sawClose -or !$report.doorClosed -or ($report.actor -and !$report.exchanged)) {
                throw "Container interaction failed on $($peer.Role). See $($peer.Report)"
            }
        } elseif ($Look) {
            $expected = if ($report.server) { 5 } else { 10 }
            if (@($report.shots).Count -ne $expected) {
                throw "Look check took $(@($report.shots).Count) of $expected shots on $($peer.Role). See $($peer.Report)"
            }
        } elseif ($report.client -and ($report.localDistance -lt 0.5 -or !$report.jumped -or !$report.tired -or !$report.recovered)) {
            throw "$($peer.Role): jump, movement or stamina check failed. See $($peer.Report)"
        }
        if ($Map -and (!$report.sawCrouch -or !$report.sawStand -or !$report.heardCrouchStep -or
            ($report.client -and !$report.server -and (!$report.mapOpened -or !$report.mapClosed)))) {
            throw "$($peer.Role): explorer map or crouch check failed. See $($peer.Report)"
        }
        foreach ($player in $report.players) {
            if ($player.serverController -ne $report.server) { throw 'CharacterController authority mismatch.' }
            if (!$Containers -and !$Look -and ($player.position.x -lt 0 -or $player.position.x -gt 10.92 -or
                $player.position.z -lt 0 -or $player.position.z -gt 10.01 -or
                [math]::Abs($player.position.y) -gt 0.2)) {
                throw "Player left the expected room or crossed a floor/wall: $($player | ConvertTo-Json -Compress)"
            }
        }
        $reports += $report
    }
    if ($Hider) {
        $hako = @($reports | Where-Object hiderOwner)
        $listener = @($reports | Where-Object { $_.client -and !$_.hiderOwner })
        $server = @($reports | Where-Object server)[0]
        if ($hako.Count -ne 1 -or !$hako[0].transferChecks -or $listener.Count -ne 1 -or
            $listener[0].hiderObjects -ne 0 -or $listener[0].rolls -ne 2 -or
            $listener[0].sector -ne $server.sector) { throw "Hider transfer, privacy or audio failed. See $runDirectory" }
        "PASS $Mode private hider, occupied destination, cooldown and two directional roll sounds."
        return
    }
    if ($Spectate) {
        $server = @($reports | Where-Object server)[0]
        $first = @($reports | Where-Object firstTaken)
        $second = @($reports | Where-Object { $_.client -and !$_.firstTaken })
        if (!$server.watchSeen -or $first.Count -ne 1 -or $second.Count -ne 1) {
            throw "The server never saw the first taken explorer watch the other one. See $runDirectory"
        }
        $f = $first[0]
        $s = $second[0]
        if (!$f.spectating -or !$f.pawnGone -or $f.watched -ne $s.localClient -or $f.spectatorRolls -lt 1 -or !$f.spectatorSawGrab -or !$f.sawDrag) {
            throw "First taken explorer: spectating, watched teammate, forwarded roll, the teammate's grab or its drag-in failed. See $runDirectory"
        }
        if (!$s.sawVanish -or !$s.sawDrag -or !$s.spectating -or !$s.pawnGone) {
            throw "Second explorer: the first one was not dragged in or did not vanish, or it did not become a spectator itself. See $runDirectory"
        }
        "PASS $Mode spectating: taken pawn dragged in and removed, the dead watch the living, hear their rolls and see them taken."
        "Reports: $runDirectory"
        return
    }
    $authority = @($reports | Where-Object server)[0]
    # The look check's peers report at different moments (the client right after its shots), so positions differ.
    foreach ($observer in @($reports | Where-Object { !$_.server -and !$Look })) {
        foreach ($player in $observer.players) {
            $expected = @($authority.players | Where-Object owner -eq $player.owner)[0]
            $dx = $expected.position.x - $player.position.x
            $dy = $expected.position.y - $player.position.y
            $dz = $expected.position.z - $player.position.z
            $distance = [math]::Sqrt($dx*$dx + $dy*$dy + $dz*$dz)
            if ($distance -gt 0.15) { throw "Player $($player.owner) observer differs by $distance metres." }
        }
    }
    if ($Ground) {
        $owners = @($reports | Where-Object client)
        if (($owners.occupied | Measure-Object -Sum).Sum -ne 10 -or
            @($owners | Where-Object { $_.held -eq 3 }).Count -ne 1) { throw 'Contested diary lost or duplicated.' }
        "PASS $Mode ground exchange, full inventory and competing pickups."
    } elseif ($Containers) { "PASS $Mode with 2 players: container opened, exchanged item, closed on all peers." }
    elseif ($Look) { "PASS $Mode look check: models, crouch, walk, flashlight hand, first-person arms and reach, teammates searching and picking up. Judge the *.png images." }
    elseif ($Map) { "PASS $Mode with 2 players: movement as usual with the explorer map open, Esc and Tab close it, crouch, stand and quiet crouch steps seen on every peer." }
    else { "PASS $Mode with 2 players: owner input, server movement, room collision, replicated positions." }
    "Reports: $runDirectory"
} finally {
    foreach ($process in $processes) {
        if (!$process.HasExited) {
            $null = $process.WaitForExit(10000)
        }
        if (!$process.HasExited) { Stop-Process -Id $process.Id }
    }
}
