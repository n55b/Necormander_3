param(
    [Parameter(Mandatory)][string]$Player,
    [Parameter(Mandatory)][string]$Results,
    [ValidateRange(2,120)][int]$Seconds = 60,
    [ValidateRange(1,10)][int]$Runs = 3,
    [switch]$Transitions,
    [switch]$Floors,
    [switch]$LargeCrowd,
    [switch]$RoomBurst,
    [switch]$AreaBurst,
    [switch]$NaturalGc,
    [ValidateRange(0,1000)][double]$MaxAreaFrameMs = 0,
    [ValidateRange(1,100)][int]$FloorCount = 6,
    # 층 1 걷기(floor-1-walk)와 층 2 what-if 구간(wf-*)을 더한다. -Floors 전용.
    [switch]$WhatIf,
    # 첫 결과 파일 번호. ABAB 측정에서 한 번에 -Runs 1씩 부르며 <suite>-<n>.json을 이어 쓴다.
    [ValidateRange(1,1000)][int]$RunNumber = 1,
    # 샌드박스 밖으로 얼린 exe(%TEMP%/NecromanderPerf/<commit>)의 저장 폴더. 주면 자동 판별 대신 이 폴더의 세이브를 치운다.
    [string]$SaveRoot
)
$ErrorActionPreference = 'Stop'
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
if ($MaxAreaFrameMs -gt 0 -and !$AreaBurst) { throw 'MaxAreaFrameMs requires AreaBurst.' }
$overBudget = @()
if ($AreaBurst) {
    $Floors = $true
    $RoomBurst = $true
    if (!$PSBoundParameters.ContainsKey('FloorCount')) { $FloorCount = 1 }
}
if (($Floors -and $Transitions) -or ($LargeCrowd -and ($Floors -or $Transitions))) { throw 'Select one scenario per run.' }
if ($RoomBurst -and !$Floors) { throw 'RoomBurst requires Floors.' }
if ($NaturalGc -and !$Floors) { throw 'NaturalGc requires a floor run.' }
if ($WhatIf -and !$Floors) { throw 'WhatIf requires Floors.' }
$exe = (Resolve-Path -LiteralPath $Player).Path
$folder = (New-Item -ItemType Directory -Force -Path $Results).FullName
# The verification builder gives each isolated Unity project its own save identity.
# Archive that identity's previous checkpoints so repeat runs start with the same inventory.
$testSaveRoot = $null
if ($AreaBurst -and $FloorCount -gt 1) {
    $project = [IO.FileInfo]::new($exe).Directory.Parent.Parent
    $settings = Join-Path $project.FullName 'ProjectSettings/ProjectSettings.asset'
    if ($project.Name -match '^NecromanderVerification-([0-9a-f]{12})$' -and (Test-Path -LiteralPath $settings)) {
        $product = "Verification-$($Matches[1])"
        $identity = [IO.File]::ReadAllText($settings)
        if ($identity -match '(?m)^  companyName: NecromanderVerification\s*$' -and
            $identity -match ("(?m)^  productName: " + [regex]::Escape($product) + '\s*$')) {
            $testSaveRoot = Join-Path ([Environment]::GetFolderPath('UserProfile')) "AppData/LocalLow/NecromanderVerification/$product"
        }
    }
}
if ($SaveRoot) { $testSaveRoot = $SaveRoot }
for ($run = $RunNumber; $run -lt $RunNumber + $Runs; $run++) {
    $budgetErrorsAtStart = $overBudget.Count
    $suite = if ($Transitions) { 'transitions' } else { 'matrix' }
    $flag = if ($Transitions) { '-flowProbe' } else { '-crowdMatrix' }
    if ($Floors) { $suite = 'floors'; $flag = '-floorSoak' }
    if ($LargeCrowd) { $suite = 'large-crowd' }
    if ($RoomBurst) { $suite = 'floors-burst' }
    if ($AreaBurst) { $suite = 'area-burst' }
    if ($Floors -and $FloorCount -ne 6) { $suite += "-$FloorCount" }
    $file = Join-Path $folder "$suite-$run.json"
    $log = Join-Path $folder "$suite-$run.log"
    $start = Get-Date
    $argsPlayer = @('-force-d3d11','-screen-fullscreen','0','-screen-width','1280','-screen-height','720',
        '-pixelBench',('"'+$file+'"'),$flag,'-benchSeconds',$Seconds,'-logFile',('"'+$log+'"'))
    if ($Floors) { $argsPlayer += @('-clearRooms','-floorCount',$FloorCount) }
    if ($LargeCrowd) { $argsPlayer += '-largeCrowd' }
    if ($RoomBurst) { $argsPlayer += '-roomBurst' }
    if ($AreaBurst) { $argsPlayer += '-areaBurst' }
    if ($NaturalGc) { $argsPlayer += '-naturalGc' }
    if ($WhatIf) { $argsPlayer += '-whatIf' }
    if ($testSaveRoot) {
        $archive = Join-Path $folder ("starting-save-$run-" + [guid]::NewGuid().ToString('N'))
        foreach ($name in 'save_data.json','save_data.json.bak') {
            $previous = Join-Path $testSaveRoot $name
            if (Test-Path -LiteralPath $previous) {
                [IO.Directory]::CreateDirectory($archive) | Out-Null
                Move-Item -LiteralPath $previous -Destination (Join-Path $archive $name)
            }
        }
    }
    Write-MachineLoad $folder "$suite-$run"
    # 숨긴 창(Hidden)은 카메라를 그리지 않는다(Phase 4 웨이브 0 기준선: 모든 구간 Draw Calls 0, 프레임 시간에 렌더가 빠짐).
    # RenderBudget은 창 검사의 Screen.SetResolution이 창을 다시 보이게 해서 그려졌다. 그래서 보이는 창으로 띄우고 아래에서 드로 콜을 확인한다.
    $process = Start-Process -FilePath $exe -ArgumentList $argsPlayer -PassThru -WindowStyle Normal
    $timeout = if ($Floors) { $FloorCount * ($Seconds + 45) + 60 } else { 17*$Seconds+180 }
    # 걷기 10초 + what-if 4회 × 4변형 × 5초와 그 사이 장면 정리.
    if ($WhatIf) { $timeout += 150 }
    if (!$process.WaitForExit($timeout*1000)) { $process.Kill(); throw "Timed out. See $log" }
    if ($process.ExitCode -ne 0 -or (Get-Item $file).LastWriteTime -lt $start) { throw "Failed run. See $log" }
    $report = Get-Content -Raw -LiteralPath $file | ConvertFrom-Json
    # 렌더 카운터가 0인 측정 구간은 창이 그려지지 않은 실행이다(-1 = 카운터 없는 판·Measure 밖 행은 통과).
    $unrendered = @($report.sections | Where-Object { $_.frames -gt 0 -and $_.drawCalls50 -eq 0 })
    if ($unrendered.Count) { throw "The player drew nothing in $($unrendered[0].name) and $($unrendered.Count - 1) more sections (Draw Calls 0: hidden or minimized window). See $file" }
    if ($Floors) {
        $roots = $null
        if (!($report.sceneResources -contains 'movingLamp restoredNear=True suspendedFar=True')) {
            throw "Moving local light did not restore and release its caster. See $file"
        }
        if ($WhatIf) {
            # 걷기가 대쉬 밖에서 1칸 이상 움직이고(moved) 실제 대쉬를 냈는지, what-if 네 변형이 모두 요약됐는지 본다(측정값 자체는 판정하지 않는다).
            if (!($report.sceneResources -match '^floor-1-walk effectsCreated=\d+ distinctInstances=\d+ dashes=[1-9]\d* moved=[1-9]\d*\.\d{2} mpbRenderers=\d+ scans=\d+ scannedSlots=\d+$')) {
                throw "The walk section did not move or dash the player. See $file"
            }
            if ($FloorCount -ge 2 -and @($report.sceneResources -like 'whatif floor-2 wf-*').Count -ne 4) {
                throw "Missing what-if summaries on floor 2. See $file"
            }
        }
        foreach ($floor in 1..$FloorCount) {
            $prefix = if ($floor -eq 1) { "" } else { "f$floor-" }
            if ($RoomBurst -and ($floor -eq 1 -or $AreaBurst)) {
                $burst = @($report.sceneResources -like "${prefix}authoredBurst *")
                if ($burst.Count -ne 1 -or $burst[0] -notmatch "^${prefix}authoredBurst count=64 peakPerFrame=(\d+) budget=(\d+)$" -or
                    [int]$Matches[1] -gt [int]$Matches[2]) { throw "Room spawn budget failed. See $file" }
            }
            if ($AreaBurst) {
                foreach ($phase in @('area-hit','area-repeat-hit','area-trigger-hit','area-kill-with-drops')) {
                    $section = "$prefix$phase"
                    $drops = if ($phase -eq 'area-kill-with-drops') { 8 } else { 0 }
                    $row = @($report.sections | Where-Object name -eq $section)
                    $contacts = @($report.sceneResources -like "$section targets=*")
                    # 폭발 상자 자신의 적중은 contacts=64·affected=64로 정확히 본다. numbers·스파크 대상은 같은 창의 다른 아군 타격(소환수 평타)도
                    # 세므로 64 이상이면 통과다: 창을 그리는 실행(웨이브 0부터)은 프레임이 길어 물리 트리거 단계에 다른 타격 하나가 섞였다
                    # (numbers=65, sparkTargets+budgetStarved=65, contacts=64).
                    if ($row.Count -ne 1 -or $row[0].frames -lt 3 -or $row[0].gpuSamples -le 0 -or
                        $contacts.Count -ne 1 -or $contacts[0] -notmatch "^$section targets=64 contacts=64 affected=64 immediate=16 numbers=(\d+) sparks=[1-9]\d* drops=$drops$" -or
                        [int]$Matches[1] -lt 64) {
                        throw "Incomplete damage, particles or drops for $section. See $file"
                    }
                    $spread = @($report.sceneResources -like "$section sparkTargets=*")
                    if ($MaxAreaFrameMs -gt 0 -and $row[0].worst -gt $MaxAreaFrameMs) {
                        $overBudget += "$section $([math]::Round($row[0].worst, 2))ms ($file)"
                    }
                    if ($spread.Count -ne 1 -or $spread[0] -notmatch 'sparkTargets=(\d+) budgetStarved=(\d+) ') {
                        throw "Hit sparks did not reach the crowd in $section. See $file"
                    }
                    # Physics-trigger hits land in the same step as enemy projectiles striking walls, whose important
                    # sparks can spend WorldSparkField's frame budget first (user decision 2026-12-02: keep the budget).
                    # A target may go without a spark only when that frame's budget was already spent.
                    $explained = if ($phase -eq 'area-trigger-hit') { [int]$Matches[2] } else { 0 }
                    if ([int]$Matches[1] + $explained -lt 64) {
                        throw "Hit sparks did not reach the crowd in $section. See $file"
                    }
                    # Finishing flights were retired with FinisherFlight (51aef674); kills no longer launch a pose.
                    if ($report.sceneResources -notcontains "$section hitFlashes=64") {
                        throw "Hit flashes changed in $section. See $file"
                    }
                }
                if ($report.sceneResources -notcontains "${prefix}area clear=True items=9 picked=9 gold=200") {
                    throw "Clear or pickup totals failed. See $file"
                }
            }
            if ($AreaBurst -and $floor -gt 1) {
                if (!($report.sceneResources -like "floor-$floor checkpointRestored=True *")) {
                    throw "Saved gold or pouch contents changed before floor $floor. See $file"
                }
                $travel = @($report.sections | Where-Object name -eq "travel-$($floor-1)-$floor")
                if ($travel.Count -ne 1 -or $travel[0].frames -lt 2) { throw "Missing floor transition $floor. See $file" }
                if ($MaxAreaFrameMs -gt 0 -and $travel[0].worst -gt $MaxAreaFrameMs) {
                    $overBudget += "$($travel[0].name) $([math]::Round($travel[0].worst,2))ms ($file)"
                }
            }
            if ($AreaBurst -and $FloorCount -gt 1) {
                $retainedPattern = if ($NaturalGc) { '\d+' } else { '0' }
                if (!($report.sceneResources -match "^floor-$floor oldRoomWrappers=$retainedPattern handoffLoaded=False$")) {
                    throw "Old room or handoff scene retained at floor $floor. See $file"
                }
                foreach ($label in @("floor-$floor", "${prefix}authored-room-64")) {
                    $section = @($report.sections | Where-Object name -eq $label)
                    if ($section.Count -ne 1) { throw "Missing $label. See $file" }
                    if ($MaxAreaFrameMs -gt 0 -and $section[0].worst -gt $MaxAreaFrameMs) {
                        $overBudget += "$label $([math]::Round($section[0].worst, 2))ms ($file)"
                    }
                }
            }
            $row = @($report.sections | Where-Object name -eq "floor-$floor")
            $snapshot = @($report.sceneResources -like "floor=$floor rooms=*")
            if ($row.Count -ne 1 -or $row[0].frames -le 0 -or $snapshot.Count -ne 1 -or
                $snapshot[0] -notmatch 'oldRuntimeNav=0 persistentRoots=(\d+) .*agents=0 ') {
                throw "Unexpected resources at floor $floor. See $file"
            }
            $count = [int]$Matches[1]
            if ($null -ne $roots -and $count -ne $roots) { throw "Persistent roots changed at floor $floor. See $file" }
            $roots = $count
            if (!($report.sceneResources -like "floor-$floor seed=907 frameTargets=1 floorMasks=1 particleFields=1") -or
                (!$AreaBurst -and !($report.sceneResources -match "^clearedFloor=$floor clear=True hits=[1-9]\d*$"))) {
                throw "Missing encounter clear or scene renderer at floor $floor. See $file"
            }
        }
        if ($overBudget.Count -eq $budgetErrorsAtStart) { Write-Output "PASS $file" }
        else { Write-Output "Frame budget exceeded: $file" }
        continue
    }
    if ($Transitions) {
        foreach ($label in 'menu-village','first-dungeon','floor-portal','reward-return','dungeon-revisit') {
            $row = @($report.sections | Where-Object name -eq $label)
            if ($row.Count -ne 1 -or $row[0].frames -le 0 -or !($report.sceneResources -like "$label input released *")) {
                throw "Incomplete $label. See $file"
            }
        }
        Write-Output "PASS $file"
        continue
    }
    $counts = if ($LargeCrowd) { 32,64 } else { 1,4,8,16 }
    foreach ($count in $counts) {
        foreach ($phase in 'movement','spawn','hits','drops') {
            $name = "crowd-$count-$phase"
            $row = @($report.sections | Where-Object name -eq $name)
            if ($row.Count -ne 1 -or $row[0].frames -le 0 -or $row[0].gpuSamples -le 0 -or
                $row[0].endQpc-$row[0].startQpc -lt $Seconds*$report.ticksPerSecond) { throw "Incomplete $name. See $file" }
        }
    }
    Write-Output "PASS $file"
}
if ($overBudget.Count) { throw "Area frame budget ${MaxAreaFrameMs}ms exceeded: $($overBudget -join ', ')" }
