# 전체 리팩토링 감사 — 종합 보고

작성 2026-12-05 · 기준 커밋 `84510c46` · 코드는 바꾸지 않았다 · 루트 `Legacy/`는 읽지 않았다.

요청은 "프로젝트 전체를 훑어 부적절한 코드, 나쁜 구조, 비효율적인 설계를 찾고, 무엇을 왜 고쳐서 어떤 효과를 낼지 보고"였다. 이 문서는 다섯 부록(A·B·C·D1·D2)을 영역을 가로질러 합친 요약이다. 항목별 근거, 줄 번호, 세부 수정법은 부록에 있다(7절).

---

## 1. 한눈에 보기

### 1.1 감사 방식

- **범위**: 코드 19개 범위를 다섯 영역으로 묶었다. 영역은 전투·플레이어·적 AI·소환수(A), 데이터·성장·저장·맵·매니저(B), 렌더링·이펙트·UI·오디오(C), 제작실(D1), 에디터 도구·검증·빌드 인프라(D2)다. 범위마다 런타임·설계·도구·검사·인프라 다섯 관점으로 봤다. 1차 탐지 에이전트는 54개였다.
- **전역 스윕 18종**: 이벤트, 정적 상태, 성능, 세이브, 배포 경계, 중복, 죽은 코드, 시간·코루틴, 직렬화·GPU 리소스, 아키텍처, 문화권, 널·예외, 입력, 물리, 과설계, DATA 파이프라인, 상태 플래그, 씬 흐름. 비평가가 빈 곳을 지적한 범위 3개는 표적 재조사를 했다.
- **2단계 검증**: 모든 발견은 회의적 검증자가 코드로 반박을 시도했다(1차). critical/high는 현재 콘텐츠·씬 구성에서 플레이어가 실제로 그 경로에 닿는지 한 번 더 확인했다(2차, 도달성).
- **걸러진 양**:

| 단계 | 건수 |
|---|---:|
| 원 발견 | 1,158 |
| 반박되어 버림(refuted) | 135 |
| 탐지 단계 중복 | 116 |
| 살아남음(confirmed 582 + plausible 325) | 907 |
| 같은 코드 위치 중복 제거 뒤 | **805** |
| 부록에서 같은 문제를 합친 뒤 대표 항목 | 624 |

검증 중 심각도를 낮춘 경우는 372건이다. 이 감사는 '최대한 많이 찾기'로 시작했지만 검증 단계에서 상당 부분을 버리거나 낮췄다.

### 1.2 심각도 분포 (805건)

| 심각도 | confirmed | plausible | 합계 | 비고 |
|---|---:|---:|---:|---|
| critical | 0 | 0 | 0 | 없음 |
| high | 26 | 0 | 26 | 26건 모두 도달성도 confirmed다. 같은 문제끼리 합치면 **13건**이다(2절) |
| medium | 115 | 36 | 151 | 조건부 버그 또는 큰 유지비 |
| low | 378 | 250 | 628 | 정리·잠재 위험 |
| 합계 | 519 | 286 | 805 | |

| 영역 | 부록 | 발견 | high | medium | low | 합친 뒤 대표 | 부록 테마 |
|---|---|---:|---:|---:|---:|---:|---:|
| A 전투·플레이어·적 AI·소환수 | [부록 A](부록A_전투_플레이어_적AI_소환수.md) | 221 | 9 | 44 | 168 | 146 | 28 |
| B 데이터·성장·저장·맵·매니저 | [부록 B](부록B_데이터_성장_저장_맵_매니저.md) | 173 | 7 | 27 | 139 | 136 | 20 |
| C 렌더링·이펙트·UI·오디오 | [부록 C](부록C_렌더링_이펙트_UI_오디오.md) | 155 | 0 | 23 | 132 | 116 | 21 |
| D1 제작실 | [부록 D1](부록D1_제작실.md) | 149 | 5 | 34 | 110 | 133 | 25 |
| D2 에디터·검증·인프라 | [부록 D2](부록D2_에디터_검증_인프라.md) | 107 | 5 | 23 | 79 | 93 | 19 |
| 합계 | | 805 | 26 | 151 | 628 | 624 | 113 |

분류 상위는 버그 127, 성능 94, 중복 89, 죽은 코드 83, 데이터 계약 54, 오류 처리 51, 결합 49, 구조 43, 수명 40, 검사 가능성 35, 설정·인프라 32다. 그 밖의 분류(이름·문서 26, 빌드 경계 23, 타이밍 21, 과설계 21, 직렬화 7, 리소스 누수 6, 셰이더 4)는 합쳐 108건이다.

### 1.3 가장 큰 위험 5개

**① 출시판이 개발 설정으로 나가고, 검사는 그 상태를 정답으로 고정했다.** (B-003·005·007, D2-001·003 high confirmed·도달 확인. B-010, C-003 medium confirmed)
`GameManager.prefab:276`의 `debugStartFloor: 1` 때문에 이어하기가 저장된 층이 아니라 1층으로 열린다. 그러면 3층 장비로 1층을 다시 돌게 되고, 포탈을 타면 3층 체크포인트가 2층으로 덮인다. 한 번 더 이동하면 `File.Replace`가 `.bak`까지 바꿔 원래 진행을 되찾을 수 없다. `BattleScene`의 `testMode_UnlimitedShopEnhancements=1`은 상점당 1회 강화 제한을 끄고 '(디버그: 횟수 제한 없음)' 문구를 보인다. F8 조명 디버그 패널도 출시판에 붙는다. 그런데 Save 스위트(`SaveCompatibilityCheck.cs:435`)는 기대 층을 `debugStartFloor`로 바꿔 이 회귀를 PASS로 만들고, 검증 빌드(`BuildWindows`)는 플래그를 보지 않는다. 고치는 일은 작다(작업량 S). 값 두 개를 0으로 바꾸고, 분기 두 곳에 디버그 빌드 가드를 두고, Save 기대값을 고정하고, 빌드 첫 줄에 설정 검사를 넣는다. 효과는 출시 회귀 3종이 사라지는 것이다. 이후 같은 실수는 빌드 단계에서 막힌다.

**② 런이 끝나는 길마다 세이브가 실제 상태와 어긋난다.** (B-001, B-002·006, B-004·033, D2-002·006 high confirmed·도달 확인. C-011 medium confirmed, B-034 plausible)
튜토리얼에서 죽고 재시작하면 정적 `TutorialFlow.IsRunning`이 남는다. 그래서 마을 던전 입구가 영구히 반응하지 않는다. 처음 하는 플레이어가 막히는 경로다. 게임을 클리어해도 세이브가 남고 시간이 멈추지 않으며 다음 층 포탈까지 생긴다. 그래서 이어하기로 보스 층을 반복 파밍할 수 있다. ESC → 메인 메뉴는 로드 전에 `timeScale`을 1로 되돌린다. 로딩 중 맞아 죽으면 `Gameover`가 세이브를 지운다. '새 게임'은 확인 없이 세이브와 `.bak`을 지운다. 씬 전환 검사는 `IsRunning`을 직접 덮어쓰고, 보스 검사는 세이브 삭제를 보지 않는다. 그래서 두 high가 검사에 드러나지 않는다. 대부분 한두 줄로 고친다. `Gameover` 첫 줄의 `if (SceneLoader.IsLoading) return;` 하나가 로딩 중 사망 경로 세 개를 막는다.

**③ 적 AI가 '취소'와 '행동불가'를 제대로 처리하지 않는다.** (A-001·005·009, A-004·007, A-008 high confirmed·도달 확인)
돌진 중 평타에 맞은 돌진 인형(Dash_Doll)은 `StopCoroutine`이 복구 코드를 건너뛰어 `NavMeshAgent`가 영구히 꺼진다. 그 적은 남은 전투 내내 추격하지 않고, 방 클리어가 늦어진다. 반대로 경직 없이 걸린 빙결·기절은 진행 중인 공격을 끊지 않는다. Stun 모션을 보이는 적이 최대 2초 뒤 실제로 때린다. 원거리 인형은 사격 직후 남은 추격 경로를 후퇴 경로로 오인해 매번 플레이어 쪽으로 걸어 들어온다. 공통 원인은 '공격 취소 뒤 복구'가 브레인마다 흩어져 있고 공용 지점(`BaseEntity.CancelAttack`)에 없다는 것이다. 검사 픽스처에는 `NavMeshAgent`가 없어서 구조적으로 보이지 않는다(D2-004). 고치면 복구 지점이 한 곳이 되고 새 브레인에도 자동으로 적용된다.

**④ 플레이어 조작의 기본 계약이 깨져 있다.** (A-002, A-003·006 high confirmed·도달 확인. A-012 medium confirmed, A-048 medium plausible)
CC 중 방향키를 바꾸면 Value 액션 콜백이 버려진다. 그래서 CC가 풀려도 키를 누른 채 멈춰 선다. 근접전에서 아주 흔한 상황이다. 피격 무적과 대쉬 무적은 bool 하나를 서로 덮어쓴다. 피격 직후 대쉬하면 대쉬가 끝날 때 남은 무적이 꺼져서 깜빡이는 동안 맞는다. 이동 검사 픽스처에는 `CharacterStatus`가 없어 `IsCCed`가 늘 false다. 대쉬 검사는 무적이 '켜졌는지'만 본다. 고치는 법은 한 줄 삭제(`|| IsCCed`)와 무적 잠금 카운트다. 같은 방식(소유자 단위 잠금)으로 입력 차단 bool을 여섯 곳이 서로 덮어쓰는 경합도 정리한다.

**⑤ 제작 도구가 작업물을 조용히 잃거나 덮어쓰고, 이를 잡을 검증망 일부가 지금 신호를 내지 못한다.** (D1-001·004, D1-002·003·031, D1-005, D2-005 high confirmed·도달 확인. D2-025 medium confirmed)
제작실 F6 시험은 플레이어 수치·대사·번역·아트 페이지의 미저장 편집을 묻지 않고 버린다. 새 콘텐츠를 '파일까지 지우기'로 지우면 다른 변형의 미저장 초안이 새 초안으로 바뀐다. 그 상태로 저장하면 편집이 영구히 사라진다. 세션 중 만든 콘텐츠는 원본값이 DATA를 적용한 값이라서, 재시작하면 수치가 조용히 바뀐다. Unity 쪽 '스킨 다시 붙이기' 버튼은 한 번만 눌러도 HUD 프리팹 5개의 UI 키트 그림을 옛 스킨으로 덮어 저장한다. 한편 12-04 DATA 추가 이후 `-Suite ProjectContent`는 항상 실패한다. 픽스처가 실제 DATA를 덮어쓰고 지우기 때문이다. 첫 실패에서 멈추므로 뒤의 굽기 케이스는 돌지 않는다. 고치면 시험 왕복에서 편집을 잃지 않고, 원클릭 회귀 경로가 사라지며, ProjectContent가 다시 회귀 신호가 된다.

---

## 2. 지금 고칠 위험 (critical/high)

critical은 없다. high 26건을 같은 문제끼리 합치면 13건이고, 모두 confirmed와 도달성 confirmed다. 영역이 다른 부록이 같은 문제를 각자 보고한 경우(예: B-003과 D2-003)는 한 줄로 합쳤다. '고치는 법'의 X 번호는 3절 테마다.

| ID | 위치 | 무엇 | 왜 | 고치는 법 | 효과 | 검증 방법 | 검증 상태 |
|---|---|---|---|---|---|---|---|
| H01 · A-001 (+A-005·A-009·D2-004) | `ChargerAIPatternSO.cs:283`(끔)·`:378`(정상 종료 때만 켬)·`:49`, `BaseEntity.cs:584`, `EliteChargerAIPatternSO.cs:868·1125` | 돌진 중 피격으로 취소된 돌진 적(Dash_Doll·엘리트)의 NavMeshAgent가 영구히 꺼진다 | `StopCoroutine`이 복구 코드를 건너뛴다. 남은 전투 내내 추격하지 않고, 방 클리어가 늦어진다 | `CancelAttack`에서 `OnAttackCancelled` 다음에 살아 있음·꺼짐·넉백 아님을 확인하고 `SamplePosition(areaMask)` → `enabled=true`·`isStopped=false`·속도 0. 엘리트는 `RestoreAgentAfterDash` (X03) | 모든 브레인(새 브레인 포함)이 취소 뒤 추격을 재개한다 | `-Suite Combat`(`EliteTelegraphCleanupCheck`에 NavMesh·에이전트 픽스처를 넣고, 수정 전 FAIL 확인), `-Suite CombatPolish`, BattleScene 수동 | confirmed · 도달성 confirmed · **수정됨(Phase 0, 2026-12-05)** · 검사 `EliteTelegraphCleanupCheck.VerifyEnemyRecovery` |
| H02 · A-004 (+A-007, 검사 공백 D2-009) | `BaseEntity.cs:261`, `BaseAIPatternSO.cs:202-224` | 경직 없이 걸린 빙결·기절이 진행 중인 공격을 끊지 않아, 얼어붙은 적이 그대로 때린다 | 선딜 중인 적을 얼음 마법사 우클릭·장비 proc·아이템으로 얼려도 최대 2초 뒤 근접·투사체·장판이 나간다 | `Play("Stun")` 앞에 `if (IsAttacking) CancelAttack();` 한 줄. D2는 `ApplyStatus` 한 곳을 제안했는데, 둘 중 하나만 쓴다 (X03) | 빙결·기절 중 적 타격 0회. 모든 상태이상 경로에서 같다 | `-Suite Combat`(새 케이스: 선딜 중 빙결 → 피해 0) | confirmed · 도달성 confirmed · **수정됨(Phase 0, 2026-12-05)** · 검사 `EliteTelegraphCleanupCheck.VerifyEnemyRecovery`(선딜 중 빙결 → 공격 취소) |
| H03 · A-002 (+D2-008) | `PlayerController.Input.cs:60` | 경직·빙결 중 방향키를 바꾸면 이동 입력이 사라져, 키를 누른 채 멈춰 선다 | Move는 Value 액션이라 버린 콜백이 다시 오지 않는다. 픽스처에 `CharacterStatus`가 없어 `IsCCed`가 늘 false다 | `|| IsCCed`만 지운다. CC 중 정지는 `Movement.cs`가 이미 맡는다 (X04) | CC가 풀리는 즉시 누르고 있는 방향으로 움직인다 | `-Suite Combat`(RunInput 픽스처에 `CharacterStatus` 추가), `-Suite Presentation` | confirmed · 도달성 confirmed · **수정됨(Phase 0, 2026-12-05)** · 검사 `CombatMovementCheck`(경직 중 방향 바꾸기) |
| H04 · A-003 (+A-006·D2-007) | `CharacterHealth.cs:56·148`, `PlayerController.cs:235·268`, `MeleeDodgeController.cs:190·418` | 피격 무적과 대쉬 무적이 bool 하나를 덮어써 서로를 일찍 끈다 | 피격 직후 대쉬하면 대쉬가 끝날 때 남은 무적이 꺼져, 깜빡이는 동안 맞는다. 순서가 반대면 그레이즈·보스 카운터 판정이 틀린다 | 소유자별 잠금 카운트: `Invincible => invincible \|\| _invulnerableLocks > 0`. 피격 코루틴과 대쉬만 Add/Remove로 옮긴다 (X04) | 무적 구간이 합집합으로 보장된다. 깜빡이는 동안 피격 0 | `-Suite Combat`(피격 직후 대쉬 겹침 케이스), `-Suite Presentation` | confirmed · 도달성 confirmed · **수정됨(Phase 0, 2026-12-05)** · 무적은 소유자 잠금 `CharacterHealth.AddInvulnerable`/`RemoveInvulnerable`. 검사 `PlayerControlPlayModeCheck.VerifyHitDashOverlap` |
| H05 · A-008 | `BaseAIPatternSO.cs:77·86` | 원거리 적이 사격 직후 '후퇴 중'으로 오판해 플레이어 쪽으로 걸어 들어온다 | Monster Doll Range가 남은 추격 경로(약 7)를 후퇴 경로로 오인한다 | `retreatPathFinished` 조건에 `_chasePathTarget != null \|\|`를 더한다 (X03) | 사격 직후부터 거리를 벌린다 | `-Suite Combat`(`EnemyAIDecisionCheck` 케이스 추가) | confirmed · 도달성 confirmed · **수정됨(Phase 0, 2026-12-05)** · 검사 `EliteTelegraphCleanupCheck.VerifyEnemyRecovery`(사격 직후 후퇴) |
| H06 · B-003 (+B-005·B-007·D2-003·D2-001) | `GameManager.prefab:276`, `GameManager.cs:208-212`, `SaveCompatibilityCheck.cs:435`, `ProjectVerification.cs:150` | 배포 프리팹의 `debugStartFloor=1` 때문에 이어하기가 늘 1층에서 열린다. Save 스위트는 이를 기대값으로 고정했고, 검증 빌드는 플래그를 보지 않는다 | 포탈을 타면 3층 체크포인트가 덮이고, 한 번 더 이동하면 `.bak`까지 바뀌어 원래 진행을 영구히 잃는다 | 값을 0으로 바꾸고 분기에 디버그 빌드 가드를 둔다. Save 기대값을 `afterRestart ? 2 : 1`로 고정한다. `BuildWindows` 첫 줄에 `ReleaseConfigCheck`. 같은 커밋에서 B-010도 끈다 (X01) | 이어하기 층 유실 0. 같은 실수를 빌드 단계에서 막는다 | `-Suite Save`(수정 전 FAIL → 후 PASS), Tools > Map > Verify Debug Start Floor, `-Suite Windows`(플래그를 켠 복사본에서 FAIL 확인) | confirmed · 도달성 confirmed · **수정됨(Phase 0, 2026-12-05)** · 출시 게이트 `ProjectVerification.CheckReleaseConfig` |
| H07 · B-002 (+B-006·D2-006) | `GameOverManager.cs:28-40`, `BossRoomEvent.cs:143·155·173` | 게임 클리어가 런을 끝내지 않는다. 세이브가 남고, 시간이 멈추지 않고, 다음 층 포탈도 생긴다 | 재시작하면 장비·골드가 이월되고, 이어하기로 보스 층을 반복 파밍할 수 있다 | `TriggerGameClear`에서 `SaveSystem.DeleteSave()`와 `SetPaused(true, GameOver)`. 최종 보스 층에서는 포탈과 클리어 중 하나만 남긴다(기획 결정, 6.4) (X02) | 클리어 후 이월과 반복 파밍 0 | `-Suite Dungeon`(`VerifyBossFinish`에 `SaveExists==false` 단언 추가), `-Suite Save` | confirmed · 도달성 confirmed · **수정됨(Phase 0, 2026-12-05)** · `floorBosses`의 가장 높은 층 보스만 런을 끝낸다 |
| H08 · B-001 (+D2-002) | `GameOverManager.cs:48-52`, `GameManager.cs:198`, `SceneLoadingTools.cs:79` | 튜토리얼에서 죽고 재시작하면 마을 던전 입구가 영구히 반응하지 않는다 | 남은 `IsRunning` 때문에 시작 층이 0이 되고, 0층 저장은 안내 없이 거부된다. 씬 전환 검사는 `IsRunning`을 직접 false로 덮어써서 이를 가린다 | 튜토리얼 중이면 튜토리얼을 다시 연다(B 제안). 또는 플래그를 풀고 마을로 보낸다(D2 제안). 어느 쪽인지는 기획이 고른다 (X02) | 첫 플레이어가 막히는 경로가 사라진다 | `-Suite CombatPolish`(새 케이스: `IsRunning=true` → `RestartGame` → 마을 포털 Interact), Run Scene Transition Check | confirmed · 도달성 confirmed · **수정됨(Phase 0, 2026-12-05)** · B 제안(튜토리얼을 다시 연다). 검사 Run Scene Transition Check(`CheckTutorialRestart`) |
| H09 · B-004 (+B-033. 같은 가드로 B-034 plausible도 막음) | `OptionManager.cs:185-186`, `GameManager.cs:116-125` | ESC → 메인 메뉴가 로드 전에 시간을 되돌려, 로딩 중 맞아 죽으면 세이브가 지워진다 | `ResetForScene`이 `timeScale`을 즉시 1로 돌린다. 페이드 동안 적은 움직이고 플레이어는 입력이 막힌 채 서 있다 | `:185`를 지운다(`SceneLoader:232`가 이미 리셋한다). `Gameover` 첫 줄에 `if (SceneLoader.IsLoading) return;` (X02) | 메뉴 이탈·층 이동 중 세이브가 지워지는 경로 0 | Run Scene Transition Check, `-Suite Save` | confirmed · 도달성 confirmed · **수정됨(Phase 0, 2026-12-05)** |
| H10 · D1-001 (+D1-004) | `RoomWorkshopWindow.cs:351`, `.Edits.cs:30`, `.Settings.cs:107`, `.Session.cs:82·99` | 제작실 시험(F6·방 시험·무대 플레이·엘리트/보스 시험)이 Title 페이지(플레이어 수치·대사·번역·아트)의 미저장 편집을 묻지 않고 버린다 | 이 페이지는 복구 파일 없는 창 메모리 상태인데, 시험은 씬을 바꿔 창을 파괴한다. 사용자는 돌아온 뒤 알림으로만 안다 | Title 페이지의 dirty만 보는 관문([저장 후 시험] / [버리고 시험]). 기존 `ConfirmUnsaved`는 쓰지 않는다. 시험할 콘텐츠 초안까지 지우기 때문이다 (X05) | 시험 왕복에서 편집 유실 0 | 자동 점검에 'Title dirty + F6 → 관문' 항목 추가, `-Suite Workshop` | confirmed · 도달성 confirmed · **수정됨(Phase 0, 2026-12-05)** · 관문 [저장 후 시험 | 버리고 시험 | 취소] |
| H11 · D1-002 (+D1-003·D1-031) | `DraftStore.cs:97·102`, `ProjectContentVariants.cs:128·193`, `ProjectParameterBindings.cs:86` | 새 콘텐츠 [파일까지 지우기]나 전용 복제의 실패 롤백 뒤, 다른 변형의 미저장 초안이 새 초안으로 말없이 바뀐다 | `ReloadCheckout`이 변형 SO를 모두 파괴하고, `Open`은 source가 다르다며 초안을 교체한다. ● 표시와 나가기 확인에서 빠지고, 저장하면 복구 파일까지 덮인다 | `Open`에서 같은 문서인데 source가 파괴됐으면 재연결한다(entry 교체, `Refields`, live면 `Apply`) (X05) | 퍼지 6곳과 롤백 2곳을 건드리지 않고 한 곳에서 고친다 | `-Suite Workshop`, `-Suite ProjectContent`. 수동: 새 아이템 A를 저장하지 않은 채 새 장비 B를 파일까지 지운 뒤 A의 값·●가 남는지 본다 | confirmed · 도달성 confirmed · **수정됨(Phase 0, 2026-12-05)** |
| H12 · D1-005 | `ProjectContentVariants.cs:143`, `ProjectParameters.cs:245·272` | 세션 중 만든 새 콘텐츠의 '원본값'이 DATA를 적용한 값이다. 되돌린 뒤 저장하면 재시작 후 수치가 조용히 바뀐다 | 재시작 때는 원본 `.asset`에서 복제하지만, 생성 세션에서는 DATA가 적용된 원본을 복제한다(예: 복제 장비의 패시브 지속시간 5 → 3) | H11을 먼저 한다. 생성 뒤 `ReloadCheckout`을 불러 재시작과 같은 순서로 만든다 (X05) | 생성 세션과 재시작 뒤의 값이 같다 | `-Suite Workshop`, `-Suite ProjectContent` | confirmed · 도달성 confirmed · **수정됨(Phase 0, 2026-12-05)** |
| H13 · D2-005 (+D2-020·D2-055) | `UISkinApplyTool.cs:347`, `UISkinSettingsEditor.cs:16-21` | '스킨 다시 붙이기' 버튼 한 번에 HUD 프리팹 5개의 UI 키트 그림이 옛 스킨으로 덮여 저장된다 | 설명이 '빠진 것만 붙인다'여서 안전해 보이고, 복구는 git으로만 된다. 옵션 씬 도구는 NRE로 반쯤 고친 dirty 씬을 남긴다 | 버튼을 바로 지운다. `UISkinApplyTool`·`OptionSceneSkinTool`은 함께 Legacy `.txt`로 퇴역한다(`SheetPath`로 묶여 있음). 기존 계획의 `OptionSceneSkinTool` 유지 결정과 충돌한다(6.3) (X06) | 원클릭 회귀 경로가 사라진다. 약 740줄 퇴역 | 오프라인 컴파일, `-Suite Presentation`(UIKit_HpFill), `-Suite Workshop`(SkinUses), `-Suite UIResolution` | confirmed · 도달성 confirmed · **수정됨(Phase 0, 2026-12-05)** · 두 스킨 도구와 `UIKitApply`는 `Legacy/Editor/UI`로 퇴역 |

### 2.1 같은 Phase 0에 넣을 medium (한두 줄 수정)

high는 아니지만 플레이어에게 바로 보이고 고치는 비용이 매우 작은 항목이다.

| ID | 위치 | 무엇 | 고치는 법 | 검증 | 상태 |
|---|---|---|---|---|---|
| B-010 (+B-018) | `BattleScene.unity:1363-1364`, `EnhanceShopNPC.cs:28` | 배포 BattleScene의 강화 상점 횟수가 무제한이고 디버그 문구가 보인다 | 오버라이드를 0으로, 디버그 빌드 가드 (H06과 같은 커밋) | 강화 1회 제한 수동, `-Suite Windows` 설정 검사 | confirmed · **수정됨(Phase 0, 2026-12-05)** |
| B-022 | `ShopRoomEvent.cs:32`, `RoomInstance.cs:404·416` | 상점·강화 상점·보상방에 들어가기만 해도 클리어 회복(HealingCharm)과 연출이 나온다 | `MarkCleared(notify:false)` 세 곳 | `-Suite Dungeon`, 수동 | confirmed · 도달성 confirmed · **수정됨(Phase 0, 2026-12-05)** (상점·보상방·전투 없는 엘리트 방, 보상 선택·상자 골드 대체 뒤의 보상방 클리어도 `MarkCleared(notify:false)`). 검사 `RoomEventRuleCheck.Run` |
| B-025 | `EliteRoomEvent.cs:149-150` | 엘리트 소환이 실패하면 전투 없이 보상과 다음 층 포탈이 나온다 | 소환 직후 `Count==0`이면 `_spawnFailed` | `-Suite Dungeon` | confirmed · **수정됨(Phase 0, 2026-12-05)** (보스방 소환 예외도 같은 실패 경로). 검사 `RoomEventRuleCheck.Run` |
| B-019 = C-002 | `SceneLoader.cs:284-295`, `:312` | 씬 초기화 실패 시 `_isLoading`이 굳어 하드락이 된다. 제작실 F6 복귀도 막힌다 | 실패 분기에서 플래그를 풀고 [타이틀로] 출구를 준다 | Run Scene Transition Check, `-Suite Dungeon` | confirmed · **수정됨(Phase 0, 2026-12-05)** (안내 3초 뒤 타이틀, 제작실 시험 중이면 제작실). 검사 Run Scene Transition Check(`CheckFailureExit`) |
| B-028 = C-023 | `Fader.cs:275` | 문 이동 암전 콜백에서 예외가 나면 검은 화면·입력 잠금·모든 문 잠금으로 굳는다 | try/catch + `LogException` (2줄) | `-Suite Presentation`(문 페이드) | plausible · **수정됨(Phase 0, 2026-12-05)**. 검사 `RoomEventRuleCheck.Run` |
| C-011 | `MainMenuManager.cs:95`, `SaveSystem.cs:76-77` | '새 게임' 한 번 클릭에 확인 없이 세이브와 `.bak`이 지워진다 | `SaveExists()`면 확인 창 | `-Suite Save`, 수동 | confirmed · **수정됨(Phase 0, 2026-12-05)** |
| C-016 | `FeedbackCatalog.asset:167·209` | 콤보 막타가 플레이어 피격음(Player_Hit_1)을 낸다 | cue 2의 소리 칸 하나를 바꾼다(DATA) | `-Suite Workshop`(SoundCheck), F7 소리 탭 | confirmed · **수정됨(Phase 0, 2026-12-05)** (막타 소리 = `Enemy_Hit_3`) |
| C-004 | `UIBasedMiniMap.cs:327-328` | 튀르키예어 Windows에서 엘리트·증강 방 아이콘이 사라진다 | `IndexOf(..., OrdinalIgnoreCase)` | `-Suite Dungeon`, tr-TR 수동 | confirmed · **수정됨(Phase 0, 2026-12-05)** |
| C-009 | `UIPunch.cs:16-41` | 스킬 준비 펀치가 활성(1.15)·대기(0.9) 칸 크기를 1.0으로 되돌린다 | 재생 중이 아니면 기준 스케일을 다시 잡는다 | `-Suite UIResolution` | confirmed · **수정됨(Phase 0, 2026-12-05)** |
| C-014 | `PlayerFeedback.cs:38` | 유도탄 피격 방향 표시가 반대쪽을 가리킨다 | `info.hitFrom ??` 공격자 위치 | `-Suite CombatPolish` | confirmed · **수정됨(Phase 0, 2026-12-05)** |
| C-003 | `PixelArtUpscaleRig.cs:32` | F8 조명 디버그 패널이 출시판에서 열리고, 열린 동안 공격 클릭을 먹는다 | 부착 한 줄을 `#if UNITY_EDITOR \|\| DEVELOPMENT_BUILD \|\| LEVEL_WORKSHOP`로 | 오프라인 컴파일(release 정의) | confirmed · **수정됨(Phase 0, 2026-12-05)** |
| D2-025 (+D2-024) | `ProjectDataBakeWindow.cs:113·346`(Phase 3 wave 3에서 `ProjectDataBakeFixture.cs`·`ProjectDataBakeCheck.cs`로 분리) | 굽기 검사 픽스처가 실제 DATA를 덮고 지워서 12-04 이후 `-Suite ProjectContent`가 항상 실패한다 | 처음 쓸 때 스냅숏하고 `Dispose`에서 복원한다. 단언을 고친다 | `-Suite ProjectContent`, `-Suite Save` | confirmed · **수정됨(Phase 0, 2026-12-05)** |

---

## 3. 리팩토링 테마 (영역 통합)

부록 테마 113개를 영역을 가로질러 30개로 합쳤다. 원 테마 표기는 부록 A·B·D1은 `T번호`, 부록 C·D2는 `테마 번호`다. 작업량은 S(반나절 이하), M(1~2일), L(여러 날), XL(주 단위)이다. 효과의 줄 수·횟수·용량은 코드를 읽어 낸 추정치이고, 측정값이 아니다.

| X | 테마 | 원 테마 | 최고 심각도 | 단계 | 작업량 |
|---|---|---|---|---|---|
| X01 | 출시 설정 게이트 | B-T01, D2-테마1, C-테마5 일부 | high | 0 → 1 | S |
| X02 | 런 종료 흐름과 세이브 일치 | B-T02, D2-테마3, C-테마1 일부, D1-T24 일부 | high | 0 | M |
| X03 | 적 공격 취소·행동불가·에이전트 복구 | A-T01, A-T04, D2-테마4(적) | high | 0 | L |
| X04 | 플레이어 무적·입력 게이트 | A-T02, A-T03, D2-테마4(플레이어), B-T14, D2-테마6 일부 | high | 0 → 2 | M~L |
| X05 | 제작실 편집 유실 막기 | D1-T2, D1-T1 | high | 0 | M |
| X06 | 에디터 도구가 작업물을 덮어쓰지 않게 | D2-테마2, 16, 11 | high | 0 → 2 | M |
| X07 | 씬 전환·암전 실패 출구 | B-T04, C-테마1, C-테마20 | medium | 1 (잔재 3) | M |
| X08 | 검증망 복구와 신뢰성 | D2-테마5, 7, 8, 12, 17, 18, D1-T21, T22, T23 | medium | 0 → 1 | L |
| X09 | 빌드 경계: 배포판에서 개발·저작 코드와 에셋 빼기 | B-T09, D1-T8, D1-T9, D2-테마9, C-테마5, A-T05 일부 | medium | 1 | L |
| X10 | Unity null·정적 상태 규약 | A-T05, C-테마11, D1-T19 | medium | 1 | M |
| X11 | 세이브 무손실 | B-T03, D1-T6 일부 | medium | 1 | M |
| X12 | 제작실 DATA 무결성 | D1-T3, T5, T6, T7, T25, D2-테마13 | medium | 1 | L |
| X13 | 방 편집 무결성과 조립 단일화 | D1-T10, T11, T12, T13 | medium | 1 → 2 | L |
| X14 | 시험 중 입력 격리와 디버그 키 정리 | D1-T18, B-T01 일부, D2-테마9 일부 | medium | 1 | S |
| X15 | 저장소·패키지·아트 파이프라인 위생 | D2-테마6, 10, 14, 15, B-T15 | medium | 1 → 3 | M |
| X16 | 피해 파이프라인(CharacterHealth·히트박스·투사체·보스 판정) | A-T07, T08, T13, T15, T17, T20, T23 | medium | 2 | XL |
| X17 | 반응 규칙과 HUD 예고 일치 | A-T06, C-테마2, B-T07 | medium | 2 | M |
| X18 | 회피 대쉬·애니메이션 잠금 한 벌로 | A-T09, A-T10 | medium | 2 | M |
| X19 | 이동 안전 판정과 방 좌표 계약 | A-T11, A-T12, B-T13, B-T12 일부, C-테마4 일부 | medium | 2 | L |
| X20 | 방 이벤트·보상·맵 생성 규칙의 단일 원본 | B-T05, B-T06, B-T12 | medium | 2 | L |
| X21 | 적 AI 브레인 정리(본마스터·엘리트·소환수 에이전트) | A-T14, T16, T19, T21, T22, T25 | medium | 2 → 3 | XL |
| X22 | 소리 경로 단일화 | A-T18, C-테마3, B-T11 | medium | 2 | L |
| X23 | 렌더링·연출: 논리 픽셀 기준과 책임 분리 | C-테마6, 8, 10, 13, A-T24 | medium | 2 | L |
| X24 | UI 수명·미니맵·툴팁 | C-테마4, 7, 9, 19 | medium | 2 | L |
| X25 | 제작실 표시를 런타임 판정과 일치 | D1-T4, T20, T24, B-T18, B-T06 일부 | medium | 2 | M |
| X26 | 현지화·문화권 | B-T08, C-테마15 | medium | 결정 뒤 2 | S + L |
| X27 | 성능(측정 먼저) | A-T26, B-T10, C-테마12, 14, D1-T13 일부, T14, T15 | medium | 4 | L |
| X28 | 제작실 중복 헬퍼 통합 | D1-T16, D1-T17 | low | 3 | L |
| X29 | 죽은 코드·잔재 퇴역 | A-T27, T28, B-T16, T17, T19, C-테마16~21, D2-테마19 | low | 3 | L |
| X30 | 매니저 결합 축소와 어셈블리(장기) | B-T20, D1-T9 일부 | low | 4 | L |

### X01 출시 설정 게이트 — high
- **무엇**: 배포 프리팹·씬에 남은 디버그 값(`debugStartFloor=1`, `testMode_UnlimitedShopEnhancements=1`, VillageScene `useDebugStartingInventory=1`)을 끈다. 그 분기는 디버그 빌드 가드 안에 둔다. F8 조명 패널 부착을 개발 심볼 안으로 옮긴다. 검증 빌드 첫 줄에 설정 검사를 둔다.
- **왜**: 디버그 값이 직렬화 값이어서 사람이 기억해서 꺼야 한다. 지금 세 값이 켜진 채로 검증 빌드가 PASS하고, Save 스위트는 그 값을 기대값으로 고정했다(H06).
- **어떻게**: 1) `GameManager.prefab:276`과 `BattleScene.unity:1364`의 값을 0으로 바꾼다. 2) `GameManager.ResolveStartingFloor:208`과 `EnhanceShopNPC:28`에 `Debug.isDebugBuild`(또는 `#if UNITY_EDITOR || DEVELOPMENT_BUILD`) 가드를 둔다. 3) `SaveCompatibilityCheck:435`의 기대값을 디스크 층으로 고정한다. 4) `PixelArtUpscaleRig.cs:32` 한 줄에 `#if`를 건다. 5) `ProjectVerification.BuildWindows`에서만 `ReleaseConfigCheck`를 부른다(`OpenPreviewScene`으로 프리팹과 빌드 씬 4개의 실제 값을 확인).
- **효과**: 출시 회귀 3종(이어하기 층 유실, 강화 무제한, 디버그 문구)과 F8 노출이 사라진다. 출시 전 수동 체크 2개가 코드 가드와 빌드 게이트로 바뀐다.
- **작업량**: S · **선행**: 없음(가장 먼저) · **결정**: 개발 중 1층 시작을 어디서 켤지, 데모의 `PlayerPrefs.DeleteAll` 범위.
- **검증**: `-Suite Save`(수정 전 FAIL → 후 PASS), Tools > Map > Verify Debug Start Floor, `-Suite Windows`(검증용 빌드. 플래그를 켠 복사본에서 FAIL 확인). 실행용 빌드는 사용자가 요청할 때만 만든다.

### X02 런 종료 흐름과 세이브 일치 — high
- **무엇**: 사망, 클리어, 튜토리얼 재시작, ESC 이탈, 층 이동, 새 게임의 여섯 경로가 세이브와 어긋나지 않게 한다.
- **왜**: H07~H09, C-011, B-026(보스 처치 때 상자·포탈·클리어 패널이 한 자리에 동시에 뜸), B-034(plausible: 층 이동 3초 연출 중 사망하면 다음 층 세이브가 지워짐).
- **어떻게**: 1) `Gameover` 첫 줄에 `IsLoading` 가드를 둔다(B-004·B-034·B-158b를 함께 막음). 2) `OptionManager.cs:185`를 지운다. 3) `TriggerGameClear`에서 `DeleteSave`와 `SetPaused`를 부른다. 4) 최종 보스 판정을 정한다. `floorBosses`의 최대 층만 게임 클리어로 할지, 문구만 고칠지다(D1-006과 같은 문제). 5) `RestartGame`에서 튜토리얼을 처리한다(6.4 결정). 6) `DeleteSave`가 실패하면 재시도하고 `LogError`를 남긴다. 체크포인트 유효 조건은 `playerHP > 0`으로 바꾼다. 7) 새 게임에 확인 창을 둔다. 8) 회귀 케이스 2개를 추가한다.
- **효과**: high 3건과 medium 3건이 사라진다. 로딩 중 사망 경로 3개를 한 줄로 막는다.
- **작업량**: M · **선행**: X01(`debugStartFloor`가 남아 있으면 이어하기 층을 검증할 수 없다).
- **검증**: `-Suite Save`, `-Suite Dungeon`(보스 층), `-Suite CombatPolish`, Tools > Loading > Run Scene Transition Check. 세 경로는 수동으로도 확인한다.

### X03 적 공격 취소·행동불가·에이전트 복구 — high
- **무엇**: `BaseEntity.CancelAttack`이 꺼 둔 에이전트를 되살리는 유일한 지점이 되게 한다. 행동불가 분기는 진행 중인 공격을 취소한다. 넉백 재활성은 마지막 넉백의 만료 시각까지 기다린다. `CanExecuteAI`는 `IsDead`를 본다. 엘리트 `OnAttackCancelled`는 에이전트와 스케줄러 페이즈를 복구한다. 원거리 후퇴 판정을 고치고, 선딜 대기는 하드코딩 1.0/2.0초 대신 `windupTime`에서 계산한다.
- **왜**: H01, H02, H05. 넉백이 연달아 들어오면 최대 2유닛 순간이동한다. 예고와 피해 시각이 어긋난다(A-022 confirmed).
- **어떻게**: 부록 A T01의 1~5단계와 T04의 1·2단계를 따른다. 검사를 먼저 더해 FAIL을 확인한다(D2 테마4). 공격 쿨타이머가 공격·경직 중 멈춰서 실제 빈도가 데이터의 약 절반인 문제(A-023)는, 우선 주석만 고친다. 의미 변경은 밸런스 재조정과 같은 커밋에서 한다.
- **효과**: high 3종이 사라지고, 넉백 경합 3건과 사망·취소 복구 누락 5건이 정리된다. 에이전트를 켜고 끄는 지점이 2곳으로 줄고, 넉백마다 생기던 `WaitForSeconds` 할당이 사라진다.
- **작업량**: M + M (L) · **선행**: 없음. NavMesh 영역 마스크 규칙은 X19와 같은 것을 쓴다. `ApplyGroggy`·자초 기절 경로와 충돌하지 않는지 확인한다.
- **검증**: `-Suite Combat`(`EnemyAIDecisionCheck`, `BoneMasterCombatCheck`, `EliteTelegraphCleanupCheck`), `-Suite CombatPolish`, BattleScene 수동(Dash_Doll 돌진을 끊은 뒤 다시 추격하는지, 선딜 중 빙결된 적의 피해가 0인지).
- **상태(2026-12-05)**: Phase 0 수정됨. H01·H02·H05, 넉백 만료 시각까지 대기 뒤 에이전트 복구, `BaseEntity.CanExecuteAI`의 사망 정지(본마스터 전용 오버라이드는 지웠다). A-023은 주석·라벨만 고쳤다(공격이 끝난 뒤 1/ATKSPD초 대기). 검사는 `EliteTelegraphCleanupCheck.VerifyEnemyRecovery`(취소 뒤 에이전트 복구·선딜 중 빙결 취소·원거리 사격 직후 후퇴·사망 시 브레인 정지).

### X04 플레이어 무적·입력 게이트 — high
- **무엇**: (Phase 0) 무적 잠금 카운트, OnMove의 `IsCCed` 조기 반환 삭제, 일시정지 중 공격 입력 해제, 상호작용 차단에 CC 추가, 로딩 중 Esc/Tab 차단, `SetInputBlocked(owner, on)` 소유자 비트 플래그, 사망 시 깜빡임 정지. (Phase 2) 레거시 `Input` 7곳과 `Input.mousePosition` 6곳을 Input System으로 옮기고 `activeInputHandler`를 1로 둔다. 미사용 액션 5개를 정리한다. `PlayerInput.actionEvents`·`Button.onClick`의 메서드명 확인을 Baseline에 넣는다.
- **왜**: H03, H04. 모달을 닫자마자 평타가 연타된다(A-012 confirmed). 입력 차단 bool을 여섯 소유자가 서로 덮어쓴다(A-048 plausible). 로딩 중 Esc는 층 이동 경로를 바꾼다. 메서드 이름을 바꾸면 키가 조용히 죽는데, VillageScene에는 이미 끊긴 `OpenChangeSkillUI` 호출이 있다(B-051).
- **어떻게**: 부록 A T02·T03, 부록 B T14. 상태 기계는 도입하지 않고 경합만 소유자 단위로 고친다. D2는 무적에 '만료 시각' 방식도 제안했지만, 잠금 카운트(A) 하나로 정한다.
- **효과**: high 2, medium 3, low 약 8건이 사라진다. 입력 백엔드가 하나가 되고, 메서드명 회귀를 검사가 잡는다.
- **작업량**: M + M (Phase 0), S (Phase 2) · **선행**: `SetInputBlocked` 호출처와 `Invincible` 직접 대입처(`BoneMasterController`, `DashWallSweep`, 검사들)를 전수 확인한다. `PlayerInput`에 직렬화된 메서드명은 유지한다.
- **검증**: `-Suite Combat`, `-Suite Presentation`(`PlayerControlPlayModeCheck`), Run Scene Transition Check, `-Suite UIResolution`(모달), `-Suite Baseline`(메서드명 검사).
- **상태(2026-12-05)**: Phase 0 범위 수정됨. 무적 소유자 잠금(`CharacterHealth.AddInvulnerable`/`RemoveInvulnerable`, H04), OnMove의 `IsCCed` 조기 반환 삭제(H03), 일시정지 중 공격 입력 무시, 상호작용 차단에 CC, 로딩 중 Esc(옵션 씬)·Tab(지도) 무시, 사망 시 깜빡임 정지, 입력 차단 소유자 비트 `PlayerController.InputBlockOwner`(A-048: 스폰·씬 로딩·문·대화·제작실 마을 편집이 자기 비트만 켜고 끈다). Phase 2 범위(입력 백엔드·메서드명 검사)는 남았다.
- **진행(Phase 2 wave 1, 2026-12-06)**: Baseline `CaptureAssets`가 직렬화된 UnityEvent 호출(`Button.onClick`·`PlayerInput` `m_ActionEvents`)의 메서드가 대상 형식에 없으면 실패한다(X04-1, PrefabInstance 덮어쓰기만 있는 호출과 애니메이션 이벤트는 보지 않는다). VillageScene의 깨진 `PlayerStateUI.OpenChangeSkillUI` 호출만 지웠다(X04-2). `Input.mousePosition` 6곳 중 3곳(`CameraTargetController`·`MouseManager`·`SkillCombatUtil`)을 `Mouse.current`로 옮겼다(X04-3, 나머지 `SkillExplainUI`·`CommonTooltipUI`·`RewardCard`는 wave 2·3). `GetAimDir`는 포인터가 없거나 방향이 0이면 `Vector2.zero`다(X04-4). 미사용 액션 5개(MapClick·ScrollWheel·PanDelta·PanHold·Pouch)와 `OnPouch`, 프리팹의 이벤트 항목을 지웠다(X04-6). 검사 `PlayerControlPlayModeCheck.VerifyPointerAim`. 남음: X04-3 나머지, X04-5(`activeInputHandler` 1, wave 3).
- **진행(Phase 2 wave 2, 2026-12-06)**: `SkillExplainUI.IsPointerOverPanel`이 `Mouse.current`를 읽는다(X04-3, 남은 `CommonTooltipUI`·`RewardCard`는 wave 3). 입력 칸에 글을 치는 동안(`PlayerController.IsTypingInField` = 제작실 `InputFocused`) `DialogueUI`의 키보드 넘기기와 `ShopPopupUI`의 F 닫기를 막는다(X04-7, X14-6의 두 자리, 검사 `WorkshopPresentationCheck` 15c). 남음: X04-5(wave 3).
- **진행(Phase 2 wave 3, 2026-12-06)**: `CommonTooltipUI`가 `Mouse.current`를 읽고 마우스가 없으면 마지막 자리에 둔다(X04-3, `RewardCard` 자리는 X24-13과 함께 지웠다, 검사 `UiResolutionCheck.VerifyTooltipHover`). `activeInputHandler: 1`(Input System만, X04-5, `Input.*`·`StandaloneInputModule` 0곳). 남음: 한글 입력(IME)은 제작실 입력칸·F7 튜닝 칸에서 손으로 확인.

### X05 제작실 편집 유실 막기 — high
- **무엇**: Title 페이지 전용 시험 관문. F7 플레이어 튜닝값은 시험 동안 정적으로 유지한다. Title 페이지 [변경 취소]는 두 번 누르기로 바꾼다. 층 저장 단축키가 튜토리얼 순서 초안을 적용하게 한다. `DraftStore.Open`이 변형을 재연결한다. 생성 뒤에는 `ReloadCheckout`을 부른다. 시작 장비 바로 저장과 빈 장비 생성에 실패 롤백을 넣는다.
- **왜**: H10~H12.
- **효과**: high 3종이 사라지고 medium 1과 low 3도 고친다. 퍼지 6곳과 롤백 2곳을 고치지 않고 `DraftStore` 한 곳에서 해결한다. 앞으로 생길 `ReloadCheckout` 경로도 안전하다. 편집기 플레이 종료로 잃는 편집은 남는다. 이를 막으려면 복구 파일이 필요해 이번 범위 밖이다.
- **작업량**: S + M · **선행**: `Open` 재연결(H11)이 생성 순서 변경(H12)보다 먼저다.
- **검증**: Tools > 제작실 > 자동 점검(관문 항목 추가), `-Suite Workshop`, `-Suite ProjectContent`.

### X06 에디터 도구가 작업물을 덮어쓰지 않게 — high
- **무엇**: '스킨 다시 붙이기' 버튼을 지운다. `UISkinApplyTool`·`OptionSceneSkinTool`(결정 필요)과 일회용 `UIKitApply`는 Legacy `.txt`로 퇴역한다. `FeedbackSetup`은 바뀐 것이 있을 때만 저장한다. 대화 미리보기는 건드린 오브젝트만 되돌린다. 레지스트리 메뉴는 플레이 중 막고 Clear 대신 빠진 것만 추가한다. 개발용 검사의 Undo는 그룹 단위로 묶는다. 카탈로그 감시 범위는 Bake 입력과 일치시킨다. 방 저장 때 생기는 이중 굽기를 막고, Play 진입 스캔은 플래그 기반으로 바꾼다.
- **왜**: H13. 사용자가 누른 도구가 바꾸지 않아도 될 프리팹·씬·레지스트리를 쓰거나 지운다. 소품·함정 프리팹을 지우면 제작실이 `MissingReferenceException`을 낸다. 방 저장마다 Bake가 2회 돈다.
- **효과**: high 1건과 NRE dirty 씬 경로가 사라진다. 무조건 저장되던 프리팹 9개 이상이 0개가 된다. 저장당 Bake가 2회에서 1회로 줄고, 해시 할당은 약 600MB에서 0에 가깝게 준다(추정). 약 1,430줄이 퇴역한다.
- **작업량**: S + S + M · **선행**: 두 스킨 도구는 같은 커밋으로 옮긴다(하나만 지우면 `OptionSceneSkinTool.cs:35`에서 컴파일이 깨진다). 인용 주석과 [작업·검증표](../작업_검증.md)의 `UIKitApply` 행을 고친다. 방 편집 기능을 바꾸면 `RoomWorkshopWindow.SelfCheck.cs`도 고친다.
- **검증**: 오프라인 컴파일, `-Suite Presentation`, `-Suite Workshop`, `-Suite UIResolution`, Tools > 제작실 > 자동 점검. 각 메뉴를 두 번 실행한 뒤 `git status`가 깨끗한지 확인한다.
- **진행(Phase 2 wave 1, 2026-12-06)**: 레지스트리 새로고침 메뉴는 `MinionRegistrySO`를 쓰지 않고 빠진 적만 보고한다(플레이 모드 거부, X06-3). 원본 카탈로그 감시가 소품 폴더(`WorkshopBuild.PieceFolders`)·팔레트·`.terrainbrush`도 보고, 카탈로그에 null 프리팹이 있으면 다시 굽는다(X06-5). 방 저장 한 번에 굽기 한 번(X06-6). 플레이 전 자산 스캔은 SessionState `Workshop.AssetsDirty`가 켜졌을 때만 한다(X06-7). 굽기 실패는 오류로 남기고, 플레이 모드가 거부되면 자동 점검·소환수 플레이테스트 대기 표식과 시작 씬을 지운다(`WorkshopBuild.ForgetIfPlayRefused`, X06-8). 검사: 자동 점검 '방 · 카탈로그 굽기' 묶음. 남음: `.cs` 변경은 더러움 표식을 켜지 않는다(키 집합이 코드에 달린 경우는 첫 플레이·`IsStale`의 다른 비교에 맡긴다).
- **진행(Phase 2 wave 2, 2026-12-06)**: 대화 미리보기 끄기가 대화 UI가 쓰는 대상(`DialogueUI.EditorPreviewTargets`)의 프리팹 덮어쓰기만 `RevertObjectOverride`로 되돌린다(되돌리기 가능, 씬 전용 덮어쓰기는 남김, X06-2, 수동 확인은 아직). 대화 검사 메뉴는 빈 대화를 문제로 센다. 개발용 검사(`DesignerInspectorCheck.Run`)는 플레이 모드를 거부하고 Undo 그룹 단위로 되돌린다(X06-4).
- **진행(Phase 2 wave 3, 2026-12-06)**: `FeedbackSetup.WirePrefab`은 바뀐 것이 있을 때만 저장하고 카탈로그가 없으면 던진다(이펙트 후보 문서 읽기·`Regex`·소환수 `feedbackTier` 루프 삭제, X06-1). 손 확인: 배선 메뉴를 두 번 돌려 git 상태가 깨끗한지.
- **진행(Phase 3 wave 3, 2026-12-07)**: X06-11 — `ProjectDataBakeWindow.cs`를 창·픽스처(`ProjectDataBakeFixture.cs`)·검사(`ProjectDataBakeCheck.cs`) 세 파일로 나눴다(클래스 이름 그대로, 창 스크립트 GUID 유지, D2-062).

### X07 씬 전환·암전 실패 출구 — medium
- **무엇**: `SceneLoader` 실패 분기가 로딩 플래그를 되돌리고 [타이틀로](시험 중이면 제작실로) 출구를 준다. `Fader` 암전 콜백을 try/catch로 감싼다. `GameManager.Start`에 진행이 멈췄을 때의 타임아웃을 둔다. `CreateSettings`를 try로 감싼다. 맵 생성이 실패하면 새 시드로 재시도하고 `_isGenerating`은 finally에서 내린다. 층 가림 중 `cullingMask` 저장에 가드를 둔다. (Phase 3) 미사용 `Fader` UI/Sprite 모드·신호 방송, `SceneLoader`의 죽은 필드·`SceneNames`·`LoadScene`을 지운다.
- **왜**: 방 앵커 오류 같은 콘텐츠 결함 하나가 버튼 없는 검은 화면과 모든 씬 이동 거부로 이어진다(B-019/C-002 confirmed). 문 이동 중 NRE 하나가 암전 소프트락이 된다(B-028/C-023, B-031 plausible). `waitChangeDelay` 툴팁은 '유지 시간 조절'을 약속하지만 실제 효과가 없다.
- **효과**: 하드락·소프트락 경로 5개가 회복 가능한 오류로 바뀐다. 맵 생성 실패는 재시도로 풀리지 않는다(정상 플레이에서 닿지 않고 자식 코루틴의 예외는 재시도 루프가 잡지 못해 X07-4를 미뤘다). 대신 진행 정지 감시가 타이틀로 돌려보낸다. 잔재를 지우면 `Fader`가 약 100~150줄 줄고 씬 전환 진입점이 2개에서 1개가 된다.
- **작업량**: M + M · **선행**: X02와 `GameManager.cs`가 겹치므로 그 다음에 한다.
- **검증**: Run Scene Transition Check, `-Suite Dungeon`, `-Suite World`, `-Suite Save`, 앵커를 깬 방 복사본으로 제작실 시험 복귀 수동 확인, `-Suite RenderBudget`(TravelStage, 잔재 단계).
- **진행(Phase 1 wave 2, 2026-12-06)**: `SceneLoader.stallSeconds`(30초) 진행 정지 감시가 같은 실패 출구로 보낸다(X07-1, 검사 `CheckFailureExit(true)`). 층 설정 생성 예외를 `InitializationError`로 바꾼다(X07-2). `_isGenerating`을 finally에서 내린다(X07-3). 층 가림의 `cullingMask` 저장 가드(X07-5). 죽은 `waitChangeDelay` 삭제(X07-6). 미룸: 새 시드 재시도(X07-4), `OptionManager` 정적 리셋(X07-7, X10), 잔재 필드(X07-8, Phase 3).
- **진행(Phase 3 wave 2, 2026-12-07)**: X07-8 완료. 8a — `Fader`는 화면 커튼 전용(UI/Sprite 모드·신호 방송·인자 없는 진입점 삭제, `ScreenFadeCanvas` 2·3번 줄 삭제, C-025·C-034). 8b — `SceneLoader`의 죽은 필드·`LoadScene` 두 벌·`SceneNames`(B26)와 프리팹 LoadingBackGround·LoadingProgress/Fill 삭제, `MainMenuManager`는 `SceneLoader.Load`를 부른다(C-063·C-024). `FloorPortalGraphic.CaptureAsync` 삭제(C-064).

### X08 검증망 복구와 신뢰성 — medium
- **무엇**:
  - 굽기 픽스처를 격리한다(D2-025, Phase 0).
  - 검사에 박힌 제작실 조절값·행 id·GUID·이름 리터럴을 런타임 값에서 읽게 바꾼다.
  - 화면 검사는 'DATA가 비어 있음' 대신 단계 시작 스냅숏과의 차이를 단언하고, 끝나면 스냅숏으로 복원한다.
  - 메뉴로만 돌던 결정적 검사 약 12개를 Combat·World 스위트에 넣는다(`SummonCombatPlaytest.RunIsolated`, `CombatMovementCheck`, BoneMaster Verify 둘 등). 넣기 전에 낡은 단언과 죽은 대사 경로를 고친다.
  - CombatPolish AreaBurst와 MiniMapCheck에 성능 상한을 둔다.
  - 러너는 try/finally로 감싸고, 결과를 한 줄씩 즉시 쓰고, `Until`에 시간 제한을 둔다.
  - `Click`이 `interactable`을 확인하게 한다.
  - `InternalsVisibleTo("Assembly-CSharp-Editor")`와 공용 `VerifyKit`을 만든다.
  - Baseline이 fileID 끊김, 허용 목록 밖 missing GUID, PPU 불일치를 실패로 처리하게 한다.
- **왜**: 현재 DATA에서 `-Suite ProjectContent`는 항상 실패하고 뒤 케이스는 돌지 않는다. 상태이상 검사는 기획 값이 저장돼 있으면 실패한다(D1-013 confirmed). 기획자가 노브 하나만 바꿔도 5개 스위트가 거짓 실패한다. 단계 예산 합(3,600초)이 ps1 제한(900초)보다 커서, 멈춤 하나면 `-Suite Workshop` 결과 전체가 사라진다. 성능이 몇 배 나빠져도 PASS가 나온다. `Click`이 `onClick.Invoke`를 직접 불러, 잘못 비활성된 버튼도 통과한다. 런타임 필드 이름을 정리하면 컴파일은 통과하는데 스위트에서 원인 모를 NRE가 난다(리플렉션 61곳). 반복된 사고 유형인 참조 끊김과 PPU 리셋도 Baseline이 PASS시킨다.
- **효과**: 스위트가 다시 회귀 신호가 된다. 거짓 실패 원인 약 20곳과 고정 상수 약 15개가 사라진다. 검사 약 100개(SummonCombatPlaytest 86개 포함)가 자동 회귀망에 들어간다. 성능 판정이 0곳에서 2곳으로 는다. 검사 헬퍼 중복이 약 400~500줄 준다(추정).
- **작업량**: M × 6 (L) · **선행**: 이후 모든 Phase의 신호이므로 D2-025는 Phase 0에 한다. 성능 상한은 기준 장치를 정하고 측정 파일에 GPU·CPU 모델을 남긴 뒤 둔다. `InternalsVisibleTo`는 X12·X30과 같이 쓴다.
- **검증**: 기획 값 하나를 저장한 격리 복사본에서 `-Suite Baseline,Presentation,Workshop,ProjectContent,Save`를 돌린다. 한 단계에서 일부러 예외를 내 결과 파일이 남는지 본다. fileID 하나를 일부러 끊은 복사본에서 Baseline이 FAIL하는지 본다.
- **진행(Phase 1 wave 1·2, 2026-12-06)**: 러너 증분 요약·try/finally 보관·자식 프로세스 종료(X08-01), 자동 점검 결과 줄 단위 기록·방 묶음 `Stage`(X08-02), `-DataOverlay` 기획 값 픽스처(X08-03), 단계 경계 DATA 복원과 스냅숏 비교(X08-04), 조절값 리터럴 제거(X08-05·07), `AssemblyInfo.cs`의 `InternalsVisibleTo`와 `VerifyKit`(X08-06), 검사 도구 `Press`·`Page`·비활성 버튼 거부(X08-08), 검증 복사본 git으로 영구 삭제 경로(X08-09), Combat·World에 메뉴 검사 8개(X08-10, `CombatMovementCheck.Run`은 콜라이더 없는 Wall 기대가 낡아 보류), InventoryUICheck 단언(X08-12), 검사 정리(X08-13), Baseline 하위 에셋 참조·`GetComponent` 가짜 null 래칫·중복 키·PPU 불일치 실패(X08-14), 미니맵 오브젝트 상한(X08-15a). 남음: 프레임 시간 상한(X08-15b, 기준 장치 측정 뒤). 중복 헬퍼·리플렉션 정리(X08-16)는 Phase 3 wave 3에서 마쳤다(X28 S9a).

### X09 빌드 경계: 배포판에서 개발·저작 코드와 에셋 빼기 — medium
- **무엇**:
  - 배포판에서 뺄 것: `WorkshopCatalog.editableFonts`(Galmuri TTF 5개, 약 22MB), DOTween(미사용, 약 741KB).
  - DATA 자산 키 해석이 카탈로그 전체 동기 로드를 부르지 않게 한다.
  - `ItemAuthoring`·`ProjectGit`·`DraftStore` 저작 경로를 `#if UNITY_EDITOR || LEVEL_WORKSHOP` 안에 둔다. `DesignerInspectorLabels` 본체도 같지만 결정이 필요하다(6.3).
  - `ReleaseLogFilter`에 `&& !LEVEL_WORKSHOP`을 붙인다.
  - `CombatCodeWarmup` 타입 목록을 `#if` 밖으로 뺀다.
  - Baseline에 `CompilePlayerScripts`(StandaloneWindows64, `DEMO_BUILD` / `LEVEL_WORKSHOP`) 단계를 넣는다.
  - 제작판 빌드를 Build Profile로 옮긴다.
  - 회사·제품명과 번들 ID를 확정한다(결정).
- **왜**: 원본 TTF가 Resources 전체(19MB)보다 크다. `#if` 경계 위반은 빌드 직전에야 드러나고, 제작판 조합은 컴파일 검사가 전혀 없다. 제작판 빌드는 전역 `PlayerSettings`를 바꿔 오염시킬 수 있다. 세이브·PlayerPrefs 경로가 템플릿 이름(DefaultCompany)에 묶여 있다.
- **효과**: 일반 배포판이 약 22.7MB 준다(비압축, Build Report로 확인할 것). 배포판에서 저작 코드 약 600줄 이상과 `Process` 의존이 빠진다. 경계 위반이 Baseline에서 컴파일 오류로 드러난다.
- **작업량**: M × 3 + L · **선행**: X01. 조건부 직렬화 필드는 카탈로그를 다시 구운 뒤 값 손실이 없는지 확인한다. 회사명을 바꾸면 세이브 경로 이전 코드가 필요하다. asmdef 분할은 X30에서 측정한 뒤 정한다.
- **검증**: 오프라인 컴파일 5종(editor·qa·player-ws·release·creator)과 `NECRO_RENDER_BENCH` 변형, `-Suite Baseline -CompareTo`, `-Suite RenderBudget`(Build Report에 `Galmuri*.ttf`·DOTween이 없는지), `-Suite Typography`, `-Suite Workshop`, `-Suite ProjectContent`.
- **진행(Phase 1 wave 2, 2026-12-06)**: Baseline `CompilePlayerScripts`(배포·제작판·벤치, X09-1), `BuildWindows`의 Build Report 검사(Galmuri TTF·DOTween, X09-2), `ReleaseLogFilter` 제작판 제외(X09-3), `CombatCodeWarmup` 상시 컴파일(X09-4), `ItemAuthoring`·`DraftStore`·`ProjectGit`·영구 삭제·편집 글꼴 `#if`(X09-5~7), 빌드용 자산 키 표(X09-8), DOTween 삭제(X09-9), 제작판 빌드 프로필 `Workshop Windows.asset`(X09-10, 회사·제품명 교체는 프로필의 플레이어 설정 덮어쓰기를 Unity 창에서 켤 때까지 남김·충돌 복구 표식 추가). 남음: 회사·제품명·번들 ID 결정(X09-11), Galmuri 실제 제외 확인은 `-Suite Windows`.

### X10 Unity null·정적 상태 규약 — medium
- **무엇**: `GetComponent<T>() ?? …` 21곳과 UnityEngine.Object에 쓴 `?.`를 `TryGetComponent`·`!= null`로 바꾼다. 정리 없는 수제 싱글턴에 `OnDestroy` 해제를 넣는다. 실패를 기억하는 캐시는 `SubsystemRegistration`에서 리셋한다. 팔레트 경로는 상수 하나로 모은다. `CameraRoomBounds`는 씬 언로드 때 정리한다. `PouchUI`는 Instance 소유를 확인한다. 제작실 창의 정적 상태는 `ResetSession`에서 비우고, 시험 임시 폴더를 정리한다.
- **왜**: C#의 `??`는 Unity의 가짜 null을 보지 못한다. 그래서 피해 갈래·회피·투사체 대상·BossCombat 키가 에디터와 배포판에서 다르게 동작할 수 있다. **전제 정정**: `EditorSettings`의 `m_EnterPlayModeOptions: 0`은 Play 진입 때 도메인을 다시 로드한다는 뜻이다. 그래서 '다음 플레이 세션까지 정적 캐시가 남는다'는 주장(C·D1 일부)은 현재 설정에서 재현되지 않는다. 이 부분은 버그가 아니라 규약 정리로 다룬다. Play를 나간 뒤 편집 모드에 상태가 남는다는 지적은 유효하다.
- **효과**: 에디터·빌드 차이 위험 21곳이 사라진다. 팔레트 경로가 8곳에서 1곳이 된다. 보일러플레이트 약 40줄이 준다. 제작실 미리보기가 게임 주머니의 입력 차단을 바꾸는 경로가 사라지고, 시험마다 임시 폴더가 쌓이지 않는다.
- **작업량**: M + M + S · **선행**: X16·X21과 같은 줄을 만지므로 그보다 먼저 한다. 치환 21곳은 한 커밋에 모은다.
- **검증**: 오프라인 컴파일, `-Suite Combat`, `-Suite CombatPolish`, `-Suite Presentation`, `-Suite Workshop`, `-Suite Baseline`. 자동 점검을 같은 세션에서 2회 연속 실행해 결과가 같은지 본다.
- **진행(Phase 1 wave 2, 2026-12-06)**: 재발 가드만 먼저 넣었다. Baseline `CaptureAssets`가 `GetComponent<T>() ??`/`?.`(여러 줄 포함)를 세고 파일별 상한 `KnownFakeNull`(그때 39개 파일 59곳)을 넘으면 실패한다(X10-0a). 주머니 `OnDestroy` 해제(X10-5 일부), 시험 세이브를 고정 폴더 하나로(X10-10). 치환과 정적 리셋은 wave 3이다. wave 3이 59곳을 모두 고쳐 상한 표를 지웠고 이제 한 곳이라도 나오면 Baseline이 실패한다(같은 뿌리의 캐시 필드 `?.` 4곳 `MonsterDeathHandler`·`MinionSkillCaster`·`MeleeDodgeController`·`ChargerAIPatternSO`도 고쳤다. 가드 정규식은 캐시 필드를 보지 못한다). wave 3: 피해 갈래 가짜 null 행동 검사(X10-0b, `EnemyAIDecisionCheck`), `GetComponent` 조회 사슬·get-or-add·`?.`·`??` 치환(X10-1~4), 수제 싱글턴 `OnDestroy` 해제(X10-5), 실패 기억 캐시 `SubsystemRegistration` 리셋(X10-6), 팔레트 경로 상수 하나(X10-7), `CameraRoomBounds` 씬 언로드 정리(X10-8), `PouchUI` 소유자만 상태 리셋(X10-9), 제작실 창 정적 상태 `ResetSession`·`WorkshopUI` 리셋(X10-11, 결정 2026-12-06: 규약으로 넣는다). 시험 세이브 폴더 정리는 X10-10 한 곳이 맡고 X11은 `.tmp`만 지운다. 남음: X10-D 묶음(`AllyRangeDisplay` 토글, 문자열 리플렉션, `ScreenCurtain` 이동, UNT0008 전수 검사).

### X11 세이브 무손실 — medium
- **무엇**: 해석하지 못한 이름 키는 원문을 보관했다가 다시 쓴다. 에셋 이름을 바꾸면 `formerAssetNames`를 자동으로 기록한다(`OnWillMoveAsset`). 레지스트리가 없으면 저장을 금지한다. 포탈 저장이 실패하면 안내한다. 에디터 세이브 파일을 분리한다. 시험 세이브 폴더와 남은 `.tmp`는 지운다.
- **왜**: 에셋 이름 변경, 제작실 '파일까지 지우기', 레지스트리 누락 중 하나만 일어나도 소환수·아이템·장비가 조용히 버려진다. 두 번 저장하면 `.bak`까지 덮여 영구히 잃는다(B-016 confirmed). 저장에 실패하면 포탈은 아무 반응이 없다(B-015 confirmed).
- **효과**: 영구 유실 경로 4종이 일시적 표시 누락으로 바뀐다. 에셋을 고치면 회복된다.
- **작업량**: M · **선행**: X02 다음(같은 `SaveSystem`·`GameManager`). 보물을 퇴역하면(6.3) 보물 처리는 뺀다.
- **검증**: `-Suite Save`(새 케이스: 레지스트리에 없는 이름 로드 → 저장 → 원문 유지), `-Suite ProjectContent`(`formerAssetNames`·`content_<id>`).
- **진행(Phase 1 wave 2, 2026-12-06)**: 해석하지 못한 소환수·아이템·보물·장비 원문 보관(S1~S3), 레지스트리 없으면 저장 거부·포탈 실패 안내(S4·S5), 에디터 세이브 `save_data.editor.json`(S6, 옮기지 않음), 저장 성공 때 남은 `.tmp` 정리(S7, 시험 세이브 폴더는 X10-10의 고정 폴더가 시작 때 비운다), 이름 변경 자동 기록 `SaveKeyRenameRecorder`(S8), 빌드의 세이브 키 충돌 거부(S9). 검사는 `SaveCompatibilityCheck`와 `ProjectDataBakeCheck.SaveKeys`.

### X12 제작실 DATA 무결성: 저장·굽기·삭제 참조·계약 — medium
- **무엇**:
  - 삭제 참조 검사가 Dirty 초안 값도 보게 하고, 저장 검증과 `ValidatePublished`(빌드)에 연결한다.
  - DATA 굽기를 원자적으로 만든다. Undo 기록을 없애고, 실패하면 만든 에셋을 지우고, 저장은 대상 에셋만(`SaveAssetIfDirty`) 한다. Git 사전 검사를 대상 `.asset`까지 넓히고, 부분 굽기의 레지스트리 순서 차이를 막는다.
  - 저장·복구 오류를 문서 하나에 가둔다. 저널 충돌은 따로 보관하고, null인 `parameters.json`을 받아들이고, Bind 루프와 `SaveAll`을 문서별 try로 감싼다.
  - DATA 계약 오류 메시지에 경로를 넣는다(`[MovedFrom]`).
  - 계산식 파서에 깊이 제한을 둔다.
  - 인스펙터가 `ProjectPlayerTuning` 덮어쓰기(플레이어 24칸)를 회색으로 표시한다.
- **왜**: 삭제한 장비·소환수·패턴·소리 프로필을 가리키는 DATA가 빌드에 남는다(D1-021 confirmed, D1-039 plausible). 굽기 중간 실패가 고아 에셋과 dirty 레지스트리를 다음 Ctrl+S에 섞고, Ctrl+Z는 에셋만 되돌린다. 외부 변경 하나에 한 문서가 세션마다 기본값으로 굳는다. 긴 '-' 붙여넣기는 catch할 수 없는 StackOverflow로 편집기를 즉시 죽인다. 인스펙터에서 바꿔도 반영되지 않는 칸이 표시 없이 있다(예: `swapCooldown`은 DATA가 8, 프리팹이 15).
- **효과**: 굽기 커밋에 대상 파일만 들어가고, 실패해도 untracked 에셋이 남지 않는다. 기본값 고착과 거짓 충돌이 없어진다. 입력 때문에 프로세스가 죽는 경로가 사라진다.
- **작업량**: M × 5 + S (L) · **선행**: X05 다음. 빌드를 막는 검사이므로 현재 DATA에 위반이 있는지 먼저 확인한다.
- **검증**: `-Suite ProjectContent`(삭제 id 참조 거부, 부분 굽기 순서, 굽기 실패 롤백, 저널 외부 변경, 전부 되돌린 저장 케이스 추가), `-Suite Workshop`, `-Suite Save`, Tools/기획/개발용 검사.
- **진행(Phase 1 wave 2, 2026-12-06)**: 미저장 초안 참조까지 보는 삭제 막기와 저장·빌드 검증의 삭제 참조 거부(X12-1·2), 굽기 롤백·대상 `.asset` Git 검사·부분 굽기 순서 거부(X12-3~5, 새 에셋은 `AssetDatabase.CopyAsset` 대신 파일 복사 + 가져오기: CopyAsset이 다른 창의 변경 에셋까지 저장했다), 저널 충돌 시 디스크 우선·`pending.conflict-<시각>.json`(X12-6), 빈 `parameters.json`·필드별 병합(X12-7), 문서별 오류 격리(X12-8·9), 옮긴 문서 위치 안내(X12-10), 계산식 깊이 제한(X12-12), 플레이어 덮어쓰기 회색 표시(X12-13), Sunyunie 플레이어 표 제거(X12-14). 남음: `[MovedFrom]` 대체 경로(X12-11, 첫 요소 클래스 이름 변경 때), X12-15 묶음.

### X13 방 편집 무결성과 조립 단일화 — medium
- **무엇**: 방 초안의 원본 판(revision) 검사를 되살린다. 방을 지우기 전에 영향받는 초안과 튜토리얼 순서를 확인하고 막는다. 배치 규칙은 하나의 함수로 모아 클릭·붙여넣기·방향키·도장·저장 창이 모두 거치게 한다. 규칙은 고정 적은 일반 전투 방만, 걸을 수 있는 바닥, ±512, 카탈로그 타일, 태그와 방 이벤트 일치다. F6 시험용 `ApplyToGame`과 프리팹 저장용 `Apply`를 하나로 합친다. 실행 취소 상한 200, compact JSON, 복구 파일 디바운스, `SetTiles` 일괄, 배치물 증분 반영을 넣는다.
- **왜**: 원본이 바뀐 초안이 엉뚱한 배치물을 옮기거나 지운 채 방 프리팹에 저장된다. 방 프리팹은 게임 빌드에 들어간다. 상점·보상 방 프리팹에 적이 저장되는 경로가 있다. 시험과 출시 프리팹의 조립 규칙도 이미 갈라졌다(튜토리얼 판정 `tutorialOrder>0` 대 `RoomTag.Tutorial` 등).
- **효과**: 규칙을 어긴 배치가 프리팹에 들어가는 경로와 시험·저장 불일치가 사라진다. 실행 취소 메모리가 '획 수 × 문서'에서 '200 × 문서'로 고정된다.
- **작업량**: M + S + M + M · **선행**: 방 편집 기능을 바꾸면 SelfCheck 항목도 고친다(AGENTS.md). 기존 방을 열고 저장해 프리팹 diff가 없는지 확인한다. 디바운스는 시험 시작과 창 파괴 때 반드시 Flush한다.
- **검증**: 자동 점검(붙여넣기·도장·채우기·실행 취소 항목 추가), `-Suite Workshop`, `-Suite Dungeon`, `-Suite World`.
- **진행(Phase 1 wave 3, 2026-12-06)**: 초안의 원본 배치물 이름 대조(`Piece.sourceName`, 맞지 않으면 '열 수 없음', T10-1), 방 삭제 막기(`WorkshopPrefabs.DeleteBlocker`: 튜토리얼 순서·`RoomPrefabData` 등록·그 방을 원본으로 쓰는 초안, 결정 2026-12-06: 셋 다 막음, T10-2), 튜토리얼 방의 등록 표시(T10-3), 사라진 튜토리얼 방 id 거름(T10-4), 클릭·붙여넣기 공용 배치 규칙(고정 적은 일반 전투 방의 걸을 수 있는 바닥만, T11-1), 방향키 이동의 ±512(T11-2), 도장의 카탈로그 밖 타일 제외(T11-3), 저장 태그와 방 이벤트 일치(`EventFits`, 저장도 거부, T11-4), 자연 정렬 ASCII 숫자(T11-5), 자동 점검 항목(SC). 남음: T12·T13(Phase 2), 기존 적의 끌기·방향키 이동에 바닥 규칙(플레이테스트에서 필요할 때).
- **진행(Phase 2 wave 3, 2026-12-06)**: 방 조립 한 벌 `WorkshopGeometry.Assemble`(F6 = `WorkshopTrial.Assemble`, 저장 = `WorkshopPrefabs.AssembleSaved`, `ApplyToGame`·`WorkshopPrefabs.Apply` 삭제, X13-1), 묶음 이름 상수(X13-2), `TileEntry.SampleOf`(X13-3), 압축 JSON 초안과 실행 취소 200개(`WorkshopTrial.UndoLimit`, X13-4), 일괄 칠하기와 이웃 새로고침(X13-5·6). 검사: 자동 점검 '방 · 조립과 칠하기'. 미룸: X13-7(복구 파일 디바운스·증분 미리보기), X13-8(적 끌기 바닥 규칙). 손 확인: 저장된 Variants 방을 그대로 다시 저장해 `git diff`가 빈지.

### X14 시험 중 입력 격리와 디버그 키 정리 — medium
- **무엇**: 제작실 입력 칸에 포커스가 있는 동안 `PlayerInput`과 디버그 키를 끈다. 단축키 카드에는 제작판에서 실제로 동작하는 키만 적는다.
- **왜**: F7 튜닝 칸에 '1.5'를 치면 Alpha1 때문에 모든 적이 기절한다. Space는 교대, ESC는 옵션 씬이 된다(D1-007, B-014 confirmed). 카드의 F4·F5·F9·1~5는 제작판에서 컴파일되지 않는다.
- **결정**: 감사 안에서 의견이 갈린다. B는 `StatusDebugKeys`를 지우자고 한다(제작실 시험 도구막대가 같은 일을 한다). D1·D2는 포커스 검사와 `LEVEL_WORKSHOP` 가드로 유지·확장하자고 한다. 권장은 삭제와 카드 정리다. 코드가 가장 적다(6.3).
- **효과**: 시험 중에 입력한 값이 플레이 상태를 오염시키지 않는다. 배포판 `PlayerController`는 바뀌지 않는다.
- **작업량**: S · **선행**: `PlayerInput` 메서드명은 바꾸지 않는다.
- **검증**: `-Suite Workshop`(F7 입력 중 플레이어·적 상태 불변 단언), `-Suite Presentation`.
- **진행(Phase 1 wave 2, 2026-12-06)**: 입력 칸 포커스 동안 `WorkshopReturn`이 플레이어 `PlayerInput`을 끄고 되살린다(X14-1, 검사 `WorkshopPresentationCheck` 15b). F7 오버레이가 같은 포커스 판정을 쓴다(X14-2). `StatusDebugKeys` 삭제(X14-3, 결정 2026-12-06). 단축키 카드에서 1~5를 빼고 F4·F5·F9를 에디터·개발 빌드에만 적는다(X14-4). 남음: `DialogueUI`·`ShopPopupUI`의 `Keyboard.current` 직접 읽기(X14-6, X04와 함께).

### X15 저장소·패키지·아트 파이프라인 위생 — medium
- **무엇**:
  - `.gitattributes`의 `*.asset binary`를 지우고, renormalize만 담은 커밋을 따로 만든다.
  - manifest에 `newtonsoft-json`을 직접 의존으로 적는다.
  - 쓰지 않는 패키지를 뺀다: 로컬 패치한 2d.animation tgz(26.8MB), `com.unity.feature.2d`, timeline, 엔진 모듈.
  - `Resources/Sprites/Old`를 Resources 밖으로 옮긴다.
  - 글꼴 아틀라스 굽기는 넘치면 예외를 내고, 주석의 한글은 수집하지 않는다.
  - ARTIST 동기화가 시작 실패에서 자동 회복하고, 거부한 항목을 다시 시도하지 않게 한다.
  - 직렬화 위생을 맞춘다. URP에서 없는 렌더러 항목을 지우고, LionMask 중복 키를 확정하고, SO 일괄 재직렬화는 별도 커밋으로 한다.
- **왜**: SO `.asset` 939개가 git에서 binary로 취급돼 diff·병합·grep이 내용을 숨긴다. AGENTS.md가 요구하는 `git grep` 참조 스캔이 `.asset`에서는 동작하지 않는다. 수작업 패치 tarball은 Unity를 올릴 때마다 다시 패치해야 한다. 아틀라스가 넘치면 글자가 □로 보이는데 알림은 `Debug.Log` 한 줄뿐이다. manifest가 잠시 깨진 채 시작하면 세션 내내 아트 동기화가 멈추는데, 상태 표시는 정상으로 보인다. LionMask의 감속이 30%인지 50%인지가 YAML 로더에 달려 있다.
- **효과**: `.asset` 939개의 diff·merge·grep이 되살아난다. 저장소가 약 31MB 줄고, 배포판 Resources가 약 742KB 준다. 조용히 두부 글자가 되는 일이 없어진다. 동기화가 멈추는 경로 2개가 사라지고, 리로드당 해시가 약 9MB에서 0에 가깝게 준다(추정).
- **작업량**: S + M + S + S + S · **선행**: renormalize는 열린 브랜치를 병합한 뒤 하고 다른 변경과 섞지 않는다. 동적 TMP 글리프 잡음은 커밋에 섞지 않는다. 패키지를 빼면 Library 재임포트 시간이 든다.
- **검증**: `git check-attr diff merge text Assets/Resources/WorkshopCatalog.asset`, 오프라인 컴파일, `-Suite Baseline -CompareTo`, `-Suite ArtDirection`, `-Suite RenderBudget`(빌드 크기), Tools > UI > Rebuild Pixel Font Atlases와 `-Suite Typography`·`UIResolution`, `-Suite ProjectContent`(재직렬화). manifest를 일부러 깨고 Unity를 재시작해 자동 회복을 수동 확인한다.
- **진행(Phase 1 wave 1·2, 2026-12-06)**: `.gitattributes`(X15-1, 커밋 18038528), manifest의 newtonsoft 직접 의존(X15-2), 아틀라스 넘침 예외·주석 글자 제외·저장된 글자 합집합 삭제(X15-3a~c, 다시 굽기는 wave 4), ARTIST 동기화 시작 실패 자동 회복·거부 원본 재시도 억제(X15-4a·b), URP의 없는 렌더러 항목 삭제(X15-5), LionMask 중복 키 정리(X15-6, Unity가 읽던 0.5/3 유지, 근거는 부록 B-126)와 Baseline 중복 키 가드. 남음: SO 일괄 재직렬화(X15-7, wave 4), 패키지·에셋 제거(X15-9, Phase 3).
- **진행(Phase 3 wave 5, 2026-12-07)**: X15-8·9 완료. 9a — URP 2D 기본 씬 템플릿 `Lit2DSceneTemplate.scenetemplate`·`Scenes/URP2DSceneTemplate.unity` 삭제(보관 없음). 9b — `Resources/Sprites/Old` png 9개를 `Legacy/Assets/Resources/Sprites/Old`로, 원본 `ARTIST/LEGACY/Old`·`PLAYER/Player.aseprite`를 `Legacy/Art/LEGACY`로 옮기고 `ARTIST/manifest.json` 9항목 삭제. 8b(B-124) — `CameraSettingsSO` Header를 '월드 분위기'·'전투 손맛'·'스침·마무리 연출'·'그림자·바람'으로 나누고 `enemyMotion`·`summonMotion`을 '표시 이동 단위'로(칸 이름·기본값 그대로, 아틀라스 다시 굽기로 '맛' 추가). 8c(B-125) — `Warrior Pattern`·`Ranged Pattern`을 같은 GUID로 `SOData/Enemy/Enemy AI Patterns`로(빈 `SOData/Minion/MinionData` 폴더 삭제). 9c — manifest에서 로컬 패치 `com.unity.2d.animation`(tgz 26.8MB, `Packages/Local` 삭제, 패치는 `Legacy/Tools/Packages`)과 `com.unity.feature.2d`를 빼고 2d.aseprite 1.1.10·2d.tilemap.extras 4.1.0·2d.sprite·2d.tilemap·2d.common 9.1.1을 직접 의존으로 적음(lock에서 2d.animation·pixel-perfect·psdimporter·spriteshape·feature.2d만 빠짐, burst·mathematics·collections 버전 그대로, 강제 전체 재임포트 뒤 에셋 변경 0). 9d — `com.unity.timeline`과 `ProjectSettings/TimelineSettings.asset` 삭제. 9e — 엔진 모듈 cloth·director·vehicles·video·wind·umbra·terrainphysics·androidjni·unityanalytics 삭제(남김: accessibility = URP 에디터 VisionUtility, screencapture = `PixelRenderBenchmark`, terrain = core 의존, physics·ai·animation·audio·assetbundle·unitywebrequest*·imageconversion·imgui·jsonserialize·particlesystem·physics2d·tilemap·ui·uielements). 9f — `com.unity.modules.vr`·`xr` 삭제(전이 의존 `subsystems`도 빠짐, `ProjectSettings/XRSettings.asset`은 남김).

### X16 피해 파이프라인(CharacterHealth·히트박스·투사체·보스 판정) — medium
- **무엇**:
  - (버그) `Heal`은 실제로 회복했을 때만 연출한다. 막타로 죽은 빙결 대상은 파쇄하지 않는다. `Die`는 try/finally로 보장한다. `OnBeforeDeath`는 모든 구독자를 확인한다. 방어 → 보호막 순서로 바꾼다(기획 확인).
  - (버그) `BaseHitBox` 적중 콜백은 피해가 실제로 들어갔을 때만 부른다. 대쉬 밀치기의 이중 넉백을 없앤다. 평타는 `isAlly`로 초기화한다.
  - (버그) 적은 `OnDeath` 시점에 `ActiveEnemies`에서 뺀다. 투사체는 움직이기 전 `CircleCast`로 경로를 검사하고 소모 플래그를 둔다. 보스의 두 피해 경로는 대상 마스크를 통일하고 엔티티 단위로 중복을 막는다.
  - (구조) 피해 진입점을 3개에서 1개(`TakeDamage`)로 줄인다. 참조를 캐시하고, 이벤트 이름을 구분하고, 경직 상수와 `DamagePopupKind`를 둔다. 특정 적 분기(사자탈 둔화, 마법 시전음, 분열 사망음)는 `EnemyMinionDataSO`의 데이터 칸으로 옮긴다.
- **왜**: 구독자 하나에서 예외가 나면 0 HP 적이 남아 방이 클리어되지 않는다. 빗나감이나 무적에도 추가 효과가 나간다. 프레임이 떨어지면 투사체가 플레이어와 벽을 통과한다. 진입점이 세 겹이라 가드를 추적하기 어렵다. 범용 경로가 특정 적을 알고 있어서, 새 적에 같은 효과를 주려면 공용 코드를 고쳐야 한다. 피격마다 계층 탐색이 약 15회 돈다.
- **효과**: 방이 막히는 0 HP 적 경로가 구조적으로 사라진다. 피해 진입점이 3개에서 1개, 피격당 탐색이 약 15회에서 몇 회로 준다(추정). 특정 적 분기 3곳이 범용 경로에서 빠지고, 그 효과를 제작실에서 보고 편집할 수 있다.
- **작업량**: S × 3 + M × 3 + L (XL) · **선행**: X04(무적) → X10(가짜 null) → 이 테마. 데이터화는 X22(소리)와 X03(후퇴 bool) 다음에 한다. 굽기 대상이 늘면 `ProjectDataBakeCheck`에 케이스를 더한다.
- **검증**: `-Suite Combat`, `-Suite CombatPolish`, `-Suite Save`, `-Suite Typography`, `-Suite ProjectContent`·`Workshop`(데이터화), 저프레임 수동.
- **진행(Phase 2 wave 1, 2026-12-06)**: 새 검사 `DamagePipelineCheck`(PlaytestRegressionCheck가 실행, 8구역)를 먼저 넣고 고쳤다. `Heal`은 실제 회복량만 알린다(X16-1a). 막타로 죽은 빙결 대상은 파쇄하지 않고 `DamageRules.TriggersBleed`는 `BreaksFreeze`로 이름을 바꿨다(X16-1b, X17-15). `ApplyDamage`는 구독자가 예외를 내도 finally에서 사망을 마무리한다(X16-1c). `OnBeforeDeath`는 모든 구독자에게 묻는다(X16-1d). 방어를 보호막보다 먼저 적용한다(X16-1e, 결정 D1, 높은 방어의 보호막이 더 오래 간다). 죽은 적은 `ActiveEnemies`에서 빠지고 다시 켜져도 재등록하지 않는다(X16-1g (1)(2)). 적은 `RefreshFinalStats`를 건너뛴다(X16-1h). `BaseHitBox` 적중 콜백은 피해가 들어갔을 때만 부른다(X16-2a). 플레이어 평타는 `isAlly: true`(X16-2c, 결정 D3). 투사체는 이동 경로를 `Collider2D.Cast`로 쓸고 한 번만 맞힌다(X16-3a). 보스 범위 판정은 몸 하나당 한 번이다(X16-4a). `BossCombat`·`CharacterStatus`·`Projectile`은 `TakeDamage`를 부른다. 남음: X16-1g (3)(`OnPlayerEnteredRoom`은 X20 쪽에서 event로 바꿈), 나머지 `GetDamage` 호출처(wave 2·3), X16-5 이후(wave 2~4).
- **진행(Phase 2 wave 2, 2026-12-06)**: 소환수 대쉬 밀치기는 `DamageInfo.knockbackDir`로 `CharacterHealth` 한 곳에서 한 번 낸다(슈퍼아머·무적·회피가 막는다, X16-2b, 검사 `DamagePipelineCheck.DashKnockbackFollowsDashDirection`는 방향만 본다: 두 번 밀기는 마지막 밀기가 속도를 덮어 자동 검사로 잡히지 않는다). 사자탈 평타 감속은 AI 패턴(`DualSplitAIPatternSO`)에서 적 데이터 `EnemyMinionDataSO.onHitSlow`·`onHitSlowSeconds`(몬스터 화면 능력치 탭 '적중 효과', 감속 id `EnemyHitSlow`)로 옮겼다(X16-5a, 값 0.5/3·0.3/2 유지, `BaseEntity.BasicAttackInfo`). 적 넉백 회복 시간 상수 `BaseEntity.KnockbackRecover`(X16-7d). 엘리트 내려찍기 원형 판정은 `entity.opponentLayer`, 충격파 고리는 대쉬 통과 회피 규칙 때문에 `Layers.PlayerAndDashMask`를 유지한다(X16-4b). 기본 히트박스 없는 대체 판정에 원 트리거 콜라이더(X16-4c). `BaseEntity` 평타·돌진 적 돌진 피해도 `TakeDamage`. 남음: X16-1g (3), 나머지 `GetDamage` 호출처(wave 3·4), X16-5 나머지 이후.
- **진행(Phase 2 wave 3, 2026-12-06)**: 적 처치음은 데이터 `EnemyMinionDataSO.deathSound`(몬스터 화면 '처치음', 사자탈 세 종 `SplitDeath`, X16-6a), 마법사 시전음은 `BaseHitBox.ActivateCue`(패턴 `castSound`, 첫 활성 때 한 번, X16-6b). `TrapSpike`·`MinionActionSkillSO`·`BoneMasterCombatCheck`가 `TakeDamage`를 부른다. 검사 `DamagePipelineCheck.DeathSoundComesFromData`·`HitBoxActivateCuePlaysOnce`. 남음: 나머지 `GetDamage` 호출처(wave 4).
- **진행(Phase 2 wave 4, 2026-12-07)**: 피해 입구는 `IDamageable.TakeDamage` 하나이고 사망·무적·회피 관문을 지나 실제로 맞았는지를 돌려준다(`GetDamage`·`ApplyDamage` 삭제, 이미 터진 폭탄 항아리는 false, `BossCombat.TryDamage`도 그 값을 돌려준다, X16-7a). `CharacterHealth.Init`이 엔티티·플레이어·사망 처리기를 캐시하고 플레이어 판정은 `Stat.IsPlayer`, 공격자 스탯은 타격당 한 번 찾는다(X16-7b). 인스턴스 이벤트 `OnDamageReceived` → `OnIncomingDamage`(버스의 `DamageEventBus.OnDamageReceived`와 구분, X16-7c). 팝업 종류 `DamagePopupKind`(Hit·Combo·Miss·Shield)가 문자열 키를 대신해, 출처 이름이 'Shield'인 피해가 보호막 스타일로 바뀌던 잠재 버그가 사라졌다(X16-7e·X26-3). `DamageInfo.popupText`는 출처 이름(DPS 미터)으로 남기고 `sourceName` 이름 바꾸기는 하지 않았다(생성자 호출처가 넓다). 검사 `DamagePipelineCheck.TakeDamageReportsLandingAndPopupKind`, `PresentationRegressionCheck` 허수아비 'Shield' 숫자(Hit 하나, 보호막 색 아님).
- **진행(Phase 3 wave 1, 2026-12-07)**: X16-2d — 효과 없던 `MeleeCombatController.hideFinisherTelegraph`를 지웠고(마무리 표시는 `ApplyTeamColor(true)` → `AllyRangeDisplay.Register`가 정한다) 평타 숨김 루프 두 벌은 `AllyRangeDisplay.Show` 하나로 합쳤다. 무구독 `DamageEventBus` 회피·회복 이벤트(A7), `ExecuteLegacyDamage`(A11), `testMode_DisableAutoBattle`(A5)도 지웠다.
- **진행(Phase 3 wave 2, 2026-12-07)**: 피해 계약 — `DamageInfo.isRedirected`·`isRanged`(필드·생성자 인자·대입)를 지우고 항상 거짓인 읽기 5곳과 `isRanged: true` 3곳을 정리했다. 위치 인자 호출 3곳은 popupText 뒤를 이름 있는 인자로 바꿨다(위치 인자 6개 이상 0곳). `BaseHitBox`의 우클릭 카운터 창구 다섯 멤버와 죽은 `bypassGuard |= isContinuousDamage`도 지웠다(A-083). Parry·`bypassGuard`는 L4대로 남는다.

### X17 반응 규칙과 HUD 예고 일치 — medium
- **무엇**:
  - 소환수 자동 공격에 `statusActionId`를 붙인다.
  - 상태이상을 다시 걸면 더 긴 남은 시간을 유지한다.
  - 진입 일격 대상에서 무적인 적을 뺀다. 0스택은 터뜨리지 않는다. 터짐 순서를 고정한다.
  - `FindEntryStrikeTarget`의 우선순위를 가득 찬 적 > 터뜨릴 수 있는 적 > 가장 가까운 적으로 바꾼다. HUD 예고와 실제 교대가 이 함수 하나를 쓴다.
  - 열린 설명창은 교대·진화 때 다시 그린다. `UIPunch` 기준 스케일과 `UIBarMotion` 보호막 보정을 바로잡는다.
  - 반응형 집합은 `ReactiveTypes` 한 곳에서 정의한다. 장비 트리거 버프는 기본 공격·스킬에만 소모된다.
- **왜**: 12-04 피드백으로 넣은 유일한 터짐 예고(스왑 게이지)가 실제 진입 일격과 다른 적을 보고 빛난다. 그래서 플레이어가 8초 교대 쿨을 엉뚱하게 쓴다(C-001 confirmed). 0스택에도 `ReactionBurst`가 나와 장비 버프가 헛나간다. 반응형을 하나 더할 때 한쪽만 고치면 조용히 어긋난다.
- **효과**: 예고와 실제가 같은 함수로 결정되고, HUD 오표시 5종이 사라진다. `ReactionBurst`는 실제 효과가 있을 때만 나온다. 반응형 정의가 2곳에서 1곳으로 준다.
- **작업량**: M + S + M · **선행**: `StatusBalanceSO` 수치는 유지한다. 대상 우선순위를 바꾸면 플레이어 동작이 바뀌므로 Combat 회귀를 돌린다. 터짐 순서와 역병 운반자의 '동작당' 규칙(최근 커밋 `84510c46`)은 기획 확인이 필요하다.
- **검증**: `-Suite Combat`, `-Suite Presentation`, `-Suite UIResolution`, `-Suite Workshop`(Status·Item·Equipment 검사), `-Suite CombatPolish`. 제작실 소환수 F6 시험으로도 본다(출혈 10스택 원거리 적 + 취약 1스택 근거리 적).
- **진행(Phase 2 wave 1, 2026-12-06)**: `DamageRules.TriggersBleed` → `BreaksFreeze` 이름 바꾸기(X17-15)만 wave 1(X16 묶음)에서 했다. 나머지는 wave 2.
- **진행(Phase 2 wave 2, 2026-12-06)**: 소환수 자동 공격 한 번 = 반응 동작 하나(`statusActionId`, X17-1). 다시 걸면 긴 남은 시간 유지(X17-2). 진입 일격 대상 `FindEntryStrikeTarget`이 사망·무적을 빼고 시전 조건(`CanCastSummonEntryStrike`)도 본다(X17-3). 0스택은 터지지 않고 지워진다(X17-4). 대상 우선순위 가득 찬 적 > 터뜨릴 수 있는 적 > 가장 가까운 적, HUD '터뜨리기' 예고(`PlayerStateUI.FullBurstReady`)가 같은 함수를 쓴다(X17-5). 진입 일격은 `max(entryStrikeDelay, linkMoveDuration + 0.05초)` 뒤(X17-6). 터짐 순서 출혈 → 취약(`StatusRules.ReactiveTypes`, 출혈 터짐은 같은 일격의 약점 노출을 받지 않는다, 제작실 상태이상 화면 '반응 규칙' 안내, X17-7), `IsReactive`는 그 배열 하나(X17-8). 장비 트리거 버프는 기본 공격·스킬 피해만(X17-9). 열린 설명창이 교대·장비 변경 때 다시 그린다(X17-10). 체력바 보호막 증감은 피해 흔적·회복 번쩍임을 내지 않는다(`UIBarMotion.Rescale`, X17-12). 교대 버프 이름은 `passive.label`(X17-13). `InventoryManager.summonEnhanceLevels`는 직렬화하지 않는다(X17-16). 6.4 결정: 우선순위 위와 같음, 터짐 순서 유지, 역병 운반자 확산은 적중당 한 번 그대로(X17-14 코드 없음). 검사: `SummonCombatPlaytest` '반응 규칙(X17)' 묶음·자동 공격·설명창 교대, `HealingFeedbackValidation`(보호막). 미룸: `reactionPower` 스냅숏, X17-15 나머지·17~19.
- **진행(Phase 3 wave 1, 2026-12-07)**: X17-17 — `InventoryManager.EquipStartingSummon`은 형 검사 뒤 강화 0·활성 칸을 먼저 정하고 `EquipMinion` 한 번으로 알린다(갱신 알림 1회). 검사 `PresentationRegressionCheck.VerifyCompanionChoices`(활성 소환수를 강화해 둔 뒤 마을 선택 → 고른 소환수 활성·강화 0·알림 1회).

### X18 회피 대쉬·애니메이션 잠금 한 벌로 — medium
- **무엇**: `MeleeDodgeController.CancelDash()`를 두고 입력 차단·사망·비활성화에서 부른다. 피격 밀림과 대쉬의 속도 경합을 없앤다. `PlayerController`의 옛 대쉬 경로를 퇴역해 대쉬 수치를 한 벌로 줄인다. `CancelPlayerAttack`에 hadSwing 가드를 둔다. 취소 복붙 5곳은 `InterruptAttack` 하나로 모은다. Idle/Walk 상태 패턴 3파일은 `bool?` 하나로 바꾼다. `HandPoseCatalog` 캐시를 고친다.
- **왜**: 대쉬로 문에 들어가 순간이동하면 옛 방 좌표로 끌려간다. 평타 뒤 0.3초 안에 대쉬 중 우클릭이나 Space를 쓰면 대쉬 애니 잠금이 풀려 Idle로 덮인다.
- **효과**: 문 이동 버그 4건과 대쉬 애니 끊김이 사라진다. 약 135줄이 지워지고, 취소 코드가 5벌에서 1벌로 준다.
- **작업량**: M + M · **선행**: X04 다음. 직렬화된 메서드명을 확인한다. 퇴역본은 Legacy `.txt`로 둔다.
- **검증**: `-Suite Combat`(`CombatMovementCheck` 리플렉션도 함께 고침), `-Suite Presentation`, Run Scene Transition Check, Tools/Necromander/Test Viper Equipment Binding, `-Suite Workshop`(EquipmentCheck).
- **진행(Phase 2 wave 1, 2026-12-06)**: 검사를 먼저 넣었다(`CombatMovementCheck` 평타 쿨다운 창 취소·손 포즈 중복·걷기 틱이 남은 고속을 덮음, `PlayerControlPlayModeCheck.VerifyDashLifecycle`). 대쉬 종료를 `MeleeDodgeController.StopDash`로 모으고 `CancelDash`를 입력 차단·사망·`OnDisable`에서 부른다(X18-1). 대쉬 중 피격 밀림이 속도를 덮지 않는다(X18-2). 대쉬 애니메이션은 1배속(X18-3, 결정 D3). 고속 넉백 보호 삭제(X18-4). `PlayerController`의 옛 대쉬 필드·`DashCooldown`과 `DashCooldownUI` 기본 모드 삭제(X18-5, 퇴역본 `Legacy/Runtime/Player/PlayerController.OldDash.cs.txt`). `CancelPlayerAttack`은 휘두름이 있을 때만 애니메이션을 되돌린다(X18-6). `PlayerController.InterruptAttack` 하나(X18-7). 상태 패턴(`PlayerAnimationState`·`IdleState`·`WalkState`)을 `bool? WalkingAnim`으로 바꾸고 Legacy로 옮겼다(X18-8). `HandPoseCatalog`는 중복·null 프레임에 던지지 않는다(X18-9). 주석 정리(X18-10). 남음: X18-11·12(미룸).
- **진행(Phase 3 wave 1, 2026-12-07)**: X18-11 — 플레이어 이동 속도 Dictionary(`SpeedModifierSource`)를 평타 걷기 배율 하나(`PlayerController.SetAttackWalkScale`·`ClearAttackWalkScale`, `SpeedMultiplier => _attackWalkScale ?? 1f`)로 줄였다. X18-12 — `PlayerEquipmentVisualController`는 `OnEquipmentUpdated` 구독 없이 `Update`의 참조 비교만 쓴다(`ViperHandBindingSmokeTest`는 `Update`를 직접 부른다). A-065 `IsOutOfCombat`·`lastCombatTime`·`RecordCombatAction` 삭제.

### X19 이동 안전 판정과 방 좌표 계약 — medium
- **무엇**: `SamplePosition`·`CalculatePath`에는 `AllAreas` 대신 에이전트 `areaMask`를 쓴다. 엘리트 미니 돌진의 착지점은 `GetSafeDestination`으로 구한다. 밀치기는 대상 엔티티의 수명에서 돌리고 스텝마다 `GetSafeDestination`을 쓴다. 순간이동은 `PlayerController.TeleportTo` 하나(문·맵 생성·제작실 시험·지도 클릭)로 모은다. `RoomInstance.WorldSize`를 노출하고, '지금 있는 방' 찾기 4벌은 `MapGenerator.CurrentRoom`을 먼저 쓴다. Health/Stat/Status 조회는 헬퍼 하나로 모은다. 분열체는 `CreateUnit`으로 만든다.
- **왜**: `roomSize`(로컬, 벽 두께 포함)는 월드 크기의 2배인데, 그 값으로 Bounds를 만들어 엉뚱한 방을 고른다. 그래서 엘리트 클램프, 충격파, 함정 화살, 보스 경계가 오염되고 분열체가 옆 방에 등록돼 방이 일찍 클리어될 수 있다. 소환수와 보스가 금지된 물·구덩이에 내려선다. 지도 클릭 순간이동은 안전 검사 없이 방 중심으로 이동한다.
- **효과**: 방 오판 약 5건과 착지 위반 약 5건이 고쳐진다. 공격마다 하던 씬 검색이 사라지고, 이동 규칙이 하나가 된다. 인라인 조회 체인이 약 50~70줄 준다(추정).
- **작업량**: M × 4 (L) · **선행**: X03과 같은 `SamplePosition` 규칙을 쓴다. 조회 헬퍼 치환은 피격 핫패스라 따로 확인한다.
- **검증**: `-Suite Dungeon`, `-Suite World`, `-Suite Combat`(`CombatMovementCheck`), `-Suite Performance`(선택).
- **진행(Phase 2 wave 1, 2026-12-06)**: 지상 NavMesh 영역 `Layers.GroundAreas`(UnsteppableArea 제외)와 `BaseEntity.WalkableAreas`, 맵 생성·방 이벤트·분열의 샘플을 바꿨다(X19-1 일부, 나머지 `AllAreas` 자리는 wave 2). 방 월드 좌표 `RoomInstance.WorldSize`·`WorldCenter`·`WorldBounds`와 `MapGenerator.RoomAt`(X19-3). 분열 적은 죽은 방을 `RoomAt`으로 찾고 `DataManager.CreateUnit`(분열 몸 프리팹을 그대로)으로 만들어 그 방에 등록한다(X19-6). 검사 `DungeonLayoutCheck`(방 좌표·물 칸·분열이 방에 남음).
- **진행(Phase 2 wave 2, 2026-12-06)**: 남은 `NavMesh.AllAreas` 자리(본마스터 워프·2페이즈 워프·도주·보스 전술 위치·엘리트·돌진 적 복구·`SummonFieldAgent`·제작실 시험 배치·바닥 보상·벤치)를 `WalkableAreas`·에이전트 `areaMask`·`Layers.GroundAreas`로 바꿨고, Baseline이 `Assets/Scripts`의 `NavMesh.AllAreas`(주석·`Layers.cs` 제외)를 실패로 본다(X19-1, 0곳). 엘리트 짧은 돌진은 비행 중 에이전트를 끄고 착지 직후 복구하며 착지점은 `SkillCombatUtil.GetSafeDestination`(X19-2). 보스 방 찾기는 `MapGenerator.RoomAt`(X19-3 (c)(d)). 방 크기·중심은 `WorldSize`·`WorldCenter`(보스 전술·궁수 보스·엘리트·화살 함정·방 이벤트·엘리트 아레나, X19-4·X20-16, 본마스터 `TryGetArenaRect`는 결정 4b로 유지). 내려찍기 고리는 보스 위치에서 가장 먼 방 모서리까지(`SlamReach`, X19-5, `slamWaveExpandTime` 1.8 유지). 플레이어 순간이동은 `PlayerController.TeleportTo` 하나(문·지도·스폰·제작실 배치, 몸과 Transform을 함께 옮김, X19-8). 지도 이동은 `MapGenerator.SafeArrival`에 내리고 암전 동안 입력을 막는다(`InputBlockOwner.MapTeleport`, 로딩 중 무시, X19-9·X24-4). 검사: `DungeonLayoutCheck` `VerifyMapTeleport`·`VerifyArrowTraps`·문 이동 몸 동기화, `EliteTelegraphCleanupCheck.VerifyMiniCharge`, `EnemyAIDecisionCheck` `CheckSlamReach`·`CheckLayerMasks`. `AIPatternSO.PlayerTarget()`(T25-target)을 더했고 호출처 전환은 wave 3·4.
- **진행(Phase 2 wave 3, 2026-12-06)**: `SkillCombatUtil.PushEnemy`가 걸음마다 대시 판정(`GetSafeDestination`)을 거치고 막히면 멈추며, 코루틴은 밀리는 적이 돌린다(시전체가 먼저 사라져도 끝까지, `onWallHit` 삭제, X19-7). 함정 가시 `targetLayer`가 머무름·솟음 순간에도 적용된다(X19-11 일부, `Find<T>`는 wave 4). 검사 `SummonCombatPlaytest` 밀기 두 건, `DungeonLayoutCheck.VerifyPushStopsBeforeWater`. 남음: 넉백 경직 만료 0.25초 < 밀기 시간(X19-D2, ponytail 주석).
- **진행(Phase 2 wave 4, 2026-12-07)**: 콜라이더에서 체력·상태·엔티티를 찾는 사슬을 `SkillCombatUtil.Find<T>`(TryGetComponent → 부모 → 자식)와 `CharacterStatus.Health`로 바꿨다(X19-10, 죽은 `IsEnemyAttacker`·`ResolveStat`·`ResolveHealth`·`MoveOverTime` 삭제, 검사 `DamagePipelineCheck.LookupsResolveTheSameBody`). 함정 가시도 `Find`를 쓴다(X19-11). `RoomFinalBlow.Track`의 자식 탐색은 맞는 코드라 그대로 둔다.

### X20 방 이벤트·보상·맵 생성 규칙의 단일 원본 — medium
- **무엇**: `MarkCleared(bool notify)`로 '문 열기'와 '클리어 알림'을 나눈다. 엘리트 스폰 실패에도 보스와 같은 가드를 둔다. Normal/Elite/Boss의 상자·포탈·적 등록은 공용으로 옮긴다. 보상 카드 수, 후보 판정, 카드 구성은 각각 한 곳에서 정하고, 제작실 요약도 같은 `VillagePool` 결과를 쓴다. 증강 보상은 상자에 넘긴다. 연결 규칙(`HasAccess`)은 한 곳으로 모으고 쌍둥이를 지운다. 방마다 `seed ^ gridPos`로 RNG를 만들어 웨이브와 스폰을 재현한다. 엘리트 후보 풀은 `EligibleFloorElites`를 쓴다. `RoomConnectivity.IsCombat`을 만든다.
- **왜**: 상점에 들어가기만 해도 회복된다(B-022). 엘리트 소환이 실패하면 공짜 진행이 된다(B-025). 새 기본형 소환수는 마을에 절대 나오지 않는데 제작실은 나온다고 표시한다(B-009 confirmed). 자동 검사는 런타임이 쓰지 않는 쌍둥이 연결 규칙을 검증한다. 같은 시드인데 적 구성이 매번 다르다.
- **효과**: 공짜 회복·클리어 경로 3개가 사라진다. 중복 약 130~150줄이 지워진다. 전투 방 정의가 4곳에서 1곳이 되고, 시드 하나로 층 전체가 재현된다.
- **작업량**: M × 3 (L) · **선행**: `MarkCleared` 호출부를 전수 확인한다. B-022·B-025는 Phase 0에서 먼저 한다. 마을 소환수 무작위화는 기획 결정이다.
- **검증**: `-Suite Dungeon`(같은 시드 2회 + 현재 씬 재생성), `-Suite World`, `-Suite Performance`(시드 907로 2회 로드해 웨이브가 같은지 보는 항목 추가), `-Suite CombatPolish`(바닥 보상), `-Suite Workshop`(MinionCheck 경고 케이스).
- **진행(Phase 2 wave 1, 2026-12-06)**: 방 연결 규칙은 `RoomConnectivity.PairDoors`·`HasAccess`·`IsCombat` 하나다. 보상 상자 `RoomRewardBox.SpawnFor`·`PlayOpen`, 포탈 `FloorProceedPortal.OpenFor`, 보스 체력바 `BossHPBarUI.ShowFor`, 슈퍼아머 `NormalRoomEvent.ApplySuperArmor`로 중복을 모았다. 증강 보상은 방 상자에 실린다(`ActiveAugment.TakePendingReward`). 방 무작위는 맵 시드·층·칸에서 정해진다(`RoomInstance.SpawnRandom`, X20-7). 층 군집 풀 `MapGenerationDataSO.ClustersForFloor`·`LastBossFloor`(가장 높은 층 보스가 게임 클리어, 몬스터 화면 '최종(게임 클리어)' 표시). 보상 후보 일치·상점 5개 상한 삭제·빈 소환수 보상 'None' 카드 삭제, `ShopRoomEvent`의 전역 검색 삭제, 보상 카드 수 상수 `RewardSelectionUI.CardCount`(X20-8, 검사는 `WorkshopMinionCheck`). 검사: `RoomTilemapCheck.VerifyDoorGraph`, `RoomEventRuleCheck`, `DungeonLayoutCheck`(시드 재현), `CriticalItemsCheck`, `WorkshopMonsterCheck` 26. 남음: X20-2 WorkshopTrial 자리(wave 2), X20-16~18(미룸), X20-19는 결정 D4로 유지. `InventoryManager.AddMinionOrIncreaseQuantity`는 호출 0(Phase 3 W1 삭제됨). `Monster Mask.prefab`의 `minionData`가 `Enemy Small Lion`을 가리키는지(가면 분열체 능력치)는 기획 결정이 필요하다.
- **진행(Phase 2 wave 2, 2026-12-06)**: `WorkshopTrial.PositionPlayer`가 `RoomConnectivity.IsCombat`을 쓴다(X20-2). X20-16은 X19-4에 흡수(화살 함정 조준이 방 안).

### X21 적 AI 브레인 정리(본마스터·엘리트·소환수 에이전트) — medium
- **무엇**:
  - 소환수 `ActionRoutine`의 perform 호출에 예외 보호를 넣고, 큰 적의 반지름은 대상 몸에서 계산한다.
  - 본마스터의 AimLock·`SafeDirTo` 폴백·그로기 점멸·게이지 가드·예고 정리를 고친다.
  - 엘리트 돌진 루프 3벌을 헬퍼 하나로, `ChargeStallDetector`를 하나로 합친다. Chase에 경로 갱신 간격을 두고, 슈퍼아머는 Init에서 건다.
  - 제작실에 노출된 무효·오해 AI 칸(`wallCheckRadius`, `phase2Threshold`, `RingLead`, `spawnTelegraph`, '반경'이라 적힌 지름)을 정리한다.
  - 본마스터 1·2페이즈가 복붙으로 공유하는 약 250줄을 `BoneMasterBrainBase`로 올린다.
  - 레이어 마스크 문자열 13곳 이상을 `Layers` 상수로 바꾸고, 매 프레임 돌던 `FindWithTag`를 없앤다.
- **왜**: 예외 하나로 소환수가 런 내내 숨은 채 멈출 수 있다(잠재). 도약의 AimLock 신호는 한 번도 재생되지 않는다. 복사본(돌진 3벌, 본마스터 2벌)이 이미 어긋나기 시작했고, 이것이 X03 같은 정리 누락의 배경이다. 제작실에서 바꿔도 효과가 없는 칸과 단위가 틀린 칸이 있다.
- **효과**: 잠재 버그 2종과 medium 약 8건을 고친다. 중복 약 250줄, 죽은 코드 약 100~150줄, 소환수 미사용 모드 약 130줄이 준다. 엘리트의 매 프레임 경로 계산이 사라지고, 제작실의 AI 칸이 모두 실제로 동작한다.
- **작업량**: L + M × 3 + L + S (XL) · **선행**: X03 다음. `FormerlySerializedAs`, DATA 키, `ProjectStructure`를 함께 고친다. 보스 AI 개편 방향(설정 SO + 런타임 브레인)과 맞춘다.
- **검증**: `-Suite Combat`(`BoneMasterCombatCheck`, `SummonCombatPlaytest`는 입력이 도착한 실행만 집계), `-Suite CombatPolish`, `-Suite Workshop`(Monster·Minion 검사), `-Suite ProjectContent`, 자동 점검, 제작실 엘리트 방 시험.
- **진행(Phase 2 wave 3, 2026-12-06)**: 본마스터: `CanTrackAim`은 순수 질의이고 조준 고정 신호 `PlayAimLock`은 추적이 처음 멈출 때 한 번(휩쓸기·엘리트 돌진 2곳, 도약은 '도약 지점 확정'에서 처음으로 난다, T16-A026·A019·A031), `SafeDirTo`·`Warp` 한 벌(보이는 방향 폴백·제자리 생략, A130·A128·A189), 미끄럼 거리 0 이하는 0, 점멸은 몸 하나만·숨기 복원은 켜져 있던 것만·2페이즈 무적 소유자 분리(A131·A188), 무적 중 카운터 게이지 불변(A185), 2페이즈 처형 카운터 뒤 Idle(A190, 손 확인), 예고 등록부 `BoneMasterTelegraphUtil.CleanupAll`(이름 검색 삭제, A015·A205), `BossCounterTelegraph.Run(gauge)`(A077·A133), 벽 마스크 `Layers.WallObjectMask`와 죽은 벽 검사 삭제(T25-masks), 타격음·착지 흔들림은 `PrepareAttack(state, result, sound, landing)`이 정한다(X22-7). 소환수: `ActionRoutine` 예외 보호(A043·A215), 교전 거리 = `MinEnemyGap` + 대상 몸 반지름(A033), 애니메이터 없는 시전체 수명(A139), 컴포넌트 캐시(A060), 판정창 `MinionSkillCaster.HitWindowOpener` 최소 0.05초(A150, 기본 공격 마무리에도). 마법사 폭발 칸은 '지름 (판정 반경은 절반)'(T21-A105), 마법사·유도 마법사 대상은 `PlayerTarget()`(T25-target, 남은 곳 `ChargerAIPatternSO`). 검사 `BoneMasterCombatCheck`(조준 경계·방향·워프·미끄럼·예고 정리·게이지·점멸·숨기·타격음), `SummonCombatPlaytest` 유지 묶음. 남음: 엘리트 돌진 헬퍼·`BoneMasterBrainBase`(wave 4), P1·P2 `SlideDistance` 중복.
- **진행(Phase 2 wave 4, 2026-12-07)**: 돌진 막힘 판정 `ChargeStallDetector` 한 벌(엘리트·돌진 적), 엘리트 일반·조준 돌진 루프 한 벌 `RunCharge`/`ChargeSpec`(끝난 이유 `ChargeEnd`, 늘 0으로 덮이던 반동 속도와 죽은 전조 분기 삭제 A-122·A-123, 콜라이더는 루틴마다 한 번 찾는다), `chargeTelegraphLength` 툴팁 정정(T19). 추격 경로 갱신 `BaseAIPatternSO.ThrottledSetDestination`을 엘리트 Chase·추격 돌진도 써서 엘리트의 매 프레임 경로 계산이 사라졌다(A-125·A-183). 엘리트·돌진 적 대상은 유효하면 유지하고 아니면 `PlayerTarget()`(`FindWithTag` 삭제, A-126·T25). 엘리트 충격파 고리는 대시 무적으로 피한다(사용자 결정 2026-12-07, `Layers.PlayerAndDashMask` 유지). 검사 `EliteTelegraphCleanupCheck`의 `VerifyChargeEnds`·`VerifyEliteChaseThrottle`·`VerifyShockwaveDashDodge`·슈퍼아머 순서, `EnemyAIDecisionCheck.CheckStallDetector`·돌진 적 대상 유지. Phase 3로 넘김: `BoneMasterBrainBase`(T22), 죽은 칸 삭제(T21), 죽은 `IsAttacking` 분기(T19-A057). `StartSpecialAttack`이 평타 코루틴을 직접 멈추는 자리는 지금 닿지 않아 그대로다.
- **진행(Phase 3 wave 1, 2026-12-07)**: T21 완료(본마스터 `wallCheckRadius`·`minRingTelegraphLead`·`RingLead` 삭제, `BossAIPatternSO` 페이즈 멤버 `phase2Threshold`·`currentPhase`·`UpdatePhase`·`OnPhaseChanged` 삭제, `GetTacticalPosition`은 궁수로 이동, `ProjectParameters.HiddenFor`에 돌진·궁수 엘리트의 상속 후퇴·선딜 칸(`ExecuteOverrideUnread`)과 궁수의 `chasePathRefreshInterval` 추가, 검사 `WorkshopMonsterCheck` 9), T19-A057(엘리트 죽은 `IsAttacking` 분기·`EnemyAIDecisions.Elite`의 attacking 인자·`EliteAction.None`), A111·A124(`EliteBossPatternLabel.Create`·`SetText` 하나) 완료. 부위 파괴 0 보너스(A21a)·`StateLastHitEventTime`·`Pattern*Label`·`_firstTickDone`·`DealCircle` excludeRadius(A21b)·호위 분기(A4b) 삭제. 정정: `phase2Threshold`는 `HiddenFor`에 들어 있던 적이 없다. BoneMasterBrainBase(T22/A21c)는 이번 웨이브 밖.
- **진행(Phase 3 wave 2, 2026-12-07)**: T22 완료: 본마스터 1·2페이즈 공통 기반 `BoneMasterBrainBase`(Assets/Scripts/SOData/AIPatterns) — 공통 칸 39개(wave 1에서 `wallCheckRadius`·`minRingTelegraphLead` 삭제 후)와 거리별 패턴 선택·카운터 전조·도약·패턴 종료를 한 벌로 합쳤다(A-030). 칸 이름이 그대로라 에셋 값·DATA 키 유지. 페이즈별로 남은 것은 상태 전환과 근거리 휩쓸기·찌르기, 1페이즈의 추격 제한·스폰 대기, 2페이즈의 집행. 기반 `Init`은 `BoneMasterController`가 아니면 throw하고 `_controller?.` 분기를 없앴다(A-129). SwapBrain(A-187)은 하지 않았다.

### X22 소리 경로 단일화 — medium
- **무엇**:
  - 적중음: `PlayerCombatSoundController`의 적 적중음 경로를 지우고 cue 79로 옮긴다. ComboFinish(cue 2)는 막타 전용 소리로 바꾼다.
  - 재생 경로: 원시 `AudioClip` `PlaySFX`를 `SoundClipGroup`으로 옮긴다. 적 공격음은 타격 지점에서 한 번만 낸다. `FeedbackRecipe`의 legacy 단일 클립 경로는 이관한 뒤 지운다. 소리 난수는 판정 난수와 분리하고, `SoundLog`는 `SoundManager.Played` 하나를 구독한다.
  - 설정: 볼륨 키를 상수로 두고 저장은 옵션을 닫을 때 한 번 한다. BGM 크로스페이드는 unscaled 시간으로 돌린다. 전투음 초기화는 HUD와 분리한다.
  - 함정 소리는 `EntitySoundSet`으로 옮긴다.
- **왜**: 평타 한 대에 같은 계열 소리가 3겹으로 나서 프레임당 6개·동시 재생 한도를 먹는다. 그래서 EnemyDeath 같은 신호가 잘린다(C-015 confirmed). 콤보 막타가 플레이어 피격음을 낸다(C-016). 원시 재생은 간격·우선순위·가청거리를 우회하고 `SoundLog`에 남지 않는다. HUD가 없는 씬에서는 전투음이 모두 꺼진다. ESC 정지 중에는 BGM 두 곡이 섞인 채 멈춘다.
- **효과**: 적중당 재생이 2~3개에서 1개로 준다. 소리 경로가 4갈래에서 2갈래가 되고, 모든 전투음이 SoundLog와 사운드 화면 판정에 잡힌다. 드래그 중 디스크 쓰기가 수십 회에서 1회로 준다. 함정 소리 6개를 제작실에서 편집할 수 있다.
- **작업량**: M × 3 (L) · **선행**: 카탈로그 값은 DATA에서 편집한 뒤 Tools > DATA 굽기를 한다. 직렬화 이름은 `FormerlySerializedAs`로 보존한다.
- **검증**: `-Suite Workshop`(SoundCheck), `-Suite ProjectContent`, `-Suite CombatPolish`, `-Suite Presentation`. F7 소리 탭에서 평타 1회가 1줄로 남는지 본다.
- **진행(Phase 2 wave 1, 2026-12-06)**: 모든 효과음이 `SoundClipGroup.PlayClip` 한 문을 지나고 `SoundClipGroup.Played`(clip·owner·what)로 알린다(X22-0, `SoundLog`는 이것만 구독). 적 적중음은 cue 79 한 겹이다(`PlayerCombatSoundController` 적중음 경로·`hitClips` 삭제, X22-1). 연출 카탈로그의 옛 단일 효과음 칸(`sound`·`volume`·`pitchVariation`)을 지우고 cue 2·4·79를 `audio` 묶음으로 옮겼다(X22-2). 플레이어 공격음 선택은 자기 `System.Random`을 쓴다(X22-3). 플레이어 소리 데이터는 `Player Melee` 프리팹에 연결하고 `GameManager` 주입을 지웠다(X22-4). 볼륨 키 상수와 옵션 닫을 때 저장(X22-8), BGM 크로스페이드는 unscaled 시간(X22-9), 사운드 화면 플레이어 보기의 적중음 안내(X22-14). 검사: `ArtDirectionPlayModeCheck`(적중당 한 겹), `FeedbackSetup.ValidateSound`, `PresentationRegressionCheck.VerifyBgmCrossfadeWhilePaused`, `WorkshopSoundCheck` 8단계. 남음: X22-6·7·11(wave 3), `SoundManager.PlaySFX`는 전달자로 남았다가 wave 4에서 지운다.
- **진행(Phase 2 wave 3, 2026-12-06)**: 적 공격음은 `BaseAIPatternSO.AttackRoutine`이 적중 순간 데이터 `AttackSound`로 한 번(비면 공용 근접음), `BaseEntity.OnHitEvent`의 `PlaySFX` 삭제(X22-6, 검사 `EliteTelegraphCleanupCheck.VerifyAttackSound`). 함정 소리는 소리 프로필 `TrapArrow`·`TrapBombBarrel`·`TrapSpike`(값 그대로)와 `EntitySoundSet.PlayNamed`(X22-11, 검사 `FeedbackSetup.ValidateSound`, 사운드 화면은 함정 프로필의 이름 바꾸기·카드 삭제를 막는다). 본마스터 타격음은 상태 이름이 아니라 패턴이 넘긴 값(X22-7). `SoundManager.PlaySFX` 호출 0곳(전달자 삭제는 wave 4).
- **진행(Phase 2 wave 4, 2026-12-07)**: `SoundManager.PlaySFX` 삭제(X22-5 남은 몫, `HITSoundPlay` 전달자는 B-061까지 남긴다).
- **진행(Phase 3 wave 1, 2026-12-07)**: X22-13 소리 부분 — 호출 0인 `SoundManager.HITSoundPlay(bool)`와 `ParabolaClip`·`PurchaseClip`을 지웠다(B8 포함).
- **진행(Phase 3 wave 3, 2026-12-07)**: X22-13 완료 — cue 80 `SoundVariation` 퇴역(카탈로그 칸·`FeedbackSetup.Default` case 삭제, 번호 유지, `RetiredCues`). Phase 2에서 미룬 `FeedbackSetup.cs:155` case도 이것으로 끝났다.

### X23 렌더링·연출: 논리 픽셀 기준과 책임 분리 — medium
- **무엇**:
  - 셰이더: 피해 숫자 잉크 그림자, 블룸, 태양 하이라이트, 디더를 640×360 논리 픽셀 기준으로 바꾸고, Noise·Dither·Swatch는 공용 include로 모은다.
  - 렌더 리그: UIHoverMotion 폴링 주입을 UI 쪽으로 옮기고, 바인딩되지 않은 Overlay 캔버스는 자동으로 바인딩한다. `PixelText`에 null 가드를 두고, `logicalSize` 0 라벨 61개에 값을 명시한다.
  - 연출: 적 반동을 `WorldSparkField`에서 `PolishFeedback.ResolvedHit`으로 옮긴다. `FeedbackCue` 배열 크기는 enum 최대값에서 계산한다. LowHealth 레시피에 null 가드를 둔다. 예고 점멸은 사망 때 멈추고, 플레이어 빙결 VFX를 연결한다.
- **왜**: Frame RT가 창 해상도를 따르므로, 장치 픽셀 단위 셰이더는 해상도마다 모양이 다르다. 4K에서 잉크 테두리가 사라지고 디더는 0.5px 잡음이 된다. 이는 AGENTS.md의 'UI 원본 1픽셀 = 논리 1픽셀' 원칙과 어긋난다(C-017 confirmed). 또 `FeedbackCue`를 하나 추가하는 순간 `ResolvedHit`이 `ApplyDamage` 안에서 IndexOutOfRange를 던져 플레이어 공격 피해가 들어가지 않는다(잠재 지뢰). 적 반동은 GPU 입자 클래스에 들어 있어서 입자를 바꾸면 함께 사라진다.
- **효과**: 7개 Game View 크기에서 논리 폭이 같아진다. 셰이더가 약 40줄 줄고 팔레트 좌표 하드코딩이 6곳에서 1곳이 된다. 전투 피해를 깨는 잠재 지뢰 1개와 연출 버그 4개가 사라진다.
- **작업량**: M × 3 + S × 2 (L) · **선행**: X27의 렌더 성능 작업보다 먼저 한다(같은 `WorldAtmosphere.shader`). 효과마다 캡처를 비교한다. 정적 구독은 도메인 리로드 ON을 전제로 한다.
- **검증**: `-Suite ArtDirection`([렌더링 검수](../픽셀아트_렌더링_검수.md) 캡처와 비교), `-Suite UIResolution`, `-Suite RenderBudget`, `-Suite Typography`, `-Suite World`, `-Suite CombatPolish`.
- **진행(Phase 2 wave 2, 2026-12-06)**: `FeedbackCue` 배열 크기는 enum 최대값 + 1(X23-1). 적 반동은 `PolishFeedback.ResolvedHit`(정적 구독, 방향 규칙은 옮기기 전과 같음)이 맡고 `WorldSparkField.Hit`은 입자만 낸다(X23-2·3). `PlayerFeedback`은 켜질 때 충전·준비·대쉬 상태를 맞춘다(X23-4). LowHealth 레시피 null 가드(X23-5), 빙결 파편이 색을 유지(X23-6), `DropLand`·`RarityGlow` 한 프레임 여러 번(X23-7), 친 소환수의 단계·색(X23-8), 사망 때 예고 점멸 정지(X23-9), 빙결 VFX는 프리팹 칸만(Resources 대체 삭제, X23-10). 피해 숫자 잉크·블룸·태양 하이라이트·화면 디더는 640×360 논리 픽셀 기준(배율 = 렌더 타깃 높이 / 360, `Dither Screen Fade.mat` `_PixelSize` 1, X23-11, 결정 D1). 공용 include `Assets/Shaders/PixelArt/PixelCommon.hlsl`(Hash·Noise·PaletteUV, X23-12, `FloorTravelBackdrop`은 자기 잡음 유지 D5). 호버 주입은 `UIHoverMotion.AttachToAllControls`(X23-13). `PixelText` null 가드(X23-14), 픽셀 단위 `PixelViewport.WorldUnitsPerPixel`(X23-16), `MissingGlyphs`는 제작판만(X23-17). 검사: `ArtDirectionPlayModeCheck.VerifyFeedbackOwnership`, `PlayerControlPlayModeCheck.VerifyFeedbackSeed`, `UiResolutionCheck` `VerifyEffectPixels`·`VerifyDetachedLabel`, `FeedbackSetup.Validate`(빙결 VFX 칸). 남음: X23-15(wave 3), X23-18~21·D6(미룸).
- **진행(Phase 2 wave 3, 2026-12-06)**: `WorldPixelAlignment.Bind`는 방 밖 첫 'Ground' 타일맵을 쓴다(X23-15, 검사 `DungeonLayoutCheck.VerifySceneGround`).
- **진행(Phase 3 wave 1, 2026-12-07)**: X23-21(= A14) — `CharacterVisualFeedback.SetShieldVFX`·`SetCCVFX`·`OriginalColor` 삭제(빙결 VFX 경로는 그대로). C-081 `FeedbackDistortionFeature`는 렌더 그래프 경로만, C-093 `WorldDepthOrder.MembershipVersion`, C-077 `VisualSquashStretch.PlayGuard`·`Squash()`·`DematerializeWithin`(A10의 VisualSquashStretch 부분, BaseHitBox·isRanged는 W2), C-030 `CameraTargetController` 조준 모드, C-059 `FloatingTextSpawner` Army 색 분기·`StatusEffectPalette.allyHitColor`·`Enemy Scarecrow.prefab`의 중복 `FloatingTextSpawner`를 지웠다.

### X24 UI 수명·미니맵·툴팁 — medium
- **무엇**: 미니맵 `RefreshMap`은 바뀐 방만 갱신하고, 닫힌 전체 지도는 열 때 그린다. 대화 UI가 해체될 때는 콜백을 버리고 `Forget`한다. 팝업 열림·닫힘 이벤트는 실제로 열고 닫았을 때만 보낸다. 키워드 호버는 `KeywordTooltipController` 하나로 통일하되, 좌표 변환과 마스크를 먼저 넣는다. 툴팁에 소유자 개념을 둔다. 상점 카드 흔들기는 `OnDisable`에서 원위치로 돌린다. 효과 없는 `startScale`을 지운다.
- **왜**: 전투 시작과 문 이동마다 방문한 모든 방 UI를 두 벌씩 다시 만든다. 이 비용은 층 진행에 비례해 늘고, Fader 암전 콜백 안에서 돈다. 씬 해제 중 NPC 상호작용이 사라지는 씬 위에 상점을 열 수 있다(C-020 plausible). 키워드 설명은 세 방식으로 구현돼 '충격파' 속 '격파'를 오탐하고 색을 하드코딩한다. 상점 카드가 최대 8px 어긋난 채 남는다.
- **효과**: 문 이동 프레임의 Instantiate/Destroy가 바뀐 방 수에 비례하게 된다(측정 필요). 해체 중 게임 로직이 실행되는 경로가 사라진다. 키워드 판정 규칙이 3개에서 1개로 줄고, 약 60줄, 파일 1개, 프리팹 컴포넌트 3개가 지워진다.
- **작업량**: M + S + M + M (L) · **선행**: X07(Fader 예외)을 먼저 하면 회귀 중 소프트락 위험이 준다. 이름 변경은 `FormerlySerializedAs`로 한다.
- **검증**: `-Suite Performance`, `-Suite Dungeon`, `-Suite Presentation`, `-Suite Typography`, `-Suite UIResolution`, `-Suite Workshop`(UI 스타일·SkinUses).
- **진행(Phase 2 wave 2, 2026-12-06)**: 대화 UI가 꺼지면 콜백을 버리고 `UIPopUpManager.Forget`, 입력 차단과 닫힘 알림은 그대로(X24-7). `PlayGreeting`은 일찍 끝나도 완료 콜백을 부른다(X24-8). NPC 팝업 열림·닫힘 알림은 `UIPopUpManager.Open` 성공·닫힘 콜백에서만(X24-9, 옛 `PopUpUI`·`ClosePopUpUI`·`CloseAll` 삭제). 보상 선택창은 실제로 열렸다 닫힐 때만 'Reward' 알림(X24-10). 상점 카드 흔들기는 `OnDisable`에서 원위치(X24-19). 지도 이동 입력 차단(X24-4)은 X19-9와 함께. 검사: `PresentationRegressionCheck.VerifyUiLifetime`·`VerifyCompanionChoices`(Reward 알림 수). 남음: 미니맵 부분 갱신·키워드 툴팁 통일(wave 3).
- **진행(Phase 2 wave 3, 2026-12-06)**: 전체 지도는 열렸을 때만 그린다(X24-1), 방 아이콘 `RoomInstance.MinimapIcon`(X24-2), 방 밖 플레이어 표식 범위(X24-3), '전체 지도 색' 직렬화 칸(X24-5, D4), 보상 카드 키워드는 `KeywordTooltipController` 한 길(X24-13, `RewardCard` 폴링 삭제), `KeywordHighlighter.FirstKeyword`(X24-14), `CommonTooltipUI.prefab` 죽은 컴포넌트와 `LocalizedSkillText` 퇴역(`Legacy/Runtime`, X24-15), 툴팁 주인 `Show(data, owner)`·`Hide(owner)`(X24-16), 재배치 생략(X24-17), 창 열림 `startScale` 삭제(X24-20, 곡선 이름표 '위치 변화 곡선'), `RoundedPlate.FocusInk`·`RimInk`(X24-21), 효과 재생기의 인라인 아이콘 늦은 조회(X24-22), `Tooltip.title`·`caption`·`NPCBase.displayName`(X24-26, `FormerlySerializedAs`). 검사 `DungeonLayoutCheck`·`MiniMapCheck`·`InventoryUICheck.CheckTooltip`·`VerifyRewardKeywordHover`·`PixelTypographyCheck.CheckInlineIconsAttachOrder`. 남음: 마우스가 멈춘 채 긴 설명을 휠로 내리면 키워드 툴팁이 옛 링크에 남는다(이동 이벤트가 없다).
- **진행(Phase 3 wave 1, 2026-12-07)**: HUD 빈 훅·죽은 캐시 — `PlayerStateUI.PopUpStateUI`·`CloseStateUI`·`SkillSlotUI.ArrowImage`·`SkillChangeButton`·`_hpFillImages`(C-044), `UIPopUpManager.IsOnBattle`과 전투 진입의 중복 지도 닫기(전체 지도도 Window라 `CloseWhere`가 닫는다), `DashCooldownUI.SetDashIcon`·`_lastCharges`(C-045), `SkillExplainSlotUI.SetEmpty`(C-046), `MainMinionSelectionUI.ToggleReadOnly`·`OnSlotSelected`(C-049), `EntityDirectionIndicator.ClearAimOverride` 삭제. C-058 — `TextEffectParser`가 태그 이름을 `range.preset`에 바로 넣고 `TextEffectType`·`TextEffectRange.type`을 지웠다.

### X25 제작실 표시를 런타임 판정과 일치 — medium
- **무엇**: 목록 ⚠, 표 요약, 비교 평균은 초안 값을 먼저 읽는다. 아이템 '꺼짐' 판정은 `CanOfferItem`과 같게 한다. 제작실도 `KoLabel` 범위(min/max 29개)를 적용한다. 반영 시점과 번역 대상 문구를 바로잡고, 대사 번역의 갈라짐을 검사한다. 마을 저작 조명은 `LightingPreview.Base` 슬롯에 두고, F7 조명 저장 대응표는 `LightingPreview.ToSettings`로 옮긴다. 상태이상 이름, 강화 비용 공식, 고정/비율 규칙은 원본 한 곳에서 파생한다. 소환수 강화 카드에 대시 피해 +20% 줄을 넣는다.
- **왜**: 소리 볼륨 3이나 음높이 0 같은 범위 밖 값이 저장·빌드까지 들어간다. 인스펙터는 잠겨 있고, 제작실은 `KoLabel` 범위를 읽지 않는다. 표에서 편집한 경고는 저장한 뒤에야 보인다. F8·F7 리셋이 마을 조명까지 지운다. 강화 카드는 실제 배율과 다르다(메인 소환수 7개 전부).
- **효과**: 선언된 범위 29개가 적용된다. 표를 편집하는 동안의 경고가 저장 결과와 같아진다. 규칙 원본 4개가 각각 1벌이 된다.
- **작업량**: M + S + M + S · **선행**: X12(초안 우선 값 헬퍼) 다음. 상태이상 이름은 `DesignerInspectorLabels.EnumLabel`을 바로 쓴다(6.3 #4 결정으로 라벨 사전이 모든 빌드에 남아 X09의 'EnumLabel 분리' 선행은 없어졌다).
- **검증**: `-Suite Workshop`(미저장 행 경고 수 단언), `-Suite Typography`, `-Suite ArtDirection`·`Presentation`(조명).
- **진행(Phase 2 wave 1, 2026-12-06)**: 초안 우선 읽기 `DraftStore.Pending`·`Refs`·`PendingOn`(X25-1). 장비 강화 트리·경고(X25-3)·아이템 경고(X25-4)·아이템 요약(X25-5)·소환수 경고·트리(X25-6)가 미저장 초안을 읽는다. 마을 소환수 선택은 `MinionSelectNPC.VillagePool`(기본형 앞 `RewardSelectionUI.CardCount`개, 결정 D2). 패턴 참조 필터(X25-7), 상태이상 이름(X25-18), 강화 카드 대쉬 피해 줄(X25-19, 결정 D3), `ShopRegistrySO.EnhanceCost`(X25-20), 새 검사 `StatReadRuleCheck`(`ItemAuthoring` 고정·비율 전용 표 대 `CharacterStat` 읽기, -Suite Combat, X25-21). 번역 화면에 `KeywordTextTable`(X25-11). 조명: `LightingPreview.Base`(마을 DATA 조명)·`Current`, F7·F8 복원은 `Active`만 지운다(X25-14, 결정 D1), 저장 칸 표 `LightingPreview.ToSettings`(X25-15), 연결 중 마을 문서는 로컬 `village.json`을 읽지 않는다(X25-16), 중복 `WorkshopId` 경고(X25-17). 남음: 나머지 X25(wave 2).
- **진행(Phase 2 wave 2, 2026-12-06)**: 몬스터 목록 ⚠·비교 평균·표 dps%/ehp%가 같은 등급 다른 적의 미저장 초안을 읽는다(X25-2, 방어 상한 `CharacterStat.MAX_DEF_PERCENT`). 제작실 숫자 칸이 `[Range]` > `KoLabel(label,min,max)` > `[Min]` 범위를 쓴다(`ProjectParameters.Range`, X25-9). 절벽 높이 반영은 '다음 층부터'(X25-10). 번역 대사의 빈 줄은 ko 같은 키 줄로 채우고 빌드는 순서·빈 줄을 경고만 한다(X25-12). 라벨 사전 중복 키 10개 정리와 `DesignerInspectorCheck.RunWordKeys`(-Suite Typography, X25-22). AI 탭은 패턴이 읽지 않는 상속 칸(`spawnTelegraph`, 본마스터 `wallCheckRadius`·`minRingTelegraphLead`)을 숨긴다(`ProjectParameters.HiddenFor`, T21·A-136, `RangedAIPatternSO.OnEnable`의 에셋 덮어쓰기 삭제). 몬스터 능력치 탭에 '적중 효과'(X16-5a). 검사: `WorkshopMonsterCheck` 7·9·13, `WorkshopSoundCheck` 범위, `ProjectDataBakeCheck.Dialogue`. 남음: 나머지 X25(wave 3).

### X26 현지화·문화권 — medium
- **무엇**: 런타임 `CultureInfo`를 `SubsystemRegistration`에서 Invariant로 고정한다. `GroundItem`의 `P0`와 `ItemEffect.Num`의 서식을 명시한다. 영어 지원 범위를 정한다. 지원하지 않으면 언어 선택을 숨기고 끝낸다. 지원하면 HUD·상점·튜토리얼·게임오버 리터럴(약 50개 문구)을 Loc 키로 옮긴다. 피해 숫자의 표시 문구와 분기 키를 분리한다.
- **왜**: de/fr/ru Windows에서 한 툴팁 안에 '1,5'와 '1.5'가 섞이고 NBSP 글리프 경고가 쌓인다(B-011 confirmed). English를 골라도 HUD·튜토리얼·상점은 한국어로 남는다. 게임 클리어 문구는 한국어 로캘에서도 'GameClear!'다. '아틀라스에서 글리프가 빠진다'는 주장은 반박됐다(`PixelFontAssetBuilder`가 `.cs`의 글자를 수집한다).
- **효과**: 모든 로캘에서 숫자 표기가 같아지고, 언어가 섞인 화면이 배포되지 않는다.
- **작업량**: S(고정·숨김) + L(번역 이관) · **선행**: 번역 범위는 사용자가 정한다. 문구를 더하면 Tools > UI > Rebuild Pixel Font Atlases를 실행한다.
- **검증**: `-Suite Typography`, `-Suite UIResolution`, `-Suite CombatPolish`(피해 숫자 색), OS 로캘 de-DE·tr-TR 수동.
- **진행(Phase 2 wave 1, 2026-12-06)**: 런타임 `RuntimeCulture`가 `CurrentCulture`·`DefaultThreadCurrentCulture`를 Invariant로 고정한다(에디터는 도메인 리로드마다, `CurrentUICulture`는 그대로, X26-1). 백분율은 `{x * 100f:0}%`(X26-2). `DialogueTableSO` 로캘 오류를 SO당 한 번 기록(X26-4). 검사 `PixelTypographyCheck.CheckInvariantNumbers`(de-DE). 언어 선택(X26 영어 범위)은 사용자 결정 대기라 wave 2로 남겼다.
- **진행(Phase 2 wave 2, 2026-12-06)**: 사용자 결정 X26 = A(한국어 우선, 2026-12-06). OptionScene 언어 줄(`Panel_LanguageOption`)과 `OptionManager` 언어 코드를 지웠고, Localization Settings 시작 선택기에서 `PlayerPrefLocaleSelector`를 뺐다(예전에 English를 고른 플레이어도 다음 시작은 ko). 시작 로캘은 실행 인수 `-language=` 다음 ko다. en 표·`DATA/LOCALIZATION`·제작실 번역 화면·`-language=` 인수는 남긴다. GameClear 문구는 그대로(X26-8). 검사: `PresentationRegressionCheck` OptionScene 블록(드롭다운 없음·PlayerPref 선택기 없음). **영어 로캘 범위(나중 작업)**: 영어 로캘에서는 플레이어가 보는 모든 글이 실제로 영어로 보여야 한다. 번역은 나중에 추가한다. 지금 번역되지 않은 곳: HUD·튜토리얼·상점·게임 오버의 하드코딩 문구 약 50개(예: `ShopPopupSlot` '판매 완료'·'구매'·'골드 부족', `ShopPopupUI` '보유 골드'), 콘텐츠 SO의 이름·설명(아이템·상태이상·소환수·장비 등 보상 카드 밖의 표시), 대사 DATA(ko만 있음). 목록은 [현지화 안내](../../Guides/현지화_안내.md)에도 있다. Phase 3: UI 표의 `Btn_Language` 키는 이제 쓰지 않는다.
- **진행(Phase 2 wave 4, 2026-12-07)**: X26-3(팝업 종류가 문자열 키)은 X16 wave 4의 `DamagePopupKind`로 마쳤다.

### X27 성능(측정 먼저) — medium
- **무엇**:
  - 생성·풀링: 사전 준비 풀에 이펙트를 반납하고 걷기 먼지를 풀링한다. 화면 밖 `FeedbackSurface`는 끈다. `WaitForSeconds`는 재사용한다.
  - 할당: `RaycastAll`·`Overlap*All`을 NonAlloc이나 List 오버로드로 바꾼다. 배포판 `Debug.Log`는 `[Conditional]` 헬퍼로 바꾼다.
  - 렌더: 월드 분위기 패스에서 양자화되는 항은 640×360 RT에서 한 번만 계산한다. 커스텀 스프라이트 셰이더를 SRP Batcher와 호환시킨다. `GroundShadowField`에 거리 컷오프를 둔다.
  - 제작실: 반사 결과를 캐시하고, 그리기 중 git 프로세스를 무제한 대기하지 않게 하고, 디스크 재읽기를 캐시한다.
- **왜**: 가장 잦은 이벤트인 걸음과 대시 연기마다 Instantiate와 Destroy가 일어난다(B-020 confirmed). 층 전체의 풀·횃불 수백 개가 매 프레임 Update를 돈다. 분위기 패스는 1440p~4K에서 같은 계산을 16~36배 반복한다(plausible, 미측정). 제작실 상세 화면은 그릴 때마다 git 2개를 메인 스레드에서 무제한 대기로 실행한다(2026-12-08 바로잡음: 삭제를 저장한 새 콘텐츠의 상세 — `PurgeRow`가 그려지는 화면 — 에서만이다. 웨이브 0 측정: 그 상세에서 다시 그리기 5번에 git 10회, 다른 화면 23개는 0회).
- **효과(측정 전 기대값)**: 걷는 동안 Instantiate/Destroy 0, 층당 Update 수백 회에서 화면 안 수십 회, 1440p 분위기 패스 프래그먼트 약 1/16. 모두 측정으로 확정해야 한다. 방 저장·삭제당 굽기 2회 → 1회는 이미 했다(Phase 2 X06-6, `ccedd807`, 검사 자동 점검 '카탈로그 · 방 저장 한 번에 굽기 한 번')라 Phase 4 계수에서 뺐다.
- **작업량**: L · **선행**: 같은 장비·시드·입력으로 기준선을 먼저 남긴다([전체 품질 개선 계획](../전체_품질_개선_계획.md) 4단계와 같은 방식). 의미 있는 항목만 진행한다. X23 다음에 한다.
- **검증**: `-Suite RenderBudget`(측정 파일에 GPU·CPU 모델 기록), `-Suite Performance`(시드 907), `-Suite CombatPolish`(`-AreaBurst -Runs 3 -MaxAreaFrameMs 16.7`), `-Suite ArtDirection`(단계마다 캡처 비교), 자동 점검.
- **진행(Phase 4 wave 0, 2026-12-08)**: 측정 하네스와 기준선(코드 변경은 측정·검사만). 벤치 행에 `cpu50`·`allocatedBytes50/Total`·`gcCollections`·`setPass50/drawCalls50/batches50`·개발 판 마커(`Instantiate`·LateUpdate 포함, `markers available:` 줄), 마을 분위기 끔/켬 엇갈림 2쌍과 `atmosphere-nobloom`, 혼전 `roster=`, 층마다 `feedbackSurfaces`, `-whatIf`의 1층 걷기(`floor-1-walk`)·2층 what-if 4변형. 스크립트: `-DevelopmentBench`(D4, `PixelBenchmarkBuild.RunDevelopment`), `Invoke-CrowdMatrix -WhatIf/-RunNumber/-SaveRoot`, `Invoke-PixelRenderPlayer -Size`, 실행마다 `machine-load.txt`(noisy = CPU>10%·GPU>5%), `Compare-CombatPolish -Prefix/-Cases/-MinSeconds/-Canary`(noisy·기준 구간 1.10배 초과 거부). 에디터 탐침(기록만): 걷기·대시 연기(마을·던전 생성 25·Instantiate 26, 발걸음 색 100회 GC.Alloc 200), 방별 미니맵 갱신(시드 907 8방, p90 4.59/4.80ms·생성 23·제거 23), 대시 착지·상호작용 GC.Alloc(1·1·0·2), 제작실 `WorkshopSelfCheck.Info` 줄(화면별 다시 그리기·git 0 검사 23개·열기 ms·2만 칸 칠하기 193ms·놓기 268ms·값 쓰기 ms·`ProjectGit.Runs`·`ProjectParameters.Traversals`·`WorkshopTooltip.Lookups`). 기준선 중 **하네스 결함 2개**를 찾아 고쳤다: 숨긴 창(`-WindowStyle Hidden`) 플레이어는 카메라를 그리지 않아(Draw Calls 0) 그동안의 `CombatPolish`·`Invoke-CrowdMatrix` 프레임 시간에 렌더가 빠져 있었다(이제 보이는 창 + Draw Calls 0이면 실패), 그린 실행의 광역 트리거 단계에 다른 타격이 섞여 `numbers`·스파크 대상 검사를 하한(≥64)으로 바꿨다(상자 자신의 contacts·affected=64는 그대로). 기계: RTX 3070 Ti + Ryzen 5 5600X(D1 기본값), 1920×1080 디스플레이라 1440p 대신 1080p. 사용자 앱(에뮬레이터·Discord·게임)이 03시 전까지 돌아 그때의 시간은 '한가할 때 다시 잴 것', 03시 이후 혼전·what-if 일부는 noisy=False. 그린 혼전 기준(배포, 한가함): crowd-64 p50 18~20ms·p99 22~503ms·SetPass 1200~1800, area-hit 최악 24~73ms(`-MaxAreaFrameMs 16.7` 3회 모두 초과), 개발 crowd-64 Physics2D.Simulate 10~23ms/프레임. **관문**: 통과 — R4(개발 LateUpdate −0.28ms), U4(−0.27ms), R3b(mpbRenderers 445), U3(표면 193~337개, BehaviourUpdate −30%), U6(crowd-64 Instantiate 0.11~0.66ms), X16-2e(Physics2D 10~23ms), X27A-7 WorldSparkField·PlayerStateUI(60초 혼전 GC 10~12회 + 개발 느린 프레임 GC), U8(미니맵 4.6~4.8ms > 2ms), W3(소환수 다시 그리기 67ms·Traversals 17), W6(아이템 열기 316ms), W7(방 목록 24ms, 자명), W8(칠하기 193·놓기 268ms), C-155(대용: 층 포탈 씬 활성→입력 반환 1.04~1.74s, 레인이 덮인 구간 분리부터). 실패(측정함 · 진행 안 함) — R1(분위기 1080p 0.31ms, 1440p 환산 ~0.55 < 1.0ms), R1b·R6(올리지 않음), R3(개발 던전 SetPass 48 < 100), B-145(대용 RefreshMap 최대 4.8 < 5ms), U5(area-burst 0.06·floors-burst 0.04 < 0.10ms, dungeon-crowd 개발 값 없음), W4(Lookups 21 < 50), W5(Viper 7ms·Traversals 1). 미측정 — X27A-7 BaseEntity(웨이브 1 뒤 프로파일러 캡처). 시간 관문(R4·U4·U3 release cpu50, U8, W6)은 한가한 PC에서 다시 확인한다. ArtDirection 캡처 462개 중 두 실행에서 바이트가 같은 것은 20개(이동 포탈 2·모션 18)뿐이라, 화면을 바꾸는 뒤 레인은 고정 프레임 캡처로 비교한다. 새 사용자 판단 거리: crowd-64의 SetPass 1200~1800(적 수에 비례)과 Physics2D 10~23ms는 웨이브 2·3 레인 범위 밖이다.
- **진행(Phase 4 wave 1, 2026-12-09)**: 개수로 증명하는 수정 3레인 + 막기 팝업. ① 걷기·대시 연기 풀(`AutoDestroyEffect.Spawn`·`Prewarm`, 씬별 `SceneEffectPool` 상한 8, `BodyAnimationEventRelay`·`MeleeDodgeController`가 Start에서 미리 채움, `DataManager`의 플레이어 연기 예열 삭제, `MapGenerator` 돌바닥 판정 캐시): Presentation `movement dust`에 마을·던전 Require(생성 ≥ 8·인스턴스 ≤ 미리 채운 수의 2배, 던전 할당 0). 배포 벤치 1층 걷기 서로 다른 인스턴스 25~28 → 0, 개발 판 걷기 Instantiate 30~31 → 4회/10초(ABAB 2바퀴, 얼린 wave 0 exe 대비). ② 질의 할당(`SkillCombatUtil.QueryFilter`와 리스트 오버로드: `ClampToWall`·`ClampBoxToWall`·`IsSafeBoxLanding`, 상호작용 `OverlapCircle` 버퍼, `EquipmentInventoryManager.ActiveEventBuffs(into)`, 원거리 적 예고선 `Raycast` 버퍼): Combat `gc-alloc` GetSafeBoxDestination 1 → 0·IsSafeBoxLanding 1 → 0·CheckForInteractable 2 → 0·ActiveEventBuffs 0(이제 측정), `EliteTelegraphCleanupCheck.VerifyRangedLane` 추가. 통합 중 찾은 남은 1회는 `PopupSystem.HideInteractionIcon`의 람다 클로저(지역 변수를 잡는 람다는 C#이 메서드 입구에서 표시 클래스를 만들어, 아이콘이 없어 바로 돌아가는 매 프레임에도 할당) — `FadeOutIcon`으로 옮겼다. 개발 판 혼전 alloc50 32마리 1760 → 1624B/프레임, 64마리 이동 4370·4082 → 4186·3942B(두 바퀴 같은 부호, 남은 몫은 다른 출처). ③ 제작실 git 캐시(`ProjectGit.Run` 비동기 읽기·시간 제한 `IOException`, `purgeBlockers` 캐시를 창 포커스 때 비움): 삭제된 새 아이템 상세 다시 그리기 5번에 git 10 → 0회(`WorkshopItemCheck` 11단계 `ProjectGit.Runs` Require, `ProjectDataBakeCheck` 시간 제한 케이스). ④ 피격 무효가 막은 한 번의 팝업 '0' → '막음'(`DamagePopupKind.Block`, 보호막 색·스타일, `DamagePipelineCheck`). 시간(p50·p99)은 이번 ABAB 대부분이 noisy(탐색기·Git 캐시·작업 중 CPU 16~91%)라 판정에 쓰지 않았고, 덜 시끄러운 둘째 바퀴에서 느려진 구간은 없었다. 검증: 오프라인 컴파일 5종 0 errors, `Baseline,Combat,Presentation,World,Performance,Workshop,ProjectContent,Typography -CompareTo inventory-p4w0`(에셋 차이 0·새 미해결 GUID 0), Combat·Presentation 재실행, ArtDirection, CombatPolish `-DevelopmentBench`. 웨이브 2 관문: 통과한 R4·U4·R3b만 진행(w2-shadow-mist-depth), R1·R1b·R6(분위기 캐시)과 R3(타일 SRP Batcher)은 'defer (measured)'.
- **진행(Phase 4 wave 2, 2026-12-09)**: 세 항목 중 R4만 남겼다. R4 그림자 거리 컷: `GroundShadowField`가 정렬 기준점(`SampledGround`)이 화면 + `ContactReach`(6.5칸) 밖인 그림자 주인은 `Renderer.bounds`를 읽지 않고 건너뛴다. 화면 근처는 예전 경계 검사 그대로라 더 그리는 그림자는 없다. 접점이 기준점에서 가장 먼 것은 마을·던전 모두 3.17칸(Tent_Center)이고 `GroundShadowRenderCheck`가 실제 씬에서 이 값을 넘으면 실패한다. 얼린 wave 1 exe와 ABAB 2바퀴(층 2개 × what-if 4회): 개발 판 LateUpdate의 그림자 몫(base − shadow-off 중앙값) 0.167 → 0.086ms(−48%, 관문 −50% 경계, 평균 −43%), 배포 cpu50은 noisy라 판정하지 않음. 되돌림(측정함): U4 가림 안개 후보 캐시(안개 몫 0.205 → 0.182ms, −11%: 층이 바뀐 지형을 다시 판정해야 해 매 프레임 검사가 남는다), R3b 안개 블록 복원(걷기 뒤 mpbRenderers 445 → 445). `ShadowContacts.csv`는 실행마다 다른 오브젝트·프레임을 표본으로 삼아(같은 코드의 ArtDirection·CombatPolish도 해시가 다름) 동일성 비교에 쓰지 않았고, 그림자 접점 검사와 캡처 검사가 통과한 것을 근거로 삼았다. 검증: 오프라인 컴파일 5종 0 errors, `World,Presentation`·`ArtDirection`·`CombatPolish -DevelopmentBench` PASS(첫 시도의 실패 3건 — 층 변경 지형 안개 복원, 마을 천막 접점 3.17 > 3 — 을 고친 뒤). 다음은 wave 3(U3·U6·X16-2e·X27A-7·U8·C-155·W3·W6·W7·W8).
- **진행(Phase 4 wave 3, 2026-12-09)**: 열 항목 중 여섯을 남겼다. U6·X16-2e 히트박스 풀: 플레이어 평타와 적 예고 히트박스가 `BaseHitBox.Spawn`(씬별 `SceneEffectPool` 상한 32)에서 나오고 `End()`·`EndAfter`가 반납한다(생애 상태·색·마스크·콜라이더·대상 캐시를 되돌림, `DamagePipelineCheck` `ReusedHitBoxHitsAgain`). 투사체는 풀이 아니라 X16-3b는 남는다. U3 표면 범위: `MapGenerator.UpdateSurfaceScope`가 현재 방과 표면 `visibleDistance` 안의 방만 `FeedbackSurface`를 켠다(`RoomInstance.SetSurfacesActive`, `ForceEnter`가 `SetCurrentRoom`을 부름, 벤치 `surfaceScope violations=0`). X27A-7 할당: `WorldSparkField` 카메라별 씬 캐시, `PlayerStateUI.RefreshSwapBuffs` 키 비교, 배포 판 `BaseAIPatternSO.ReadAttackClip` 같은 컨트롤러 조기 반환. X27A-8(클립 캐시)은 `SummonCombatPlaytest` 탐침이 클립 읽기 0바이트라 하지 않는다. U8 미니맵: 방 UI를 층마다 한 번 만들고 갱신은 보이기·색·위치만(`MiniMapCheck` 문 이동 생성 0·제거 0, `DungeonLayoutCheck.VerifyDoorTravel`). W7·W8 제작실: 방 초안 목록·도장 읽기 캐시, 복구 파일 0.5초 묶어 쓰기(`WorkshopDrafts.WriteSoon`·`Flush`), 지도 다시 만들기 증분 경로(`WorkshopPreview.SyncPieces`, 점검은 `Rebuild(true)`). 결과(얼린 wave 2 exe와 ABAB 2바퀴, 모두 noisy): 개발 판 Instantiate crowd-16 드롭 579 → 366·crowd-1 타격 12 → 0, 표면 몫(wf-surfaces-off) 0.12 → 약 0ms, crowd-8·16 B/프레임 −3~11%(초당 바이트는 fps가 올라 늘어 보임, GC 횟수는 같음), 미니맵 갱신 4.6~4.8 → 1.95~2.08ms(생성·제거 0), 놓기 232~262 → 95~107ms, 방 목록 19.5 → 16.4~17.2ms. crowd-64는 배포 cpu50 +1~3%(잡음 범위), 개발 판 Physics2D는 CPU 부하가 큰 한 바퀴에서만 올라 지켜볼 거리로 남긴다. 되돌림(측정함): W3 소환수 칸 표 캐시(Traversals 17 → 6이지만 다시 그리기 52ms 그대로), W6 몬스터 배선 캐시(열기 162~170 → 178ms, 아이템 열기의 실제 비용은 `ProjectParameterBindings.All()`), C-155 층 로드 우선순위를 덮인 뒤 되돌리기(덮인 구간 전환 ABAB 3바퀴 A 757~805 · B 742~795ms, 관문 −10%/150ms 미달). 검증: 오프라인 컴파일 5종 0 errors, `Baseline,Combat,Presentation,World,Dungeon,UIResolution,Performance,Workshop,ProjectContent -CompareTo inventory-p4w1` 38/38, ArtDirection, CombatPolish `-DevelopmentBench`, 되돌린 뒤 Workshop 재실행. 다음은 wave 4.

### X28 제작실 중복 헬퍼 통합 — low
- **무엇**: 아이템·몬스터·소환수·장비·소리 화면에 복사된 수명주기, 표 칸, 글리프 경고, 진화·강화 트리, 전용 복제 롤백을 `Skeleton.cs`의 작은 도우미로 뽑는다. 하나씩으로 줄일 것: Picker 세 벌, 시험 도구막대 패널 다섯 개, 분할 보기 두 벌, 미리보기 마커 풀 여섯 벌, 원자적 쓰기 두 벌. 경고색은 상수로 둔다.
- **왜**: 규칙 하나를 바꾸려면 6~7곳을 고쳐야 하는데, 이미 갈라졌다. 대사·번역 화면은 글리프 검사 사본을 받지 못해서, 제작판에서 쓴 글자가 게임에서 빈칸으로 나온다(D1-047 confirmed, 실제 버그).
- **효과**: 약 400~500줄이 지워진다. 새 화면이나 패널을 더할 때 고칠 곳이 하나가 된다. 진화 형태·강화 선택지 후보 필터(RefListRow refFilter)가 항목마다 BFS를 돌던 O(N²)에서 그리기마다 한 번 계산으로 준다(S6). 고르기 창(Picker)은 원래 O(N)이고 S7a는 쪽 골격만 합친다.
- **작업량**: L + M · **선행**: X05 다음. 검사가 누르는 버튼 id를 유지한다. 바뀌면 검사도 함께 고친다.
- **검증**: `-Suite Workshop` 전체, 자동 점검 화면 열기 묶음(`ScreenChecks`), `-Suite Typography`.
- **진행(Phase 3 wave 1, 2026-12-07)**: S3b(D1-077: `RoomWorkshopWindow.New(Template)`·`Selection.stampName`·`WorkshopDrafts.Exists`·`Save()` 별칭), S3c(D1-041/090: `WorkshopFiles` → `ProjectContentStore.ReplaceFile`, 읽는 곳 없던 `.bak` 백업 제거), S3d(`RoomWorkshopWindow.Pages.cs` 머리 주석이 실제 페이지 계약 — `RegisterPages` + `Session.cs`의 Here·Restore·Location + `StartContentTrial` 경고 줄 — 을 적는다), D1-102(`ProjectDataBake.PurgeBlocker` 통과 함수 삭제) 완료.
- **진행(Phase 3 wave 3, 2026-12-07)**: S1(D1-047·D1-063) — 대사·번역 미리보기·대사 표시 이름·마을 인사말 글꼴 경고(`WorkshopUI.GlyphLine`, `TextPreview`가 부름), 경고 문구 하나(`Skeleton.GlyphWarning`)로 5곳 통합, Skeleton 입력 줄 경고 두 벌 → `GlyphLine`, 검사 `ScreenChecks` "번역 · 글꼴 경고"(수정 전 FAIL 165/166 → 수정 후 PASS). S3a(D1-074) — `WorkshopUI.Error`·`Caution`·`Warn`, 리터럴 남은 곳 0. S7b(D1-072) — `WorkshopReturn` 패널 한 칸 + `OpenPanel`·`ClosePanels`. S7c(D1-080·D1-082) — 분할 보기 `OpenSplit`/`CloseSplit`, 실행 취소 줄 `DrawHistoryRow`. S8(D1-094) — `WorkshopPreview.MarkerPool`, 정적 `CellCorners`. S9a(D1-046/057 = X08-16) — 콘텐츠 검사 6개 `using static WorkshopStatusCheck;`와 전달 함수 삭제, 경고색 사본 3곳 → `WorkshopUI.Warn`, `MinionWarnings` internal 직접 호출. S9b(D2-062) — `ProjectDataBakeWindow.cs` 세 파일 분리. S9d(D2-060 나머지) — `PlaytestRegressionCheck.Run` 격리 가드. 미룸: S7a(고르기 창 `Pager`, wave 4), S9c(글꼴 단계 표, X23-20).
- **진행(Phase 3 wave 4, 2026-12-07)**: S4(D1-067·059·065·124) — `Skeleton`의 `PurgeContent`(파일까지 지우기 6곳), `RecordOpened`(연 기록 7곳), `PinButton`(고정 7곳), `ScrollToFocus`(경고 스크롤 4곳), `CloneForOwner`(패턴·스킬 전용 복제 롤백 2곳), 이름 정리 `IsVariant`·`Growth`·`DraftBadge`·`DisplayName`·`Removed`를 `Skeleton`으로, `OpenContent` 한 번 찾기. S5(D1-062·061) — 표 보기 `TableHead`·`TableName`·`TableWarnings`·`TableStepper`, `WorkshopUI.Choice`의 `tint`, `childCount-1` 0곳. S6(D1-060·058) — 제네릭 `Ancestors<T>`, 진화·강화 후보 필터를 그리기마다 한 번 계산(`EvolutionCandidate`·`UpgradeCandidate`·`UpgradeAncestors` 삭제), `DraftAsset<T>`, `HoverHelp`. S7a(D1-071) — `WorkshopUI.Pager`(Picker·IconPicker·SoundPicker 쪽 골격) 완료. 남음: S9c(글꼴 단계 표, X23-20 미룸). 표 보기의 `ResetMinions`만 표를 끄는 차이는 그대로다.

### X29 죽은 코드·잔재 퇴역 — low
- **무엇**: 5절의 목록.
- **왜**: 호출·구독·데이터가 없는데도 매 프레임 Update나 getter가 돈다(`ArcMovement`, 속도 버프 루프, `NearestTargetFinder` 레이캐스트). 살아 있는 기능처럼 보여서 새 코드가 잘못된 경로를 고르게 된다('생성 완료 이벤트', '패링 반사', 벽을 무시하는 이동 유틸). 일부는 켜면 고장 난다(`MonsterDeathHandler` 풀링). 제작실에서 고쳐도 효과가 없는 연출 번호가 6개 더 있다.
- **어떻게**: 영역별로 한 커밋씩 한다. 퇴역 코드와 도구는 AGENTS.md 규칙대로 루트 `Legacy`에 `.txt`로 메타와 함께 보관한다. 새 최상위 폴더를 만들면 거부 규칙도 더한다. 세이브 JSON 필드는 읽고 무시하게 남긴다. 열거 값은 번호를 명시하거나 그대로 둔다(정수 직렬화). 먼저 사전 점검 스크립트로 DATA에서 지울 필드 키와 대상 GUID 문서를 찾는다. 남아 있으면 그 문서 전체가 무시되기 때문이다([이관 계획](../제작도구_인게임_이관과_레거시_정리_계획.md) 8장 규칙). 사용자 결정 항목(5.3)은 결정한 뒤에 한다.
- **효과**: 프로젝트 코드 약 5,600줄(추정), 서드파티 DOTween 2,225줄, 저장소 약 31MB가 준다.
- **작업량**: M × 8 이상 (L) · **선행**: 같은 파일을 만지는 Phase 2 테마 뒤에 한다.
- **검증**: 오프라인 컴파일 5종, `-Suite Baseline -CompareTo`(이전 `asset-inventory.json`), `-Suite Save`(v2의 treasures·isShattered·quantity 호환), `-Suite Combat`, `-Suite Dungeon`, `-Suite Workshop`, `-Suite ProjectContent`, `-Suite ArtDirection`.
- **진행(Phase 3 wave 1, 2026-12-07)**: 참조 0 삭제를 마쳤다. A — A2(`MonsterDeathHandler` 좌표 계측·고장 난 풀링, `Legacy/Runtime/Entities/Enemy`), A3(`BaseEntity`·`AIPatternSO` 미사용 멤버, 런타임 상태 `[SerializeField]` 제거), A4a(`SetupLayers` Ally 분기), A4b(호위 분기), A5(`testMode_DisableAutoBattle`·미사용 `Layers` 마스크 5개), A7(`DamageEventBus` 회피·회복 이벤트), A8(`StatModifier`), A11(`ExecuteLegacyDamage`), A14, C-072/B8(`GameManager.SetTimeStop`·`IsTimeStopped`). B — B1(미니맵 타일 그리기, `Legacy/Runtime/Systems/MapGeneration`), B3(`OnMapGenerated`·`PrepareSpawnCells`·`GetRandomPrefab`, `MergeTilesToGlobal`·`EraseTilesFromGlobal`은 `#if UNITY_EDITOR`), B4(방 이벤트 무구독 UnityEvent, `BossRoomEvent.OnBossCombatClear`는 검사·벤치가 구독해 유지), B5(`DialogueTrigger`·`PlayEntryDialogue`, `Legacy/Runtime/UI/Dialogue`), B6(`_myTiles`·`ContainsCell`은 에디터 전용), B7(`InteractionPrompt`·`InteractNPC`·`ResetStock`), B8(맵·성장·UI·소리 부분), B15/X15-8a(`MapGenerationDataSO.wallTile`·`shadowTile`), B19(`Metamorphosis` 분기·`NotifyHandSlotSelectionComplete`·`techIndex`, 열거는 유지), B20(인벤토리 죽은 경로, 세이브 `isShattered`·`quantity`는 읽고 무시), B22(`isSuperEliteBox`), B24(X17-17), B25(번역 키 `Btn_Language`). C — C-030·044·045·046·047(`Legacy/Runtime/UI/Reward`)·049·058·059·070(`Legacy/Runtime/UI/Skin`)·077·081·093. D — D1-041/090·077·102, D2-035·040·066. 고아 YAML 키(프리팹·씬·SO에 남은 지운 필드)는 다음 저장 때 Unity가 버린다.
- **진행(Phase 3 wave 2, 2026-12-07)**: 선행이 필요한 삭제를 마쳤다. A — A1/A-084(`ArcMovement`, `Legacy/Runtime/Combat`), A6/A-080·A-143(`CharacterStatus` 속도 버프 루프·빈 보호막 폭발 훅·`LastAttackMissed`), A10(`BaseHitBox` 카운터 잔재, `isRanged`), A15/T14-A151·B10(`MinionSkillCaster`의 `damageState` 태그 모드·`effectState` 오버레이·`AnimPhase` 이동·`AttachVisual`·`PlayStateFitted`, `MinionAnimSet.effectState`·`damageState`와 `AnimPhase.offset`·`snap`·`movementCurve`, `Legacy/Runtime/Entities/Minion/MinionSkillCaster.UnusedModes.cs.txt` — 판정은 이벤트 창·이벤트당 펄스·폴백 셋), A21c(`BoneMasterBrainBase`). B — B12(단일 값 enum `BuffCondition`·`BuffTrigger`와 칸 `condition`·`trigger`, 조건형 버프의 "능력치 없음" 경고는 `…/reapplyDelay` 줄), B18(마우스 커서 매니저 4종·커서 SO 2개, B-080), B21(`EquipmentStatusPassive` 경로: 클래스·장비 매니저 질의 4개·`CharacterHealth` 발동 블록·제작실 종류 행·경고, `Legacy/Runtime/SOData/Define/Equipment/EquipmentStatusPassive.cs.txt`), B23(`isRedirected`·`isRanged`), B26(`SceneNames`). C — C-024·025·034·042·051·063·064·131(+146). 고아 YAML 키(소환수 SO의 `effectState`·`damageState`·`offset`·`snap`·`movementCurve`, 프리팹의 `LastAttackMissed`·Fader 옛 칸)는 다음 저장 때 Unity가 버린다.
- **진행(Phase 3 wave 3, 2026-12-07)**: C — 퇴역 연출 번호 10개(C-087·C-028, X22-13 cue 80: `RetiredCues`, 카탈로그 칸 삭제, `PolishFeedback` 가드 예산 분기 삭제, 열거형 번호 유지). D — 검사 헬퍼 사본(D1-046/057), `PlaytestRegressionCheck` 격리 가드(D2-060). 퇴역본 없음(코드 삭제와 카탈로그 칸 삭제뿐).

### X30 매니저 결합 축소와 어셈블리(장기) — low
- **무엇**: 사실과 다른 주석·필드·중복 호출부터 바로잡는다. `GameManager.Instance`는 `{ get; private set; }`로 바꾼다. `MapGenerator`의 지형 질의는 partial 파일로 옮긴다. asmdef 분할은 `InternalsVisibleTo`와 `#if` 경계를 정리한 뒤 측정해서 정한다.
- **왜**: `GameManager`는 79개 파일이 참조하는 서비스 로케이터이고 접근 경로가 두 갈래다. Singleton 주석은 초기화 순서를 거꾸로 설명한다. `MapGenerator`는 1,437줄이다. asmdef가 0개라 한 줄 수정에 약 9.7만 줄이 다시 컴파일된다. 다만 두 접근 경로가 어긋나 생긴 실제 버그는 없으므로, 대규모 분리는 미룬다.
- **효과**: 주석이 실제 동작과 맞고, 외부에서 싱글턴을 바꾸는 경로가 막히고, 파일 충돌이 준다.
- **작업량**: L · **선행**: Phase 0~3 뒤에 한다. 구조를 옮기기 전후로 `asset-inventory.json`을 비교한다.
- **검증**: `-Suite Baseline -CompareTo`, `-Suite Dungeon`, `-Suite Combat`, `-Suite Save`, 오프라인 컴파일.
- **진행(Phase 4 wave 4, 2026-12-09)**: 구조만(성능 주장 없음). X30-1 `Singleton<T>` 주석을 실제 순서로(Awake 순서는 정해지지 않아 다른 싱글턴 Instance는 Start·OnEnable부터 읽는다, 수동 싱글턴 20개, InitializeGame이 초기화하는 다섯과 OnEnable이 스스로 하는 Camera·HitStop), `persistAcrossScenes`와 DontDestroyOnLoad 갈래 삭제(YAML 15줄은 고아 키로 둔다). X30-2 GameManager의 `cameraManager`·`hitStopManager` 칸·조회·중복 `Initialize` 삭제(둘 다 OnEnable에서 하고 다시 불러도 같다). X30-3 `DataManager` 요약 고침, `BOSS_MINION_DATA`·빈 `Initialize` 삭제. X30-4 `GameManager.Instance`·`MapGenerator.Instance`는 `{ get; internal set; }`(에디터 검사는 InternalsVisibleTo로 끼운다). X30-5 런타임 `GameManager.Instance.inventoryManager` 7곳 → `InventoryManager.Instance`(필드는 런 성장·세이브 검사가 쓴다). X30-6 `MapGenerator` 지형 질의를 `MapGenerator.Terrain.cs`(partial)로, X30-7 맵 메뉴 두 개를 `Assets/Editor/Map/MapGenerationMenu.cs`로(같은 메뉴 경로, 본 파일 1,345 → 1,136줄). A13 집행 예고선의 꺼 두던 `AmbientOutlinePulse`(cue 16)·LowerEdge/UpperEdge LineRenderer와 `ExistingFeedbackCue.ExecutionLane`·카탈로그 행·`BaseHitBox.Awake` 끄기 블록 삭제(`PlaytestRegressionCheck`: LineRenderer 없음). C-056 본마스터 `CounterGaugeBarUI`를 프리팹에서 직접 연결(fillImage·gauge·UI_HpbarWhite)하고 자동 탐색·Resources 폴백 삭제(`BoneMasterCombatCheck.VerifyCounterGaugeBar`). S9c·X23-20 글꼴 단계 표는 `PixelFontAssetBuilder.Faces` 한 벌(굽기·카탈로그·Typography가 읽고 `PixelText.ChooseFace`와 일치를 검사, 아틀라스 다시 굽지 않음). 검증: 오프라인 컴파일 5종 0 errors, `Baseline,Combat,Presentation,World,Dungeon,Workshop,ProjectContent,Typography -CompareTo inventory-p4w3`(에셋 차이 = 새 스크립트 2·지운 참조 3·스프라이트 참조 1·Resources.Load 1, 새 미해결 GUID 0), ArtDirection. 첫 실행의 Presentation `CameraImpact` 조준 투영 실패(< .002) 1건은 같은 코드로 다시 돌린 Presentation이 통과했다(바꾼 두 `Initialize`는 다시 불러도 같은 동작이고 마을에는 HitStop이 카메라의 것 하나뿐이라 부하에 따른 흔들림으로 본다). G 안내 NPC는 사용자 결정(2026-12-10)으로 지금처럼 둔다.
- **마감(Phase 4, 2026-12-10)**: 얼린 wave 0 exe(`%TEMP%/NecromanderPerf/f166026e-p4w0`, A0)와 마감 exe(`…/p4close`, C, main `6c2c51b2` + 이 커밋의 문서·검사 변경)를 같은 기계·같은 시간대에 번갈아 쟀다(`abab-close/{A0,C}{rel,dev}`, 혼전 행렬 20초·큰 혼전 20초·층 2개 what-if 10초 × 2바퀴, 화면 플레이어 1280×720·1920×1080 × 2바퀴, 전환 × 3바퀴). 기계 RTX 3070 Ti + Ryzen 5 5600X, D3D11, 시드 907. 첫 바퀴는 A0·C 모두 탐색기·Git 캐시 부하(CPU 51~99%)라 배포 시간은 둘째 바퀴(noisy=False 또는 CPU 11~12%)로 판정했다. **배포 p50/p95/p99 ms(A0 → C)**: 던전 1.56/1.85/2.10 → 1.39/1.59/1.70, crowd-16 타격 4.54/5.54/6.49 → 4.55/5.48/6.24, crowd-64 타격 13.91/17.23/20.31 → 14.85/18.63/22.95, crowd-64 드롭 14.28/28.34/54.97 → 15.35/28.85/37.36, 2층 2.17/2.92/4.52 → 2.15/2.83/3.45, what-if base-1 2.10/2.62/3.15 → 1.98/2.56/3.15. 최장 프레임은 구간마다 한 번 튀는 값이라 양쪽으로 흔들린다(crowd-64 타격 228 → 162ms, crowd-16 드롭 19 → 153ms, 던전 6.2 → 6.0ms). 화면 플레이어 p95 1.5~1.9ms·SetPass 111~119는 같고, 전환의 입력 반환(3바퀴 중앙값 ms)은 마을 1011 → 1028·첫 던전 1798 → 1774·층 포탈 4311 → 4311·보상 복귀 534 → 537·던전 재방문 1610 → 1517로 같다. **개발 판 계수(2바퀴 중앙값)**: 층 cpu50 −20~35%, 층 B/프레임 1700~2470 → 1450~1600, 1층 걷기 Instantiate 29 → 4.5, crowd-64 타격 Instantiate 570 → 355·B/프레임 51.4k → 47.6k, crowd-64 Physics2D 2.7~5.3 → 2.5~6.1ms(그대로). 판정: 배포 시간에서 회귀는 없고(crowd-64 +7%는 CPU 11% 실행이라 잡음 범위), 개선은 개발 판 계수로 확인된다. **남긴 것**: wave 1 연기 풀·질의 할당·제작실 git 캐시·막기 팝업, wave 2 R4, wave 3 U6·X16-2e·U3·X27A-7·U8·W7·W8, wave 4 X30·A13·C-056·S9c. **되돌림(측정함)**: U4, R3b, W3, W6, C-155. **진행 안 함(관문 미달로 측정함)**: R1, R1b, R6, R3, B-145, U5, W4, W5. **미측정**: X27A-7 BaseEntity, X27A-8(탐침이 0바이트라 안 함), X16-3b 투사체 풀. 사용자 판단으로 남는 것: crowd-64 SetPass 1150~1430·Physics2D, area-hit 최장 프레임 예산. 검증: `Baseline,Performance,ArtDirection -CompareTo inventory-p4w4`(새 미해결 GUID 0), RenderBudget PASS(cpu95/gpu95 ≤ 13.3ms, p99 ≤ 16.7ms), CombatPolish `-DevelopmentBench` PASS. 첫 ArtDirection의 마을 문 이동 도착 위치 실패(목적지에서 0.2칸 초과) 1건은 CombatPolish 안의 같은 검사와 다시 돌린 ArtDirection이 통과해 간헐로 본다. 다시 나오면 원인을 보도록 실패 문구가 실제 위치와 목적지에 겹친 콜라이더를 찍는다(`PresentationRegressionCheck.VerifyFloorDeparture`).

---

## 4. 단계별 실행 순서

**공통 규칙**
- 커밋은 테마 하나(또는 Phase 0의 묶음 하나)에 하나다. 코드, 문서, 다시 구운 에셋, 검사 수정을 같은 커밋에 넣는다. 예외는 `.gitattributes` renormalize와 SO 일괄 재직렬화다. 이 둘은 기계적 변경이라 따로 커밋한다.
- 단계마다 오프라인 컴파일(`dotnet build Assembly-CSharp-Editor.csproj`)과 그 단계를 직접 검사하는 빠른 스위트 하나를 돌린다. Windows 빌드를 포함하는 무거운 스위트와 전체 회귀는 Phase 끝에 `-Suite A,B,C` 한 번으로 묶어 돌린다.
- 동작이 바뀌는 수정은 고치기 전에 검사 케이스를 먼저 넣어 FAIL을 확인한다.
- 실행용 Windows 빌드는 사용자가 요청할 때만 만든다. `-Suite Windows`와 `-IncludeWindowsBuild`는 검증용 빌드다.

| Phase | 목표 | 포함 | 완료 조건 | 검증(Phase 끝 한 번에) |
|---|---|---|---|---|
| **0 즉시 버그 수정** | 플레이어가 겪는 high 13건과 한 줄 medium 12건을 없앤다 | X01(값·가드), X02, X03, X04(Phase 0 범위), X05, X06(버튼·스킨 도구), X08의 D2-025, 2.1 표 | ① high 13건마다 수정 전 FAIL하던 검사가 수정 후 PASS한다. ② 배포 프리팹·씬의 디버그 값이 0이다. ③ 현재 DATA 그대로 `-Suite ProjectContent`가 PASS한다. ④ 오프라인 컴파일 0 errors | `-Suite Combat,CombatPolish,Save,Dungeon,Presentation,UIResolution,Workshop,ProjectContent`, Run Scene Transition Check, Verify Debug Start Floor, Tools > 제작실 > 자동 점검 |
| **1 안전망·경계** | 같은 종류의 결함이 다시 들어오지 못하게 막는다 | X01(빌드 게이트), X07, X08(나머지), X09, X10, X11, X12, X13(T10·T11), X14, X15(`.gitattributes`·manifest·아틀라스·ARTIST) | ① 플래그를 켠 복사본에서 `BuildWindows`가 FAIL한다. ② Baseline에 비제작판·제작판 플레이어 스크립트 컴파일 단계가 있고 0 errors다. ③ Build Report에 `Galmuri*.ttf`·DOTween이 없다. ④ 기획 값을 저장한 상태에서도 Baseline·Presentation·Workshop이 PASS한다. ⑤ 레지스트리에 없는 이름을 로드해 저장해도 원문이 남는다. ⑥ `git diff`로 `.asset` 내용이 보인다. ⑦ 멈춤 하나가 Workshop 결과 전체를 지우지 않는다 | `-Suite Baseline -CompareTo`, `-Suite Windows`, `-Suite RenderBudget`, `-Suite Save,Workshop,ProjectContent,Typography,UIResolution,ArtDirection,Dungeon,World`, 오프라인 컴파일 5종 |
| **2 구조 정리** | 버그를 함께 고치는 구조 개선 | X04(입력 백엔드), X06(나머지), X13(T12·T13), X16~X26 | ① 테마별 검증 PASS. ② Baseline 비교에서 새 미해결 참조가 0이다. ③ 동작이 바뀌는 항목(밸런스·게임 규칙)은 6.4의 결정을 반영했다 | 테마별 스위트 + Phase 끝 `-Suite Combat,CombatPolish,Dungeon,World,Performance,Presentation,UIResolution,Typography,ArtDirection,Workshop,ProjectContent,Save` |
| **3 삭제·단순화** | 죽은 코드·잔재·중복을 걷어낸다 | X15(패키지·에셋), X21(공통 기반·죽은 칸), X28, X29, X07(잔재) | ① Baseline 비교에 의도한 삭제만 나온다. ② 오프라인 컴파일 5종 0 errors. ③ 옛 v2 세이브가 읽힌다(퇴역 필드는 무시). ④ 퇴역본이 Legacy에 `.txt`로 있고 거부 규칙이 맞다. ⑤ [작업·검증표](../작업_검증.md)와 AGENTS.md의 경로가 실제와 맞다 | `-Suite Baseline -CompareTo`, `-Suite Save,Combat,Dungeon,Workshop,ProjectContent,ArtDirection,RenderBudget`, 오프라인 컴파일 5종 |
| **4 성능·장기 구조** | 측정한 병목만 고치고 결합을 줄인다 | X27, X30 | ① 같은 장비·시드·입력의 전후 p95·p99·최장 프레임이 남아 있고, 측정 파일에 GPU·CPU 모델이 있다. ② 개선되지 않은 항목은 되돌리거나 미측정으로 표시했다 | `-Suite RenderBudget,Performance,CombatPolish,ArtDirection`, `-Suite Baseline -CompareTo` |

Phase 1 진행(2026-12-06): wave 1·2(X07, X08 대부분, X09 대부분, X10 가드, X11, X12, X14, X15-1~6)와 wave 3(X10 치환·정적 리셋, X13 T10·T11)을 마쳤고, wave 4는 문서 마감(작업·검증표 빌드 경계 행, 툴 사용 가이드 방 삭제·붙여넣기·저장 태그, 이관 계획 9장)을 마쳤다. 각 테마의 **진행** 줄을 본다. wave 4의 Unity 작업(아틀라스 다시 굽기 X15-3d `80e458ad`, SOData 일괄 재직렬화 X15-7 `06ee8373`)과 마감 스위트(Typography·Save·Workshop·ProjectContent·Windows·RenderBudget)도 마쳐 **Phase 1을 완료했다**(2026-12-06). RenderBudget의 창 검사 기대값은 렌더 타깃이 창 해상도를 따르는 현재 설계에 맞췄고, 첫 측정의 Analytic-Low p99 17.7ms는 재측정에서 2.7ms라 측정 소음으로 본다(프레임 시간 상한 확정은 X08-15b). Phase 1 밖으로 미룬 것: X07-4(새 시드 재시도), X08-15b(프레임 시간 상한, 기준 장치 측정 뒤), X08-16·X10-D(X28), X09-11(회사·제품명·번들 ID, 6.4), X12-11·X12-15, X13 T12·T13(Phase 2), X14-6(X04), X15-4c·4d·8·9.

Phase 2 진행(2026-12-06): wave 1(X16 피해 파이프라인 핵심, X18 대쉬·애니메이션, X20·X19 일부 방 규칙·좌표, X22 소리 문, X25 제작실 초안 우선·조명 기본값, X26 문화권, X04-1·2·3·4·6, X06-3·5~8)을 마쳤다. 각 테마의 **진행(Phase 2 wave 1)** 줄을 본다. wave 2(X16-2b·4b·4c·5a·7d, X17 대부분, X19-1·2·3·4·5·8·9 — `NavMesh.AllAreas` 0곳, X20-2·16, X23 대부분, X24-4·7·8·9·10·19, X25-2·9·10·12·22·T21, X26 언어 선택(결정 A), X04-3·7, X06-2·4)도 마쳤다(**진행(Phase 2 wave 2)** 줄). wave 3(X21 본마스터·소환수 에이전트, X19-7 밀치기, X24 미니맵·툴팁, X16-6 적 소리 데이터, X22-11 함정 소리 프로필, X13 T12·T13 방 조립 한 벌, X04-5 Input System만, X06-1, X23-15, 커밋 `84edbf2a`)와 wave 4(X16-7 피해 입구 하나·`DamagePopupKind`, X19-10·11 몸 찾기, X21 돌진 한 벌·추격 경로 간격·대상 규칙·충격파 대시 회피 결정, X22-5, X26-3)도 마쳐 **Phase 2를 완료했다**(2026-12-07). 마감 스위트(2026-12-07)는 모두 PASS다: `-Suite Baseline,Combat,Presentation,Dungeon,World,UIResolution,Typography,Workshop,ProjectContent,Save`, `CombatPolish`, `ArtDirection`, `-DataOverlay Tools/Verification/DesignerValues`의 `Workshop,ProjectContent`, `Windows`, `RenderBudget`(RTX 3070 Ti, 초안 예산 안). `Performance`는 wave 3 마감에서 돌렸다. Phase 2 밖으로 미룬 것은 설계의 미룬 목록(X16-2d·2e·2f·3b, X17-17~19, X18-11·12, X19-D1~D3, X20-17·18, T14-A151·A097, T19-A057, T21·T22 공통 기반·죽은 칸, X22-10·12·13, X23-18~21, X24-6·11·18·24, X25-8, X06-9~11, X13-7·8, X26-6)이다. 남은 수동 확인: ① 제작실 입력 칸과 F7 튜닝 칸의 한국어 IME(X04-5) ② 본마스터 2페이즈 시험에서 처형 일격을 카운터한 뒤 Idle로 돌아옴(T16-A190) ③ 'Tools/연출/프리팹 배선 확인 및 누락 연결'을 두 번 돌려 git 상태가 깨끗함(X06-1) ④ 저장된 Variants 방을 고치지 않고 다시 저장해 프리팹 diff가 없음(X13-1) ⑤ VillageScene 대화 미리보기를 끄고 Ctrl+Z로 되돌림(X06-2) ⑥ 컴파일 오류 상태로 자동 점검을 부른 뒤 고치고 플레이해 일반 씬으로 들어감(X06-8) ⑦ F6 › F7 › 소리에서 평타 한 번이 '플레이어 · 공격'과 '게임 행동 · 타격음 층 분리' 한 줄씩(X22-0) ⑧ 엘리트 방 시험(`WorkshopTrial.PlayFoe`, Charger Elite)에서 돌진 멈춤 자리와 추격 돌진의 0.12초 경로 갱신 손맛(X21 T19) ⑨ 실제 프로젝트를 처음 열 때 손으로 쓴 함정 소리 `.asset`·프리팹 YAML이 다시 쓰이지 않음(X22-11). 굵은 글꼴(Emphasis)의 ǥ↔와 큰 글꼴(Large)의 ǥ›⚠는 원본 글꼴(Galmuri11-Bold·Galmuri14)에 없어 아틀라스를 다시 구워도 채워지지 않는다(ǥ는 NavMesh 에셋의 이진 잡음).

Phase 3 진행(2026-12-07): wave 1(참조 0 삭제 — X29 A·B·C·D의 바로 지울 것, X21 T21·T19-A057·A111·A124, X18-11·12, X17-17, X16-2d, X22-13 소리, X23-21, X28 S3b·S3c·S3d)을 마쳤다. 각 테마의 **진행(Phase 3 wave 1)** 줄과 5.1·5.2 아래 처리 줄을 본다. 퇴역본은 `Legacy/Runtime/Entities`·`Systems`·`UI`(목록은 `Legacy/README.md`)이고, 지운 필드의 고아 YAML 키는 다음 저장 때 Unity가 버린다. 사용자 결정(A12 조준선·돌진 레인, 궁수 엘리트, `VillageDebugLoadout`, 보물, `RewardCategory`, D2-088)은 아직 열려 있어 wave 1은 기본값(모두 유지)을 따랐다. 검증(2026-12-07): 오프라인 컴파일 5종 0 errors, `-Suite Baseline -CompareTo`(Phase 2 마감 인벤토리, 차이는 의도한 삭제뿐: 스크립트 6개 퇴역·Scarecrow 중복 `FloatingTextSpawner`·`MapGenerationData`의 `wallTile`·`shadowTile` 참조, 새 미해결 GUID 0), `Combat,Presentation,Dungeon,World,Save,Typography,UIResolution,Performance`, `Workshop,ProjectContent`(자동 점검 165/165, `-DataOverlay Tools/Verification/DesignerValues`로도 PASS), `CombatPolish`, `ArtDirection` 모두 PASS. 수동 메뉴: `Tools/Necromander/Test Viper Equipment Binding`·`Apply Viper Family Visuals`·레지스트리 새로고침 통과, `Tools/Village/Verify Minion Evolution Line`은 오래전(1fbb2b02)부터 같은 계열 재장착 거절에 걸려 실패하던 검사 쪽 가정을 고쳐 통과(활성 칸 직접 장착, 마을 버튼마다 칸 비우기).

Phase 3 wave 2(2026-12-07): 선행이 필요한 삭제를 마쳤다 — 본마스터 공통 기반 `BoneMasterBrainBase`(X21 T22, A-030·A-129), 피해 계약 `isRedirected`·`isRanged`와 `BaseHitBox` 카운터 잔재(B23, A-083), 소환수 시전자 미사용 모드(A15/T14-A151·B10), 장비 `EquipmentStatusPassive` 경로와 단일 값 enum(B21·B12), 플레이어 프리팹의 `ArcMovement`·Debuff 터미널·`CharacterStatus` 죽은 멤버(A-084·C-051·A-080·A-143), 마우스 커서 매니저(B18/B-080), 화면 커튼 전용 `Fader`·`SceneLoader` 죽은 필드와 진입점·`CaptureAsync`(X07-8, C-024·025·034·042·063·064, B26), `TitleCrystalBall` 중복 갱신(C-131·146). 각 테마의 **진행(Phase 3 wave 2)** 줄과 5.1·5.2 아래 처리 줄을 본다. 퇴역본은 `Legacy/Runtime/Combat`·`Entities/Minion`·`Managers/Mouse`·`SOData/Define`·`UI/Debuff`와 `Legacy/Assets/SOData/MouseCursor`(목록은 `Legacy/README.md`). 사용자 결정은 기본값(A12 조준선·레인 유지, 궁수 유지, `VillageDebugLoadout` 그대로, D2-088 미룸, Parry·`bypassGuard` 유지)을 따랐다. 검증(2026-12-07): 오프라인 컴파일 5종 0 errors, `-Suite Baseline -CompareTo`(wave 1 인벤토리, 차이는 의도한 삭제뿐: 스크립트 8개(`ArcMovement`·`Base_DebuffUITerminal`·`PlayerDebuffTerminal`·커서 5종) 퇴역과 커서 SO 에셋 2개, `GameManager`·`Player Melee` 프리팹의 해당 컴포넌트 참조, `SceneLoader.prefab`의 배경·진행 막대 그림 참조 2개, 새 `BoneMasterBrainBase.cs`, 새 미해결 GUID 0), `Save,Combat,Dungeon,Presentation,Typography,UIResolution,World`, `CombatPolish`(씬 전환 검사 `SceneLoadingTools.RunTransitions` 포함), `ArtDirection`, `Workshop,ProjectContent`(자동 점검 165/165, `-DataOverlay Tools/Verification/DesignerValues`로도 PASS) 모두 PASS. Scarecrow·Range_Doll의 `debuffTerminal`은 `EnemyDebuffTerminal` 스크립트 컴포넌트를 가리켜 형식이 맞다(YAML 확인, `CombatMovementCheck.RunStatusIcons` PASS).

Phase 3 wave 3(2026-12-07): X28 제작실 도우미 첫 단계와 검사 도우미, 퇴역 연출 번호를 마쳤다 — 글꼴 경고 D1-047(대사·번역 미리보기·대사 표시 이름·마을 인사말, `WorkshopUI.GlyphLine`)과 경고 문구 하나(D1-063), 경고색 상수(D1-074), 시험 도구막대 패널 한 칸(D1-072), 분할 보기·실행 취소 줄(D1-080·082), 미리보기 표시 풀 `MarkerPool`(D1-094), 콘텐츠 검사 전달 함수 삭제(D1-046/057 = X08-16), `ProjectDataBakeWindow.cs` 세 파일 분리(D2-062), `PlaytestRegressionCheck.Run` 격리 가드(D2-060), 퇴역 연출 번호 10개(C-087·C-028, X22-13 cue 80). 각 테마의 **진행(Phase 3 wave 3)** 줄과 부록의 처리 줄을 본다. 퇴역본은 없다. W3-growth-decisions(보물·`RewardCategory`)는 기본값(유지)이라 돌리지 않았다. 검증(2026-12-07): 오프라인 컴파일 5종 0 errors. 새 검사 "번역 · 글꼴 경고"는 `TextPreview`의 `GlyphLine` 세 줄을 되돌린 채 `-Suite Workshop`에서 FAIL(자동 점검 165/166, 그 항목만 실패), 수정 뒤 PASS(166/166). `-Suite Baseline,Workshop,ProjectContent,Save,Typography,World,Combat -CompareTo`(wave 2 인벤토리, 차이는 의도한 것뿐: 새 `ProjectDataBakeCheck.cs`·`ProjectDataBakeFixture.cs`, `FeedbackCatalog.asset`의 `PerfectGuard.wav`·`GuardRaise.wav` 참조 2개, 새 미해결 GUID 0), `ArtDirection`, `Workshop,ProjectContent -DataOverlay Tools/Verification/DesignerValues`(166/166) 모두 PASS. `CombatPolish`는 사용자 결정(2026-12-07)으로 Phase 3 마감에서 한 번 돈다. 남은 수동 확인: 마을 편집 인사말에 '뷁'을 넣으면 y176 경고 줄이 [대사 미리보기]와 겹치지 않는지, 대사 편집 표시 이름 경고 줄(y135) 배치. 사용자 확인: 다른 PC나 올리지 않은 브랜치의 DATA `PRESENTATION/FEEDBACK` 초안에 지운 카탈로그 칸 id(`effects/@b68d8d0f9135` 등 10개) 키가 있으면 그 문서가 무시된다(이 저장소에는 없다).

Phase 3 wave 4(2026-12-07): X28 콘텐츠 도우미를 마쳤다 — 수명주기(파일까지 지우기·연 기록·고정·경고 스크롤·전용 복제 롤백, D1-067·059·124)와 공용 이름(D1-065), 표 보기 칸(D1-062·061), 진화·강화 조상 `Ancestors<T>`와 그림 칸 `DraftAsset<T>`·`HoverHelp`(D1-060·058), 고르기 창 쪽 골격 `WorkshopUI.Pager`(D1-071). X28 **진행(Phase 3 wave 4)** 줄과 부록 D1의 처리 줄을 본다. 검사가 누르는 버튼 id·이름은 그대로다(표 보기 소환수 경고 칸에 `표/<id>/⚠` 이름이 새로 붙었다). 새 검사는 없다(기존 `-Suite Workshop` 콘텐츠 단계가 모든 경로를 지난다). 퇴역본은 없다. 검증(2026-12-07): 오프라인 컴파일 5종 0 errors. `-Suite Baseline,Workshop -CompareTo`(wave 3 인벤토리) PASS — 에셋·스크립트 GUID 차이 0, 새 미해결 GUID 0(바뀐 것은 `runtimeLookups`의 `Workshop.Opened.`·`Workshop.Pinned.` 줄이 `Skeleton.cs`로 모인 것뿐), 자동 점검 166/166(화면 열기 묶음·방 단계 포함). `Workshop,ProjectContent -DataOverlay Tools/Verification/DesignerValues` PASS(166/166). `CombatPolish`는 사용자 결정(2026-12-07)으로 Phase 3 마감에서 한 번 돈다. 남은 수동 확인: 아이템 표 보기 이름 칸 폭(92 → 94px)에서 긴 이름이 ● 와 겹치지 않는지.

Phase 3 wave 5(2026-12-07): X15 에셋·패키지 정리를 마쳤다 — W5-assets(9a 씬 템플릿 삭제, 9b `Resources/Sprites/Old`·원본 보관, 8b `CameraSettingsSO` Header(B-124), 8c 적 패턴 폴더(B-125))와 W5-packages 1~4단계(9c 2d.animation·feature.2d, 9d timeline, 9e 엔진 모듈 9개, 9f vr·xr)를 순서대로 했다. X15 **진행(Phase 3 wave 5)** 줄과 5.4 표를 본다. 퇴역본은 `Legacy/Assets/Resources/Sprites/Old`·`Legacy/Art/LEGACY`·`Legacy/Tools/Packages`(목록은 `Legacy/README.md`, 거부 규칙은 기존 `Assets`·`Art`·`Tools` 줄이 덮는다). 새 검사는 없다. 검증(2026-12-07): W5-assets 뒤 오프라인 컴파일 5종 0 errors, 아틀라스 다시 굽기, `-Suite Baseline,Workshop,Combat,Typography -CompareTo`(wave 4 인벤토리, 차이는 의도한 것뿐: 템플릿 2·Sprites/Old 9 파일 삭제, 패턴 2개 같은 GUID로 이동과 그 참조 3곳, 새 미해결 GUID 0, 자동 점검 166/166), `ArtDirection` PASS. 패키지 단계마다 실제 프로젝트에서 배치 모드로 패키지를 풀어 컴파일 오류 0과 lock 차이(1단계 5개, 2단계 timeline, 3단계 모듈 9개, 4단계 vr·xr·subsystems)를 확인하고 오프라인 컴파일 5종 0 errors 뒤 스위트를 돌렸다: 1단계 `Baseline,World -CompareTo`·`ArtDirection`, 2·3단계 `Baseline -CompareTo`·`ArtDirection`, 4단계 `Baseline,RenderBudget -CompareTo`·`ArtDirection` 모두 PASS(에셋 인벤토리 차이 0). 1단계 뒤 `Assets` 강제 전체 재임포트로 `.aseprite`·`.meta`·`.asset`·`.anim`·`.controller` 변경 0을 확인했다. RenderBudget(RTX 3070 Ti)은 3단계 상태에서 따로 잰 기준과 4단계 뒤가 측정 소음 안이다(구간별 cpu95 1.5~3.4ms·gpu95 0.8~1.9ms, 예: dungeon-crowd cpu95 3.14→3.17ms, boss-finisher p99 4.28→3.78ms, 벤치 빌드 크기 약 −30KB). `CombatPolish`는 Phase 3 마감에서 한 번 돈다.

Phase 3 완료(2026-12-07): wave 1~5로 **Phase 3을 완료했다**. 걷어낸 것은 참조 0 코드(X29 A~D, X21 T21 죽은 칸, X18-11·12, X17-17, X16-2d, X22-13, X23-21), 선행 뒤 삭제(본마스터 1·2페이즈 공통 기반 `BoneMasterBrainBase`로 합침, 피해 계약 잔재, 소환수 시전자 미사용 모드, `EquipmentStatusPassive`, 플레이어 프리팹 죽은 컴포넌트, 마우스 커서 매니저, `Fader`·`SceneLoader` 잔재, `TitleCrystalBall` 중복 갱신), 제작실 도우미 통합(X28 1·2단계: 글꼴 경고·경고색·패널 칸·분할 보기·`MarkerPool`, 수명주기·고정·연 기록·표 보기 칸·`Ancestors<T>`·`DraftAsset<T>`·`Pager`), 퇴역 연출 번호 10개, X15 에셋·패키지(씬 템플릿, `Resources/Sprites/Old`, 적 패턴 폴더 이동, 2d.animation 로컬 포크·feature.2d·timeline·엔진 모듈 9개·vr·xr)다. 크기: Phase 2 마감(`d91c9da3`) 대비 `Assets`의 C# 2,559줄 추가·5,435줄 삭제(순 −2,876줄), `Legacy` 밖 파일 76개 삭제·6개 추가·4개 이동(GUID 유지). 퇴역본은 모두 `Legacy`의 기존 최상위 폴더(`Runtime`·`Assets`·`Art`·`Tools`) 아래 `.txt`·원본이고, `.claude/settings.json`의 폴더별 `Read(/Legacy/<폴더>/**)` 12줄과 `.rgignore`의 `/Legacy/`가 실제 최상위 폴더 12개를 모두 덮는다. AGENTS.md·[작업·검증표](../작업_검증.md)가 인용한 경로를 `git ls-files`로 대조했다(Phase 3이 지운 이름은 문서에 없음, 오래된 `ARTIST/UI/UI_Icon.aseprite`는 `ARTIST/LEGACY/UI/UI_Icon.aseprite`로 고침). 마감 검증(2026-12-07, 모두 첫 실행에서 PASS, 고친 회귀 없음): 오프라인 컴파일 5종(editor·release·qa·ws·bench) 0 errors. `-Suite Baseline,Save,Combat,Dungeon,Workshop,ProjectContent,Presentation,Typography,UIResolution,World -CompareTo`(Phase 2 마감 인벤토리) 37/37 PASS — 인벤토리 차이 102줄이 모두 wave 1~5의 의도 목록과 맞는다(스크립트 14개 퇴역·커서 SO 2개·템플릿 2개·`Sprites/Old` 9개 삭제, 새 `BoneMasterBrainBase`·`ProjectDataBakeCheck`·`ProjectDataBakeFixture`, 패턴 2개 같은 GUID로 이동과 참조 3곳, Scarecrow 중복 `FloatingTextSpawner`와 그 stripped 원본 참조, `MapGenerationData` 타일 참조 2개, `SceneLoader.prefab` 그림 2개, `FeedbackCatalog` 소리 2개, `runtimeLookups`의 고정·연 기록 줄이 `Skeleton.cs`로 모임, 새 미해결 GUID 0), 자동 점검 166/166. `CombatPolish`(waves 3~5 포함 첫 실행) PASS — 씬 전환 5회·층 6개·64마리 생성·범위 피해와 전리품·군집 4크기, 3회 모두 33ms 초과 프레임 0, 가장 무거운 crowd-16-drops p95 9.3ms·p99 11.4ms·최장 30.7ms, crowd-16-movement p95 4.6ms. `ArtDirection` PASS. `RenderBudget`(RTX 3070 Ti, Ryzen 5 5600X, 1280×720, 시드 907) PASS — wave 5 3단계 기준 → 4단계 → 마감: dungeon-crowd cpu95 3.14 → 3.17 → 3.05ms, boss-finisher p99 4.28 → 3.78 → 3.92ms, boss-room cpu95 2.85 → 2.84 → 2.79ms, 구간별 cpu95 1.5~3.2ms·gpu95 0.8~1.9ms로 측정 소음 안, dungeon-reentry·boss-entry 구간(`SceneLoader.TravelStage`, C-064)이 시간 초과 없이 지나감, 벤치 빌드 182.1MB(wave 5와 같음). `-DataOverlay Tools/Verification/DesignerValues`의 `Workshop,ProjectContent` PASS(166/166). `-Suite Windows`는 요청이 없어 돌리지 않았다(Phase 2 마감 PASS, Phase 3은 배포 설정 값을 바꾸지 않음).

main 병합(2026-12-07): 야전식당 1~8단계·아이템 툴 1206·UI 개선을 리팩토링 구조로 옮겨 합침. 옮긴 것 — 피해 입구 `TakeDamage` 하나에 main의 피격 무효(`CharacterHealth.HitBlocks`, 회피 관문 뒤·막으면 false·팝업 `Shield`)와 `ItemProjectile`(`GetDamage`·`isRanged` 대신 `TakeDamage`), 계기 효과 '회피'가 듣는 `DamageEventBus.OnEvasionOccurred` 복원(wave 1에서 무구독으로 지웠던 것), 지운 `IInteractable.InteractionPrompt`를 쓰던 식당 NPC 두 곳 정리, 배포판에 없는 `ItemAuthoring`의 효과 분류 이름을 `ItemEffectInfoAttribute.Group*`로, 층 보스마다 `RestaurantRun.OnStageBossDefeated`·페소 정산 `SettleRun`은 마지막 보스만(`LastBossFloor`), 엘리트·보스 보상은 `RoomRewardBox.SpawnFor`·`FloorProceedPortal.OpenFor` 위에, 식당 방은 `RoomConnectivity.IsCombat` 밖, 제작실 식당 화면·검사는 공용 도우미(`PinButton`·`Press`·`Page`·`ScreenMenu`의 `탭/식당`·`Home`) 위로, `GetComponent<T>() ??`/`?.` 두 곳은 `TryGetComponent`. 옛 방 입장 보호막·방 클리어 회복 효과는 main의 계기 효과(`ItemShieldProcEffect`·`ItemHealProcEffect`)로 바뀌어 `ProjectDataBakeCheck`·`PixelTypographyCheck`가 새 클래스를 쓴다. 검사 보정 — `RoomPrefabCheck`는 새 식당 칸(기본 1)을 0으로 두고, `WorkshopItemCheck`는 옛 효과 이전을 에셋 파일로 본다(main 기획 DATA 1206이 휴대 방패 보호막을 새 id로 바꿔서, 행동 바꾸기는 회복의 부적 원본 효과로). 검증: Baseline·Save·Combat·Dungeon·Workshop·ProjectContent·Presentation·Typography·UIResolution·World, ArtDirection, `-DataOverlay` Workshop·ProjectContent, CombatPolish 통과.

남은 수동 확인(Phase 2·3에서 이어짐, Unity에서 사용자가 본다): ① 본마스터 1·2페이즈 실제 전투 한 판(`BoneMasterBrainBase` 통합 뒤), 2페이즈 처형 일격 카운터 뒤 Idle(T16-A190) ② StartScene 편집 모드에서 타이틀 수정 구슬 인스펙터(2026-12-07부터 캐시한 공용 인스펙터와 `[KoLabel]`)의 설정 SO 편집·Undo·기본값 되돌리기 뒤 다시 그려짐, 보기 패드 미리보기 ③ 전체 지도를 연 채 전투에 들어가면 지도가 닫힘(`CloseWhere`) ④ 보상 고르기 창(던전 보상·마을 소환수·강화 상점): 열 때 강조된 카드가 없고, 방향키·패드가 첫 카드부터 고르고, 마우스를 올린 카드로 선택(강조 하나)이 옮겨가며 클릭·건너뛰기가 그대로 동작 ⑤ 제작실 아이템 표 보기에서 긴 이름이 ● 와 겹치지 않음(이름 칸 94px) ⑥ 마을 편집 인사말에 '뷁'을 넣었을 때 y176 경고 줄이 [대사 미리보기]와 겹치지 않음, 대사 편집 표시 이름 경고 줄(y135) 배치 ⑦ File > New Scene 목록에 'Lit 2D (URP)' 템플릿이 없고 기본 템플릿으로 새 씬이 열림 ⑧ 제작실 입력 칸과 F7 튜닝 칸의 한국어 IME(X04-5) ⑨ 'Tools/연출/프리팹 배선 확인 및 누락 연결'을 두 번 돌려 git 상태가 깨끗함(X06-1) ⑩ 저장된 Variants 방을 그대로 다시 저장해 프리팹 diff 없음(X13-1) ⑪ VillageScene 대화 미리보기 끄기 → Ctrl+Z(X06-2) ⑫ 컴파일 오류 상태로 자동 점검 → 고친 뒤 플레이(X06-8) ⑬ F6 › F7 › 소리에서 평타 한 번이 '플레이어 · 공격'과 '게임 행동 · 타격음 층 분리' 한 줄씩(X22-0) ⑭ 엘리트 방 시험(Charger Elite) 돌진 멈춤 자리와 0.12초 경로 갱신 손맛(X21 T19) ⑮ 실제 프로젝트를 처음 열 때 손으로 쓴 함정 소리 `.asset`·프리팹 YAML이 다시 쓰이지 않음(X22-11) ⑯ Scarecrow·Range_Doll의 피격 숫자가 한 번씩만 뜸(중복 `FloatingTextSpawner` 삭제 뒤) ⑰ 차저·원거리 인형의 선딜 예고(머리 위 게이지·원거리 발사 레인)가 조준선 퇴역 뒤에도 같음.

사용자 결정 처리(2026-12-07): 열려 있던 결정 6개에 답을 받아 ①~⑤는 퇴역·정리, ⑥은 정리했다. ① 조준선·돌진 레인(A12, A-108) 퇴역 — 차저·원거리 칸 8개와 `BaseEntity.SetActiveHitbox`, 퇴역본 `Legacy/Runtime/SOData/AIPatterns/ChargerAimLane.cs.txt` ② 궁수 엘리트(6.3 #1) 퇴역 — 스크립트·패턴·데이터 2종·프리팹·몸 그림·ARTIST 원본을 `Legacy/Runtime`·`Legacy/Assets`·`Legacy/Art`로, `HiddenFor` 궁수 행·라벨 3행·제작실 2페이즈 패턴 사용처 분기·`CharacterStat.SetBaseMoveSpeed` 삭제, 아트 왕복 검사는 허수아비·밀도 표본은 원거리 인형으로(화살 투사체와 연출 89는 남김) ③ `VillageDebugLoadout`(5.3) 퇴역 — 스크립트는 `Legacy/Runtime/NPC`, `VillageLoadoutCheck`는 `Legacy/Editor/Gameplay`, `MinionSelectNPCSetup.VerifyVillageChoices` 삭제, VillageScene `ShopUI`의 컴포넌트를 YAML에서 지우고 템플릿 버튼 `Button_SkillSelect`를 껐다 ④ 보물(6.3 #2) 능력치 보너스 퇴역, 세이브 무손실 왕복은 유지 ⑤ `RewardCategory`(6.3 #6) 번호 명시와 Metamorphosis·Gold 삭제 ⑥ `TitleCrystalBallEditor`(D2-088) 라벨을 SO의 `[KoLabel]`로 옮기고 캐시한 공용 인스펙터 하나로. 같은 묶음에서 보상 선택 창(던전 보상·마을 소환수·강화 상점)의 이중 강조를 고쳤다: 창을 열 때 첫 카드를 선택하던 것을 없애고 `ChoiceFocus`(`Assets/Scripts/UI/Common`)가 선택을 창에 두며, 첫 방향키가 첫 카드를, 마우스 올림이 그 카드를 선택으로 고른다(`UIHoverMotion`이 이 창 안에서는 호버를 따로 그리지 않는다, Presentation 검사 `VerifyChoiceFocus`). 검증(2026-12-07~08): 오프라인 컴파일 5종 0 errors. `-Suite Baseline,Save,Combat,Dungeon,Workshop,ProjectContent,Presentation,Typography,UIResolution,World -CompareTo`(main 병합 인벤토리) 37/37 PASS — 인벤토리 차이는 퇴역 GUID 8개(궁수 스크립트·패턴·데이터 2·프리팹·그림, `VillageDebugLoadout`, `VillageLoadoutCheck`)와 그 참조, 새 `ChoiceFocus.cs`뿐이고 새 미해결 GUID 0, 자동 점검 169/169. `ArtDirection` PASS(원거리 인형 밀도 1, 허수아비 왕복). `-DataOverlay Tools/Verification/DesignerValues`의 `Workshop,ProjectContent` PASS(169/169). `CombatPolish` PASS(33ms 초과 0)지만 구간 시간이 Phase 3 마감의 약 2배였다(빈 던전 구간 p50 0.95 → 2.4ms, crowd-16-drops p95 9.2 → 16.6~19.3ms, GPU 시간도 같이 늘었다). 실행 중 다른 앱(게임·에뮬레이터)이 CPU 50~70%·GPU 40%를 쓰고 있었고 군집 없는 구간까지 고르게 느려져 코드 원인으로 보지 않는다. 한가한 PC에서 다시 재야 한다. 남은 것: 마을 안내 NPC(기본 꺼짐, DATA로 켬)의 창 `ShopUI`가 이제 빈 창(제목 '스킬 선택')이라 켤 때 무엇을 보일지 결정이 필요하다. 두 패턴 에셋의 고아 키(aimLinePrefab 등)는 다음 저장에서 빠진다.

Phase 4 진행(2026-12-08): wave 0(측정 하네스·기준선)을 마쳤다 — X27 **진행(Phase 4 wave 0)** 줄. 설계 원본은 refactor-state의 phase4-design.json, 기준선 수치는 p4-baseline.md, 얼린 실행 파일은 `%TEMP%/NecromanderPerf/f166026e-p4w0`다. 검증: 오프라인 컴파일 5종 0 errors, `-Suite Baseline,Combat,Performance,Workshop,ProjectContent -CompareTo`(결정 처리 인벤토리, 에셋 차이 0·새 미해결 GUID 0, 자동 점검 192/192), RenderBudget, CombatPolish `-DevelopmentBench`와 보이는 창으로 고친 뒤 CombatPolish 재실행, ArtDirection 2회, `Workshop,ProjectContent -DataOverlay`(192/192). wave 1(연기 풀·질의 할당·제작실 git·막기 팝업)도 마쳤다 — X27 **진행(Phase 4 wave 1)** 줄. wave 2는 그림자 거리 컷만 남기고 안개 두 항목은 측정 뒤 되돌렸다 — **진행(Phase 4 wave 2)** 줄. wave 3는 히트박스 풀·표면 범위·할당·미니맵 재사용·제작실 놓기를 남기고 W3·W6·C-155를 측정 뒤 되돌렸다 — **진행(Phase 4 wave 3)** 줄. wave 4(X30 매니저·MapGenerator 분할, A13, C-056, 글꼴 표)도 마쳤다 — X30 **진행(Phase 4 wave 4)** 줄. G 안내 NPC는 지금처럼 둔다(사용자 결정 2026-12-10). 마감 측정(2026-12-10)으로 Phase 4를 마쳤다 — X30 아래 **마감(Phase 4)** 줄.

**다음(2026-12-07 중단 지점)**: Phase 3을 마쳤다. Phase 4(X27 성능·X30 장기 구조)는 사용자 지시가 있을 때 시작한다. 설계 원본(phase3-design.json)과 마감 에셋 목록(inventory-phase3-close.json)은 저장소 밖 Claude 작업 폴더(`~/.claude/projects/…/049c5890-…/refactor-state`)에 있다. 열려 있던 사용자 결정 6개는 2026-12-07에 답을 받아 처리했다(①~⑤ 퇴역·정리, ⑥ 정리 — 아래 '사용자 결정 처리' 줄). S9c·X23-20(글꼴 단계 표 한 벌)과 설계의 미룬 목록(A13, C-056, B19b, B30, B31·B-145, B-069, D2-070, X15-4c·4d, X28-D1~D3, X24-11, X19-D3, D2-066 등)은 Phase 4 또는 해당 테마로 넘어간다.

Phase 0 안의 순서: D2-025(검증망) → X01 → X02 → X03·X04 → X05 → X06 → 2.1 표. 앞 둘이 다음 단계의 검사 신호를 만든다. X03과 X04는 서로 독립이다.

---

## 5. 지울 수 있는 것

부록의 삭제 후보 111건을 세 묶음으로 나눴다. 줄 수는 코드를 읽어 낸 추정이다. 이 정리에서 13개 파일의 실제 줄 수를 다시 셌고 부록과 같았다(예: `ArcherBossAIPatternSO.cs` 519, `UIKitApply.cs` 686, `UISkinApplyTool.cs` 427, `OptionSceneSkinTool.cs` 309, `VillageDebugLoadout.cs` 197, `ArcMovement.cs` 132). 퇴역하는 코드와 도구는 지우지 않고 루트 `Legacy`에 `.txt`로 보관한다(AGENTS.md).

### 5.1 바로 지울 수 있는 것 (호출·참조 0 확인, 선행 없음) — 약 2,070줄

| 영역 | 주요 대상 | 줄 |
|---|---|---:|
| A | `ArcMovement`(차지 투척 잔재. 플레이어 프리팹에서 매 프레임 Update), `MonsterDeathHandler` 좌표 계측·고장 난 풀링, `BaseEntity`·`AIPatternSO` 미사용 멤버, 꺼진 조준선·레인, `Team.Ally`, 본마스터의 항상 0인 보너스·죽은 벽 검사, `BossAIPatternSO` 미사용 API, 속도 버프 루프, 카운터·가드 잔재, 이동 속도 Dictionary, 엘리트 죽은 분기, Army testMode, `DamageEventBus` 무구독 이벤트, `StatModifier`, `IsOutOfCombat` 등 | 826 |
| B | 미니맵 타일 그리기(아무것도 그리지 않음), 연결 규칙 쌍둥이, 생성 쪽 죽은 API, 호출 0 전투 유틸, `InteractionPrompt`, 매니저 죽은 API, `SkillSO.ExecuteSkill`, `EnemyFlying`, 단일 값 enum, 엘리트 후보 풀 중복, 미사용 입력 액션 5개, `MapGenerationDataSO`의 죽은 타일 키, 없는 URP 렌더러, 끊긴 `OpenChangeSkillUI` 호출 등 | 589 |
| C | 보상 Surface 3종, Debuff 터미널 추상 계층, `LocalizedSkillText`(2026-12-06 퇴역, `Legacy/Runtime`), Fader UI/Sprite 모드·신호, `SceneLoader` 죽은 필드, 가드 연출 분기, `VisualSquashStretch` 죽은 API, HUD 빈 훅·죽은 캐시, `TitleCrystalBall` 중복 갱신, `TextEffectType` 등 | 537 |
| D1 | 호출 없는 `New`·`stampName`·`Exists`·`SpriteOf`, `KoLabel` 2인자 생성자, 굽기 Undo 호출 | 25 |
| D2 | Sunyunie 플레이어 기본값 표, `FeedbackSetup` 생성 분기, Viper 진입점, Deprecated 조건, 퇴역 이름·동어반복 단언, `.gitignore` 죽은 항목 | 90 |

**Phase 3 wave 1 처리(2026-12-07)**: A(계측·풀링, 미사용 멤버, Ally 분기, 본마스터 0 보너스·죽은 벽 검사·`RingLead`, `BossAIPatternSO` 페이즈 멤버, 이동 속도 Dictionary, 엘리트 죽은 분기, testMode, `DamageEventBus` 무구독 이벤트, `StatModifier`, `IsOutOfCombat`), B(미니맵 타일 그리기, 생성 쪽 죽은 API, `InteractionPrompt`, 매니저 죽은 API, `MapGenerationDataSO` 죽은 타일 키), C(보상 Surface 3종, `VisualSquashStretch` 죽은 API, HUD 빈 훅·죽은 캐시, `TextEffectType`), D1(`New`·`stampName`·`Exists`), D2(Viper 진입점, Deprecated 조건, `.gitignore`)를 지웠다. 남은 것(`ArcMovement`, 조준선·레인(A12 결정), `Team.Ally` 열거, 속도 버프 루프, 카운터·가드 잔재, 연결 규칙 쌍둥이, `SkillSO.ExecuteSkill`, 단일 값 enum, Debuff 터미널, Fader, `SceneLoader` 등)은 wave 2 이후다. 각 테마의 **진행(Phase 3 wave 1)** 줄을 본다.

**Phase 3 wave 2 처리(2026-12-07)**: `ArcMovement`(A-084 퇴역), 속도 버프 루프·빈 보호막 폭발 훅(A-080)·`LastAttackMissed`(A-143), 카운터·가드 잔재(A-083: `BaseHitBox`의 우클릭 카운터 창구와 `DamageInfo.isRanged`, `PlayGuard`는 wave 1), 단일 값 enum(B12 `BuffCondition`·`BuffTrigger`), Debuff 터미널(C-051), Fader(C-025·C-034), `SceneLoader`(C-063·C-024·B26)를 지웠다. 남은 것은 조준선·레인(A12 결정, 유지), `Team.Ally` 열거, 연결 규칙 쌍둥이, `SkillSO.ExecuteSkill` 등이다.

**사용자 결정 처리(2026-12-07)**: 조준선·레인(A12, A-108)을 퇴역했다(사용자 결정 1). 차저·원거리의 꺼진 조준선(0 피해 더미 히트박스)과 차저 돌진 예고 레인, 그 칸 8개를 지웠고 호출처가 조준선뿐이던 `BaseEntity.SetActiveHitbox`도 지웠다. 퇴역본 `Legacy/Runtime/SOData/AIPatterns/ChargerAimLane.cs.txt`. 머리 위 예고 게이지(`BossAttackIndicator`)와 원거리 발사 예고 레인은 그대로라 플레이어가 보는 동작은 같다. 제작실 몬스터 AI 탭에서 차저 칸 6개·원거리 칸 2개가 빠졌다. `Telegraph Line Hitbox Prefab`은 본마스터 `laneTelegraphPrefab`이 써서 남는다. 두 패턴 에셋의 고아 키는 다음 저장에서 빠진다.

**Phase 3 wave 3 처리(2026-12-07)**: C의 가드 연출 분기와 재생 코드가 없는 연출 번호(C-087·C-028, 카탈로그 칸 10개)를 지웠다(열거형 번호는 `RetiredCues`로 남김).

### 5.2 선행 작업 뒤 지울 것 — 약 1,880줄

| 대상 | 선행 | 줄 |
|---|---|---:|
| `UIKitApply.cs`(일회용, 재실행하면 607줄에서 throw) | 인용 주석 3곳과 작업·검증표 57행을 프리팹 값 기준으로 고친다 | 686 |
| 마우스 커서 매니저 4종과 커서 SO 2개, `DialogueTrigger`와 `RoomInstance.PlayEntryDialogue`, 보상 퇴역 경로, 인벤토리 죽은 경로, `_myTiles`, `EquipmentStatusPassive` 경로 | `PlaytestRegressionCheck:681` 수정, 대화 README 수정, B-109(`OpenMinionPicker`) 선행, 제작실 장비 패시브 case 함께 | 483 |
| `MinionSkillCaster` 미사용 모드, `PlayerController` 옛 대쉬, `PlayerAnimationState` 3파일, `ExecuteLegacyDamage`, 장비 외형 이벤트 구독 | 제작실 소환수 화면·DATA 확인, X04 뒤, `CombatMovementCheck` 리플렉션 수정, `BoneMasterCombatCheck`로 경로 미사용 확인 | 326 |
| 제작실 검사 헬퍼 사본, 실행되지 않는 `capture?.Invoke` 19곳, 검사의 else 분기·복구 줄, `WorkshopFiles`, 시험 사후 알림, `PurgeBlocker` 통과 함수 | X08·X05·X28, ps1의 복사본 git 초기화, `InternalsVisibleTo` | 144 |
| `TitleCrystalBallEditor` 수작업 칸, `WorkshopBuild` PlayerSettings 바꾸기 | 라벨을 속성으로 옮김, Build Profile 전환 · **`TitleCrystalBallEditor` 처리(2026-12-07, 사용자 결정 6)**: 라벨·툴팁·범위를 `TitleCrystalBallSettingsSO`의 `[KoLabel]`로 옮기고 수작업 칸을 캐시한 공용 인스펙터 하나로 바꿨다(D2-088) | 130 |
| `FeedbackRecipe` legacy 클립, `UIPopUpManager` Obsolete API, `CounterGaugeBarUI` 탐색, `UIKeepOnTop`·`UIChildrenWatcher` | cue 2·4·79 이관, 호출처 2곳 이관, 프리팹 연결, 스킨 도구 퇴역 | 108 |

**Phase 3 wave 1 처리(2026-12-07)**: `DialogueTrigger`·`RoomInstance.PlayEntryDialogue`(퇴역), 인벤토리 죽은 경로, `_myTiles`(지우지 않고 `#if UNITY_EDITOR`로 감쌌다: 에디터 검사 `DashWallSweep`가 쓴다), `ExecuteLegacyDamage`, 장비 외형 이벤트 구독, `WorkshopFiles`, `PurgeBlocker` 통과 함수, `UIKeepOnTop`·`UIChildrenWatcher`(퇴역).

**Phase 3 wave 2 처리(2026-12-07)**: `MinionSkillCaster` 미사용 모드(T14-A151: `damageState` 태그 모드·`effectState` 오버레이·`AnimPhase` 이동·`AttachVisual`(B10)·`PlayStateFitted`, `Legacy/Runtime/Entities/Minion/MinionSkillCaster.UnusedModes.cs.txt`), `EquipmentStatusPassive` 경로(클래스·장비 매니저 질의 4개·`CharacterHealth` 발동 블록·제작실 종류 행·경고·안내, `Legacy/Runtime/SOData/Define/Equipment/EquipmentStatusPassive.cs.txt`), 마우스 커서 매니저 4종·커서 SO 2개·`GameManager` 필드·프리팹 Input Systems·`PlaytestRegressionCheck.CheckCursorMaterials`(X29-C B18, B-080, 루트 Legacy로 보관), `TitleCrystalBall` 중복 갱신(C-131, C-146 함께).

**Phase 3 wave 3 처리(2026-12-07)**: 제작실 검사 헬퍼 사본(D1-046/057, `using static WorkshopStatusCheck;`)과 `MinionWarnings` 리플렉션을 지웠다.

### 5.3 사용자 결정이 필요한 것 — 약 1,880줄

기존 계획의 결정과 충돌하거나(6.3) 감사 안에서 의견이 갈린다.

| 대상 | 쟁점 | 줄 |
|---|---|---:|
| `UISkinApplyTool` + `OptionSceneSkinTool` + 버튼 | **결정(2026-12-05): 퇴역.** 버튼을 지우고 두 도구는 `Legacy/Editor/UI`로 옮겼다 | 742 |
| 궁수 엘리트(`ArcherBossAIPatternSO`, 에셋 3종, `BossAIPatternSO` 전용 헬퍼) | **결정(2026-12-07): 퇴역**(사용자 결정 2, 되살림 전제 철회). 스크립트·패턴·데이터 2종·프리팹·그림·ARTIST 원본을 Legacy로 옮겼다(아래 '사용자 결정 처리'). 이전 쟁점: 이관 계획 2026-11-26 결정이 '남긴다(되살릴 수 있다)'이다. 감사 근거는 레지스트리 미등록, 데이터 참조는 `.meta`뿐이다. 다만 프리팹은 ArtDirection 스위트와 `FeedbackCatalog`가 쓴다 | 580 |
| `VillageDebugLoadout` | **결정(2026-12-07): 퇴역**(사용자 결정 3). 스크립트와 `VillageLoadoutCheck`는 Legacy, `MinionSelectNPCSetup.VerifyVillageChoices` 삭제, VillageScene `ShopUI`의 컴포넌트를 지우고 템플릿 버튼을 껐다. 이전 쟁점: 이관 계획은 시험 로드아웃으로 합치기로 했다. 감사는 삭제 또는 출시 가드를 제안한다 | 197 |
| 보물 시스템(세이브 필드 읽기는 유지) | **결정(2026-12-07): 보너스 퇴역**(사용자 결정 4). 옛 세이브 전용 공격력·최대 체력 보너스만 지우고 세이브 무손실 왕복은 남겼다. 이전 쟁점: 이관 계획 '남기는 것'에 있다(레지스트리와 Save 호환 검사가 씀). 감사 근거는 얻는 경로가 없고, 옛 세이브에서만 보너스가 되살아난다는 것이다 | 180 (A 100 + B 80, 겹침 포함) |
| `NearestTargetFinder` | 아군 BaseEntity 계획이 없을 때만 지운다 | 94 |
| `StatusDebugKeys` | **처리됨**(2026-12-06 삭제 결정, X14-3) | 64 |
| `DamageInfo` 은퇴 필드와 `DamageCategory.Parry` | 이관 계획 L4는 Parry 열거 값(정수 직렬화)과 `bypassGuard`(이름 있는 인자 호출 21곳)를 남기기로 했다 | 20 |

### 5.4 서드파티·에셋·용량

| 대상 | 양 | 근거 |
|---|---|---|
| DOTween(`Assets/Plugins/Demigiant` 42개 파일, `DOTweenSettings.asset`, `DOTWEEN` define) | 2,225줄, 약 741KB | `DG.Tweening` 참조 0, `#if DOTWEEN` 0 · **삭제됨**(Phase 1 X09-9, 2026-12-06) |
| 로컬 패치 `com.unity.2d.animation` tgz와 패치, `com.unity.feature.2d` | 26.8MB | SpriteSkin·SpriteResolver·SpriteLibrary 사용 0 · **삭제됨**(Phase 3 X15-9c, 2026-12-07, 패치는 `Legacy/Tools/Packages`) |
| `Lit2DSceneTemplate.scenetemplate` | 3.9MB | 참조가 자기 자신뿐 · **삭제됨**(Phase 3 X15-9a, 2026-12-07) |
| `Resources/Sprites/Old` png 9개 | 205KB(배포판에 포함됨) | GUID·`Resources.Load` 참조 0 · **옮김**(Phase 3 X15-9b, 2026-12-07, `Legacy/Assets/Resources/Sprites/Old`) |
| timeline과 쓰지 않는 엔진 모듈 | 패키지 약 10개 | 사용 0 · **삭제됨**(Phase 3 X15-9d·9e·9f, 2026-12-07: timeline과 모듈 11개, 남긴 모듈과 이유는 X15 진행 줄) |
| (삭제가 아니라 배포판 제외) `WorkshopCatalog`의 Galmuri TTF 5개 | 약 22MB | X09 |

**합계**: 프로젝트 코드의 단순 합은 약 5,800줄이다(바로 약 2,070 + 선행 뒤 약 1,880 + 결정 뒤 약 1,880). 영역 사이에서 같은 코드를 두 번 센 것(보물, 전투 유틸·AI 도우미 일부, `SceneNames`, `SetTimeStop`, 스킨 도구 인용 등)이 약 200줄이다. 그래서 실제로는 **약 5,600줄**이고, `Assets/Scripts`와 `Assets/Editor`를 합친 약 96,900줄의 약 6%다. 결정 없이 지울 수 있는 것만 치면 약 3,800줄이다. 이와 별도로 서드파티 2,225줄과 저장소 약 31MB를 지울 수 있고, 배포판은 약 22.7MB 줄일 수 있다.

---

## 6. 기존 계획 문서와의 관계

대조한 문서는 [전체 품질 개선 계획](../전체_품질_개선_계획.md), [프로젝트 재구성 계획](../프로젝트_재구성_계획.md), [제작 도구 인게임 이관과 레거시 정리 계획](../제작도구_인게임_이관과_레거시_정리_계획.md)(아래 '이관 계획'), [작업·검증표](../작업_검증.md)다.

### 6.1 이미 계획에 있음 (감사가 근거나 범위를 더함)

| 감사 테마 | 기존 계획 | 감사가 더한 것 |
|---|---|---|
| X01 `debugStartFloor`·`VillageDebugLoadout` | 이관 계획 3장: '시험용 인스펙터 값은 시험 로드아웃 하나로 합친다' | 배포판에 남은 실제 위험(이어하기 층 유실), Save 스위트의 은폐, 빌드 게이트 |
| X08 메뉴 전용 검사 편입 | 품질 계획 1단계: `SummonCombatPlaytest` 중첩 입력 보강. 이관 계획 10장: `VillageLoadoutCheck`·`SummonCombatPlaytest`는 스위트 밖 메뉴 검사(`VillageLoadoutCheck`는 2026-12-07 퇴역해 편입 후보에서 빠짐) | 약 12개 검사의 스위트 편입 목록과, 넣기 전에 고칠 낡은 단언 |
| X08 참조 무결성 | 재구성 계획 완료 기준: '누락된 직렬화 참조가 늘지 않는다' | 지금 Baseline은 하위 에셋 fileID 끊김과 PPU 리셋을 잡지 못한다 |
| X27 성능 | 품질 계획 4단계: 같은 조건으로 Windows에서 측정한 뒤 수정 | 측정 후보 목록(풀 재생성, 분위기 패스, 층 전체 Update) |
| X20 맵 생성, X30 `MapGenerator` | 품질 계획 5단계·재구성 계획 4단계: 맵 생성 책임 분리 | 연결 규칙 쌍둥이, 시드 재현성, `WorldSize` 혼동 |
| X03·X21 엘리트 | 품질 계획 5단계: 엘리트를 행동 결정·텔레그래프·취소 정리로 분리 | 취소 정리 누락(H01)과 돌진 루프 3벌이 그 배경임 |
| X29 패링·은퇴 잔재 | 이관 계획 L4(패링 잔재, 선언만 남은 필드, 보상·상점 정리) | L4 이후에도 남은 경로(`BaseHitBox` 카운터·가드 분기, `RewardManager` Metamorphosis case 등) |
| X07 문 페이드 | 작업·검증표 '문 페이드 중단과 조작 잠김' 행: 검사가 일반 문의 페이드만 본다 | 암전 콜백 예외 하나가 소프트락이 되는 경로 |
| X15 아트 동기화 | 품질 계획 '아트·임포트' 행: 출력만 사라진 경우를 놓친다 | 시작 실패 뒤 세션 내내 동기화가 멈추는 경로 |
| X30 어셈블리 | 재구성 계획 10단계: '다음 단계는 어셈블리 의존성 검토' | 분할 전에 `InternalsVisibleTo`·`#if` 경계부터 정리하고, 분할은 측정한 뒤 정할 것을 권함 |

### 6.2 새로 발견 (기존 계획 어디에도 없음)

- high 13건 전부. 이관 계획에 `debugStartFloor`가 언급되기는 하지만 출시 위험과 검사 은폐는 다루지 않는다.
- 빌드 경계: Galmuri TTF 22MB와 미사용 DOTween이 배포판에 포함되고, F8 패널이 출시판에 붙으며, 비제작판·제작판 컴파일 검사가 없다(X09).
- `.gitattributes`의 `*.asset binary` 때문에 SO 939개의 diff·병합·grep이 막혀 있다(X15).
- `-Suite ProjectContent`가 현재 항상 실패한다(D2-025). 화면 검사는 기획 값이 저장돼 있으면 깨진다(D1-013).
- 세이브 이름 해석 실패로 영구 유실(B-016), '새 게임' 확인 없음(C-011), 상점 진입 회복(B-022), 엘리트 소환 실패 공짜 클리어(B-025).
- 문화권(B-011, C-004), 장치 픽셀 단위 셰이더(C-017), 소리 3겹 재생(C-015), 콤보 막타 피격음(C-016), HUD 터짐 예고 불일치(C-001).
- 제작실: 삭제 참조 무결성(X12), DATA 굽기 원자성(X12), 방 초안 원본 판 검사 무력화(X13), 시험 중 입력 오염(X14).
- 사용하지 않는 로컬 패치 패키지 26.8MB(X15).

### 6.3 충돌 (사용자 결정 필요)

| # | 감사 제안 | 기존 결정 또는 다른 제안 | 권장 |
|---|---|---|---|
| 1 | 궁수 엘리트 퇴역(A-T28) | 이관 계획 9장(2026-11-26): '남긴다, 되살릴 수 있다'. '남기는 것' 표 | 결정을 유지한다면 A-T28에서 궁수 부분만 빼고, 다른 적이 쓰는 `BossAIPatternSO` 멤버만 정리한다 · **Phase 3 wave 1**: 결정(유지)대로 궁수 동작을 바꾸지 않는 정리만 했다(`BossAIPatternSO` 페이즈 멤버 삭제, `GetTacticalPosition`은 궁수로 이동) · **결정(2026-12-07): 퇴역**(사용자 결정 2, 되살림 전제 철회). 처리: 스크립트·패턴·데이터 2종·프리팹·그림·ARTIST 원본을 Legacy로, `HiddenFor` 궁수 행·라벨 3행·제작실 2페이즈 패턴 사용처 분기와 `CharacterStat.SetBaseMoveSpeed` 삭제. `Archer Projectile.prefab`·연출 89는 원거리 인형·화살 함정이 써서 남김 |
| 2 | 보물 시스템 퇴역(A-T27, B-T16) | 이관 계획 '남기는 것': 보물 획득 경로와 `Minion Stat Treasure.asset` | 얻는 경로가 없어 옛 세이브에서만 보너스가 되살아난다. 퇴역한다면 `treasures` 필드는 읽고 무시하고 Save 검사 기대값을 고친다 · **결정(2026-12-07): 보너스 퇴역**(사용자 결정 4). 처리: 옛 세이브 전용 스택당 +100% 공격력·최대 체력 보너스(`CharacterStat` ATK·MAXHP 항과 `GetTreasureBonus`, `InventoryManager.GetTreasureBonus`)를 `Legacy/Runtime/Entities/CharacterStat.TreasureBonus.cs.txt`·`Legacy/Runtime/Systems/Growth/InventoryManager.TreasureBonus.cs.txt`로 옮겼다. 세이브 무손실 왕복(`TreasureStacks`·`SaveData.treasures`·`GrowthRegistrySO.treasures`/`ResolveSavedTreasure`·`TreasureSO`·에셋)은 남기고, `SaveCompatibilityCheck`가 복원·되쓰기·능력치 무영향을 본다 |
| 3 | `OptionSceneSkinTool` 퇴역(D2 테마2) | 이관 계획 '남기는 것'('다시 실행해도 결과가 같은 저작 경로')과 P6: 'Unity에 남긴다' | **결정(2026-12-05): 퇴역.** `UISkinApplyTool`·`OptionSceneSkinTool`·`UIKitApply`를 `Legacy/Editor/UI`로 옮겼고 이관 계획의 결정 기록도 고쳤다 |
| 4 | `DesignerInspectorLabels` 본체를 배포판에서 제외(B-T09) | 이관 계획 9장: '한글 라벨 사전은 모든 빌드에 넣는다(54KB)' | 크기 이득이 작다. 기존 결정을 유지하고 중복 키 경고(B-149)만 넣어도 위험은 낮다 · **결정(2026-12-06): 유지**(X09-12). B-149 중복 키 정리는 X25와 함께 |
| 5 | `DamageCategory.Parry`·`bypassGuard` 삭제(B-T17) | 이관 계획 L4: Parry는 정수 직렬화 때문에, `bypassGuard`는 호출 21곳 때문에 남긴다 | 기존 결정을 유지하고 `isRedirected`·`isRanged`만 지운다 · 참고(Phase 3 wave 1): `DamageCategory`를 직렬화하는 곳이 이제 없어 L4의 직렬화 이유는 더 이상 성립하지 않는다. 결정이 나기 전까지 유지한다 · **처리됨(Phase 3 wave 2, 2026-12-07)**: `DamageInfo.isRedirected`·`isRanged`(필드·생성자 인자·대입)를 지우고 항상 거짓인 읽기 5곳(PolishFeedback·WorldSparkField·CameraManager·WorldAtmosphere·CombatHudMotion)과 `isRanged: true` 3곳을 정리했다. 위치 인자 호출 3곳은 popupText 뒤를 이름 있는 인자로 바꿨다(위치 인자 6개 이상 0곳). `BaseHitBox.Init`의 죽은 `bypassGuard |= isContinuousDamage`도 지웠다. Parry·`bypassGuard`는 L4대로 남는다 · 참고(2026-12-07): 궁수 퇴역으로 `bypassGuard: true`를 만들던 유일한 런타임 생산자('Archer Bombardment')가 사라졌다. 이제 정의와 에디터 검사·벤치만 쓴다 |
| 6 | `RewardCategory` 죽은 값 삭제(B-T16) | 이관 계획 L4: Metamorphosis 열거 값은 정수 직렬화 때문에 남긴다 | 감사 방식(번호를 명시한 뒤 삭제)이면 직렬화 값이 유지된다. 조건부로 일치한다 · **결정(2026-12-07): 감사 방식으로 정리**(사용자 결정 5). 남긴 값에 번호를 명시(Minion = 0, Treasure = 2, Equipment = 5, Item = 6, MinionEnhance = 7, MinionEvolve = 8)하고 Metamorphosis(1)·Gold(3)를 지웠다. `RewardCandidate`는 직렬화되지 않고 main 병합(d0e44d89) 뒤에도 새 값·사용처가 없었다. 옛 선언은 `Legacy/Runtime/Systems/Growth/RewardProcessor.RewardCategory.cs.txt` |
| 7 | `StatusDebugKeys` 삭제(B-T01) | 감사 안 D1-T18·D2 테마9: 포커스 검사와 `LEVEL_WORKSHOP` 가드로 확장. 이관 계획 5.4는 제작실 시험용 상태이상 부여를 따로 만들었다 | 삭제하고 단축키 카드에서 해당 키를 빼는 쪽이 코드가 가장 적다 · **결정(2026-12-06): 삭제**(X14-3) |
| 8 | 튜토리얼 사망 재시작(H08) | 감사 안: B는 튜토리얼을 다시 열자, D2는 플래그를 풀고 마을로 보내자 | **결정(2026-12-05): B.** 튜토리얼에서 죽고 재시작하면 튜토리얼을 다시 연다(`GameOverManager.RestartGame`) |
| 9 | 무적 소유권(H04) | 감사 안: A는 잠금 카운트, D2는 만료 시각 또는 카운트 | 잠금 카운트 하나로 정한다. **적용(2026-12-05)**: 소유자 잠금 |
| 10 | `DialogueTrigger` | 감사 안: B는 파일과 `RoomInstance` 훅을 함께 삭제, C는 훅 때문에 파일을 유지하고 분기 3줄만 삭제 | B를 따른다(훅도 함께 지우면 C의 이유가 사라진다) · **적용(Phase 3 wave 1)**: `Legacy/Runtime/UI/Dialogue`로 퇴역, `RoomInstance.PlayEntryDialogue` 삭제 |
| 11 | `InteractionPrompt` | 감사 안: B는 `IInteractable.InteractionPrompt`를 삭제, C는 같은 이름의 정적 클래스를 새로 만들 것을 제안 | B를 먼저 하고, C의 새 클래스는 다른 이름으로 만든다 · **적용(Phase 3 wave 1)**: B — `IInteractable.InteractionPrompt` 삭제. C의 새 정적 클래스는 다른 이름으로 만든다 |
| 12 | 도메인 리로드 전제 | D1-T19·C 일부는 '리로드가 꺼진 환경'을 전제로 썼다 | 실제 설정은 Play 진입 때 리로드가 켜져 있다. 정적 상태 항목은 규약 정리로 낮춰 다룬다(X10) |

### 6.4 그 밖에 기획이 정할 것

- 어느 층 보스가 게임 클리어인가(B-026·D1-006·D2-006): **적용(2026-12-05)**: `floorBosses`에서 보스가 있는 가장 높은 층만 런을 끝낸다(클리어 창). 그 아래 층 보스는 보상 상자와 다음 층 포탈을 낸다.
- 공격 쿨타이머의 의미(A-023): 지금은 공격·경직 중 멈춰서 실제 빈도가 데이터의 약 절반이다. **결정(2026-12-11): 의도대로 유지** — 때린 적이 경직 동안 공격하지 못해야 하므로 쿨은 공격·경직 중 멈춘다(ATKSPD = 공격이 끝난 뒤 1/ATKSPD초 대기, Phase 0 주석 그대로).
- 보호막과 방어의 적용 순서(A-180), 반응 터짐 순서(A-221), 역병 운반자의 '동작당' 규칙(B-131): **적용(2026-12-06)**: 방어가 보호막보다 먼저(X16-1e), 터짐 순서 출혈 → 취약 유지, 역병 운반자 확산은 적중당 한 번 그대로, 진입 일격 대상은 가득 찬 적 > 터뜨릴 수 있는 적 > 가장 가까운 적(X17).
- 마을 소환수 선택을 무작위로 할지(B-009): **결정(2026-12-11): 고정 유지** — 시작 소환수(기본형)가 DashDoll·Fighter·IceMage 셋뿐이라 `MinionSelectNPC.VillagePool`의 앞 3개가 곧 전부다. 데모의 PlayerPrefs 초기화 범위(B-155): **결정(2026-12-11): 전부 지움(현행)** — 데모 실행마다 세이브·식당 메타·PlayerPrefs(음량 포함)를 모두 지우는 `DemoDataReset`을 그대로 둔다.
- 회사·제품명과 번들 ID(D2-104). 세이브 경로가 함께 바뀐다. **나중에 정한다(사용자, 2026-12-11).**
- 세이브 설계: **결정(2026-12-11): 이어하기는 같은 지도** — 체크포인트(`SaveData.layoutSeed`)에 그 층 지도의 배치 시드를 저장하고 이어하기·층 이동이 그 시드로 만든다(`GameManager.SavedLayoutSeed`, 순서는 명시 요청 > 고정 시드 > 저장 시드 > 무작위). 층 중간 저장은 하지 않는다. 검사 `SaveCompatibilityCheck`(같은 층 저장은 지금 시드, 다음 층은 새 시드, 재시작 뒤 이어하기가 저장 시드로 생성).
- 영어 지원 범위(X26): **결정(2026-12-06): A, 한국어 우선.** 언어 선택 줄을 지우고 시작은 ko(`-language=` 인수만). 번역은 나중에 한다(X26 진행 줄의 미번역 목록).

### 6.5 작업 뒤 고칠 문서

- [작업·검증표](../작업_검증.md): `UIKitApply` 행(57행), 문 페이드 행(17행), `MonsterDeathHandler` 행(13·46행, 계측 삭제 뒤).
- 이관 계획: 6.3에서 결정이 바뀐 항목의 '남기는 것' 표와 9장 결정 기록.
- [프로젝트 재구성 계획](../프로젝트_재구성_계획.md) 10단계: 어셈블리 검토 순서.
- AGENTS.md: 퇴역한 도구·패키지가 언급된 경우.

---

## 7. 부록과 검증 상태 표기

### 7.1 부록

| 부록 | 범위 | 발견 / 대표 | 테마 |
|---|---|---:|---:|
| [부록 A — 전투·플레이어·적 AI·소환수](부록A_전투_플레이어_적AI_소환수.md) | Player, Combat, Entities, AI 패턴, 소환수 | 221 / 146 | 28 |
| [부록 B — 데이터·성장·저장·맵 생성·월드·매니저](부록B_데이터_성장_저장_맵_매니저.md) | SOData, Growth, SaveLoad, MapGeneration, World, Managers, NPC | 173 / 136 | 20 |
| [부록 C — 렌더링·셰이더·이펙트·UI·오디오](부록C_렌더링_이펙트_UI_오디오.md) | Rendering, Effect, UI, Audio, 셰이더 | 155 / 116 | 21 |
| [부록 D1 — 제작실 런타임·창·검사](부록D1_제작실.md) | `Assets/Scripts/World/Workshop`, 제작실 검사 | 149 / 133 | 25 |
| [부록 D2 — 에디터 도구·검증·빌드 인프라](부록D2_에디터_검증_인프라.md) | `Assets/Editor`, `Tools/*.ps1`, ProjectSettings, Packages, 저장소 설정 | 107 / 93 | 19 |

각 부록에는 항목마다 위치, 문제(왜), 근거, 고치는 법, 효과, 작업량, '함께 보고됨'이 있다.

### 7.2 검증 상태 표기 규칙

| 표기 | 뜻 |
|---|---|
| **confirmed** (확인됨) | 반박 검증자가 코드·에셋을 직접 열어 주장이 성립함을 확인했다 |
| **plausible** (개연) | 코드상으로는 성립하지만, 현재 데이터·플레이 경로에서 실제로 일어나는지는 확인하지 못했다 |
| **unverified** (미검증) | 검증자가 실패한 항목이다. 이번 감사에서는 모든 영역에서 0건이다 |
| **도달성 confirmed** | critical/high에 대한 2차 검증. 현재 콘텐츠와 씬 구성에서 플레이어가 실제로 그 경로에 닿는다. high 26건 모두 해당한다 |
| refuted (반박됨) | 반박된 135건은 부록과 이 문서에서 뺐다 |
| 검증기 보정 / 주장 일부 반박 | 검증자가 원래 주장을 줄이거나 바로잡은 경우다. 부록 항목에 그대로 적었다 |
| 추정 | 줄 수, 호출 횟수, 메모리, 속도 같은 효과 수치는 코드를 읽어 낸 값이고 측정값이 아니다. 성능 효과는 해당 스위트로 측정해야 확정된다 |

- 심각도: high는 정상 플레이에서 진행·세이브가 깨지거나 작업물을 잃는 것이다. medium은 조건부 버그나 큰 유지비, low는 정리할 것이나 잠재 위험이다.
- 줄 번호는 커밋 `84510c46` 기준이다. 부록은 top risk 위치를 파일을 다시 열어 확인했다.
- 이 README는 부록의 판정을 옮겨 합친 것이다. 이번 정리에서 직접 다시 연 것은 high 위치 일부(`GameManager.prefab:276`, `BattleScene.unity:1363-1364`, `PlayerController.Input.cs:60`, `OptionManager.cs:185`, `GameOverManager.cs:28-52`, `EditorSettings.asset:27-28`, `.gitattributes:5`)와 삭제 후보 파일 13개의 줄 수뿐이다. 나머지는 부록의 판정을 그대로 따른다.
