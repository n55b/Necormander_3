[CmdletBinding(DefaultParameterSetName = 'Run')]
param(
    [Parameter(Mandatory, ParameterSetName = 'Run')][string]$Player,
    [Parameter(Mandatory, ParameterSetName = 'Review')][switch]$ReviewOnly,
    [Parameter(Mandatory)][string]$Results,
    [string]$ExpectedGpu,
    # 렌더 해상도(C-018 분위기 패스의 해상도 비례 비용). 기본 1280x720은 지금의 창 검사 경로 그대로다.
    # 다른 크기는 테두리 없는 전체 화면으로 띄우고 창 검사(-windowQA)를 뺀다: VerifyWindows가 끝에 1280x720으로 되돌린다.
    [ValidatePattern('^\d+x\d+$')][string]$Size = '1280x720'
)
$ErrorActionPreference = 'Stop'
# Invoke-CrowdMatrix.ps1과 같은 함수(공용 파일 없이 두 실행 스크립트에 둔다).
# 기준선과 A/B는 한가한 기계에서만 유효하다(결정 D2). 실행 직전 10초 부하를 machine-load.txt에 남기고, 측정은 막지 않는다.
# Compare-CombatPolish.ps1이 noisy=True인 실행을 비교에서 거부한다.
function Write-MachineLoad([string] $folder, [string] $run) {
    $cpu = 'unknown'; $gpu = 'unknown'
    $before = @{}
    foreach ($p in Get-Process) { if ($p.CPU) { $before[$p.Id] = $p.CPU } }
    try {
        $sets = @(Get-Counter -Counter '\Processor(_Total)\% Processor Time', '\GPU Engine(*engtype_3D)\Utilization Percentage' -SampleInterval 1 -MaxSamples 10 -ErrorAction Stop)
        $cpu = ($sets | ForEach-Object { ($_.CounterSamples | Where-Object Path -like '*\processor(*' | Measure-Object CookedValue -Sum).Sum } | Measure-Object -Average).Average
        $gpu = ($sets | ForEach-Object { ($_.CounterSamples | Where-Object Path -like '*\gpu engine(*' | Measure-Object CookedValue -Sum).Sum } | Measure-Object -Average).Average
    } catch {
        # 지역화된 Windows(한국어 등)는 카운터 경로 이름이 달라 Get-Counter가 실패한다. CIM 클래스 이름은 지역화되지 않는다.
        $cpuValues = @(); $gpuValues = @()
        foreach ($n in 1..10) {
            try { $cpuValues += [double](Get-CimInstance Win32_PerfFormattedData_PerfOS_Processor -Filter "Name='_Total'" -ErrorAction Stop).PercentProcessorTime } catch {}
            try {
                $gpuValues += [double](@(Get-CimInstance Win32_PerfFormattedData_GPUPerformanceCounters_GPUEngine -ErrorAction Stop |
                    Where-Object Name -like '*engtype_3D') | Measure-Object UtilizationPercentage -Sum).Sum
            } catch {}
            Start-Sleep -Seconds 1
        }
        if ($cpuValues.Count) { $cpu = ($cpuValues | Measure-Object -Average).Average }
        if ($gpuValues.Count) { $gpu = ($gpuValues | Measure-Object -Average).Average }
    }
    # 프로세스 CPU는 누적 초라 창 앞뒤 차이로 지금 쓰는 프로세스를 고른다.
    $top = Get-Process | Where-Object { $_.CPU -and $before.ContainsKey($_.Id) } |
        Sort-Object { $_.CPU - $before[$_.Id] } -Descending | Select-Object -First 5 |
        ForEach-Object { '{0}({1:F1}s)' -f $_.ProcessName, ($_.CPU - $before[$_.Id]) }
    $noisy = if ($cpu -is [string] -and $gpu -is [string]) { 'unknown' } else { ($cpu -isnot [string] -and $cpu -gt 10) -or ($gpu -isnot [string] -and $gpu -gt 5) }
    $format = { param($v) if ($v -is [string]) { $v } else { '{0:F1}' -f $v } }
    $line = "$(Get-Date -Format s) run=$run cpu=$(& $format $cpu) gpu3d=$(& $format $gpu) noisy=$noisy top=$($top -join ',')"
    Add-Content -LiteralPath (Join-Path $folder 'machine-load.txt') -Value $line -Encoding utf8
    if ($noisy -eq $true) { Write-Warning "Busy machine before $run ($line)" }
}
$defaultSize = $Size -eq '1280x720'
$width, $height = $Size.Split('x')
if (!$ReviewOnly) { New-Item -ItemType Directory -Force -Path $Results | Out-Null }
$output = (Resolve-Path -LiteralPath $Results).Path
$suffix = if ($defaultSize) { '' } else { "-$Size" }
$report = Join-Path $output "pixel-render-60$suffix.json"
$log = Join-Path $output "pixel-render-player$suffix.log"
$windowReport = Join-Path $output 'WindowChecks/results.txt'
if (!$ReviewOnly) {
    $exe = (Resolve-Path -LiteralPath $Player).Path
    $arguments = if ($defaultSize) {
        @('-force-d3d11','-screen-fullscreen','0','-screen-width','1280','-screen-height','720','-windowQA')
    } else {
        @('-force-d3d11','-screen-fullscreen','1','-window-mode','borderless','-screen-width',$width,'-screen-height',$height)
    }
    $arguments += @('-pixelBench',('"'+$report+'"'),'-benchSeconds','60','-logFile',('"'+$log+'"'))
    Write-MachineLoad $output "pixel-render-60$suffix"
    $started = Get-Date
    # 숨긴 창(Hidden)의 테두리 없는 전체 화면은 최소화로 취급돼 카메라를 그리지 않는다(웨이브 0 첫 1920x1080 실행: SetPass·Draw Calls 0,
    # 프레임 0.7ms). 그래서 기본 크기가 아니면 보이는 창으로 띄우고, 아래에서 실제로 그렸는지(드로 콜) 확인한다.
    $style = if ($defaultSize) { 'Hidden' } else { 'Normal' }
    $process = Start-Process -FilePath $exe -ArgumentList $arguments -PassThru -WindowStyle $style
    if (!$process.WaitForExit(720000)) { $process.Kill(); throw "Benchmark timed out. See $log" }
    if ($process.ExitCode -ne 0) { throw "Benchmark player exited with $($process.ExitCode). See $log" }
    foreach ($path in @($report) + @($windowReport | Where-Object { $defaultSize })) {
        if (!(Test-Path -LiteralPath $path) -or (Get-Item -LiteralPath $path).LastWriteTime -lt $started) {
            throw "Benchmark player did not produce a new $path. See $log"
        }
    }
}
$data = Get-Content -Raw -LiteralPath $report | ConvertFrom-Json
if (!$data.device -or $data.api -ne 'Direct3D11') { throw "Missing D3D11 device identity in $report" }
if ($data.ticksPerSecond -le 0) { throw "Missing frame timer frequency in $report" }
if ($ExpectedGpu -and $data.device -ne $ExpectedGpu) {
    throw "Expected GPU '$ExpectedGpu', measured '$($data.device)'. See $report"
}
if (!$defaultSize -and ($data.width -ne [int]$width -or $data.height -ne [int]$height)) {
    throw "Requested $Size, the player rendered $($data.width)x$($data.height) (display clamp). Use a size the display supports. See $report"
}
$windows = if ($defaultSize) { @(Get-Content -LiteralPath $windowReport) } else { @() }
# 루프 변수는 $Size(매개변수, 대소문자 무시)와 겹치지 않게 $window다.
foreach ($window in @('640x360','1280x720','1366x768','1920x1080') | Where-Object { $defaultSize }) {
    $windowWidth, $windowHeight = $window.Split('x')
    # 월드·HUD 렌더 타깃은 실제 창 해상도를 따른다(AGENTS.md, 640×360은 UI 논리 좌표). 그래서 frame 은 창 크기다.
    $expected = "$window actual=$window frame=$window rect=(x:0, y:0, width:$windowWidth, height:$windowHeight) cornerColors=4/4 inputRaycasts=4/4 clicks=4/4 logicalTargets=1"
    if (@($windows -eq $expected).Count -ne 1) { throw "Missing successful $window viewport and input check. See $windowReport" }
}
if (@($data.sceneResources | Where-Object {$_ -match 'seed=907 frameTargets=1 floorMasks=1 particleFields=1'}).Count -ne 3 -or !($data.sceneResources -like 'boss clear=True*')) {
    throw "Reload or boss clear verification failed. See $report"
}
$crowd = @($data.sections | Where-Object name -eq 'dungeon-crowd')
if ($crowd.Count -ne 1 -or !($data.sceneResources -match 'active dungeon encounter peakActors=[1-9][0-9]* successfulHits=[1-9][0-9]*')) {
    throw "A live dungeon encounter was not measured. See $report"
}
$scenarios = @('Analytic-Low','Analytic-Medium','Analytic-High','Compute-Low','Compute-Medium','Compute-High','dungeon-crowd')
$measured = foreach ($name in $scenarios) {
    $row = @($data.sections | Where-Object name -eq $name)
    if ($row.Count -ne 1 -or $row[0].frames -le 0 -or $row[0].gpuSamples -le 0 -or
        $row[0].cpu95 -le 0 -or $row[0].gpu95 -le 0 -or $row[0].p99 -le 0) {
        throw "Missing CPU, GPU or frame samples for $name. See $report"
    }
    if (($row[0].endQpc - $row[0].startQpc) -lt 60 * $data.ticksPerSecond) {
        throw "The $name timing sample covers less than 60 seconds. See $report"
    }
    $row[0]
}
$measured | Format-Table name,frames,cpu95,gpu95,p99,worst,allocatedBytes95,areaDrops
# 렌더 카운터가 0이면 창이 그려지지 않은 채(최소화·숨김) 잰 것이라 시간 값이 무의미하다. -1(카운터 없는 판)은 통과시킨다.
$unrendered = @($measured | Where-Object { $_.drawCalls50 -eq 0 })
if ($unrendered.Count) { throw "The player drew nothing in $($unrendered.name -join ', ') (Draw Calls 0: hidden or minimized window). See $report" }
if (!$defaultSize) { Write-Host "MEASURED $Size $($data.device) (no window checks or draft budget at this size) | $report"; return }
$over = @($measured | Where-Object { $_.cpu95 -gt 13.3 -or $_.gpu95 -gt 13.3 -or $_.p99 -gt 16.7 })
if ($over.Count) { throw "Draft timing budget exceeded on $($data.device) in $($over.name -join ', '). See $report" }
Write-Host "PASS $($data.device) | $report"
