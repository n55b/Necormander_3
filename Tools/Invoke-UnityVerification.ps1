[CmdletBinding()]
param(
    [ValidateSet('Baseline', 'Assets', 'Presentation', 'World', 'Dungeon', 'Combat', 'Save', 'Windows', 'Performance', 'Typography', 'UIResolution', 'ArtDirection', 'RenderBudget', 'CombatPolish', 'ProjectContent', 'Workshop')]
    [string[]] $Suite = @('Baseline'),
    [string] $UnityEditor,
    [string] $CompareTo,
    [switch] $IncludeWindowsBuild,
    # 다른 작업이 기본 작업 공간을 쓰는 동안 별도 복사본을 쓴다. Invoke-CrowdMatrix -AreaBurst -FloorCount 2+를 직접 돌릴 때만 12자리 16진수 이름이 필요하다.
    [ValidatePattern('^[0-9A-Za-z]+$')] [string] $RunId = '5a4dbc0ffee0'
)

$ErrorActionPreference = 'Stop'
function Want([string[]] $names) { @($Suite | Where-Object { $_ -in $names }).Count -gt 0 }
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

# The Unity MCP editor package can stop the local MCP server on editor shutdown.
# Exclude it from the verification copy so the user's live editor keeps its session.
$manifestPath = Join-Path $sandbox 'Packages/manifest.json'
$manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
$manifest.dependencies.PSObject.Properties.Remove('com.coplaydev.unity-mcp')
$manifest | ConvertTo-Json -Depth 25 | Set-Content -LiteralPath $manifestPath -Encoding utf8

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
        $process.Kill()
        $process.WaitForExit()
        $result = "FAIL $LogName (timed out)"
    } elseif ($process.ExitCode -ne 0) {
        $result = "FAIL $LogName (exit $($process.ExitCode))"
    } else {
        $result = "PASS $LogName"
    }
    $results.Add("$result | $log")
    Write-Host $result
}

if ((Want @('Baseline', 'Assets'))) {
    Invoke-EditorCheck 'ProjectVerification.CaptureAssets'
    if ($CompareTo -and $results[0].StartsWith('PASS ')) {
        $previous = $previousInventory | ConvertFrom-Json
        $current = Get-Content -LiteralPath (Join-Path $logs 'asset-inventory.json') -Raw | ConvertFrom-Json
        $report = [Collections.Generic.List[string]]::new()
        foreach ($field in @('editorVersion', 'windowsBuildProfile', 'windowsDefines', 'enabledScenes', 'files', 'objectReferences', 'missingGuids', 'eventMethods', 'managedTypes', 'runtimeLookups')) {
            if ($null -eq $previous.PSObject.Properties[$field]) { throw "Baseline lacks $field." }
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
        $results.Add("$result | $reportPath")
        Write-Host $result
    }
}
if ((Want @('Baseline', 'World'))) { Invoke-EditorCheck 'ProjectVerification.CheckWorldAssets' }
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
if ((Want @('Baseline', 'Presentation', 'World', 'Performance', 'Typography'))) { Invoke-EditorCheck 'PresentationRegressionCheck.Run' -PlayMode }
if ((Want @('Baseline', 'Typography'))) { Invoke-EditorCheck 'InventoryUICheck.RunRuntimeBatch' -PlayMode }
if ((Want @('Baseline', 'Presentation'))) { Invoke-EditorCheck 'HealingFeedbackValidation.Run' -PlayMode }
if ((Want @('Baseline', 'Combat'))) {
    Invoke-EditorCheck 'CombatMovementCheck.RunPlayerControlChecks'
    Invoke-EditorCheck 'EnemyAIDecisionCheck.Run'
    Invoke-EditorCheck 'BoneMasterCombatCheck.Run'
    Invoke-EditorCheck 'EliteTelegraphCleanupCheck.RunBatch' -PlayMode
    Invoke-EditorCheck 'PlaytestRegressionCheck.Run' -PlayMode
    Invoke-EditorCheck 'PlaytestRegressionCheck.RunThreats' -PlayMode
}
if ((Want @('Baseline', 'Save'))) {
    Invoke-EditorCheck 'SaveCompatibilityCheck.VerifyFileStorage'
    Invoke-EditorCheck 'SaveCompatibilityCheck.VerifyBakedVariantKeys'
    Invoke-EditorCheck 'SaveCompatibilityCheck.VerifyItemLifecycle'
    Invoke-EditorCheck 'SaveCompatibilityCheck.VerifyMinionLifecycle'
    Invoke-EditorCheck 'SaveCompatibilityCheck.VerifyEquipmentLifecycle'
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
    & (Join-Path $source 'Tools/Verification/Build-GpuTimer.ps1') -UnityEditor $UnityEditor -VerificationProject $sandbox
    Invoke-EditorCheck 'PixelBenchmarkBuild.Run'
    if ($results[$results.Count-1] -like 'PASS*') {
        $exe = Join-Path $sandbox 'Builds/PixelBench/PixelBench.exe'
        if ((Want @('CombatPolish'))) {
            $matrix = Join-Path $source 'Tools/Verification/Invoke-CrowdMatrix.ps1'
            & $matrix -Player $exe -Results $logs -Transitions
            & $matrix -Player $exe -Results $logs -Floors -RoomBurst -Runs 1 -Seconds 2
            & $matrix -Player $exe -Results $logs -AreaBurst -Runs 1 -Seconds 2
            & $matrix -Player $exe -Results $logs
            $results.Add("PASS five transitions, six cleared floors, 64-enemy spawning, area damage and loot, and four crowd sizes | $logs")
        } else {
            & (Join-Path $source 'Tools/Verification/Invoke-PixelRenderPlayer.ps1') -Player $exe -Results $logs
            $results.Add("PASS Windows frame sampling and four native windows | $logs")
        }
    }
}
# 제작실 자동 점검(Tools > 제작실 > 자동 점검)의 방 묶음 뒤에 상태이상·아이템 화면 검사를 잇는다. 이 둘은 격리 복사본의 DATA에만 쓴다.
# 콘텐츠 단계 예산(RoomWorkshopWindow.SelfCheck.cs Stage, 300~600초)만 합쳐 3600초다. 방·화면 점검과 실패 단계마다의 복구(Recover, 최대 약 120초)를
# 더해도 결과 파일을 쓰기 전에 끊기지 않게 90분을 준다. 단계 예산을 늘리면 이 값도 늘린다.
if ((Want @('Workshop'))) { Invoke-EditorCheck 'WorkshopSelfCheckMenu.RunBatch' -PlayMode -TimeoutSeconds 5400 }
if ((Want @('ProjectContent'))) { Invoke-EditorCheck 'ProjectDataBakeCheck.Run' }
if ((Want @('Windows')) -or $IncludeWindowsBuild) { Invoke-EditorCheck 'ProjectVerification.BuildWindows' -Build }
$results | Set-Content -LiteralPath (Join-Path $logs 'verification-summary.txt') -Encoding utf8
# Keep each run's logs; the shared Logs/Verification folder is cleared by the next run.
$archive = Join-Path $sandbox ('Logs/Runs/' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '-' + ($Suite -join '+'))
New-Item -ItemType Directory -Path (Split-Path $archive) -Force | Out-Null
Copy-Item -LiteralPath $logs -Destination $archive -Recurse
Get-ChildItem -LiteralPath (Split-Path $archive) -Directory | Sort-Object Name -Descending | Select-Object -Skip 20 |
    Remove-Item -Recurse -Force
$lock.Dispose()
Write-Host "Results: $archive"
if ($results -like 'FAIL *') { exit 1 }
