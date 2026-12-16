[CmdletBinding()]
param(
    [ValidateSet('Baseline', 'Assets', 'Presentation', 'World', 'Dungeon', 'Combat', 'Save', 'Windows', 'Performance', 'Typography', 'UIResolution', 'ArtDirection', 'RenderBudget', 'CombatPolish', 'ProjectContent', 'Workshop')]
    [string[]] $Suite = @('Baseline'),
    [string] $UnityEditor,
    [string] $CompareTo,
    [switch] $IncludeWindowsBuild,
    # 다른 작업이 기본 작업 공간을 쓰는 동안 별도 복사본을 쓴다. Invoke-CrowdMatrix가 제품명의 RunId를 12자리 16진수로 읽으므로 같은 형식만 받는다.
    [ValidatePattern('^[0-9a-f]{12}$')] [string] $RunId = '5a4dbc0ffee0',
    # 격리 복사본의 DATA 위에 덮어쓸 폴더(그 안의 DATA/…). 기획 값이 저장된 상태에서도 검사가 원본 값을 가정하지 않는지 본다.
    # 예: -DataOverlay Tools/Verification/DesignerValues
    [string] $DataOverlay,
    # 배포 벤치 뒤에 개발 판(Builds/PixelBenchDev)을 따로 지어 할당 바이트·프로파일러 마커·Instantiate 수를 센다(결정 D4, 기본은 끔).
    [switch] $DevelopmentBench
)

$ErrorActionPreference = 'Stop'
function Want([string[]] $names) { @($Suite | Where-Object { $_ -in $names }).Count -gt 0 }
if ($DevelopmentBench -and -not (Want @('RenderBudget', 'CombatPolish'))) { throw '-DevelopmentBench requires the RenderBudget or CombatPolish suite.' }
if ($CompareTo) {
    if (-not (Want @('Baseline', 'Assets'))) { throw '-CompareTo requires the Baseline or Assets suite.' }
    # Read now: the shared workspace clears its logs before this run starts.
    $previousInventory = Get-Content -LiteralPath (Resolve-Path -LiteralPath $CompareTo).Path -Raw
}
$source = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$legacyExtensions = '.cs', '.dll', '.exe', '.asmdef', '.asmref', '.shader', '.shadergraph', '.compute',
    '.ps1', '.cmd', '.bat', '.sh', '.py', '.js', '.mjs', '.ts', '.lua'
$activeLegacyFiles = @(Get-ChildItem -LiteralPath (Join-Path $source 'Legacy') -File -Recurse -Force |
    Where-Object { $_.Extension -in $legacyExtensions })
if ($activeLegacyFiles.Count) {
    throw "Archive executable files with a .txt suffix: $($activeLegacyFiles.FullName -join ', ')"
}
# Every Legacy subfolder must be read-denied for agents; Legacy/README.md stays readable as the index.
$denied = (Get-Content -LiteralPath (Join-Path $source '.claude/settings.json') -Raw | ConvertFrom-Json).permissions.deny
$unblocked = @(Get-ChildItem -LiteralPath (Join-Path $source 'Legacy') -Directory |
    Where-Object { "Read(/Legacy/$($_.Name)/**)" -notin $denied })
if ($unblocked.Count) {
    throw "Add Read(/Legacy/<folder>/**) to .claude/settings.json for: $($unblocked.Name -join ', ')"
}
$version = (Select-String -LiteralPath (Join-Path $source 'ProjectSettings/ProjectVersion.txt') -Pattern '^m_EditorVersion: (\S+)').Matches[0].Groups[1].Value
if (-not $UnityEditor) {
    $UnityEditor = Join-Path $env:ProgramFiles "Unity/Hub/Editor/$version/Editor/Unity.exe"
}
$UnityEditor = (Resolve-Path -LiteralPath $UnityEditor).Path

# One reusable isolated copy. Mirroring keeps its Library (import cache), so only the first run imports everything.
# The product name comes from $RunId (PowerShell names are case-insensitive, so $runId below is the parameter).
$sandbox = Join-Path ([IO.Path]::GetTempPath()) "NecromanderVerification-$runId"
New-Item -ItemType Directory -Path $sandbox -Force | Out-Null
$lock = try { [IO.File]::Open("$sandbox.lock", 'OpenOrCreate', 'ReadWrite', 'None') }
    catch { throw "Another verification run is using $sandbox." }
Write-Host "Verification workspace: $sandbox"

# 복사본은 %TEMP% 아래라 Windows 저장소 센스의 임시 파일 정리가 오래된 수정 시각의 패키지 파일(.meta 포함)을 지울 수 있다.
# 반쯤 지워진 패키지는 Unity가 다시 풀지 않아 컴파일 실패나 'Could not read file Packages/...' 크래시가 난다.
# .meta 짝이 빠진 파일이 있는 패키지 폴더만 지우면 다음 실행이 전역 UPM 캐시에서 다시 푼다.
$packageCache = Join-Path $sandbox 'Library/PackageCache'
if (Test-Path -LiteralPath $packageCache) {
    foreach ($package in Get-ChildItem -LiteralPath $packageCache -Directory) {
        $broken = [IO.Directory]::EnumerateFiles($package.FullName, '*', 'AllDirectories') | Where-Object {
            $relative = $_.Substring($package.FullName.Length + 1)
            -not $relative.EndsWith('.meta') -and $relative -notmatch '(^|\\)[.]|~(\\|$)' -and -not [IO.File]::Exists("$_.meta")
        } | Select-Object -First 1
        if ($broken) {
            Write-Host "Removing damaged package cache $($package.Name) (no .meta for $broken)"
            Remove-Item -LiteralPath $package.FullName -Recurse -Force
        }
    }
}

foreach ($name in @('Assets', 'Packages', 'ProjectSettings', 'ARTIST', 'DATA')) {
    & robocopy.exe (Join-Path $source $name) (Join-Path $sandbox $name) /MIR /XJ /R:1 /W:1 /NFL /NDL /NJH /NJS /NP
    if ($LASTEXITCODE -ge 8) { throw "Failed to copy $name (robocopy $LASTEXITCODE)." }
}
if ($DataOverlay) {
    # /MIR가 실행마다 DATA를 원본으로 되돌리므로 픽스처는 복사 직후에 덮는다.
    & robocopy.exe (Join-Path (Resolve-Path -LiteralPath $DataOverlay).Path 'DATA') (Join-Path $sandbox 'DATA') /E /R:1 /W:1 /NFL /NDL /NJH /NJS /NP
    if ($LASTEXITCODE -ge 8) { throw "Failed to overlay $DataOverlay (robocopy $LASTEXITCODE)." }
}
# Workshop 스위트만 복사본을 git 저장소로 만든다(아래). 끊긴 실행이 남긴 .git이 다른 스위트를 git 체크아웃 위에서 돌리지 않게 시작할 때도 지운다.
$sandboxGit = Join-Path $sandbox '.git'
if (Test-Path -LiteralPath $sandboxGit) { Remove-Item -LiteralPath $sandboxGit -Recurse -Force }

# The Unity MCP editor package can stop the local MCP server on editor shutdown.
# Exclude it from the verification copy so the user's live editor keeps its session.
$manifestPath = Join-Path $sandbox 'Packages/manifest.json'
$manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
$manifest.dependencies.PSObject.Properties.Remove('com.coplaydev.unity-mcp')
# Write UTF-8 without a BOM: Windows PowerShell 5.1 'Set-Content -Encoding utf8' adds one and Unity rejects the manifest.
[IO.File]::WriteAllText($manifestPath, ($manifest | ConvertTo-Json -Depth 25))

# Run tests against a separate PlayerPrefs registry and persistent data directory.
$settingsPath = Join-Path $sandbox 'ProjectSettings/ProjectSettings.asset'
$settings = [IO.File]::ReadAllText($settingsPath)
foreach ($item in @{ companyName = 'NecromanderVerification'; productName = "Verification-$runId" }.GetEnumerator()) {
    $pattern = "(?m)^(  $($item.Key): )[^\r\n]*"
    if (-not [regex]::IsMatch($settings, $pattern)) { throw "Missing player setting $($item.Key)." }
    $settings = [regex]::Replace($settings, $pattern, ('${1}' + $item.Value))
}
[IO.File]::WriteAllText($settingsPath, $settings)

# Reset per-run state so a reused workspace behaves like a fresh one.
$product = "Verification-$runId"
foreach ($stale in @((Join-Path ([Environment]::GetFolderPath('UserProfile')) "AppData/LocalLow/NecromanderVerification/$product"),
    "HKCU:/Software/NecromanderVerification/$product", "HKCU:/Software/Unity/UnityEditor/NecromanderVerification/$product",
    # DATA 쓰기 일지·잠금·초안 복구 파일(ProjectContentStore). 지난 실행이 남긴 일지가 새로 복사한 DATA 위에 다시 적용되지 않게.
    (Join-Path $sandbox 'Library/ProjectContent'),
    # ARTIST 반영 도장(ArtistSourceSync). 끊긴 왕복 검사가 남긴 도장은 다시 복사한 원본·출력과 어긋나 다음 왕복의 내보내기를 막는다.
    (Join-Path $sandbox 'Library/ArtistSync'))) {
    if (Test-Path -LiteralPath $stale) { Remove-Item -LiteralPath $stale -Recurse -Force }
}
$logs = Join-Path $sandbox 'Logs/Verification'
if (Test-Path -LiteralPath $logs) { Remove-Item -LiteralPath $logs -Recurse -Force }
New-Item -ItemType Directory -Path $logs -Force | Out-Null
$results = [Collections.Generic.List[string]]::new()
# 결과는 정해지는 즉시 한 줄씩 쓴다. 뒤 단계의 throw나 외부 도구 실패가 앞선 결과를 지우지 않게.
$summaryPath = Join-Path $logs 'verification-summary.txt'
function Add-Result([string] $line) {
    $results.Add($line)
    Add-Content -LiteralPath $summaryPath -Value $line -Encoding utf8
    Write-Host $line
}

function Invoke-EditorCheck {
    param([string] $Method, [switch] $PlayMode, [switch] $Build, [string[]] $ExtraArgs = @(), [string] $LogName = $Method, [int] $TimeoutSeconds = 900)

    $log = Join-Path $logs "$LogName.log"
    $arguments = @('-batchmode', '-projectPath', ('"' + $sandbox + '"'), '-executeMethod', $Method, '-logFile', ('"' + $log + '"'))
    $arguments += $ExtraArgs
    if (-not $PlayMode) { $arguments += '-quit' }
    if ($Build) { $arguments += @('-activeBuildProfile', '"Assets/Settings/Build Profiles/New Windows Profile.asset"') }
    $process = Start-Process -FilePath $UnityEditor -ArgumentList $arguments -WindowStyle Hidden -PassThru
    Write-Host "Running $Method (PID $($process.Id))"
    if (-not $process.WaitForExit($TimeoutSeconds * 1000)) {
        # 자식(AssetImportWorker 등)까지 끝낸다. 남으면 다음 실행이 같은 복사본의 Library 잠금에 걸린다. pwsh(.NET Core) 전용 오버로드.
        $process.Kill($true)
        $process.WaitForExit()
        $result = "FAIL $LogName (timed out)"
    } elseif ($process.ExitCode -ne 0) {
        $result = "FAIL $LogName (exit $($process.ExitCode))"
    } else {
        $result = "PASS $LogName"
    }
    Add-Result "$result | $log"
}

# 결과 요약과 Logs/Runs 보관은 어떤 단계가 throw해도 finally에서 남긴다. 실패 판정(exit 1)은 finally 뒤에 둔다.
try {
if ((Want @('Baseline', 'Assets'))) {
    Invoke-EditorCheck 'ProjectVerification.CaptureAssets'
    # CaptureAssets는 인벤토리를 쓴 뒤에 가드(참조 끊김·가짜 null·중복 키)로 실패하므로, 파일이 있으면 실패해도 비교한다.
    if ($CompareTo -and (Test-Path -LiteralPath (Join-Path $logs 'asset-inventory.json'))) {
        $previous = $previousInventory | ConvertFrom-Json
        $current = Get-Content -LiteralPath (Join-Path $logs 'asset-inventory.json') -Raw | ConvertFrom-Json
        $report = [Collections.Generic.List[string]]::new()
        foreach ($field in @('editorVersion', 'windowsBuildProfile', 'windowsDefines', 'enabledScenes', 'files', 'objectReferences', 'missingGuids', 'eventMethods', 'managedTypes', 'runtimeLookups', 'brokenSubAssets')) {
            # brokenSubAssets는 2026-12 Phase 1에 생겼다. 그 전 인벤토리에는 없으므로 빈 목록으로 본다.
            if ($null -eq $previous.PSObject.Properties[$field] -and $field -ne 'brokenSubAssets') { throw "Baseline lacks $field." }
            $before = [string[]] @($previous.$field | Where-Object { $null -ne $_ })
            $after = [string[]] @($current.$field | Where-Object { $null -ne $_ })
            $beforeSet = [Collections.Generic.HashSet[string]]::new([Collections.Generic.IEnumerable[string]] $before, [StringComparer]::Ordinal)
            $afterSet = [Collections.Generic.HashSet[string]]::new([Collections.Generic.IEnumerable[string]] $after, [StringComparer]::Ordinal)
            $report.Add($field)
            foreach ($item in $before) { if (!$afterSet.Contains($item)) { $report.Add("- $item") } }
            foreach ($item in $after) { if (!$beforeSet.Contains($item)) { $report.Add("+ $item") } }
        }
        $reportPath = Join-Path $logs 'asset-inventory-diff.txt'
        $report | Set-Content -LiteralPath $reportPath -Encoding utf8

        # Match by owner GUID to allow moving an asset with its .meta file.
        function Get-UnresolvedReferences($inventory) {
            $owners = @{}
            foreach ($file in $inventory.files) {
                $guid, $path = $file -split ' \| ', 2
                $owners[$path] = $guid
            }
            foreach ($missing in $inventory.missingGuids) {
                $path, $guid = $missing -split ' \| ', 2
                "$($owners[$path]) | $guid"
            }
        }
        $known = @(Get-UnresolvedReferences $previous)
        $added = @(Get-UnresolvedReferences $current | Where-Object { $_ -cnotin $known })
        $result = if ($added.Count) { "FAIL asset comparison ($($added.Count) new unresolved GUID references)" }
        else { 'PASS asset comparison (no new unresolved GUID references)' }
        Add-Result "$result | $reportPath"
    }
}
# 배포·제작판·벤치 정의 조합으로 플레이어 스크립트를 컴파일한다. #if 경계가 깨지면 요청 빌드 전에 여기서 걸린다.
if ((Want @('Baseline'))) { Invoke-EditorCheck 'ProjectVerification.CompilePlayerScripts' }
if ((Want @('Baseline', 'World'))) {
    Invoke-EditorCheck 'ProjectVerification.CheckWorldAssets'
    Invoke-EditorCheck 'GameplaySpriteAnimations.Validate'
    Invoke-EditorCheck 'ViperHandVisualSetup.ValidateGenerated'
    Invoke-EditorCheck 'FeedbackSetup.Validate'
}
if ((Want @('Baseline', 'World', 'Dungeon'))) { Invoke-EditorCheck 'DungeonLayoutCheck.Run' -PlayMode }
if ((Want @('Baseline', 'Dungeon'))) { Invoke-EditorCheck 'RoomEventRuleCheck.Run' }
if ((Want @('UIResolution'))) {
    Invoke-EditorCheck 'UiResolutionCheck.Run' -PlayMode
    Invoke-EditorCheck 'UiResolutionCheck.RunInventory' -PlayMode
}
if ((Want @('ArtDirection'))) {
    Invoke-EditorCheck 'ArtistWorkflowCheck.Run' -PlayMode
    Invoke-EditorCheck 'PixelDensityAudit.Run'
    Invoke-EditorCheck 'ArtDirectionPlayModeCheck.Run' -PlayMode
}
if ((Want @('Performance'))) { Invoke-EditorCheck 'MiniMapCheck.MeasureTerrain' }
if ((Want @('Baseline', 'Presentation', 'Typography'))) { Invoke-EditorCheck 'PixelTypographyCheck.Run' }
# 인스펙터·제작실 라벨 단어 사전의 중복 키(X25-22). 전체 DesignerInspectorCheck.Run은 배치 기준선이 없어 넣지 않고 사전 검사만 돈다.
if ((Want @('Typography'))) { Invoke-EditorCheck 'DesignerInspectorCheck.RunWordKeys' }
# ArtDirectionPlayModeCheck.Run이 같은 회귀 검사를 ArtDirection 요청과 함께 돌리므로(상위 집합) 같은 실행이면 건너뛴다.
if ((Want @('Baseline', 'Presentation', 'World', 'Performance', 'Typography')) -and -not (Want @('ArtDirection'))) { Invoke-EditorCheck 'PresentationRegressionCheck.Run' -PlayMode }
if ((Want @('Baseline', 'Typography'))) { Invoke-EditorCheck 'InventoryUICheck.RunRuntimeBatch' -PlayMode }
if ((Want @('Baseline', 'Presentation'))) { Invoke-EditorCheck 'HealingFeedbackValidation.Run' -PlayMode }
if ((Want @('Baseline', 'Combat'))) {
    Invoke-EditorCheck 'CombatMovementCheck.RunPlayerControlChecks'
    Invoke-EditorCheck 'EnemyAIDecisionCheck.Run'
    Invoke-EditorCheck 'BoneMasterCombatCheck.Run'
    Invoke-EditorCheck 'EliteTelegraphCleanupCheck.RunBatch' -PlayMode
    Invoke-EditorCheck 'PlaytestRegressionCheck.Run' -PlayMode
    Invoke-EditorCheck 'PlaytestRegressionCheck.RunThreats' -PlayMode
    # CombatMovementCheck.Run(메뉴 Tools/Combat)은 넣지 않는다(2026-12-06 첫 실행): 콜라이더 없는 Wall 타일에서 '중심선이 빗나가는 모서리'와
    # '실제 물리 틱에서 Wall 통과 불가'가 실패한다. a1b23434(2026-12-01, 대시 벽 판정을 실제 충돌체 기준으로) 이전부터의 낡은 기대인지 버그인지 정한 뒤 넣는다.
    Invoke-EditorCheck 'CombatMovementCheck.RunStatusIcons'
    Invoke-EditorCheck 'BoneMasterCombatCheck.VerifyMotionTiming'
    Invoke-EditorCheck 'BoneMasterCombatCheck.VerifyMinionTargetRegistration'
    Invoke-EditorCheck 'CriticalItemsCheck.Run'
    # 제작실 '게임이 읽지 않는 능력치 조합' 표(ItemAuthoring)가 CharacterStat 게터와 맞는지(X25-21)
    Invoke-EditorCheck 'StatReadRuleCheck.Run'
    # 배치 모드에서 가상 입력이 도착하지 않으면 직접 호출로 바뀌어 exit 1이 난다. 그 경우 이 줄을 다시 빼고 이유를 작업_검증.md에 남긴다
    # (직접 호출은 입력 경로 검증으로 세지 않는다).
    Invoke-EditorCheck 'SummonCombatPlaytest.RunIsolated' -PlayMode
}
if ((Want @('Baseline', 'Save'))) {
    Invoke-EditorCheck 'SaveCompatibilityCheck.VerifyFileStorage'
    Invoke-EditorCheck 'SaveCompatibilityCheck.VerifyBakedVariantKeys'
    Invoke-EditorCheck 'SaveCompatibilityCheck.VerifyItemLifecycle'
    Invoke-EditorCheck 'SaveCompatibilityCheck.VerifyMinionLifecycle'
    Invoke-EditorCheck 'SaveCompatibilityCheck.VerifyEquipmentLifecycle'
    Invoke-EditorCheck 'SaveCompatibilityCheck.VerifyRunEdges'
    Invoke-EditorCheck 'SaveCompatibilityCheck.WriteAndReload' -PlayMode
    Invoke-EditorCheck 'SaveCompatibilityCheck.ReadAfterRestart' -PlayMode
}
if ((Want @('CombatPolish'))) {
    Invoke-EditorCheck 'SceneLoadingTools.RunTransitions' -PlayMode
    Invoke-EditorCheck 'ArtDirectionPlayModeCheck.Run' -PlayMode
    Invoke-EditorCheck 'PixelTypographyCheck.Run'
    Invoke-EditorCheck 'CombatMovementCheck.RunPlayerControlChecks'
}
if ((Want @('RenderBudget','CombatPolish'))) {
    # GPU 타이머(VS C++ 필요)가 없어도 C#은 FrameTimingManager로 잰다. 빌드 실패는 경고로만 남긴다.
    try { & (Join-Path $source 'Tools/Verification/Build-GpuTimer.ps1') -UnityEditor $UnityEditor -VerificationProject $sandbox }
    catch { Write-Warning "GPU timer build failed: $_" }
    Invoke-EditorCheck 'PixelBenchmarkBuild.Run'
    if ($results[$results.Count-1] -like 'PASS*') {
        $exe = Join-Path $sandbox 'Builds/PixelBench/PixelBench.exe'
        # CombatPolish의 RAN 줄은 시나리오가 끝까지 돌았다는 뜻일 뿐 프레임 상한을 판정하지 않는다(상한은 기준 장치를 정한 뒤 X08-15b).
        # RenderBudget은 Invoke-PixelRenderPlayer.ps1이 초안 상한을 넘으면 throw하므로 PASS로 남긴다.
        if ((Want @('CombatPolish'))) {
            try {
                $matrix = Join-Path $source 'Tools/Verification/Invoke-CrowdMatrix.ps1'
                & $matrix -Player $exe -Results $logs -Transitions
                & $matrix -Player $exe -Results $logs -Floors -RoomBurst -Runs 1 -Seconds 2
                & $matrix -Player $exe -Results $logs -AreaBurst -Runs 1 -Seconds 2
                & $matrix -Player $exe -Results $logs
                Add-Result "RAN five transitions, six cleared floors, 64-enemy spawning, area damage and loot, and four crowd sizes (no frame budget) | $logs"
            } catch { Add-Result "FAIL CombatPolish matrix: $_ | $logs" }
        } else {
            try {
                & (Join-Path $source 'Tools/Verification/Invoke-PixelRenderPlayer.ps1') -Player $exe -Results $logs
                Add-Result "PASS Windows frame sampling and four native windows (draft budget: cpu95/gpu95 <= 13.3 ms, p99 <= 16.7 ms) | $logs"
            } catch { Add-Result "FAIL RenderBudget player: $_ | $logs" }
        }
    }
    if ($DevelopmentBench) {
        # 개발 판의 시간은 배포 판과 비교하지 않는다. 결정적 계수(바이트·마커·생성 수)와 what-if 마커 평균만 읽는다.
        Invoke-EditorCheck 'PixelBenchmarkBuild.RunDevelopment'
        if ($results[$results.Count-1] -like 'PASS*') {
            $devLogs = Join-Path $logs 'dev'
            try {
                $matrix = Join-Path $source 'Tools/Verification/Invoke-CrowdMatrix.ps1'
                $devExe = Join-Path $sandbox 'Builds/PixelBenchDev/PixelBench.exe'
                & $matrix -Player $devExe -Results $devLogs -Runs 1 -Seconds 10
                & $matrix -Player $devExe -Results $devLogs -Floors -FloorCount 2 -WhatIf -Runs 1 -Seconds 10
                Add-Result "RAN development counter pass: crowd matrix and two floors with walk and what-if sections (counters only, no frame budget) | $devLogs"
            } catch { Add-Result "FAIL development counter pass: $_ | $devLogs" }
        }
    }
}
# 제작실 자동 점검(Tools > 제작실 > 자동 점검)의 방 묶음 뒤에 콘텐츠 화면 검사 일곱 단계(상태이상·아이템·몬스터·플레이어·소환수·장비·화면·연출·사운드)를
# 잇는다. 이 검사들은 격리 복사본의 DATA에만 쓴다.
# 콘텐츠 단계 예산(RoomWorkshopWindow.SelfCheck.cs Stage, 300~600초)만 합쳐 3600초다. 방·화면 점검과 실패 단계마다의 복구(Recover, 최대 약 120초)를
# 더해도 결과 파일을 쓰기 전에 끊기지 않게 90분을 준다. 단계 예산을 늘리면 이 값도 늘린다.
if ((Want @('Workshop'))) {
    # [파일까지 지우기]의 PurgeBlocker는 git 상태를 읽는다. 복사본을 DATA만 담은 저장소로 만들어 화면의 영구 삭제 경로를 실제로 돌린다.
    # 다른 스위트는 지금처럼 git이 아닌 복사본을 보도록 끝나면 지운다.
    try {
        if (Test-Path -LiteralPath $sandboxGit) { Remove-Item -LiteralPath $sandboxGit -Recurse -Force }
        & git -C $sandbox init -q
        & git -C $sandbox add DATA
        & git -C $sandbox -c user.name=qa -c user.email=qa@example.invalid commit -q -m base
        if ($LASTEXITCODE -ne 0) { throw "git commit in $sandbox failed ($LASTEXITCODE)." }
        Invoke-EditorCheck 'WorkshopSelfCheckMenu.RunBatch' -PlayMode -TimeoutSeconds 5400
    } finally {
        if (Test-Path -LiteralPath $sandboxGit) { Remove-Item -LiteralPath $sandboxGit -Recurse -Force }
    }
}
if ((Want @('ProjectContent'))) { Invoke-EditorCheck 'ProjectDataBakeCheck.Run' }
if ((Want @('Windows')) -or $IncludeWindowsBuild) { Invoke-EditorCheck 'ProjectVerification.BuildWindows' -Build }
} catch {
    # throw를 결과 줄로 남겨 요약에 원인이 보이고 아래 exit 1이 걸리게 한다.
    Add-Result "FAIL runner: $_"
} finally {
    $results | Set-Content -LiteralPath $summaryPath -Encoding utf8
    # Keep each run's logs; the shared Logs/Verification folder is cleared by the next run.
    $archive = Join-Path $sandbox ('Logs/Runs/' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '-' + ($Suite -join '+'))
    New-Item -ItemType Directory -Path (Split-Path $archive) -Force | Out-Null
    Copy-Item -LiteralPath $logs -Destination $archive -Recurse
    Get-ChildItem -LiteralPath (Split-Path $archive) -Directory | Sort-Object Name -Descending | Select-Object -Skip 20 |
        Remove-Item -Recurse -Force
    $lock.Dispose()
    Write-Host "Results: $archive"
}
if ($results -like 'FAIL *') { exit 1 }
