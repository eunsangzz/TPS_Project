[CmdletBinding()]
param(
    [ValidateSet('challenge','mission','team','authority','lag','loading','timeout','full')]
    [string[]]$Scenario = @('challenge','mission','team'),
    [ValidateRange(1,65535)][int]$Port = 17777,
    [ValidateRange(0,240)][int]$RepeatMinutes = 0
)

$ErrorActionPreference = 'Stop'
$project = Join-Path (Split-Path -Parent $PSScriptRoot) 'TpsProject'
$exe = (Resolve-Path (Join-Path $project 'Builds/CoopWindows/TPSCoop.exe')).Path
$logs = Join-Path $project ('Logs/CoopRuns-' + [guid]::NewGuid().ToString('N'))
Write-Output "Logs: $logs"

function Invoke-CoopScenario {
    param([string]$Name, [int]$Round)
    $directory = Join-Path $logs "$Round-$Name"
    New-Item -ItemType Directory -Path $directory | Out-Null
    $mode = switch ($Name) {
        'challenge' { 'Challenge' }
        'mission' { 'Mission' }
        default { 'Survival' }
    }
    $players = @{}
    $common = "-batchmode -nographics -noSteam -coopPort $Port -coopTestDir `"$directory`" -coopScenario $Name"
    try {
        foreach ($role in 'server','a','b') {
            $endpoint = if ($role -eq 'server') { "-coopServer -runMode $mode" } else { '-coopConnect 127.0.0.1' }
            $arguments = "$common $endpoint -coopDedicatedSmoke $role -logFile `"$directory/$role.log`""
            $players[$role] = Start-Process -FilePath $exe -WorkingDirectory (Split-Path -Parent $exe) -ArgumentList $arguments -WindowStyle Hidden -PassThru
            if ($role -eq 'server') {
                $limit = [DateTime]::UtcNow.AddSeconds(30)
                do {
                    Start-Sleep -Milliseconds 250
                    if ($players.server.HasExited -or [DateTime]::UtcNow -ge $limit) { throw "Server startup failed. See $directory/server.log" }
                } until (Select-String -LiteralPath "$directory/server.log" -Pattern '^\[CoopServer\] Listening' -Quiet -ErrorAction SilentlyContinue)
            }
        }
        $limit = [DateTime]::UtcNow.AddSeconds(250)
        do {
            Start-Sleep -Milliseconds 500
            $pending = 0
            foreach ($role in $players.Keys) {
                $process = $players[$role]
                if (!$process.HasExited) { $pending++; continue }
                if ($process.ExitCode -ne 0 -or !(Test-Path -LiteralPath "$directory/pass-$role")) {
                    throw "Failed $role. See $directory/$role.log"
                }
            }
            if ([DateTime]::UtcNow -ge $limit) { throw "Timeout. See $directory" }
        } while ($pending -gt 0)
        Write-Output "PASS $Round $Name"
    }
    finally {
        foreach ($process in $players.Values) {
            if (!$process.HasExited) { Stop-Process -InputObject $process }
            $process.Dispose()
        }
    }
}

$timer = [Diagnostics.Stopwatch]::StartNew()
$round = 0
do {
    foreach ($name in $Scenario) {
        $round++
        Invoke-CoopScenario -Name $name -Round $round
    }
} while ($timer.Elapsed.TotalMinutes -lt $RepeatMinutes)
Write-Output "Passed $round scenarios in $($timer.Elapsed)."
