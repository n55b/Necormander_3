[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $Before,
    [Parameter(Mandatory)][string] $After,
    [Parameter(Mandatory)][string] $OutputCsv,
    [switch] $Transitions,
    # 파일 이름 앞부분(<Prefix>-1..3.json). 기본은 matrix, -Transitions면 transitions. 층·what-if는 Invoke-CrowdMatrix의 스위트 이름(floors-2 등).
    [string] $Prefix,
    # 비교할 구간 이름. 기본은 지금의 혼전 16구간 또는 전환 5구간.
    [string[]] $Cases,
    # 구간 최소 길이(초). 층·걷기·what-if 구간은 짧으므로 0을 준다.
    [ValidateRange(0,600)][int] $MinSeconds = 60,
    # 부하 확인용 대조 구간. 실행마다 이 구간 p50이 Before 중앙값의 1.10배를 넘으면 비교를 거부한다. 층 비교는 floor-1.
    # 전환 측정에는 한가한 구간이 없어 -Transitions의 기본값은 대조 없음('')이다.
    [string] $Canary
)
$ErrorActionPreference = 'Stop'
# PowerShell 변수는 대소문자를 가리지 않는다: 아래 $prefix·$cases는 매개변수 $Prefix·$Cases 그 자체다.
if (!$Prefix) { $Prefix = if ($Transitions) { 'transitions' } else { 'matrix' } }
if (!$PSBoundParameters.ContainsKey('Canary')) { $Canary = if ($Transitions) { '' } else { 'dungeon' } }
if (!$Cases) {
    $Cases = if ($Transitions) {
        'menu-village', 'first-dungeon', 'floor-portal', 'reward-return', 'dungeon-revisit'
    } else {
        foreach ($count in 1,4,8,16) {
            foreach ($phase in 'movement','spawn','hits','drops') { "crowd-$count-$phase" }
        }
    }
}
function Read-Runs([string] $folder) {
    # 기계 부하 기록(Invoke-CrowdMatrix·Invoke-PixelRenderPlayer가 실행 직전에 쓴다). 같은 실행 이름의 마지막 줄이 그 실행의 상태다.
    $load = Join-Path $folder 'machine-load.txt'
    $loadLines = if (Test-Path -LiteralPath $load) { @(Get-Content -LiteralPath $load) } else { @() }
    foreach ($number in 1..3) {
        $file = Join-Path $folder "$prefix-$number.json"
        $state = @($loadLines | Where-Object { $_ -like "* run=$prefix-$number *" }) | Select-Object -Last 1
        if ($state -match ' noisy=True') { throw "Machine was busy during $file ($state). Close other apps and measure again." }
        $report = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json
        if ($report.ticksPerSecond -le 0) { throw "Missing timer in $file" }
        foreach ($case in @($cases) + @($Canary | Where-Object { $_ })) {
            $rows = @($report.sections | Where-Object name -eq $case)
            if ($rows.Count -ne 1 -or $rows[0].frames -le 0) { throw "Incomplete $case in $file" }
            if (!$Transitions -and $case -ne $Canary -and ($rows[0].gpuSamples -le 0 -or
                $rows[0].endQpc - $rows[0].startQpc -lt $MinSeconds * $report.ticksPerSecond)) {
                throw "Missing ${MinSeconds}s CPU/GPU sample for $case in $file"
            }
        }
        $report
    }
}
# 값이 없는 칸(-1, 옛 보고서에 없는 칸)은 뺀다. 남은 값이 없으면 빈 칸.
function Usable($values) { @($values | Where-Object { $null -ne $_ -and [double]$_ -ne -1 }) }
function Median($values) {
    $sorted = @(Usable $values | Sort-Object { [double]$_ })
    if (!$sorted.Count) { return $null }
    [Math]::Round(([double]$sorted[[Math]::Floor(($sorted.Count - 1) / 2)] + [double]$sorted[[Math]::Floor($sorted.Count / 2)]) / 2, 2)
}
function Spread($values) {
    $kept = Usable $values
    if (!$kept.Count) { return $null }
    $range = $kept | Measure-Object -Minimum -Maximum
    [Math]::Round($range.Maximum - $range.Minimum, 2)
}
$beforeRuns = @(Read-Runs $Before)
$afterRuns = @(Read-Runs $After)
if ($Canary) {
    function Get-CanaryP50($run) { @($run.sections | Where-Object name -eq $Canary)[0].p50 }
    $reference = Median @($beforeRuns | ForEach-Object { Get-CanaryP50 $_ })
    foreach ($run in $beforeRuns + $afterRuns) {
        $p50 = Get-CanaryP50 $run
        if ($p50 -gt 1.10 * $reference) {
            throw "Canary $Canary p50 $p50 ms is above 1.10 x the Before median $reference ms. The machine load changed between runs."
        }
    }
}
foreach ($field in 'device','api','cpu','width','height','seed') {
    $values = @(($beforeRuns + $afterRuns) | ForEach-Object { $_.$field } | Sort-Object -Unique)
    if ($values.Count -ne 1) { throw "Runs differ on $field" }
}
$table = foreach ($case in $cases) {
    foreach ($version in 'Before','After') {
        $runs = if ($version -eq 'Before') { $beforeRuns } else { $afterRuns }
        $rows = @($runs | ForEach-Object { $_.sections | Where-Object name -eq $case })
        $elapsed = for ($n=0; $n -lt 3; $n++) {
            1000 * ($rows[$n].endQpc - $rows[$n].startQpc) / $runs[$n].ticksPerSecond
        }
        [pscustomobject][ordered]@{
            scene = $case
            version = $version
            medianDurationMs = Median $elapsed
            medianCpu50Ms = if (!$Transitions) { Median $rows.cpu50 }
            medianCpu95Ms = if (!$Transitions) { Median $rows.cpu95 }
            spreadP95Ms = if (!$Transitions) { Spread $rows.p95 }
            medianGpu95Ms = if (!$Transitions) { Median $rows.gpu95 }
            medianP99Ms = Median $rows.p99
            medianWorstMs = Median $rows.worst
            worstAnyRunMs = [Math]::Round([double](($rows.worst | Measure-Object -Maximum).Maximum), 2)
            above33msTotal = if ($null -ne $rows[0].PSObject.Properties['above33ms']) { ($rows.above33ms | Measure-Object -Sum).Sum }
            visibleAbove33msTotal = if ($Transitions -and $null -ne $rows[0].PSObject.Properties['visibleAbove33ms']) { ($rows.visibleAbove33ms | Measure-Object -Sum).Sum }
            worstVisibleMs = if ($Transitions -and $null -ne $rows[0].PSObject.Properties['worstVisible']) { [Math]::Round([double](($rows.worstVisible | Measure-Object -Maximum).Maximum), 2) }
            # 결정적 계수(결정 D3): 같은 시드·입력이면 기계 부하와 무관하다. 배포 판의 할당은 GC 사용량 증가분(하한)이다.
            medianAlloc50 = Median $rows.allocatedBytes50
            medianAllocTotal = Median $rows.allocatedBytesTotal
            gcTotal = if ((Usable $rows.gcCollections).Count) { (Usable $rows.gcCollections | Measure-Object -Sum).Sum }
            medianSetPass50 = Median $rows.setPass50
            medianBatches50 = Median $rows.batches50
        }
    }
}
$table | Export-Csv -LiteralPath $OutputCsv -NoTypeInformation -Encoding utf8
$table
