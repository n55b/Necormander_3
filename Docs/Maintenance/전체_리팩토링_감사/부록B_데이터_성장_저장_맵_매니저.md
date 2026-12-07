# 부록 B — 데이터·성장·저장·맵 생성·월드·매니저

작성일: 2026-12-05 · 대상 커밋: `84510c46` · 범위: `Assets/Scripts/Managers`, `Systems/SaveLoad`, `Systems/Growth`, `Systems/MapGeneration`, `SOData`, `World`(제작실 화면 제외), 관련 프리팹·씬·SO 에셋

이 문서는 반박 검증을 통과한 발견 173개를 정리한다. 의미가 같은 발견은 하나로 합치고, 한 번의 작업(커밋)으로 처리할 단위인 **테마**로 묶었다. 코드는 수정하지 않았다.

## 표기

- **검증 상태**
  - `confirmed`: 검증기가 코드·에셋에서 직접 확인했다.
  - `plausible`: 코드상으로는 맞지만 실제 발생은 확인하지 못했다.
  - `unverified`: 검증기가 실패했다(이번 영역에는 없음).
  - `도달성 confirmed`: high 항목에 대한 2차 검증으로, 현재 콘텐츠·씬 구성으로 플레이어가 실제로 그 경로에 닿는다는 것까지 확인했다.
- **심각도**: high(정상 플레이에서 진행·세이브가 깨짐), medium(조건부 버그 또는 큰 유지비), low(정리·잠재 위험).
- **작업량**: S(반나절 이하), M(1~2일), L(여러 날), XL(주 단위).
- 줄 번호는 `84510c46` 기준이다. top risk 위치는 이번 정리에서 파일을 다시 열어 확인했다.
- 검증기가 원 발견의 일부를 반박한 경우 해당 항목에 **[검증기 보정]**으로 적었다.

## 집계

### 원 발견 173개

| 심각도 | confirmed | plausible | unverified | 계 |
|---|---|---|---|---|
| high | 7 | 0 | 0 | 7 |
| medium | 19 | 8 | 0 | 27 |
| low | 93 | 46 | 0 | 139 |
| 계 | 119 | 54 | 0 | 173 |

2차 도달성까지 확인된 항목은 B-001~B-007과 B-022다.

### 중복 병합 뒤

중복 37개를 합쳐 대표 항목은 **136개**다. 심각도별로 high 4, medium 24, low 108이다.

| 대표 | 함께 보고됨 |
|---|---|
| B-003 | B-005, B-007 (debugStartFloor=1) |
| B-002 | B-006 (게임 클리어 후 세이브 유지) |
| B-004 | B-033 (ESC 메인 메뉴 정지 해제) |
| B-010 | B-018 (상점 강화 무제한 플래그) |
| B-014 | B-040, B-073 (StatusDebugKeys) |
| B-015 | B-150 (저장 실패 무반응 포탈) |
| B-074 | B-172 (게임 오버 세이브 삭제 실패) |
| B-020 | B-067 (프리웜 큐 재생성) |
| B-028 | B-032 (문 이동 암전 콜백 예외) |
| B-042 | B-056 (보상 퇴역 경로) |
| B-043 | B-059 (SkillSO.ExecuteSkill) |
| B-083 | B-046, B-149 (DesignerInspectorLabels 런타임 포함) |
| B-047 | B-120 (EquipmentStatusPassive) |
| B-080 | B-044 (마우스 커서 매니저) |
| B-051 | B-062 (OpenChangeSkillUI 끊긴 호출) |
| B-087 | B-054 (DamageInfo 죽은 필드) |
| B-055 | B-127 (SO 에셋의 사라진 키) |
| B-061 | B-081 (매니저 죽은 공개 API) |
| B-082 | B-152 (NPCBase name 가림) |
| B-096 | B-064 (기즈모 FindAssets) |
| B-066 | B-079 (음량 PlayerPrefs) |
| B-068 | B-076 (DPSMeter) |
| B-086 | B-069 (NearestTargetFinder) |
| B-157 | B-070 (public 델리게이트 필드) |
| B-098 | B-071, B-112 (생성 쪽 죽은 API·검사 전용 메서드) |
| B-072 | B-102, B-123 (엘리트 후보 풀 중복) |
| B-103 | B-093 (_myTiles HashSet) |
| B-106 | B-169 (MapGenerator 신 클래스) |
| B-109 | B-159 (AddMinionOrIncreaseQuantity) |
| B-114 | B-115 (MinionEnhance 설명·툴팁) |
| B-133 | B-164 (PushEnemy 코루틴 수명) |
| B-163 | B-167 (VillageDebugLoadout 치트 창) |

## 테마 목록(우선순위 순)

| 순위 | 테마 | 최고 심각도 | 대표 수 | 작업량 |
|---|---|---|---|---|
| 1 | T01 출시 빌드에 남은 디버그·테스트 설정 차단 | high | 6 | S |
| 2 | T02 런 종료 흐름(사망·클리어·메뉴 이탈·층 이동)을 세이브와 일치 | high | 8 | M |
| 3 | T03 세이브 무손실: 이름 해석 실패 보존과 저장 실패 안내 | medium | 6 | M |
| 4 | T04 씬 초기화·전환 실패 소프트락 제거 | medium | 6 | M |
| 5 | T05 방 이벤트의 클리어·스폰 실패 규칙 통일 | medium | 6 | M |
| 6 | T06 보상 후보·카드 계약 단일화 | medium | 13 | M |
| 7 | T07 성장 매니저 상태와 반응·장비·아이템 효과 규칙 | low | 9 | M |
| 8 | T08 표시 숫자 문화권 고정과 언어 선택 정리 | medium | 2 | L(1단계 S) |
| 9 | T09 제작실·에디터 전용 코드의 빌드 경계 | low | 5 | S |
| 10 | T10 핫패스 할당·불필요 비용 제거 | medium | 7 | M |
| 11 | T11 사운드 경로 정리 | low | 6 | M |
| 12 | T12 맵 생성 규칙의 단일 원본과 시드 재현성 | medium | 7 | M |
| 13 | T13 이동·물리·피격 대상 조회 일관성 | medium | 5 | M |
| 14 | T14 입력 경로 정리 | low | 4 | S |
| 15 | T15 직렬화 데이터·설정 위생 | medium | 6 | S |
| 16 | T16 죽은 코드 삭제 — 보상·성장·세이브 | low | 10 | M |
| 17 | T17 죽은 코드 삭제 — 맵·월드·매니저·전투 계약 | low | 13 | M |
| 18 | T18 표시 문구·공식의 단일 원본 | low | 4 | S |
| 19 | T19 월드·맵 코드 위생(이름·주석·이벤트 계약) | low | 7 | S |
| 20 | T20 매니저 결합 축소(장기) | low | 6 | L |

## 가장 중요한 위험(요약)

high는 4개뿐이다. 그래서 medium 가운데 플레이어 영향이 큰 항목을 보충으로 넣었다. 위치는 모두 파일을 다시 열어 확인했다.

| ID | 심각도 | 위치 | 한 줄 요약 |
|---|---|---|---|
| B-003 | high | `Assets/Prefabs/GameManager.prefab:276`, `GameManager.cs:208` | 이어하기가 항상 1층에서 시작하고, 두 번 이동하면 원래 층 진행을 되찾을 수 없다 |
| B-002 | high | `GameOverManager.cs:28`, `BossRoomEvent.cs:173` | 클리어 후 세이브가 남아 재시작·이어하기에 장비가 넘어간다 |
| B-001 | high | `GameOverManager.cs:51`, `GameManager.cs:198` | 튜토리얼에서 죽고 재시작하면 마을 던전 입구가 반응하지 않는다 |
| B-004 | high | `OptionManager.cs:185` | ESC → 메인 메뉴 로딩 중 맞아 죽으면 세이브가 지워진다 |
| B-010 | medium | `BattleScene.unity:1363`, `EnhanceShopNPC.cs:28` | 배포판 강화 상점 횟수 제한이 꺼져 있고 '(디버그…)' 문구가 보인다 |
| B-016 | medium | `ItemPouch.cs:321`, `InventoryManager.cs:517-520·552` | 이름을 해석하지 못한 항목을 버리고, 두 번 저장하면 백업까지 덮인다 |
| B-022 | medium | `ShopRoomEvent.cs:32`, `RoomInstance.cs:416` | 상점에 들어가기만 해도 방 클리어 회복 아이템이 발동한다 |
| B-025 | medium | `EliteRoomEvent.cs:149-150` | 엘리트 소환이 실패하면 전투 없이 보상과 포탈이 나온다 |
| B-034 | medium(plausible) | `GameManager.cs:116-125·428` | 층 이동 연출 3초 동안 죽으면 다음 층 세이브가 삭제된다 |
| B-019 | medium | `SceneLoader.cs:291·295·312` | 초기화 실패 화면에서 `_isLoading`이 풀리지 않아 빠져나갈 수 없다 |
| B-028 | medium(plausible) | `Fader.cs:275`, `DoorController.cs:14·88` | 암전 콜백 예외 하나로 화면이 검게 멈추고 모든 문이 죽는다 |
| B-009 | medium | `MinionSelectNPC.cs:68` | 새 기본형 소환수는 마을에 나오지 않는데 제작실은 나온다고 표시한다 |
| B-020 | medium | `DataManager.cs:194` | 걷기·대시 연기마다 Instantiate와 Destroy가 계속된다 |
| B-011 | medium | `ItemEffect.cs:74` | OS 로캘에 따라 숫자 표기가 섞이고 글리프 경고가 쌓인다 |

---

## T01 출시 빌드에 남은 디버그·테스트 설정 차단 (우선순위 1)

- **무엇을**
  - 출시판의 디버그 값을 되돌린다. `GameManager.prefab`의 `debugStartFloor`를 0으로, `BattleScene`의 `testMode_UnlimitedShopEnhancements` 오버라이드를 0으로 바꾼다.
  - 두 플래그는 `Debug.isDebugBuild`(에디터·개발 빌드에서 true)일 때만 읽게 한다.
  - 회귀 검사의 잘못된 기대값을 고친다.
  - 낡은 디버그 도구(`StatusDebugKeys`, `VillageDebugLoadout`)는 삭제하거나 가드한다.
- **왜**
  - 이어하기가 층 진행을 잃는다.
  - 강화 상점 1회 제한이 꺼진다.
  - '(디버그: 횟수 제한 없음)' 문구가 플레이어에게 보인다.
  - 디버그 값이 씬·프리팹 직렬화 값이라 사람이 기억해서 꺼야 하는 구조이고, 이미 두 번 출시 설정에 섞였다.
  - 저장 호환 검사(`SaveCompatibilityCheck.cs:435`)는 디버그 값을 기대값으로 삼아 이 회귀를 통과시킨다.
- **어떻게**
  1. 프리팹 값 `debugStartFloor: 0`, BattleScene 오버라이드 `value: 0`.
  2. `GameManager.ResolveStartingFloor`의 debugStartFloor 분기와 `EnhanceShopNPC.UnlimitedEnhancements`에 `Debug.isDebugBuild &&` 조건을 붙인다. debugStartFloor 기능 자체는 에디터 디버깅용으로 남긴다.
  3. `SaveCompatibilityCheck.cs:435`의 기대값을 `afterRestart ? 2 : 1`로 고정한다. `DebugStartFloorCheck`의 '첫 진입: 저장 층 대신 디버그 시작 층' 케이스는 '개발 빌드에서만'이라는 의미로 고친다.
  4. `StatusDebugKeys.cs`와 `GameManager.prefab`의 그 컴포넌트를 삭제한다. 제작실 시험 도구막대의 상태이상 부여가 같은 기능을 한다.
  5. `VillageDebugLoadout`을 VillageScene에서 삭제하거나 `Populate` 첫 줄에 빌드 가드를 둔다. `InventoryManager.useDebugStartingInventory` 조건에도 `Debug.isDebugBuild`를 붙인다.
  6. 데모 빌드의 `PlayerPrefs.DeleteAll`은 시연 의도를 확인한 뒤에만 `TutorialFlow.Reset()`으로 좁힌다.
- **효과**
  - 출시 회귀 버그 3개(이어하기 층 유실, 강화 무제한, 디버그 문구 노출)가 사라진다.
  - 잠재 치트 경로 2개(마을 지급 창, 디버그 시작 인벤토리)가 출시판에서 꺼진다.
  - 출시 전 수동 체크 항목 2개가 코드 가드로 바뀐다.
  - 삭제 가능한 코드는 `StatusDebugKeys.cs` 64줄과 `VillageDebugLoadout.cs` 197줄이다.
- **작업량**: S
- **선행·주의**: 없다. 다만 T02의 이어하기 검증이 이 테마에 달려 있으므로 가장 먼저 한다. 데모 초기화 범위는 기획 결정이다.
- **검증**
  - `-Suite Save`: 기대값을 고친 뒤 3층 이어하기 복원을 확인한다.
  - `Tools > Map > Verify Debug Start Floor`
  - BattleScene 강화 상점 1회 제한을 수동으로 확인한다.
  - 오프라인 컴파일(`dotnet build Assembly-CSharp-Editor.csproj`)
  - AGENTS.md 배포 점검 항목: `GameManager.prefab`의 `debugStartFloor`, BattleScene 상점 플래그, `DEMO_BUILD`

### B-003 · high · confirmed · 도달성 confirmed — 배포 GameManager 프리팹의 debugStartFloor=1 때문에 '이어하기'가 항상 1층에서 시작한다
- **함께 보고됨**
  - B-005: 같은 결론이다. `#if` 가드 제안을 더했다.
  - B-007: 같은 결론이다. 덮어쓰기 연쇄(.bak 교체)를 보였다.
- **위치**: `Assets/Prefabs/GameManager.prefab:276` (+ `Assets/Scripts/Managers/GameManager.cs:208-212`, `Assets/Editor/Gameplay/SaveCompatibilityCheck.cs:435`, `Assets/Editor/Gameplay/DebugStartFloorCheck.cs`, `Assets/Scripts/UI/Menu/MainMenuManager.cs:119`)
- **문제(왜)**
  - 타이틀의 이어하기는 BattleScene을 바로 로드하므로 `_pendingNextFloor`가 0이다. 그래서 `ResolveStartingFloor`의 debugStartFloor 분기가 저장 층보다 먼저 걸린다.
  - 3층에서 저장하고 이어하면 장비·골드·소환수는 3층 기준으로 복원되는데 지형은 1층이다.
  - 1층 포탈을 타면 `TrySaveRunAtFloor(2)`가 3층 체크포인트를 덮는다. 한 번 더 이동하면 `File.Replace`가 `.bak`까지 교체해 원래 진행을 되찾을 수 없다.
- **근거**
  - `debugStartFloor: 1`(커밋 60cda27d7)이고 BattleScene·VillageScene 어디에도 이 값의 오버라이드가 없다.
  - `GameManager.cs:208` `if (debugStartFloor > 0) { … return debugStartFloor; }`는 `return savedFloor;`(:211)보다 앞에 있다.
  - `SaveCompatibilityCheck.cs:435` `int expectedFloor = manager.debugStartFloor > 0 ? manager.debugStartFloor : …`
- **고치는 법**
  - 프리팹 값을 0으로 되돌린다.
  - 분기를 `Debug.isDebugBuild`로 가드한다.
  - 검사 기대값을 `afterRestart ? 2 : 1`로 고정한다.
  - `_loadedSaveData == null`일 때만 적용하는 방식은 쓰지 않는다. 세이브가 있을 때의 디버그 시작 층 기능까지 죽기 때문이다(B-007 검증기 의견).
- **효과**: 이어하기의 층 유실이 0건이 된다. 디버그 값이 켜진 빌드도 세이브를 손상시키지 않고, 회귀 검사가 같은 문제를 다시 잡는다.
- **작업량**: S

### B-010 · medium · confirmed — 배포 BattleScene에 testMode_UnlimitedShopEnhancements=1이 켜져 있어 강화 상점 횟수 제한이 없다
- **함께 보고됨**: B-018(`Debug.isDebugBuild` 한 줄로 막자는 최소 수정안)
- **위치**: `Assets/Scenes/BattleScene.unity:1363-1364` (+ `Assets/Scripts/NPC/Shop/InDungeon/EnhanceShopNPC.cs:28-29·58`, `Assets/Scripts/Managers/GameManager.cs:132-133`)
- **문제(왜)**
  - 상점 하나에서 장비를 최종 단계까지 강화할 수 있어 '상점당 1회' 밸런스가 무너진다.
  - 플레이어에게 '(디버그: 횟수 제한 없음)'이 보인다.
- **근거**
  - 프리팹 오버라이드 `propertyPath: testMode_UnlimitedShopEnhancements / value: 1`(커밋 252ba9f7f, 2026-10-16)
  - `UpgradeLimitReached => _used && !UnlimitedEnhancements;`
  - 빌드 전처리기(`ProjectContentBuild.OnProcessScene`)는 이 플래그를 보지 않는다.
- **고치는 법**: 오버라이드를 0으로 되돌린다. `EnhanceShopNPC.cs:28`을 `Debug.isDebugBuild && GameManager.Instance != null && …`로 바꾼다. 별도 빌드 검사기는 만들지 않는다.
- **효과**: 배포 밸런스가 테스트 설정에 좌우되지 않는다. 골드 비용과 최종 단계 제한은 이미 있어 크래시는 없다.
- **작업량**: S

### B-014 · medium · confirmed — StatusDebugKeys가 입력창 포커스를 보지 않아 시험 중 숫자를 입력하면 모든 적에게 상태이상이 걸린다
- **함께 보고됨**
  - B-073: 레거시 Input, 취약 누락, 이미 없는 SummonButton 액션을 언급하는 주석, 제작실 도구막대와 중복
  - B-040: '유물/아이템 시스템이 아직 없다'는 낡은 주석
- **위치**: `Assets/Scripts/Systems/StatusDebugKeys.cs:40` (+ `:8-9·15·25-31`, `Assets/Prefabs/GameManager.prefab:79`, `Assets/Scripts/World/Workshop/Window/WorkshopTuning.cs:322-324`, `WorkshopReturn.cs:377-398`)
- **문제(왜)**
  - F7 튜닝 오버레이의 수치 칸(`WorkshopUI.Stepper` → `TMP_InputField`)에 '3'을 입력하면 `Input.GetKeyDown(Alpha3)`도 함께 발동한다. 그러면 모든 적이 출혈 상태가 되어 튜닝 시험이 오염된다.
  - 바인딩은 1~5(기절~BloodPop)뿐이고 취약·약점 노출은 없다.
  - 주석이 현재 시스템과 맞지 않는다.
- **근거**
  - `if (!Input.GetKeyDown(key)) continue;`에는 포커스 검사가 없다. `WorkshopTuning.cs:324`는 자기 단축키에만 `input.isFocused`를 검사한다.
  - `enableDebugKeys: 1`
  - 파일 전체가 `#if UNITY_EDITOR || DEVELOPMENT_BUILD` 안이므로 릴리스에는 들어가지 않는다.
- **고치는 법**: 파일과 GameManager 프리팹의 컴포넌트를 삭제하고 제작실 시험 도구막대(`WorkshopReturn.ApplyStatus`)로 일원화한다. 남겨야 한다면 `Update` 첫 줄에서 `EventSystem.current?.currentSelectedGameObject`의 `TMP_InputField.isFocused`를 검사하고 `Keyboard.current`로 바꾼다.
- **효과**: 입력 중 디버그 키가 오동작하지 않고 튜닝 시험을 재현할 수 있다. 64줄과 파일 1개가 줄어든다.
- **작업량**: S

### B-154 · low · plausible — VillageDebugLoadout 창 닫기가 폐기 예정 API(ClosePopUpUI)를 쓰고 UIEventBus 닫힘을 알리지 않는다
- **위치**: `Assets/Scripts/NPC/VillageDebugLoadout.cs:150-151` (+ `Assets/Scripts/Managers/UI/UIPopUpManager.cs:229`, `Assets/Scripts/UI/Common/PopupSystem.cs:28`)
- **문제(왜)**: `SetActive(false)` 뒤에 '맨 위 창 닫기'를 부른다. 그래서 `NotifyClose`가 빠지고 닫힘 소리와 NPC 팝업의 열림 상태가 어긋날 수 있다.
- **근거**: `UIPopUpManager.Instance.ClosePopUpUI();`(`[Obsolete("Close(root) 를 쓰세요…")]`). [검증기 보정] 버튼을 누르는 순간 맨 위 창은 보통 이 창이라, 엉뚱한 창이 닫히는 경로는 확인하지 못했다.
- **고치는 법**: `UIPopUpManager.Instance.Close(gameObject)` 한 줄로 바꾼다. B-163에서 이 파일을 삭제하면 이 항목도 함께 사라진다. `PopupSystem`도 `Open(root, Layer.Window)`로 옮긴 뒤 obsolete 멤버를 지운다.
- **효과**: 폐기 API가 사라지고 팝업 스택이 일관된다.
- **작업량**: S

### B-155 · low · plausible — 데모 빌드가 실행할 때마다 PlayerPrefs.DeleteAll로 음량·언어 옵션까지 지운다
- **위치**: `Assets/Scripts/Systems/SaveLoad/DemoDataReset.cs:6-13` (+ `Assets/Scripts/Managers/TutorialFlow.cs:42`)
- **문제(왜)**: 진행 초기화가 목적이라면 BGM·SFX 음량과 Localization의 selected-locale도 매번 지워진다.
- **근거**: `#if DEMO_BUILD && !UNITY_EDITOR && !LEVEL_WORKSHOP` → BeforeSceneLoad에서 `PlayerPrefs.DeleteAll();`. [검증기 보정] 시연장에서 방문자마다 처음 상태로 시작하는 것이 의도일 수 있다. 버그라기보다 설계 선택이다.
- **고치는 법**: 옵션을 보존하기로 정했다면 `TutorialFlow.Reset()`만 호출한다. 진행용 PlayerPrefs 키는 튜토리얼 완료 키 하나뿐이다.
- **효과**: 초기화 범위가 진행 데이터로 좁아진다.
- **작업량**: S

### B-163 · low · plausible — 출시 VillageScene에 가드 없는 치트 로드아웃(VillageDebugLoadout)과 디버그 시작 인벤토리 설정이 남아 있다
- **처리(사용자 결정 3, 2026-12-07)**: 퇴역. `VillageDebugLoadout`(`Legacy/Runtime/NPC`)과 검사 `VillageLoadoutCheck`(`Legacy/Editor/Gameplay`)를 옮기고 `MinionSelectNPCSetup.VerifyVillageChoices`를 지웠다. VillageScene `ShopUI`의 컴포넌트를 지우고 템플릿 버튼 `Button_SkillSelect`를 껐다(B-167 해소). 디버그 시작 인벤토리는 `CheckReleaseConfig`가 계속 본다.
- **함께 보고됨**: B-167(활성 컴포넌트가 붙은 ShopUI가 NPC로 열릴 수 있다는 지적)
- **위치**: `Assets/Scripts/NPC/VillageDebugLoadout.cs:7-17` (+ `Assets/Scenes/VillageScene.unity:134379-134386·32848-32849`, `Assets/Scripts/Systems/Growth/InventoryManager.cs:247·278·557`)
- **문제(왜)**: 씬 체크박스 하나만 바뀌어도 출시판에 모든 장비·소환수·아이템을 공짜로 주는 창이 열린다. `useDebugStartingInventory`의 기본값도 true다.
- **근거**: 파일에 `#if`가 없다. ShopUI는 `m_IsActive: 0`이고 그 부모 'NPC'도 비활성이다. 씬의 `debugStartingMinions` 크기가 0이라 지금은 효과가 없는 잠재 위험이다.
- **고치는 법**: 제작실 시험 지급이 같은 기능을 대체하므로 씬 오브젝트와 스크립트를 삭제한다. 남긴다면 `Populate`에 `#if !(UNITY_EDITOR || DEVELOPMENT_BUILD || LEVEL_WORKSHOP)` 비활성 가드를 두고, `InventoryManager.cs:278·557` 조건에 `Debug.isDebugBuild`를 붙인다.
- **효과**: 출시판에서 치트 경로가 컴파일 단계에서 사라진다. 197줄을 지울 수 있다.
- **작업량**: S

---

## T02 런 종료 흐름(사망·클리어·메뉴 이탈·층 이동)을 세이브와 일치 (우선순위 2)

- **무엇을**: 런이 끝나거나 씬을 떠나는 다섯 경로에서 세이브가 실제 런 상태와 일치하게 한다. 다섯 경로는 사망, 게임 클리어, 튜토리얼 재시작, ESC 메뉴 이탈, 층 이동이다.
- **왜**
  - 튜토리얼에서 죽고 재시작하면 마을 던전 입구가 반응하지 않는다.
  - 보스를 클리어해도 세이브가 남아 장비가 이월되고 보스 층을 반복할 수 있다.
  - 메뉴 이탈이나 층 이동의 로딩 중에 죽으면 진행 중이던 세이브가 지워진다.
  - 이 문제들은 `GameManager.Gameover` / `GameOverManager` / `SceneLoader` 세 파일의 같은 흐름에 있다.
- **어떻게**
  1. `GameManager.Gameover` 맨 앞(WorkshopTrial 처리 뒤)에 `if (UnityNote.SceneLoader.IsLoading) return;`을 둔다. 이 한 줄이 B-004·B-034·B-158(b) 세 경로를 함께 막는다.
  2. `OptionManager.LoadMainMenu`에서 `HitStopManager.ResetForScene()` 호출을 지운다. `SceneLoader.cs:232`가 스트리밍 뒤에 정지를 풀고, 페이드는 unscaled라 정지 중에도 진행된다.
  3. `GameOverManager.TriggerGameClear`에 `SaveSystem.DeleteSave()`와 `HitStopManager.SetPaused(true, PauseOwner.GameOver)`를 넣는다. 최종 보스 층에서 포탈을 만들지 않을지 클리어 패널을 없앨지는 기획에서 정한다. 포탈을 남긴다면 상자와 겹치지 않게 `rewardSpawnPoint`를 지정한다.
  4. `GameOverManager.RestartGame`에서 `TutorialFlow.IsRunning`이면 BattleScene(튜토리얼)을 다시 연다.
  5. `DeleteSave`가 실패하면 짧게 재시도하고 `LogError`를 남긴다. 체크포인트 검증은 `playerHP > 0f`로 바꾼다.
  6. `ResolveStartingFloor`에서 `nextFloor > 0 && _loadedSaveData?.currentFloor != nextFloor`이면 경고하고 메인 메뉴로 보낸다.
- **효과**
  - high 3건(B-001, B-002, B-004)과 medium 2건(B-026, B-034)의 경로가 사라진다.
  - plausible 3건(B-074, B-158, B-161)이 차단된다.
  - 로딩 중 사망 경로 3개를 한 줄로 막는다.
- **작업량**: M
- **선행·주의**: T01을 먼저 한다. debugStartFloor가 남아 있으면 이어하기 층을 검증할 수 없다. 3층 보스 뒤로도 계속 진행할지는 기획 결정이 필요하다.
- **검증**
  - `-Suite Save`: 이어하기, 층 이동, 재실행 복원
  - `Tools > Loading > Run Scene Transition Check`
  - `-Suite Dungeon`: 보스 층
  - 수동:
    - 튜토리얼 사망 → 재시작 → 마을 던전 입구
    - 보스 클리어 → 재시작/메인 메뉴 → 이어하기 비활성
    - ESC → 메인 메뉴 중 피격

### B-001 · high · confirmed · 도달성 confirmed — 튜토리얼에서 죽고 '재시작'하면 마을의 던전 입구가 영구히 반응하지 않는다
- **위치**: `Assets/Scripts/Managers/GameOverManager.cs:48-52` (+ `GameManager.cs:198`, `GameManager.RunProgress.cs:33`, `World/DungeonTeleporter.cs:13`, `Managers/TutorialFlow.cs`)
- **문제(왜)**
  - [재시작]은 VillageScene을 로드한다. 이때 static `TutorialFlow.IsRunning`이 true로 남는다.
  - 마을 GameManager의 `ResolveStartingFloor`가 0층을 돌려준다.
  - 던전 입구의 `SaveCurrentState`는 0층 저장을 거부해 false를 돌려준다. 안내는 없고 로그 경고만 남는다.
  - 풀려면 타이틀로 나가 새 게임을 눌러야 하고, 그러면 튜토리얼을 처음부터 다시 해야 한다.
- **근거**
  - `RestartGame → UnityNote.SceneLoader.Load("VillageScene");`(:51)
  - `IsRunning`을 false로 바꾸는 곳은 `MainMenuManager.Start:40`, `GoToNextFloor`의 `Complete`(:421), SubsystemRegistration 리셋뿐이다.
  - `:198 if (TutorialFlow.IsRunning) return 0;`
- **고치는 법**: `RestartGame`에서 `TutorialFlow.IsRunning`이면 `SceneLoader.Load("BattleScene")`, 아니면 VillageScene을 로드한다. 저장 실패 안내는 T03 B-015에서 함께 처리한다.
- **효과**: 첫 플레이어가 던전 입구에 막히는 경로가 사라진다.
- **작업량**: S

### B-002 · high · confirmed · 도달성 confirmed — 게임 클리어가 런을 끝내지 않는다: 세이브가 남고 시간이 멈추지 않으며 다음 층 포탈이 동시에 생긴다
- **함께 보고됨**: B-006(클리어 → 재시작 시 마을이 클리어 런의 골드·장비 단계·진화 소환수를 불러오고, 마을 포탈이 이를 보스 층으로 다시 저장하는 흐름)
- **위치**: `Assets/Scripts/Managers/GameOverManager.cs:28-40` (+ `Systems/MapGeneration/BossRoomEvent.cs:146-163·173`, `GameManager.cs:159`, `GameManager.RunProgress.cs:14-21`, `Assets/SOData/Map/MapGenerationData.asset:74-77`)
- **문제(왜)**
  - 최종 보스를 잡은 뒤 [재시작]을 누르면 지난 런의 장비·골드·아이템·소환수로 새 런이 시작된다.
  - [메인 메뉴]로 나가면 '이어하기'가 켜져 있어 보스 층 체크포인트를 같은 장비로 반복 파밍할 수 있다.
  - 클리어 패널이 뜬 채로 포탈을 타면 4층 이상으로도 진행된다.
- **근거**: `TriggerGameClear`는 `tmp.text = "GameClear!"` 후 패널만 띄운다. `DeleteSave` 호출은 사망(:123)·튜토리얼(:420)·새 게임·데모에만 있다. `floorBosses`는 3층 하나다.
- **고치는 법**: `TriggerGameClear` 첫 줄에 `SaveSystem.DeleteSave();`와 `HitStopManager.SetPaused(true, PauseOwner.GameOver)`를 넣는다. 최종 보스 층의 포탈 생성 여부를 정한다(B-026). 패널 문구는 `Find("Text (TMP)")` 대신 직렬화된 참조를 쓰는 것을 권장한다.
- **효과**: 클리어 후 장비가 이월되거나 보스 층을 반복하는 일이 없어진다. 클리어와 진행 중이 하나의 상태로 정해진다.
- **작업량**: S

### B-004 · high · confirmed · 도달성 confirmed — ESC 메뉴의 '메인 메뉴'가 로드 전에 시간을 되돌려, 로딩 중 맞아 죽으면 Gameover가 세이브를 지운다
- **함께 보고됨**: B-033(같은 경로. 피해 경로에 로딩 중 무적이 없다는 점을 보였다)
- **위치**: `Assets/Scripts/Managers/OptionManager.cs:185-186` (+ `UI/Menu/SceneLoader.cs:106·232`, `GameManager.cs:123`, `Entities/CharacterHealth.cs:412`)
- **문제(왜)**
  - `ResetForScene`이 timeScale을 즉시 1로 되돌린다.
  - 0.18초 페이드와 StartScene 스트리밍 동안 이전 씬의 적 AI·투사체·히트박스가 계속 움직인다. 플레이어는 입력만 막힌 채 서 있다.
  - 이 사이에 체력이 낮은 상태로 맞아 죽으면 `DeleteSave`가 실행된다.
- **근거**: `HitStopManager.ResetForScene(); // 정지 상태(ESC 메뉴)에서 나갈 경우를 대비해 반드시 복구` 바로 다음 줄이 `SceneLoader.Load("StartScene")`다. `SceneLoader.cs:232`가 이미 같은 리셋을 한다.
- **고치는 법**: :185를 지운다. `Gameover` 첫 줄에 `IsLoading` 가드를 둔다(테마 공통).
- **효과**: 메뉴로 나가는 동안 전투가 0프레임 진행되고, 세이브 삭제 경로가 사라진다.
- **작업량**: S

### B-026 · medium · confirmed — 보스 처치 시 보상 상자와 다음 층 포탈이 방 정중앙 같은 자리에 생기고 GameClear 패널까지 함께 뜬다
- **위치**: `Assets/Scripts/Systems/MapGeneration/BossRoomEvent.cs:143·154-155·173` (+ `Room_Boss.prefab:21489·21491`)
- **문제(왜)**: 두 `IInteractable`이 겹쳐 F 포커스가 위치 정렬에 좌우된다. 상자를 열기 전에 포탈을 밟으면 보상을 잃는다. 'GameClear'와 '다음 층'이라는 서로 다른 종료 흐름이 동시에 열린다.
- **근거**: `rewardSpawnPoint: {fileID: 0}`이면 상자는 방 중앙에 생기고, `portalPos`도 방 중앙이다.
- **고치는 법**: B-002에서 정한 흐름 하나만 남긴다. 포탈을 남긴다면 `Room_Boss`에 `rewardSpawnPoint`를 지정한다.
- **효과**: 보상이 사라지는 경로와 서로 상충하는 종료 UI가 없어진다.
- **작업량**: S

### B-034 · medium · plausible — 층 이동 3초 연출 중에 사망하면 이미 쓴 다음 층 세이브가 지워지고 새 층이 빈 런으로 시작한다
- **위치**: `Assets/Scripts/Managers/GameManager.cs:116-125` (+ `:428`, `UI/Menu/SceneLoader.cs:189-201`, `UI/Menu/FloorTravel.cs`, `Entities/CharacterHealth.cs:148·412`)
- **문제(왜)**
  - `GoToNextFloor`는 N+1층을 먼저 저장한 뒤 3초 포탈 연출을 돈다. 그동안 timeScale은 1이고 입력만 막힌다.
  - 남은 출혈·중독 틱이나 날아오던 투사체로 죽으면 게임 오버 패널이 옛 씬과 함께 사라진다.
  - 플레이어는 장비·골드 없이 체력이 가득 찬 채 다음 층에 도착하고, 세이브는 없다.
- **근거**: `Gameover`에 `IsLoading` 검사가 없다. [검증기 보정] 경로는 성립하지만 3초 안에 치명타가 들어오는 실제 사례는 확인하지 못했다.
- **고치는 법**: 테마 공통의 `IsLoading` 가드 한 줄을 쓴다. 피해 핫패스에 SceneLoader 의존성을 넣지 않는다.
- **효과**: 층 이동 중 사망으로 세이브가 삭제되거나 런이 초기화되는 일이 0건이 된다.
- **작업량**: S

### B-074 · low · confirmed — SaveSystem.DeleteSave가 .bak을 먼저 지우고, Gameover는 그 결과를 무시한다
- **함께 보고됨**: B-172(잠금으로 삭제가 실패하면 사망 후 '이어하기'로 체크포인트가 되살아난다)
- **위치**: `Assets/Scripts/Systems/SaveLoad/SaveSystem.cs:69-85` (+ `GameManager.cs:123`, `UI/Menu/MainMenuManager.cs:95`)
- **문제(왜)**: 백신이나 클라우드 동기화가 파일을 잠근 순간 죽으면 원본이 남아 영구 사망 규칙이 우회된다. 새 게임은 false를 받아도 아무 반응 없이 시작하지 않는다.
- **근거**: `File.Delete(path + ".bak"); File.Delete(path);` 뒤에 `GameManager.cs:123 SaveSystem.DeleteSave();`가 반환값을 버린다. [검증기 보정] 순서를 바꿔도 소용없다. `ReadCheckpoint`가 원본이 없으면 백업으로 복구하기 때문이다.
- **고치는 법**: 실패하면 짧게 재시도하고 `LogError`를 남긴다. 그래도 실패하면 `GameOverManager`의 재시작·메인 메뉴 진입 직전에 한 번 더 지운다. 새 게임 실패는 사용자에게 안내한다. 'dead' 표시 파일은 과하다.
- **효과**: 사망 후 체크포인트가 되살아나는 경로와 새 게임 무반응이 사라진다.
- **작업량**: S

### B-158 · low · plausible — 다음 층 로드가 디스크 세이브의 층과 목표 층을 비교하지 않는다
- **위치**: `Assets/Scripts/Managers/GameManager.cs:159·196-206` (+ `Systems/SaveLoad/SaveSystem.cs:102-107`, `GameManager.RunProgress.cs:43-46`)
- **문제(왜)**
  - (a) 원본이 일시적으로 Unreadable이면 `.bak`(이전 층 체크포인트)으로 N+1층에 진입해, 그 층에서 얻은 것이 사라진다.
  - (b) 로딩 중 사망으로 세이브가 없으면 시작 장비로 N+1층을 시작한다.
  - 두 경우 모두 경고 로그만 남는다.
- **근거**: `ResolveStartingFloor`는 `nextFloor > 0`이면 저장 층과 비교하지 않고 바로 반환한다.
- **고치는 법**: (b)는 테마 공통 가드로 막힌다. 불일치하면 경고하고 메인 메뉴로 보낸다. 백업으로 넘어가는 정책은 바꾸지 않는다.
- **효과**: 인벤토리 롤백과 시작 장비로 바뀌는 무증상 경로 2개가 사라진다.
- **작업량**: M

### B-161 · low · plausible — 체력 0인 체크포인트도 유효로 받아 isDead=true인 플레이어가 생성될 수 있다
- **위치**: `Assets/Scripts/Systems/SaveLoad/SaveSystem.cs:140` (+ `GameManager.RunProgress.cs:29`, `Entities/CharacterHealth.cs:427-431`)
- **문제(왜)**: HP 0이 기록되면 죽은 채로 생성되고, Gameover는 다시 불리지 않아 조작할 수 없는 상태가 된다.
- **근거**: `data.playerHP >= 0f`. [검증기 보정] 정상 플레이에서는 사망 시 세이브를 지우므로 HP 0이 쓰이는 경로를 찾지 못했다. 외부 편집이나 경합으로만 생긴다.
- **고치는 법**: `data.playerHP > 0f`로 바꾼다(1줄).
- **효과**: 죽은 상태로 생성되는 체크포인트를 원천 차단한다.
- **작업량**: S

---

## T03 세이브 무손실: 이름 해석 실패 보존과 저장 실패 안내 (우선순위 3)

- **무엇을**
  - 세이브의 이름 키를 해석하지 못하면 버리지 않고 원문 그대로 다시 쓴다.
  - 에셋 이름을 바꾸면 `formerAssetNames`가 자동으로 남게 한다.
  - 레지스트리가 없으면 저장을 금지한다.
  - 저장이 실패한 포탈은 화면에 안내를 띄운다.
  - 에디터 세이브 파일을 빌드 세이브와 분리한다.
- **왜**
  - 에셋 이름 변경, 제작실 '파일까지 지우기', 레지스트리 누락 중 하나만 일어나도 소환수·아이템·장비·보물이 조용히 사라진다.
  - 층을 두 번 이동하면 원본과 `.bak`이 모두 손실된 상태가 된다.
  - 저장이 실패하면 포탈은 아무 반응이 없다.
- **어떻게**
  1. `ItemPouch`·`InventoryManager`·`EquipmentInventoryManager`가 해석하지 못한 키를 보관했다가 `SaveToData`에서 다시 쓴다. 보물 해석 실패에는 경고를 남긴다.
  2. `Assets/Editor`에 `AssetModificationProcessor.OnWillMoveAsset`을 둔다. 대상은 `ItemSO`/`EquipmentSO`/`MainMinionDataSO`이고, 파일 이름이 바뀌면 옛 이름을 추가하고 `SetDirty`한다. `ProjectContentBuild.PrepareForBuild`에서 이름과 별칭의 충돌을 검사한다.
  3. `InitializeRunGrowth`에서 `hasSave && registry == null`이면 오류를 내고 저장을 금지한다.
  4. `DungeonTeleporter`와 `FloorProceedPortal`이 false일 때 기존 알림 경로로 한 줄 안내를 띄운다.
  5. 에디터 전용 파일명 `save_data.editor.json`을 쓰고, `WorkshopTrial.End`에서 시험 세이브 폴더를 지운다.
- **효과**
  - 영구 유실 경로 4종(소환수·아이템·장비·보물)이 사라진다. 이름 해석 실패는 일시적인 표시 누락으로 끝나고, 에셋을 고치면 다음 로드에서 복구된다.
  - 수동으로 별칭을 관리하던 일이 없어진다.
  - '포탈이 안 열림' 무반응이 안내로 바뀐다.
- **작업량**: M
- **선행·주의**: T02 다음에 한다(같은 SaveSystem·GameManager 파일). T16에서 보물 시스템을 퇴역시키면 2단계의 보물 처리는 빠진다.
- **검증**
  - `-Suite Save`: v2 이전 세이브, 백업 복구, 재실행 복원. 레지스트리에 없는 이름을 로드 → 저장 → 원문 유지 케이스를 추가한다.
  - `-Suite ProjectContent`: `formerAssetNames` 굽기와 `content_<id>` 해석

### B-015 · medium · confirmed — 체크포인트 저장이 실패하면 포탈이 아무 반응 없이 멈춘다
- **함께 보고됨**: B-150(마을·층 포탈 공통. [검증기 보정] 손상된 세이브는 이어하기를 끄고 새 게임이 지우므로 '영원히 실패'는 과장이다)
- **위치**: `Assets/Scripts/Systems/SaveLoad/SaveSystem.cs:51-55` (+ `GameManager.cs:428`, `World/FloorProceedPortal.cs:40`, `World/DungeonTeleporter.cs:13`, `Player/PlayerController.Interaction.cs:12`)
- **문제(왜)**: 디스크 부족, 파일 잠금, 권한, 다른 스키마의 `.bak` 중 하나만 있어도 F를 눌러도 아무 일이 없다. 배포판에서는 로그도 보이지 않는다.
- **근거**: `catch (Exception ex) { Debug.LogWarning(…); return false; }`. `InteractWithFocusedTarget`은 반환값을 무시한다.
- **고치는 법**: 두 포탈에서 false일 때 '저장하지 못했습니다. 잠시 후 다시 시도하세요' 한 줄을 띄운다. 사유를 담는 enum은 만들지 않는다.
- **효과**: 원인을 알 수 없는 진행 막힘 신고가 사라진다.
- **작업량**: S

### B-016 · medium · confirmed — 세이브의 이름을 찾지 못하면 소환수·아이템·장비·보물을 조용히 버리고, 체크포인트 두 번 안에 원본과 백업이 모두 덮인다
- **위치**: `Assets/Scripts/Systems/Growth/ItemPouch.cs:321` (+ `InventoryManager.cs:499-503·517-520·551-552`, `EquipmentInventoryManager.cs:398-404`, `SaveSystem.cs:48`)
- **문제(왜)**: 해석 실패가 그대로 다음 저장의 원본이 된다. 사용자에게는 안내가 없고, 개발자가 에셋을 되돌려도 복구할 데이터가 남지 않는다.
- **근거**
  - 아이템: `if (item == null) { Debug.LogWarning(…); continue; }`
  - 소환수: 경고만 남기고 슬롯을 비운다.
  - 보물: 로그도 없이 버린다.
  - 장비: 시작 장비로 바꾼다.
  - 레지스트리가 null이면 골드를 복원하기 전에 return한다.
- **고치는 법**: 해석하지 못한 원본 키를 보존했다가 다시 쓴다(테마 1단계). 레지스트리 null은 B-138의 저장 금지로 처리한다.
- **효과**: 영구 유실 경로 4개가 사라진다.
- **작업량**: M

### B-017 · medium · confirmed — 세이브 키가 에셋 파일 이름인데, Unity에서 이름을 바꿀 때 formerAssetNames를 남기거나 막는 장치가 없다
- **위치**: `Assets/Scripts/SOData/Define/Registry/GrowthRegistrySO.cs:30·44·52` (+ `ItemSO.cs:87`, `EquipmentSO.cs:13`, `MainMinionDataSO.cs:109`, `Assets/Editor/Map/ProjectContentBuild.cs:47`)
- **문제(왜)**: Project 창에서 이름을 바꾸면 GUID 참조는 유지되지만 기존 세이브는 그 항목을 찾지 못한다. 'MeleeDoll Minion' 같은 이름 변경 이력이 있어, 지금은 사람이 기억해서 별칭을 넣는 방식이다.
- **근거**: `m.name == key`로 찾는다. `AssetModificationProcessor`는 `OnWillSaveAssets`(ProjectContentBuild) 하나뿐이다.
- **고치는 법**: 테마 2단계의 `OnWillMoveAsset` 자동 별칭과 빌드 시 충돌 검사를 둔다.
- **효과**: 이름 변경으로 세이브가 깨지는 경로가 0개가 된다.
- **작업량**: M

### B-065 · low · confirmed — 크래시로 남은 .tmp와 제작실 시험마다 새로 만든 세이브 폴더를 지우지 않는다
- **위치**: `Assets/Scripts/Systems/SaveLoad/SaveSystem.cs:28` (+ `World/Workshop/Runtime/WorkshopTrial.cs:137·159-166`)
- **문제(왜)**: `temporaryCachePath/WorkshopTrial/<GUID>` 폴더가 시험 횟수만큼 쌓인다.
- **근거**: `End()`에 폴더 삭제가 없다. [검증기 보정] `.tmp`가 남는 경우는 쓰기와 Move 사이에 프로세스가 죽을 때뿐이라 매우 드물다.
- **고치는 법**: `WorkshopTrial.End`에서 `try { Directory.Delete(SaveFolder, true); } catch {}`를 한다. `.tmp` 청소는 생략한다.
- **효과**: 고아 폴더가 더 쌓이지 않는다.
- **작업량**: S

### B-138 · low · plausible — 레지스트리가 없으면 인벤토리·주머니가 일부만 로드된 뒤 다음 저장이 원본 세이브를 덮는다
- **위치**: `Assets/Scripts/Systems/Growth/InventoryManager.cs:499-503` (+ `ItemPouch.cs:312-314`, `Managers/GameManager.RunProgress.cs:7-21`)
- **문제(왜)**: 레지스트리 참조가 깨진 빌드에서는 이어하기가 골드 0·빈 칸으로 시작하고, 층 이동 저장이 진짜 세이브를 덮는다.
- **근거**: [검증기 보정] `growthRegistry`는 GameManager 프리팹 기본값(:344)으로 연결되어 있다. 설정 오류를 가정한 시나리오다.
- **고치는 법**: `InitializeRunGrowth`에 가드 하나를 둔다(테마 3단계).
- **효과**: 설정 오류가 세이브의 영구 손실로 번지지 않는다(3~5줄).
- **작업량**: S

### B-160 · low · plausible — 에디터 플레이와 배포 빌드가 같은 save_data.json을 쓴다
- **위치**: `Assets/Scripts/Systems/SaveLoad/SaveSystem.cs:10` (+ `ProjectSettings/ProjectSettings.asset:15-16`)
- **문제(왜)**: 에디터에서 BossTestScene 같은 테스트 씬을 돌리면 같은 PC에 설치된 빌드의 런을 덮는다.
- **근거**: 둘 다 `LocalLow/DefaultCompany/Necromander_3`를 쓴다. [검증기 보정] PlayerPrefs는 에디터와 빌드의 레지스트리 경로가 달라 공유되지 않는다.
- **고치는 법**: `#if UNITY_EDITOR`일 때 `SaveFileName = "save_data.editor.json"`을 쓴다. companyName 변경은 기존 플레이어의 세이브 경로를 옮기므로 따로 판단한다.
- **효과**: 에디터 플레이가 빌드 세이브를 덮지 않는다.
- **작업량**: S

---

## T04 씬 초기화·전환 실패 소프트락 제거 (우선순위 4)

- **무엇을**: 다음 실패를 모두 '오류 화면 + 타이틀로' 경로로 끝내고, 무한 로딩이나 암전으로 굳는 일이 없게 한다.
  - `GameManager.Awake`·`Start`의 초기화 예외
  - 맵 생성 실패
  - 문 이동 중 암전 콜백 예외
- **왜**: 실패 분기가 `SceneLoader._isLoading`을 풀지 않는다. 예외가 나면 Unity가 코루틴을 조용히 끝내 `InitializationError`도 설정되지 않는다. `Fader` 암전 콜백에는 try가 없다. 결과는 Alt+F4 외에 나갈 방법이 없는 상태다.
- **어떻게**
  1. `SceneLoader.FinishWhenReady`의 실패 분기와 `manager == null` 분기를 try/finally로 묶어 `_isLoading`을 정리하고 '타이틀로' 버튼을 띄운다.
  2. `GameManager.Start`의 각 준비 단계를 `Guard(step, "이름")` 래퍼로 감싼다. 또는 `LoadingProgress`가 N초 동안 변하지 않으면 실패로 처리하는 타임아웃 하나를 둔다. 후자가 더 작다.
  3. `GameManager.cs:184-185`의 `ProjectFloorData.CreateSettings`를 try/catch로 감싸 실패하면 `InitializationError`를 설정한다.
  4. `MapGenerator` 후반(인스턴스 생성~문 연결)이 실패하면 `ClearExistingMap` 뒤 새 시드로 N회 다시 시도한다. `_isGenerating`은 finally로 해제한다.
  5. `Fader.FadeOutInRoutine`의 `onBlackoutCallback?.Invoke()`를 try/catch로 감싼다. 문과 SceneLoader를 한 번에 보호한다.
  6. `OptionManager.OpenDirectlyToSettings`에 SubsystemRegistration 리셋 한 줄을 둔다.
- **효과**: 무한 로딩·암전 소프트락 경로 5개(B-019·B-028·B-029·B-031·B-162)가 회복 가능한 오류로 바뀐다. 맵 생성 실패는 재시도로 풀리지 않는다(4번 새 시드 재시도는 정상 플레이에서 닿지 않고 자식 코루틴 예외를 잡지 못해 미뤘다). 대신 진행 정지 감시(`SceneLoader.stallSeconds`)가 타이틀로 돌려보낸다(README X07 진행 줄).
- **작업량**: M
- **선행·주의**: T02와 `GameManager.cs`에서 충돌하므로 순서대로 커밋한다.
- **검증**
  - `Tools > Loading > Run Scene Transition Check`
  - `-Suite Dungeon`: 같은 시드로 두 번 로드하고 현재 씬에서 다시 생성
  - `-Suite World`
  - 수동: 앵커를 깨뜨린 방 프리팹 사본으로 실패 화면과 재시도를 확인

### B-019 · medium · confirmed — 씬 초기화가 실패하면 SceneLoader가 _isLoading=true인 채 로딩 화면에 영구히 머문다
- **위치**: `Assets/Scripts/UI/Menu/SceneLoader.cs:285-295·312` (+ `Managers/GameManager.cs:274·282·414`)
- **문제(왜)**: `IsLoading`이 true로 남아 모든 포탈·메뉴 입력이 막힌다. 세이브는 이미 다음 층으로 기록되어 있어, 다시 실행해도 같은 실패를 반복할 수 있다.
- **근거**: `loadingText.text = "씬 준비 실패 · 게임을 다시 시작해 주세요."; … yield break;`가 :312의 `_isLoading = false`에 닿지 않는다. 발생 조건이 드물어 medium으로 둔다.
- **고치는 법**: 테마 1단계(+ 4단계의 재시도)를 적용한다.
- **효과**: 치명적인 초기화 실패가 하드락 대신 회복 가능한 오류가 된다.
- **작업량**: M

### B-028 · medium · plausible — 문 이동의 암전 콜백 안에서 예외가 나면 화면 암전·입력 잠금·문 전체 잠금으로 굳는다
- **함께 보고됨**: B-032(static `_isTeleporting`에 리셋이 없다는 관점. [검증기 보정] 시나리오 (2) '플레이 간 잔존'은 틀렸다. `m_EnterPlayModeOptions`가 0이라 도메인이 리로드되고, `Fader.OnDisable`의 Interrupt가 플래그를 푼다)
- **위치**: `Assets/Scripts/UI/Tool/Fader.cs:275` (+ `Systems/MapGeneration/DoorController.cs:14·67·88·124`, `MapGenerator.cs`의 `UpdateMiniMapCameraFocus`)
- **문제(왜)**: 미니맵·새 무리·타일 애니메이션 범위처럼 이동과 무관한 시스템 하나의 null 참조가 진행 불능으로 번진다.
- **근거**: `onBlackoutCallback?.Invoke();`에는 try가 없다. 예외가 나면 `FadeTo(1)`과 `ReleasePlayer`가 실행되지 않고 `_isTeleporting`은 true로 남는다.
- **고치는 법**: `try { onBlackoutCallback?.Invoke(); } catch (Exception e) { Debug.LogException(e); }`. 방 진입 부수효과를 `OnPlayerEnteredRoom` 구독으로 옮기는 것은 선택이다.
- **효과**: 2줄 수정으로 부가 시스템의 예외가 소프트락으로 번지지 않는다.
- **작업량**: S

### B-029 · medium · plausible — 맵 생성 실패 경로에 전체 재시도와 try/finally가 없어 '씬 준비 실패' 화면에 갇힌다
- **위치**: `Assets/Scripts/Systems/MapGeneration/MapGenerator.cs:1239-1244` (+ `:1178-1182`, `GameManager.cs:274`, `SceneLoader.cs:289-291`)
- **문제(왜)**: 플래너는 15회 재시도하지만 문 연결 실패나 방 생성 예외에는 다른 시드로 다시 시도하는 경로가 없다. 제작실에서 방 개수·프리팹을 편집할 수 있어 이런 조합이 생기기 쉬워졌다.
- **근거**: `if (!ApplyGridDoorLink(link)) { ClearExistingMap(); _isGenerating = false; yield break; }`. [검증기 보정] `ApplyGridDoorLink`는 프리팹·카탈로그 결함일 때만 실패한다.
- **고치는 법**: 테마 4단계를 적용한다.
- **효과**: 드물지만 치명적인 '층 진입 불가'가 자동 재시도로 대부분 해소된다.
- **작업량**: M

### B-031 · medium · plausible — GameManager.Start 초기화 코루틴에서 예외가 나면 로딩 화면이 오류 메시지 없이 무한 대기한다
- **위치**: `Assets/Scripts/Managers/GameManager.cs:253` (+ `:274·282·314·318·328`, `UI/Menu/SceneLoader.cs:281-293`)
- **문제(왜)**: `PrepareFloorSpawnCells`·`PrewarmEncounter`·`PolishFeedback.Prewarm` 가운데 하나라도 예외를 던지면 `IsPlayerReady`와 `InitializationError`가 모두 비어 있고, 대기 루프에는 타임아웃이 없다.
- **근거**: `IEnumerator Start`에 try가 없고, `InitializationError`는 두 경우에만 설정된다.
- **고치는 법**: 테마 2단계를 적용한다(타임아웃 권장).
- **효과**: 무한 로딩이 원인 메시지가 있는 실패 화면으로 바뀐다.
- **작업량**: S

### B-151 · low · plausible — OptionManager.OpenDirectlyToSettings 정적 플래그를 다시 초기화하지 않는다
- **위치**: `Assets/Scripts/Managers/OptionManager.cs:11·33` (+ `UI/Menu/MainMenuManager.cs:132-133`, `Assets/Editor/UI/UIKitApply.cs:530`)
- **문제(왜)**: 옵션 씬의 Start 전에 로드가 실패하면 메인 메뉴의 옵션 버튼이 반응하지 않는다.
- **근거**: [검증기 보정] B-032 판정상 이 프로젝트는 도메인 리로드가 켜져 있다. 그래서 플레이 사이에 값이 남는 일은 없고, 같은 플레이 세션 안에서 1~2프레임 창에 로드가 실패하거나 `UIKitApply` 검사가 중간에 실패한 경우만 남는다. 발생은 확인하지 못했다.
- **고치는 법**: `[RuntimeInitializeOnLoadMethod(SubsystemRegistration)] static void Reset() => OpenDirectlyToSettings = false;`
- **효과**: 다른 정적 플래그(TutorialFlow 등)와 리셋 규칙이 같아진다.
- **작업량**: S

### B-162 · low · plausible — 층 설정을 만들다 예외가 나면 GameManager.Awake가 중단되어 로딩 화면이 무한 대기한다
- **위치**: `Assets/Scripts/Managers/GameManager.cs:184-185` (+ `World/Workshop/Runtime/WorkshopFloor.cs:108-109`, `ProjectFloorData.cs`)
- **문제(왜)**: `CreateSettings`의 검증 예외(`InvalidDataException("튜토리얼 방 원본을 찾을 수 없습니다.")`)가 Awake 밖으로 나가면 `InitializeGame`이 실행되지 않는다.
- **근거**: [검증기 보정] 지금 DATA에는 `WORLD/FLOORS`가 없어 `ForGame`이 null을 돌려주므로 당장은 발생하지 않는다. 카탈로그를 다시 구운 뒤 DATA 튜토리얼 경로가 사라진 방을 가리키면 재현된다.
- **고치는 법**: 테마 3단계를 적용한다.
- **효과**: 데이터 불일치 상황에서 무한 로딩 대신 오류 화면이 뜬다.
- **작업량**: S

---

## T05 방 이벤트의 클리어·스폰 실패 규칙 통일 (우선순위 5)

- **무엇을**
  - '문 열기'와 '방 클리어 알림'을 분리한다(`MarkCleared(bool notify)`).
  - 엘리트 소환이 실패했을 때 보스 방과 같은 가드를 둔다.
  - Normal·Elite·Boss 세 방 이벤트에 복제된 보상 상자·포탈·적 등록 코드를 공용으로 옮긴다.
  - 스폰 대체 규칙의 순서와 캐시를 고친다.
- **왜**
  - 상점에 들어가기만 해도 '방 클리어' 전역 신호가 나가 회복 아이템과 클리어 연출이 발동한다.
  - 데이터 결함(엘리트 풀이 비거나 NavMesh 밖에서 소환)이 '공짜 보상 + 다음 층 포탈'로 이어진다.
  - 같은 버그를 Boss에서만 고치고 Elite에서는 놓친 것처럼, 수정이 형제 클래스로 퍼지지 않는다.
- **어떻게**
  1. `RoomInstance.MarkCleared(bool notify = true)`. `ShopRoomEvent:32`, `EliteRoomEvent:123`, `RewardRoomEvent:41`은 `false`를 넘긴다.
  2. `EliteRoomEvent.DelayedSpawnElite`: `SpawnEliteOnly` 뒤에 `_activeEnemies.Count == 0`이면 실패로 처리한다. 문을 열고 `_spawnFailed`를 켠 다음 `_isSpawnPending`을 푼다. `OnPlayerEnter` 맨 앞에서 `_spawnFailed`를 검사한다.
  3. 보상 상자·포탈 생성을 static 도우미 하나로 옮긴다. `IEnemyOwnerRoom.RegisterActiveEnemy`를 세 이벤트에 붙여 `DualSplitAIPatternSO`의 세 갈래 분기를 한 줄로 줄인다.
  4. `NormalRoomEvent`의 빈 등록부 검사를 층 풀 대체 뒤로 옮긴다.
  5. 스폰 칸 캐시가 '비어 있음'도 기억하게 한다.
  6. EnhanceShop → Shop 프리팹 대체와 `ShopRoomEvent`의 전역 `FindFirstObjectByType`을 지운다.
- **효과**
  - 공짜 회복·공짜 클리어 경로 3개(상점·전투 없는 엘리트 방, 엘리트 소환 실패, 빈 등록부)가 사라진다.
  - 중복 코드 60~80줄과 DualSplit의 3분기가 사라진다.
  - 후보가 0인 방의 웨이브당 스캔이 N회에서 1회로 준다.
- **작업량**: M
- **선행·주의**: 없다. `MarkCleared`를 부르는 곳을 모두 grep해서 notify 여부를 정한다.
- **검증**
  - `-Suite Dungeon`: 튜토리얼·일반·엘리트 아레나·보스 층
  - `-Suite CombatPolish`: 바닥 보상
  - `-Suite Workshop`: 몬스터 화면 엘리트 방 시험
  - 수동: 시작 아이템 HealingCharm을 지닌 채 상점에 들어가도 회복되지 않는다.

### B-022 · medium · confirmed · 도달성 confirmed — 상점 입장을 MarkCleared로 처리해 방 클리어 회복과 클리어 연출이 발동한다
- **위치**: `Assets/Scripts/Systems/MapGeneration/ShopRoomEvent.cs:32` (+ `RoomInstance.cs:406-417`, `Systems/Growth/ItemPouch.cs:260-278`, `Effect/PlayerFeedback.cs`, `EliteRoomEvent.cs:123`, `RewardRoomEvent.cs:41`)
- **문제(왜)**: '문을 닫지 않는다'는 목적에 전역 '클리어' 신호를 재사용했다. 시작 아이템 HealingCharm이 층마다 상점·강화 상점·전투 없는 엘리트 방에서 공짜로 회복시킨다. 앞으로 `OnAnyRoomCleared`를 구독하는 기능이 생길 때마다 같은 오작동이 늘어난다.
- **근거**: `room.MarkCleared()`가 `OnAnyRoomCleared?.Invoke(this)`를 부르고, `ItemPouch.HandleRoomCleared`가 `health.Heal(total)`을 한다.
- **고치는 법**: 테마 1단계를 적용한다.
- **효과**: 회복과 연출이 실제 전투 클리어에서만 발동한다.
- **작업량**: S

### B-024 · medium · confirmed — Normal·Elite·Boss 방 이벤트가 같은 전투 상태기계를 세 번 복제했다
- **위치**: `Assets/Scripts/Systems/MapGeneration/NormalRoomEvent.cs:315` (+ `EliteRoomEvent.cs:326·316·159-181·248`, `BossRoomEvent.cs:240·67·145-164`, `SOData/AIPatterns/DualSplitAIPatternSO.cs:101-117`)
- **문제(왜)**: 한 곳을 고쳐도 형제 클래스에 퍼지지 않는다(B-025가 그 예다). 새 적 소유 패턴을 추가할 때마다 세 타입을 모두 알아야 한다.
- **근거**: `SpawnRoomRewardBox` 3벌은 로그 태그만 다르다. `RegisterActiveEnemy`도 3벌이다. 포탈 생성은 2벌이고 슈퍼아머 리터럴(100f, 2)도 2벌이다.
- **고치는 법**: 테마 3단계를 적용한다. 상태기계 전체 통합은 네 번째 전투 방이 생길 때 한다.
- **효과**: 60~80줄이 줄고 DualSplit 분기가 한 줄이 된다.
- **작업량**: M

### B-025 · medium · confirmed — 엘리트 소환이 실패하면 전투 없이 방이 클리어되어 보상 상자와 다음 층 포탈이 나온다
- **위치**: `Assets/Scripts/Systems/MapGeneration/EliteRoomEvent.cs:146-150` (+ `:107-111·290-313`, `BossRoomEvent.cs:111-134`)
- **문제(왜)**: 제작실에서 엘리트를 삭제 표시해 풀이 비거나 방 중앙이 NavMesh 밖이면, 0.5초 뒤 보상과 다음 층 포탈이 공짜로 나온다.
- **근거**: `_isSpawnPending = false;` 다음에 `SpawnEliteOnly(room);`가 결과 확인 없이 실행된다. 실패하면 경고만 남고, Update가 `Count == 0`을 보고 클리어로 판정한다. Boss에는 `_spawnFailed` 가드가 있다.
- **고치는 법**: 테마 2단계를 적용한다.
- **효과**: 데이터 결함이 공짜 층 진행 대신 '에러 로그 + 열린 문'으로 드러난다.
- **작업량**: S

### B-038 · low · confirmed — 군집 등록부가 비면 층 전용 군집 풀이 있어도 일반 방이 적 없이 즉시 클리어되어 보상을 준다
- **위치**: `Assets/Scripts/Systems/MapGeneration/NormalRoomEvent.cs:359-374` (+ `Managers/DataManager.cs:139-140`, 제작실 `Monsters.Clusters.cs:91`)
- **문제(왜)**: 빈 등록부의 early return이 층 풀 대체보다 앞에 있다. 제작실 도움말은 '지정 목록이 있는 층은 그 목록만 씁니다'라고 안내해, 등록부 후보를 모두 끄는 상황을 유도한다.
- **근거**: 프리웜(DataManager)은 층 풀을 먼저 보므로 두 경로의 판정이 다르다.
- **고치는 법**: 빈 목록 검사를 층 풀 대체 뒤로 옮긴다.
- **효과**: 적 없는 방에서 보상이 나오는 경로가 사라진다.
- **작업량**: S

### B-142 · low · plausible — 유효한 스폰 칸이 0개인 방은 적을 하나 낼 때마다 타일맵 전체를 다시 스캔한다
- **위치**: `Assets/Scripts/Systems/MapGeneration/NormalRoomEvent.cs:468·476·522-523·573`
- **문제(왜)**: 캐시 조건 `_floorSpawnCells.Count > 0` 때문에 '비어 있음'을 기억하지 못해, 적마다 스캔과 경고를 반복한다.
- **근거**: 후보가 0인 실제 방이 있는지는 확인하지 못했다.
- **고치는 법**: 캐시 조건을 `_floorCellsRoom == room`으로 바꾸고, 일찍 빠져나가는 경로에서도 `_floorCellsRoom`을 기록한다.
- **효과**: 웨이브당 스캔이 N회에서 1회로 줄고 경고도 한 번만 남는다.
- **작업량**: S

### B-144 · low · plausible — EnhanceShop → Shop 프리팹 대체로 상점 방이 중복 배치될 수 있고, 상점 NPC를 전역에서 찾는 대체 경로가 있다
- **위치**: `Assets/Scripts/SOData/Map/RoomPrefabDataSO.cs:33` (+ `DungeonLayoutPlanner.cs:143·183`, `ShopRoomEvent.cs:40`, `MapGenerationDataSO.cs:28`)
- **문제(왜)**: 강화 상점 수를 1로 두면 같은 Room_Shop이 한 층에 두 번 놓인다. 자식 탐색이 실패하면 다른 방의 NPC를 초기화한다.
- **근거**: C# 기본값 `enhanceShopCount = 1`이지만 에셋 값은 0이라 지금은 발생하지 않는다.
- **고치는 법**: 테마 6단계를 적용한다.
- **효과**: 데이터 한 칸 변경으로 생기는 잠재 버그를 차단한다.
- **작업량**: S

---

## T06 보상 후보·카드 계약 단일화 (우선순위 6)

- **무엇을**
  - 보상 카드 수(3장·4장), 후보 판정, 카드 구성 코드를 각각 한 곳에 둔다.
  - 제작실 경고가 실제 런타임 규칙과 일치하게 한다.
  - 보상이 엉뚱하게 지급되는 대체 경로를 정상 경로로 합친다.
- **왜**: 제작실이 '나온다'고 말하는데 실제로는 나오지 않는 콘텐츠가 생긴다(진화형 4번째, 새 기본형 소환수의 마을 노출). 증강 방이 둘 이상이면 보상이 엇갈리고, UI 참조가 비면 보상이 로그 없이 사라진다. 같은 규칙이 2~3벌 있어 한쪽만 고치면 어긋난다.
- **어떻게**
  1. `MinionSelectNPC`의 풀 계산을 `VillagePool(registry)`와 상수 3으로 뺀다. 제작실 요약(`Minions.Detail.cs:42`)은 이 결과를 쓴다. 진화형 4개 이상 경고를 한 줄 추가한다.
  2. `AugmentTableSO.cardCount`를 `[Range(1, 4)]`로 바꾼다. `RewardProcessor`의 상점 후보 상한 5를 지우고 `ShopNPC.stockCount`에만 자르기를 맡긴다.
  3. 증강 보상은 방이 클리어될 때 `TakePendingReward()`로 꺼내 상자에 넘긴다. null인 보상 제안은 제외하고 경고한다.
  4. `RewardManager.cs:152`의 대체 경로를 `OpenMinionPicker`로 바꾼다. `selectionUI`가 null이면 `LogError` 후 `ProcessNextReward()`를 부른다. `RewardProcessor`의 'None' 채움 카드를 지우고 registry null을 일찍 반환한다.
  5. `HasRewardItem`을 `CollectDropCandidates` 기반으로 바꾸고, 죽은 `PickRandomItem`을 지운다. 마을 카드 설명은 `rewardItemData.description`을 우선 쓴다.
  6. 상자 여는 코루틴과 `GetClipLength`를 공용 하나로 합친다. 강화 상점 UI 인스턴스는 필요할 때만 재사용한다.
- **효과**
  - 콘텐츠 도달성 불일치 3건(진화 4번째, 새 기본형 마을, 증강 P3 잘림)을 경고하거나 수정한다.
  - 오지급 2건(증강 보상 엇갈림, 다른 소환수 수량 증가)과 로그 없는 보상 유실 1건이 사라진다.
  - 영어 'None' 카드가 사라지고, 상자 연출 3벌이 1벌이 된다.
  - 약 60~80줄이 삭제된다.
- **작업량**: M
- **선행·주의**: 마을 소환수를 무작위 3개로 뽑을지는 기획 결정이다. T16의 `AddMinionOrIncreaseQuantity` 삭제와 겹치므로 4단계와 함께 처리한다.
- **검증**
  - `-Suite Workshop`: `WorkshopMinionCheck`에 경고 케이스를 추가하고, `WorkshopItemCheck`
  - `-Suite CombatPolish`: 바닥 보상, UI 대기
  - `-Suite Save`
  - 수동: 보상방, 증강방, 마을 NPC

### B-008 · medium · confirmed — 진화 형태가 4개 이상이면 넷째부터 보상 카드에서 말없이 잘리는데, 소환수 화면에는 경고가 없다
- **위치**: `Assets/Scripts/Systems/Growth/RewardProcessor.cs:152` (+ `EliteRewardBox.cs:55`, `UI/Reward/RewardSelectionUI.cs:69`, 제작실 `Equipment.cs:323`, `Skeleton.cs:199`)
- **문제(왜)**: 4번째 진화형은 엘리트 보상에서 영영 고를 수 없다. 진화형(`isEvolvedForm`)이라 다른 경로로도 얻을 수 없다.
- **근거**: 보상창 프리팹의 카드는 3장이다. 장비 화면에는 '선택지 4개 이상' 경고가 있다.
- **고치는 법**: `MinionWarnings`의 forms 계산 뒤에 경고 한 줄을 넣는다.
- **효과**: 얻을 수 없는 진화형이 생기지 않는다.
- **작업량**: S

### B-009 · medium · confirmed — 새 기본형 소환수는 마을 소환수 선택에 절대 나오지 않는데, 제작실 요약은 '마을 소환수 선택·보상 카드에 나옵니다'라고 한다
- **위치**: `Assets/Scripts/NPC/MinionSelectNPC.cs:63·68` (+ 제작실 `Minions.Detail.cs:42·213·218`, `Minions.Lifecycle.cs:41`, `World/Workshop/Runtime/ProjectStructure.cs:107-110·294`, `VillageScene.unity:1962-1970`)
- **문제(왜)**: 원본 기본형이 정확히 3개(DashDoll·Fighter·IceMage)이고, 새 항목은 레지스트리 뒤에 붙으며 순서를 바꿀 수 없다. 그래서 새 기본형은 언제나 4번째 이후가 된다.
- **근거**: `for (int i = 0; i < pool.Count && i < 3; i++)`
- **고치는 법**: 테마 1단계를 적용한다.
- **효과**: 표시와 실제 런의 차이가 0건이 되고, 카드 수 3이 한 상수로 모인다.
- **작업량**: S

### B-027 · medium · plausible — 증강 보상이 전역 _pendingReward 하나에 담겨, 증강 방이 둘 이상이면 다른 방의 보상이 지급된다
- **위치**: `Assets/Scripts/Systems/Growth/ActiveAugment.cs:38-45` (+ `:163-231`, `RewardManager.cs:58`, `MapGenerationDataSO`의 `floorTuning`)
- **문제(왜)**: A 방에서 증강을 고르고 상자를 열지 않은 채 B 방에서 고르면, A 상자는 B의 보상을 주고 B 상자는 아무것도 주지 않는다.
- **근거**: 층별 증강 방 수는 제작실에서 편집할 수 있지만 현재 에셋은 1이라 아직 드러나지 않았다.
- **고치는 법**: 테마 3단계를 적용한다. 한 번에 한 방만 전투하므로 Dictionary는 필요 없다.
- **효과**: 증강 방 수를 늘려도 각 상자가 자기 증강의 보상을 준다.
- **작업량**: S

### B-036 · low · confirmed — 상점 후보 수 5가 RewardProcessor에 하드코딩되어 stockCount를 5보다 크게 올려도 효과가 없다
- **위치**: `Assets/Scripts/Systems/Growth/RewardProcessor.cs:236` (+ `NPC/Shop/InDungeon/ShopNPC.cs:12·82`)
- **문제(왜)**: 같은 값이 두 곳에 있어 한쪽만 고치면 말없이 어긋난다.
- **근거**: `for(int i = 0; i < 5 && combinedPool.Count > 0; i++)`
- **고치는 법**: 5 상한을 지운다.
- **효과**: 조절점이 하나가 되고, 유효하지 않은 후보가 섞여도 진열 칸이 덜 빈다.
- **작업량**: S

### B-037 · low · confirmed — 마을 소환수 카드가 '보상 카드 · 설명'(rewardItemData.description)을 쓰지 않는다
- **위치**: `Assets/Scripts/NPC/MinionSelectNPC.cs:80-96` (+ `RewardProcessor.cs:270-287`)
- **문제(왜)**: 같은 설명 칸이 던전 카드에는 반영되고 마을 카드에는 반영되지 않는다.
- **근거**: 마을 카드는 `sb.Append(m.minionSkill.description)`만 쓴다.
- **고치는 법**: 본문을 `rewardItemData.description`에서 먼저 가져오고, 비어 있으면 스킬 설명을 쓴다. 스킬 이름 태그는 유지한다.
- **효과**: 설명 칸의 효과가 한 가지로 정해진다.
- **작업량**: S

### B-039 · low · confirmed — 증강 cardCount는 1~6을 허용하지만 UI 카드는 4장이라, 섞은 뒤 자르면서 P3 보장 카드가 잘릴 수 있다
- **위치**: `Assets/Scripts/SOData/Define/Augment/AugmentTableSO.cs:132` (+ `:177-200`, `UI/Augment/AugmentSelectionUI.cs:67-70`)
- **문제(왜)**: 5나 6으로 올리면 넘치는 제안이 버려지고, P3 보장이 1/3~1/2 확률로 화면에서 사라진다.
- **근거**: [검증기 보정] cardCount는 제작실·DATA에 노출되지 않아 인스펙터에서만 바꿀 수 있다.
- **고치는 법**: `[Range(1, 4)]`
- **효과**: 설정 가능한 값과 실제 카드 수가 일치한다.
- **작업량**: S

### B-107 · low · confirmed — 보상 아이템 후보 판정이 3벌이다(CanOfferItem·CollectDropCandidates·HasRewardItem)
- **위치**: `Assets/Scripts/Systems/Growth/RewardProcessor.cs:41-42·71-81·83-89` (+ `AugmentTableSO.cs:215`)
- **문제(왜)**: 규칙을 바꾸면 세 곳을 맞춰야 한다.
- **근거**: [검증기 보정] '예약 때문에 있다고 판정한 뒤 null'이라는 시나리오는 성립하지 않는다. `PickRandomItem`은 호출하는 곳이 0인 죽은 코드다.
- **고치는 법**: `HasRewardItem`을 `CollectDropCandidates` 결과의 Count로 바꾸고 `PickRandomItem`을 지운다.
- **효과**: 판정 규칙이 하나가 된다. 동작 변화는 없다.
- **작업량**: S

### B-109 · low · confirmed — UI가 없을 때의 소환수 보상 대체 경로가 minionType(직업)으로 찾아 엉뚱한 소환수의 수량을 올린다
- **처리(Phase 3 wave 1, 2026-12-07)**: 완료. `InventoryManager.AddMinionOrIncreaseQuantity`와 `EquipMinion`의 `amount` 인자 삭제.
- **함께 보고됨**: B-159(레지스트리 첫 원소인 DashDoll이 장착될 수 있다는 점과, `SaveData`의 '변형은 CommandData 공유' 계약 위반)
- **위치**: `Assets/Scripts/Systems/Growth/RewardManager.cs:152` (+ `InventoryManager.cs:371-383`, `RewardManager.cs:254-258`)
- **문제(왜)**: 메인 소환수 7종 가운데 IceMage를 뺀 6종이 `minionType 0`이다. 2칸 교대 모델에는 수량 개념 자체가 없다.
- **근거**: `inven.AddMinionOrIncreaseQuantity(minion.minionType, 1);`. [검증기 보정] `handSlotUI`가 비는 씬(VillageScene 기본값, 시험 씬)에서만 이 경로를 탄다.
- **고치는 법**: `OpenMinionPicker(minion)`으로 바꾼다. 이 함수는 이미 바닥 드롭 대체 경로를 갖고 있다. 그 뒤 `AddMinionOrIncreaseQuantity`·`Quantity`·`HasJobInSlots`·`HasMinion`을 지운다. `SaveData.quantity`는 남긴다.
- **효과**: 약 30줄이 줄고 잘못된 보상이 쌓이는 경로가 사라진다.
- **작업량**: S

### B-121 · low · confirmed — 상자 여는 코루틴이 3벌, GetClipLength가 2벌 복붙되어 있다
- **위치**: `Assets/Scripts/Systems/Growth/EliteRewardBox.cs:82·107·127` (+ `RoomRewardBox.cs:50·73`)
- **문제(왜)**: 상자 연출(대기, 리타이어 지연 .16)을 바꾸려면 세 곳을 함께 고쳐야 한다.
- **근거**: 세 코루틴이 같은 7줄로 시작한다.
- **고치는 법**: `ChestOpen.Play(Animator, Transform)` 정적 코루틴 하나와 `GetClipLength` 하나로 합친다.
- **효과**: 약 30줄이 줄고 고칠 곳이 1곳이 된다.
- **작업량**: S

### B-132 · low · plausible — 증강 RollReward가 null이면 페널티만 있고 보상이 없는 증강이 제시된다
- **위치**: `Assets/Scripts/SOData/Define/Augment/AugmentTableSO.cs:219` (+ `:184·192`)
- **문제(왜)**: 어떤 등급의 보상이 아이템뿐인데 아이템이 다 떨어지면 그 등급은 페널티만 적용된다.
- **근거**: 현재 에셋은 모든 등급에 Gold·Heal이 있고 크래시는 없다.
- **고치는 법**: 보상이 null인 제안은 제외하고 저장 시점에 경고한다.
- **효과**: 표를 편집하다 생긴 실수를 저장할 때 잡는다.
- **작업량**: S

### B-140 · low · plausible — selectionUI가 비면 보상 상자가 사라지고 아무 창도 뜨지 않는다(로그 없음)
- **위치**: `Assets/Scripts/Systems/Growth/RewardManager.cs:100·108` (+ `GameManager.prefab:1033`, `EliteRewardBox.cs:99-103`)
- **문제(왜)**: 새 씬이 프리팹 기본값을 그대로 쓰면 보상이 사라지고 보상방도 클리어되지 않는다.
- **근거**: [검증기 보정] 오버라이드하는 씬은 4개다(5개 아님).
- **고치는 법**: `else { Debug.LogError("[Reward] selectionUI 미연결"); ProcessNextReward(); }`
- **효과**: 조용한 유실이 즉시 드러나거나 복구된다.
- **작업량**: S

### B-141 · low · plausible — RewardProcessor가 registry·inven null에서 NRE를 내고, 빈 자리를 번역되지 않은 영어 'None'으로 채운다
- **위치**: `Assets/Scripts/Systems/Growth/RewardProcessor.cs:173·190-194·262` (+ `EliteRewardBox.cs:64-68`)
- **문제(왜)**: 구성이 빠진 시험 씬에서 보상 생성이 예외로 끊긴다. 한국어 UI에 영어 문구가 보인다.
- **근거**: `growthRegistry`는 프리팹에 연결되어 있어 정상 플레이에서 null이 되는 경로는 없다.
- **고치는 법**: 채움 분기를 지우고 registry null이면 일찍 반환한다.
- **효과**: 번역되지 않은 문구와 시험 씬의 예외가 사라진다.
- **작업량**: S

### B-153 · low · plausible — 강화 상점 NPC마다 RewardSelectionUI 프리팹을 따로 Instantiate하고, 후보 조립 코드가 세 곳에 있다
- **위치**: `Assets/Scripts/NPC/Shop/InDungeon/EnhanceShopNPC.cs:62-63` (+ `MinionSelectNPC.cs:125-155`, `VillageDebugLoadout.cs`)
- **문제(왜)**: 처음 F를 누를 때 보상창 전체가 생성된다.
- **근거**: [검증기 보정] `OnDestroy`에서 파괴하므로 누수는 없다. 첫 입력의 끊김은 측정하지 않았다. 후보 조립 중복은 각 6줄 안팎이다.
- **고치는 법**: 우선순위가 낮다. 필요하면 `FindFirstObjectByType<RewardSelectionUI>(Include)`로 재사용하도록 한 줄만 바꾼다.
- **효과**: 창 사본이 1개로 준다.
- **작업량**: S

---

## T07 성장 매니저 상태와 반응·장비·아이템 효과 규칙 (우선순위 7)

- **무엇을**
  - 반응형 상태이상 집합을 한 곳에서 정의한다.
  - 장비 트리거 버프와 역병 운반자 퍼뜨리기의 '동작당' 규칙을 문서와 맞춘다.
  - 성장 매니저의 직렬화·이벤트·수명 처리를 정리한다.
  - 피격 경로의 작은 할당을 줄인다.
- **왜**: 반응형을 하나 더 추가할 때 한쪽만 고치면 스택은 쌓이는데 터지지 않는 식으로 조용히 어긋난다. 출혈 터짐이 '다음 평타 강화' 버프를 가져갈 수 있다. 런 상태가 프리팹에 직렬화된다.
- **어떻게**
  1. `StatusRules.IsReactive`를 `ReactiveTypes`에서 파생한다. `ReactiveTypes`는 `IReadOnlyList`로 노출한다.
  2. `EquipmentInventoryManager.cs:333`의 조건을 `info.category != DamageCategory.BasicAttack`이면 return으로 바꾼다.
  3. 역병 운반자의 확률 추첨을 '동작당 1회'로 할지 기획에서 정한다. 정해지면 마지막으로 처리한 `statusActionId`를 static에 기억해 중복을 막는다.
  4. `InventoryManager.summonEnhanceLevels`에서 `[SerializeField]`를 지운다. `EquipStartingSummon`은 `activeSummonSlot`을 먼저 설정해 중간 상태 알림을 없앤다.
  5. `ActiveEventBuffs` 이터레이터를 리스트 채우기 API로 바꾼다. `ItemReactionDriver`의 `PlayerPower()`는 루프 밖에서 계산한다.
  6. 조건형·체력형 장비 패시브나 두 번째 전염 아이템이 실제로 생기면 그때 B-135·B-139를 반영한다.
- **효과**
  - 반응형 집합의 정의가 2곳에서 1곳으로 준다.
  - 잠재 오소모 버그 1개(트리거 버프)가 사라진다.
  - 프리팹에 직렬화되는 런 상태 1개가 없어진다.
  - HUD의 매 프레임 할당 1개가 없어진다.
- **작업량**: M
- **선행·주의**: B-131은 최근 커밋 `84510c46`이 같은 파일(`ItemReactionDriver`)을 고쳤으니 그 동작과 함께 본다. 아이템 툴팁(`ItemEffect.cs:271`)은 '타격 1번에'라고 적고 있어 지금 동작이 의도일 수 있다.
- **검증**
  - `-Suite Combat`: 반응 규칙
  - `-Suite Workshop`: `WorkshopItemCheck`, `WorkshopEquipmentCheck`
  - `-Suite CombatPolish`: 혼전 성능

### B-035 · low · confirmed — 반응형 집합이 IsReactive와 ReactiveTypes 두 곳에 따로 정의돼 있고, 배열은 public이라 바꿀 수 있다
- **위치**: `Assets/Scripts/Core/CommandData.cs:145·147` (+ `Entities/CharacterStatus.cs`, `Player/PlayerSkillController.cs`, `Systems/Growth/ItemReactionDriver.cs`)
- **문제(왜)**: 세 번째 반응형을 한쪽에만 넣으면 컴파일 오류 없이 터짐과 스택 규칙이 어긋난다.
- **근거**: 주석은 'IsReactive 와 같은 집합이다'라고 적혀 있다. 배열을 바꾸는 코드는 없다.
- **고치는 법**: `IsReactive(t) => Array.IndexOf(ReactiveTypes, t) >= 0`
- **효과**: 반응형을 추가할 때 고칠 곳이 1곳이 된다.
- **작업량**: S

### B-110 · low · confirmed — ActiveEventBuffs yield 이터레이터가 HUD Update에서 매 프레임 할당된다
- **위치**: `Assets/Scripts/Systems/Growth/EquipmentInventoryManager.cs:34-37` (+ `Assets/Scripts/UI/State/PlayerStateUI.cs:205·210·411·443`. 원 보고의 `UI/HUD` 경로는 틀렸다)
- **문제(왜)**: 버프 표시가 바뀌지 않는 프레임에도 이터레이터가 할당되고, 버프가 켜진 동안에는 문자열도 할당된다.
- **근거**: 할당량은 수십 바이트 수준이다.
- **고치는 법**: `GetActiveEventBuffs(List<…> into)`로 바꾸고, 표시 초가 바뀔 때만 문자열을 만든다.
- **효과**: HUD의 상시 프레임당 할당이 사라진다.
- **작업량**: S

### B-129 · low · plausible — 장비 트리거 버프가 출혈 터짐 피해에도 소모된다
- **위치**: `Assets/Scripts/Systems/Growth/EquipmentInventoryManager.cs:333` (+ `Entities/CharacterStatus.cs:423`)
- **문제(왜)**: '다음 공격 강화' 패시브를 만들면 출혈 터짐(attacker=플레이어, Debuff)이 버프를 가져간다.
- **근거**: [검증기 보정] '회피·무적 전에 소모'와 '도트가 소모'는 틀렸다. 회피·무적이 먼저 return하고, 도트는 attacker가 null이다. 트리거 패시브 데이터는 지금 없다.
- **고치는 법**: 테마 2단계를 적용한다.
- **효과**: 버프가 설명대로 다음 평타에만 적용된다.
- **작업량**: S

### B-131 · low · plausible — 역병 운반자 퍼뜨리기가 타격마다 새 statusActionId를 만들어 '동작당 한 번 스택' 규칙을 깬다
- **위치**: `Assets/Scripts/Systems/Growth/ItemReactionDriver.cs:61·79` (+ `SOData/Define/StatusBalanceSO.cs:72`, `Player/MeleeDodgeController.cs:372`)
- **문제(왜)**: 다단 히트 대시 한 번에 주변 적의 출혈이 상한 10에 바로 도달해, 교대 진입 일격의 터짐 피해가 설계값보다 커질 수 있다.
- **근거**: [검증기 보정] 아이템 툴팁(`ItemEffect.cs:271`)은 '소환수 타격 1번에 퍼질 확률'이라고 적고 있어 타격당 추첨이 의도일 수 있다.
- **고치는 법**: 규칙을 '동작당'으로 정하면 확률 추첨만 동작당 1회로 묶는다. 대상 쪽 `actionId`는 지금처럼 새 번호를 유지한다. `info.statusActionId`를 그대로 넘기면 기본 스택과 번호가 충돌한다.
- **효과**: 기획 의도와 실제 동작이 일치한다.
- **작업량**: S

### B-135 · low · plausible — EquipmentInventoryManager 수명 처리: OnDisable이 조건 버프를 남기고, 죽어가는 적을 살아 있는 적으로 세며, 체력 패시브가 CurHP를 보정하지 않는다
- **위치**: `Assets/Scripts/Systems/Growth/EquipmentInventoryManager.cs:251-281` (+ `ItemPouch.cs:241-247`)
- **문제(왜)**: 관리자가 꺼졌다 켜지면 장비 스탯이 어긋날 수 있다.
- **근거**: [검증기 보정] 플레이 중 비활성화되는 경로를 찾지 못했다. 조건형 버프 데이터는 0개다.
- **고치는 법**: 조건형·체력 패시브가 실제로 저작될 때 OnDisable 회수와 `IsDead` 제외를 넣고, 체력 보정은 `ItemPouch.Refresh` 공용 함수를 쓴다.
- **효과**: 장비와 아이템의 최대 체력 규칙이 같아진다.
- **작업량**: M

### B-136 · low · plausible — InventoryManager의 런타임 강화 단계 배열이 [SerializeField]다
- **위치**: `Assets/Scripts/Systems/Growth/InventoryManager.cs:163` (+ `GameManager.prefab:365`)
- **문제(왜)**: 런 상태가 프리팹 직렬화 대상이다. 인스펙터에서 편집한 값이 런 시작 값으로 새어 들어갈 수 있다.
- **근거**: [검증기 보정] `SLOT_COUNT`는 const 2이고 바꿀 계획이 없어 IOOR 시나리오는 가정이다.
- **고치는 법**: `[SerializeField]`와 `[Header]`를 지우고 `private readonly int[]`로 둔다.
- **효과**: 프리팹에 런 상태가 섞이지 않는다.
- **작업량**: S

### B-137 · low · plausible — EquipStartingSummon이 OnMinionUpdated를 두 번 발행한다
- **위치**: `Assets/Scripts/Systems/Growth/InventoryManager.cs:400-411·426`
- **문제(왜)**: 첫 발행 시점에 `activeSummonSlot`이 아직 반영되지 않아 구독자가 중간 상태를 본다.
- **근거**: [검증기 보정] 'LoadFromData가 data가 비면 return'은 틀렸다. registry가 null일 때만 return한다. `SpendGold`는 고칠 필요가 없다.
- **고치는 법**: `activeSummonSlot` 설정을 `EquipMinion` 호출 앞으로 옮긴다.
- **효과**: 중간 상태 알림 1회가 사라진다.
- **작업량**: S

### B-139 · low · plausible — 전염 아이템이 여러 개여도 첫 아이템의 반경·대상 수만 쓴다
- **위치**: `Assets/Scripts/Systems/Growth/ItemReactionDriver.cs:99-114`
- **문제(왜)**: 서로 다른 전염 아이템을 함께 들면 주머니 순서에 따라 결과가 달라진다.
- **근거**: [검증기 보정] DATA의 전염 아이템은 1개뿐이고, 사망당 할당은 핫패스가 아니다.
- **고치는 법**: 두 번째 전염 아이템이 생기면 퍼뜨리기(:70)처럼 Max로 합친다. 할당 최적화는 생략한다.
- **효과**: 중첩 결과가 순서와 무관해진다.
- **작업량**: S

### B-156 · low · plausible — ItemReactionDriver가 명중마다 효과 수집·적 목록 선형 검색·GetComponent를 반복한다
- **위치**: `Assets/Scripts/Systems/Growth/ItemReactionDriver.cs:39·43·51·56·67·79`
- **문제(왜)**: 혼전에서 명중 수 × 적 수에 비례해 비용이 커질 수 있다.
- **근거**: [검증기 보정] Sort와 ToArray는 명중마다가 아니라 사망마다 실행된다. 명중당 실제 비용은 작고 측정되지 않았다.
- **고치는 법**: `PlayerPower()`를 루프 밖에서 한 번만 계산하고, `StatusOf`에서 `target.Stat` 캐시를 쓴다.
- **효과**: 확산 루프 안의 중복 계산이 사라진다.
- **작업량**: S

---

## T08 표시 숫자 문화권 고정과 언어 선택 정리 (우선순위 8)

- **무엇을**: 런타임 문화권을 Invariant로 고정한다. 번역 범위가 갖춰질 때까지 English 선택지를 숨긴다. 플레이어용 리터럴은 단계적으로 'UI Text Table' 키로 옮긴다.
- **왜**
  - 독일어·프랑스어·러시아어 Windows에서 아이템 툴팁은 '1,5'로, 장비 패시브는 '1.5'로 섞여 보인다.
  - 천 단위 NBSP 글리프가 없어 TMP 경고가 Player.log에 쌓인다.
  - English를 고르면 HUD·튜토리얼·상점·상태이상 팝업이 한국어로 남아 혼합 언어 화면이 된다.
- **어떻게**
  1. `[RuntimeInitializeOnLoadMethod(SubsystemRegistration)]`에서 `CultureInfo`의 네 속성을 Invariant로 고정한다.
  2. `GroundItem.cs:224`의 `P0`를 `{progress*100f:0}%`로 바꾼다. Invariant의 P0는 '50 %'다. `ItemEffect.Num`은 `EquipmentPassive.Num`과 같이 Invariant를 명시한다.
  3. `OptionManager.cs:72` 앞에서 `ko`만 남기는 필터 한 줄을 둔다.
  4. 단계적으로 튜토리얼 퀘스트와 상태이상 팝업부터 `LocalizedString` 키로 옮기고, 제작실 번역 화면에서 편집한다.
- **효과**
  - 모든 OS 로캘에서 숫자 표기가 한국어 Windows와 같아지고, 같은 툴팁 안의 소수점 혼재와 글리프 경고가 사라진다.
  - 혼합 언어 화면이 배포되지 않는다.
- **작업량**: L. 1~3단계는 S다.
- **선행·주의**: 현지화 규칙(LocText)을 따른다. 새 문구를 추가했다면 `Tools > UI > Rebuild Pixel Font Atlases`를 실행한다.
- **검증**
  - `-Suite Typography`: 언어 선택, 피해 숫자, 인벤토리 입력
  - `-Suite UIResolution`
  - Windows 빌드를 OS 로캘 de-DE에서 수동 확인한다. 빌드는 사용자가 요청할 때만 만든다.

### B-011 · medium · confirmed — 전역 문화권을 고정하지 않아 숫자 표기가 OS 문화권에 따라 갈리고, 같은 툴팁 안에서도 소수점 기호가 섞인다
- **위치**: `Assets/Scripts/SOData/Define/Item/ItemEffect.cs:74` (+ `:84·197·240`, `EquipmentPassive.cs:68`, `SkillExplainUI.cs:242`, `ShopPopupSlot.cs`, `ShopPopupUI.cs`, `GroundItem.cs:224`, `FloatingTextSpawner.cs`, `MinionStandbyInfusion.cs:58`, `MinionFinisher.cs`, `MinionEnhance.cs`, `MinionDashModifier.cs`)
- **문제(왜)**: Mono 플레이어는 OS 사용자 로캘을 `CurrentCulture`로 쓴다. DATA·세이브·설정 저장은 Invariant·JsonUtility·SetFloat라 안전하고, 문제는 표시 계층에만 있다.
- **근거**: `v.ToString("0.##")`(현재 문화권)과 `EquipmentPassive.cs:68`의 `CultureInfo.InvariantCulture`가 함께 쓰인다. 런타임 어디에서도 문화권을 설정하지 않는다.
- **고치는 법**: 테마 1~2단계를 적용한다.
- **효과**: 모든 로캘에서 '1,000 / 1.5'로 같게 표시되고, 튀르키예어 `ToLower` 문제도 함께 막힌다.
- **작업량**: S

### B-012 · medium · confirmed — 언어 선택에 English를 노출하지만 HUD·상점·주머니·튜토리얼·상태이상 팝업 문구가 코드 리터럴 한국어다
- **위치**: `Assets/Scripts/Managers/OptionManager.cs:72` (+ `PlayerStateUI.cs:426-429`, `PouchUI.cs:130`, `ShopPopupSlot.cs:56·65`, `ShopPopupUI.cs:169`, `SkillExplainUI.cs`, `SceneLoader.cs`, `EnhanceShopNPC.cs`, `TutorialQuestPanelController.cs`, `StatusEffectPalette.cs`, `MainMinionSelectionUI.cs`)
- **문제(왜)**: 튜토리얼 문구는 첫 플레이의 조작 안내라, 읽지 못하면 진행이 막힌다. 새 UI를 리터럴로 쓰는 것이 기본이라 격차가 계속 커진다. 런타임 한국어 리터럴은 약 515줄이다.
- **근거**: 'UI Text Table'의 키는 17개(메뉴·보상)뿐이다.
- **고치는 법**: 테마 3~4단계를 적용한다.
- **효과**: 혼합 언어 화면이 나가지 않고, 이후 번역은 DATA 표로만 할 수 있다.
- **작업량**: L

---

## T09 제작실·에디터 전용 코드의 빌드 경계 (우선순위 9)

- **무엇을**: 제작실이나 에디터만 쓰는 코드(`ItemAuthoring`, `DesignerInspectorLabels` 본체, 기즈모 메뉴)를 `#if UNITY_EDITOR || LEVEL_WORKSHOP` 안이나 Editor 폴더로 옮긴다. 제작판 로그 필터를 바로잡고, 가드 누락을 잡는 컴파일 단계를 검증에 추가한다.
- **왜**: AGENTS.md는 제작실 코드를 일반 배포판에 넣지 않는다고 정했지만 두 파일이 경계 밖에 있다. 제작판에서는 `[DATA]` 경고가 로그에서 사라져 '값이 반영되지 않는다'는 보고를 추적할 수 없다. 가드 누락은 지금 컴파일러가 잡지 못한다.
- **어떻게**
  1. `ReleaseLogFilter` 조건에 `&& !LEVEL_WORKSHOP`을 더한다.
  2. `ItemAuthoring.cs` 전체를 가드로 감싸거나 `World/Workshop/Runtime`으로 옮긴다(.meta 함께).
  3. `DesignerInspectorLabels.EnumLabel`만 작은 런타임 파일로 분리하고, 나머지와 `ProjectParameters`·`ProjectStructure`의 labels 분기를 가드한다. T16에서 `EquipmentStatusPassive`를 지우면 런타임 호출자가 아예 사라진다. `ParseWords`는 중복 키에 경고하고 충돌 키를 정리한다.
  4. 기즈모의 `FindAssets`와 `GUIStyle`을 static으로 캐시하고, MenuItem 2개를 `Assets/Editor/Map`으로 옮긴다.
  5. 검증 스위트에 LEVEL_WORKSHOP 없는 플레이어 스크립트 컴파일(`PlayerBuildInterface.CompilePlayerScripts`)을 추가한다. asmdef 분할은 컴파일 시간이 실제 문제가 될 때 한다.
- **효과**
  - 일반 배포판에서 제작실 규칙 코드 125줄과 라벨 사전 약 490줄이 빠진다.
  - 경계 위반이 검증 단계에서 컴파일 오류로 드러난다.
  - 제작판에서 DATA 판 차이를 로그로 추적할 수 있다.
  - 라벨 중복 키 5개 이상과 오타 키 1개가 정리된다.
- **작업량**: S
- **선행·주의**: T16의 B-047을 먼저 하면 3단계가 단순해진다.
- **검증**
  - 오프라인 컴파일(`dotnet build Assembly-CSharp-Editor.csproj`)
  - 새로 추가하는 비제작판 플레이어 컴파일 단계
  - `-Suite Workshop`
  - `-Suite Baseline`

### B-063 · low · confirmed — ReleaseLogFilter가 제작판에도 적용되어 [DATA] 경고가 Player.log에서 사라진다
- **위치**: `Assets/Scripts/Systems/ReleaseLogFilter.cs:9-13` (+ `World/Workshop/Runtime/ProjectParameters.cs:264`, `Assets/Editor/Map/WorkshopBuild.cs:199`)
- **문제(왜)**: 제작판은 `DEVELOPMENT_BUILD` 없이 빌드된다.
- **근거**: `#if !UNITY_EDITOR && !DEVELOPMENT_BUILD … filterLogType = LogType.Error;`
- **고치는 법**: 조건에 `&& !LEVEL_WORKSHOP`을 더한다.
- **효과**: 제작판에서 DATA 판 차이를 추적할 수 있다.
- **작업량**: S

### B-083 · low · confirmed — 에디터·제작실 전용 표시 사전(약 490줄)이 런타임 어셈블리에 들어 있고, 값이 다른 중복 키가 조용히 덮어써진다
- **함께 보고됨**
  - B-046: 런타임 호출은 `EquipmentPassive.cs:116` 한 곳뿐이다.
  - B-149: 플레이어 툴팁이 에디터 라벨 사전에 의존한다. [검증기 보정] `EnumLabel`은 `InspectorNameAttribute`만 읽고 `Words` 사전이나 정규식을 쓰지 않는다. 그래서 '첫 툴팁 히치'와 '런타임 의존' 주장은 틀렸고, 남는 것은 중복 키 문제다.
- **위치**: `Assets/Scripts/Core/DesignerInspectorLabels.cs:10-20·117-118·486·491` (+ `SOData/Define/Equipment/EquipmentPassive.cs:116`, `World/Workshop/Runtime/ProjectParameters.cs:158-163`, `ProjectStructure.cs:152`)
- **문제(왜)**: 배포판에 쓰이지 않는 대형 문자열과 Regex 초기화가 들어간다. 앞쪽 라벨을 고쳐도 뒤쪽 중복이 이겨 화면이 바뀌지 않는다.
- **근거**: `result[key] = …`로 덮어쓴다. 중복 키는 burst·inset·lines·slow·fuse·simultaneous·material·kind·combat·vulnerable이고, 'ciri' 같은 오타 키도 있다. 파일 전체에 가드가 없다.
- **고치는 법**: 테마 3단계를 적용한다.
- **효과**: 릴리스에서 약 490줄이 빠지고 라벨 중복이 정리된다.
- **작업량**: S

### B-096 · low · confirmed — 런타임 클래스 안의 에디터 코드: 리페인트마다 AssetDatabase 검색, 기즈모마다 GUIStyle 할당, 메뉴 2개
- **함께 보고됨**: B-064(방 프리팹을 선택한 동안 FindAssets가 반복되어 씬 뷰가 끊긴다)
- **위치**: `Assets/Scripts/Systems/MapGeneration/NormalRoomEvent.cs:750-761` (+ `RoomInstance.cs:115`, `MapGenerator.cs:80·112`)
- **문제(왜)**: 방 프리팹을 선택한 채 씬 뷰를 움직이면 다시 그릴 때마다 에셋 DB를 검색한다. `:753`의 '위 Awake 참고' 주석은 존재하지 않는 Awake를 가리킨다.
- **근거**: 모두 `#if UNITY_EDITOR` 안에 있어 빌드에는 영향이 없다. 에디터 사용성만의 문제다.
- **고치는 법**: 테마 4단계를 적용하고 낡은 주석을 고친다.
- **효과**: 씬 뷰 프레임 저하가 사라진다.
- **작업량**: S

### B-117 · low · confirmed — 제작실 전용 ItemAuthoring(Regex·어셈블리 리플렉션)이 일반 배포판에도 컴파일된다
- **위치**: `Assets/Scripts/SOData/Define/Item/ItemAuthoring.cs:9·20-21·69` (+ 제작실 `Items.cs`, `Equipment.Passives.cs`, `Equipment.cs`, `WorkshopItemCheck.cs`)
- **문제(왜)**: 런타임 코드가 실수로 참조해도 컴파일러가 막지 못한다. IL2CPP 코드 크기 부담도 있다.
- **근거**: '런타임이라 플레이어 빌드의 제작판에서도 돈다'는 주석이 있고 `#if`는 없다. World/Workshop 밖의 참조는 0건이다. [검증기 보정] 실제 경로는 `SOData/Define/Item`이다.
- **고치는 법**: 테마 2단계를 적용한다.
- **효과**: 배포판에서 125줄이 빠진다.
- **작업량**: S

### B-166 · low · plausible — asmdef가 없어 런타임·제작실·검사 코드가 한 Assembly-CSharp에 섞여 있다
- **위치**: `Assets/Scripts/Managers/GameManager.cs:184` (+ `Core/DamageData.cs`, `Rendering/WorldDepthOrder.cs`, `BossRoomEvent.cs`, `SaveSystem.cs`, `PlayerController.cs`, `PlayerController.Input.cs:46-48`, `World/Workshop/Window/RoomWorkshopWindow.cs`)
- **문제(왜)**: 가드를 하나만 빠뜨려도 배포 빌드가 깨지거나 제작실 코드가 포함된다. 계층 사이의 순환을 컴파일러가 잡지 못한다.
- **근거**: 집계상 UI↔Gameplay가 132/85, Rendering↔Gameplay가 68/69 서로 참조한다. [검증기 보정] Workshop/Window는 약 18.8k줄이고, asmdef가 없는 것은 버그가 아니라 설계 선택이다.
- **고치는 법**: 테마 5단계를 적용한다. asmdef 분할은 하지 않는다.
- **효과**: 가드 누락을 빌드 전에 잡는다.
- **작업량**: S(검증 단계 추가). 분할은 L로 보류한다.

---

## T10 핫패스 할당·불필요 비용 제거 (우선순위 10)

- **무엇을**: 이동·대시·상호작용·생성처럼 자주 실행되는 경로에서 재생성·배열 할당·문자열 할당을 없앤다.
- **왜**
  - '프리웜'이 Instantiate를 없애지 못하고 몇 프레임 뒤로 미룰 뿐이다.
  - 소환수 2마리, 상호작용, 대시 루프에서 초당 수백 개의 물리 결과 배열이 만들어진다.
  - 측정 도구인 DPSMeter의 할당이 측정값에 섞인다.
- **어떻게**
  1. `DataManager`: 이펙트(걷기·대시·빙결 연기)는 수명이 끝나면 비활성화해 큐에 돌려놓는 `ReturnPrepared`를 쓴다. 리필은 적 유닛에만 남긴다.
  2. `SkillCombatUtil.ClampToWall`과 `PlayerController.CheckForInteractable`을 `ContactFilter2D` + `List` 오버로드로 바꾼다.
  3. `DPSMeter.HandleDamage` 첫 줄에 `if (!_showUI) return;`
  4. `FootstepColor`는 `Dictionary<TileBase,bool>`로 캐시한다. 엘리트 방의 `string.Join` 진단 로그를 지운다.
  5. `RoomInstance._myTiles`를 `#if UNITY_EDITOR`로 감싸고, 죽은 지연 계산 경로(약 45줄)를 지운다.
  6. `FinalizeAnimatedCells`는 `-Suite Performance`로 측정한 뒤에만 손댄다. RuleTile 때문에 캐시가 틀릴 수 있다.
- **효과**
  - 걷기·대시 중 Instantiate와 Destroy가 0이 된다.
  - 소환수 이동과 상호작용의 프레임당 배열 할당이 사라진다.
  - 배포판에서 층마다 방별 셀 HashSet이 생기지 않는다.
  - 발소리마다 생기던 문자열 2개가 사라진다.
  - 약 45줄이 삭제된다.
- **작업량**: M
- **선행·주의**: 1단계는 `AutoDestroyEffect`를 쓰는 다른 프리팹에 영향이 없는지 확인한다.
- **검증**
  - `-Suite CombatPolish`: 혼전 성능
  - `-Suite Performance`: 던전 생성 시간, 시드 907
  - `-Suite RenderBudget`: DPSMeter 노이즈가 빠졌는지
  - 오프라인 컴파일

### B-020 · medium · confirmed — 사전 준비 풀이 재사용 없이 소모 즉시 재생성되어, 발걸음·대시 연기마다 Instantiate와 Destroy가 계속된다
- **함께 보고됨**: B-067(반납 API가 없고 호출부 네 곳 모두 돌려주지 않는다. `FeedbackCatalog.prewarmMovementCount: 6`)
- **위치**: `Assets/Scripts/Managers/DataManager.cs:194` (+ `:57-72·105·107·167-183·185-196`, `Player/BodyAnimationEventRelay.cs:70`, `Player/MeleeDodgeController.cs:129`, `Effect/AutoDestroyEffect.cs:14`, `CharacterVisualFeedback.cs:359`, `World/GroundItem.cs:67`)
- **문제(왜)**: 총 생성 수가 '준비 수 + 소비 수'라 혼전의 GC와 생성 스파이크가 그대로 남는다. 층이 끝나면 남은 준비분은 한 번도 쓰이지 않고 파괴된다.
- **근거**: `TakePreparedObject` 끝에서 `_refillRoutine = StartCoroutine(RefillPreparedUnits());`를 시작한다. 연기 프리팹은 `AutoDestroyEffect`로 스스로 파괴된다.
- **고치는 법**: 테마 1단계를 적용한다. 적 리필은 '층에 남은 예정 스폰 수'까지만 하도록 줄이는 것도 검토한다.
- **효과**: 이동·대시 중 생성과 파괴가 0에 가까워진다.
- **작업량**: M

### B-049 · low · confirmed — 할당형 물리 질의(CircleCastAll·OverlapBoxAll·OverlapCircleAll)가 매 프레임 GC를 만든다
- **위치**: `Assets/Scripts/SOData/Define/Skill/SkillCombatUtil.cs:63·115·151` (+ `Entities/Minion/SummonFieldAgent.cs:467`, `Player/PlayerController.Interaction.cs:33`, `Combat/Boss/BossCombat.cs:47·62·89·114·134`, `World/Traps/TrapSpike.cs`)
- **문제(왜)**: 소환수 이동(`GetSafeDestination` → `ClampToWall` 2회 이상)과 상호작용 검사가 매 프레임 배열을 만든다.
- **근거**: `NearestTargetFinder`와 `BossCombat.ExpandingRing`은 이미 비할당 API를 쓴다.
- **고치는 법**: 매 프레임 경로 두 곳만 List 오버로드로 바꾼다. 배열 버퍼는 개수 상한에서 결과가 잘리므로 쓰지 않는다.
- **효과**: 두 경로의 매 프레임 할당이 사라진다. 전체 전투 GC가 0이 되지는 않는다.
- **작업량**: S

### B-068 · low · confirmed — DPSMeter가 숨겨진 상태에서도 모든 피해를 문자열 키로 기록하고, 치명·방어 전 값을 센다
- **함께 보고됨**: B-076(측정 스위트 수치를 왜곡한다는 관점)
- **위치**: `Assets/Scripts/Systems/DPSMeter.cs:37·80·90·96·104` (+ `Entities/CharacterHealth.cs:235·281`)
- **문제(왜)**: F5로 켜지 않아도 피격마다 `GetComponent`·`name`·딕셔너리 갱신이 일어난다. 표시 DPS가 실제 피해와 다르다.
- **근거**: `#if UNITY_EDITOR || DEVELOPMENT_BUILD` 안이라 릴리스에는 없다.
- **고치는 법**: `_showUI`일 때만 기록한다. 정확도가 필요하면 버스 인자로 최종 피해를 넘긴다.
- **효과**: 개발 빌드 측정의 노이즈가 사라진다.
- **작업량**: S

### B-100 · low · confirmed — FootstepColor가 발소리마다 타일 이름을 소문자 문자열로 새로 할당한다
- **위치**: `Assets/Scripts/Systems/MapGeneration/MapGenerator.cs:153-161` (+ `Player/BodyAnimationEventRelay.cs:65`)
- **문제(왜)**: 같은 TileBase는 결과가 늘 같은데 걸음마다 문자열 2개를 만든다.
- **근거**: `tile.name.ToLowerInvariant()`
- **고치는 법**: 캐시를 두고 `IndexOf(…, OrdinalIgnoreCase)`로 비교한다.
- **효과**: 발소리 경로의 할당이 0이 된다.
- **작업량**: S

### B-101 · low · confirmed — 전투·이동 경로에 무조건 Debug.Log(문자열 결합·string.Join)가 있다
- **위치**: `Assets/Scripts/Systems/MapGeneration/EliteRoomEvent.cs:104` (+ `MapGenerator.cs:1142`, `RoomInstance.cs:369`, `ShopRoomEvent.cs:27`)
- **문제(왜)**: 인자 문자열을 만드는 비용과 에디터 콘솔 잡음이 생긴다.
- **근거**: [검증기 보정] 릴리스에서는 `ReleaseLogFilter`가 출력과 스택 수집을 이미 막는다.
- **고치는 법**: `string.Join` 진단 로그를 지운다. 나머지는 `logGenerationTimings` 플래그로 감싼다.
- **효과**: 할당 몇 건과 잡음이 사라진다.
- **작업량**: S

### B-103 · low · confirmed — 방마다 모든 스탬프 셀을 HashSet에 층 내내 보관하는데, 실제로 읽는 곳은 에디터 검사뿐이다
- **함께 보고됨**: B-093(같은 결론. 즉시 경로와 지연 경로의 셀 정의가 다르다)
- **위치**: `Assets/Scripts/Systems/MapGeneration/RoomInstance.cs:568-575` (+ `:428·520-565`, `Assets/Editor/Map/DashWallSweep.cs:57·121·209·354`)
- **문제(왜)**: 층마다 방 약 9개 × 수천 셀을 할당하고 상주시킨다. 두 경로의 결과가 달라 검사 결과가 호출 시점에 따라 바뀔 수 있다.
- **근거**: [검증기 보정] `RegisterCells`는 런타임 애니메이션용 `_animCandidates`도 채우므로 함수째 지우면 안 된다.
- **고치는 법**: `_myTiles` 관련만 `#if UNITY_EDITOR`로 감싸고 죽은 지연 경로를 지운다. `DashWallSweep`의 리플렉션 접근은 그대로 동작한다.
- **효과**: 배포판에서 로딩 중 할당과 상주 메모리가 줄고 약 45줄이 삭제된다.
- **작업량**: S

### B-147 · low · plausible — FinalizeAnimatedCells가 벽과 그림자를 포함한 모든 셀에 GetAnimationFrameCount를 호출한다
- **위치**: `Assets/Scripts/Systems/MapGeneration/RoomInstance.cs:475-498`
- **문제(왜)**: 생성 프레임에 셀 단위 네이티브 호출이 몰린다.
- **근거**: [검증기 보정] 이미 2ms 예산으로 프레임을 나눠 돈다. RuleTile처럼 셀마다 결과가 다른 경우를 놓치지 않으려는 범용 판정이라는 주석(476-477)이 있다.
- **고치는 법**: 측정한 뒤에만 TileBase별 캐시를 검토한다(AnimatedTile 타입만 캐시).
- **효과**: 측정에서 확인되면 생성 시간이 줄어든다.
- **작업량**: S

---

## T11 사운드 경로 정리 (우선순위 11)

- **무엇을**: 볼륨 키와 저장 시점을 하나로 정한다. BGM 크로스페이드를 unscaled로 바꾼다. SoundManager를 단일 원본으로 만든다. 전투음 초기화를 HUD에서 떼어 낸다. 소리 선택이 게임 시드 RNG를 소모하지 않게 한다. 함정 소리를 제작실 사운드 체계로 옮긴다.
- **왜**
  - ESC 정지 중에는 BGM 두 곡이 섞인 채 멈춘다.
  - 슬라이더를 드래그하는 매 틱마다 레지스트리에 동기 쓰기를 한다.
  - HUD 참조가 없는 씬에서는 모든 전투음이 조용히 꺼진다.
  - 타격음 추첨이 WorkshopTrial의 시드 재현성을 깬다.
  - 함정 소리는 제작실 사운드 화면과 SoundLog에 보이지 않는다.
- **어떻게**
  1. `SoundManager.BgmKey`/`SfxKey` 상수를 쓰고, `PlayerPrefs.Save`는 옵션을 닫을 때 1회만 한다.
  2. `CrossFade`는 `Time.unscaledDeltaTime`을 쓴다. `newSource`/`oldSource`는 private, `Instance`는 `{ get; private set; }`.
  3. SoundManager 프리팹 하나를 GameManager 프리팹과 StartScene이 인스턴스로 쓴다.
  4. `GameManager.cs:294-299`를 `if (playerStateUI != null)` 블록 밖으로 옮긴다.
  5. `PlayerAttackSoundData`는 `PolishFeedback.VisualRange`나 static `System.Random`을 쓴다.
  6. 함정 프리팹에 `EntitySoundSet` + 함정 프로필을 붙이고 직접 클립 필드를 지운다.
- **효과**
  - 정지 중 BGM 고착 버그 1개가 사라진다.
  - 드래그 중 디스크 쓰기가 수십 회에서 1회로 준다.
  - 키 리터럴 7~8곳이 상수 2개로 모인다.
  - 사운드 설정 원본이 1개가 되고, 시드 재현성이 오디오와 무관해진다.
  - 함정 소리 6개를 제작실에서 편집·기록할 수 있고, 직렬화 필드 약 12개가 삭제된다.
- **작업량**: M
- **선행·주의**: T17의 SoundManager 죽은 API 삭제(B-061)와 같은 파일이다. 3단계는 StartScene과 GameManager 프리팹의 현재 값이 같은지 먼저 대조한다.
- **검증**
  - `-Suite Workshop`: `WorkshopSoundCheck`
  - `-Suite Presentation`: 마을 실제 플레이어 프리팹
  - `-Suite CombatPolish`
  - 시험 중 F7 › 소리 탭 기록

### B-066 · low · confirmed — 볼륨 PlayerPrefs 키 문자열이 3개 파일에 흩어져 있고, 슬라이더 드래그 매 틱마다 PlayerPrefs.Save()를 호출한다
- **함께 보고됨**: B-079(대체 분기 복제와 옵션 화면 끊김 가능성. 끊김은 측정하지 않았다)
- **위치**: `Assets/Scripts/Managers/OptionManager.cs:41-42·118-142` (+ `SoundManager.cs:130-131·135-149`, 제작실 `Sound.cs:266`)
- **문제(왜)**: 키 하나를 바꾸면 다섯 곳을 고쳐야 한다. 하나만 놓쳐도 설정이 조용히 초기화된다.
- **근거**: `PlayerPrefs.SetFloat("BGM_Volume", volume); PlayerPrefs.Save();`
- **고치는 법**: 테마 1단계를 적용한다.
- **효과**: 위 테마 효과와 같다.
- **작업량**: S

### B-077 · low · confirmed — SoundManager의 BGM 크로스페이드만 스케일 시간을 써서 정지·감속 중에 멈추고, 호환용이라던 공개 멤버가 모두 미사용이다
- **위치**: `Assets/Scripts/Managers/SoundManager.cs:216` (+ `:196·124-125·35-36`)
- **문제(왜)**: 방에 들어가 전환이 시작된 직후 ESC를 누르거나 보스 처치 슬로모션이 걸리면 두 곡이 섞인 채 멈추거나 늘어진다.
- **근거**: `elapsed += Time.deltaTime;`인데 `FadeOutAndStop`은 unscaled다.
- **고치는 법**: 테마 2단계를 적용한다. 죽은 멤버는 T17 B-061에서 지운다.
- **효과**: 정지 중 BGM 고착이 사라진다.
- **작업량**: S

### B-078 · low · confirmed — SoundManager가 GameManager.prefab과 StartScene에 이중으로 배치되어 설정 원본이 둘이다
- **위치**: `Assets/Scripts/Managers/SoundManager.cs:51-54` (+ `GameManager.prefab:124`, `StartScene.unity:2571`)
- **문제(왜)**: 진입 경로(타이틀 경유인지 BattleScene 직접 실행인지)에 따라 살아남는 인스턴스가 다르다.
- **근거**: 지금은 값이 같지만, StartScene 쪽에는 `newSource`/`oldSource`가 직렬화되어 있다.
- **고치는 법**: 테마 3단계를 적용한다.
- **효과**: 오디오 설정의 원본이 하나가 된다.
- **작업량**: S

### B-088 · low · confirmed — 전투음 데이터 연결과 UI 소리 준비가 HUD 참조가 있을 때만 실행된다
- **위치**: `Assets/Scripts/Managers/GameManager.cs:288-299` (+ `Audio/UISoundController.cs`, `Player Melee.prefab:1527`, `GameManager.prefab:268`)
- **문제(왜)**: HUD가 없는 새 시험 씬에서는 공격·피격·구르기·UI 소리가 경고 없이 모두 꺼진다.
- **근거**: 플레이어 프리팹의 `soundData`는 `{fileID: 0}`이고, 씬 5개가 `playerStateUI`를 오버라이드한다.
- **고치는 법**: 테마 4단계를 적용한다.
- **효과**: 사운드 초기화가 UI 구성과 분리된다.
- **작업량**: S

### B-089 · low · confirmed — 공격·피격음 선택이 UnityEngine.Random을 소비해 시드를 고정한 시험이 소리 재생에 따라 달라진다
- **위치**: `Assets/Scripts/Audio/PlayerAttackSoundData.cs:45·62`. 원 보고의 `Assets/Audio/…` 경로는 틀렸다. (+ `Effect/PolishFeedback.cs:12-13`, `World/Workshop/Runtime/WorkshopTrial.cs:141·162`)
- **문제(왜)**: 소리 설정, 클립 수, 적중 횟수에 따라 회피 판정, 드롭, AI 선택이 바뀐다. `PolishFeedback`이 명시한 '연출은 별도 난수' 규칙을 위반한다.
- **근거**: `arr[Random.Range(0, arr.Length)]`. `comboIndex` 인자는 쓰이지 않는다.
- **고치는 법**: 테마 5단계를 적용하고 `comboIndex`를 지운다.
- **효과**: 버그 재현이 오디오 설정과 무관해진다.
- **작업량**: S

### B-091 · low · confirmed — 함정 소리가 SoundManager.PlaySFX와 클립 필드로 직접 재생되어 제작실 사운드 체계를 우회한다
- **위치**: `Assets/Scripts/World/Traps/TrapSpike.cs:142·172` (+ `TrapArrow.cs:99·196`, `TrapBombBarrel.cs:174`, `World/Workshop/Runtime/SoundLog.cs:22-25`)
- **문제(왜)**: 사운드 작업자가 함정 소리를 편집할 수 없고, '왜 안 나는지'에도 잡히지 않는다.
- **근거**: 버그가 아니라 기능 공백이다.
- **고치는 법**: 테마 6단계를 적용한다.
- **효과**: 위 테마 효과와 같다.
- **작업량**: M

---

## T12 맵 생성 규칙의 단일 원본과 시드 재현성 (우선순위 12)

- **무엇을**: 연결 규칙, 엘리트 후보 규칙, 전투 방 집합, 층 조절표 해석을 한 함수씩으로 모은다. 웨이브 구성과 스폰 위치도 층 시드로 재현되게 한다. `roomSize`(로컬 칸)와 월드 크기의 단위 혼동을 바로잡는다.
- **왜**
  - 자동 검사가 실제 던전이 쓰지 않는 쌍둥이 규칙을 검증한다.
  - 같은 시드인데 적 구성이 매번 다르다.
  - 함정 화살 대체 경로와 보스 AI 전술 위치가 실제 방의 2배 크기로 계산된다.
- **어떻게**
  1. `DungeonLayoutPlanner.HasAccess`를 `RoomConnectivity`의 internal static으로 옮기고 `PreviewDoorGraph`·`HasRequiredAccess`를 지운다. `RoomTilemapCheck`는 같은 함수를 쓴다.
  2. `RoomInstance.WorldSize`를 한 번 계산해 노출한다. TrapArrow·BossAIPatternSO·EliteCharger·ArcherBoss·`MapGenerator:651`·Elite/Normal 대체 경로만 이것으로 바꾼다. `roomSize`는 미니맵과 BoneMaster가 의존하므로 그대로 둔다.
  3. `EliteRoomEvent`의 풀 구성을 `MapGenerator.EligibleFloorElites` 한 줄로 바꾸고 컬러 로그를 지운다.
  4. `MapGenerator`가 방마다 `new System.Random(seed ^ gridPos 해시)`를 만들어 `NormalRoomEvent.Prepare`에 넘긴다.
  5. `RoomConnectivity.IsCombat(RoomType)`을 만들어 `RoomInstance` 209·340·356과 `WorkshopTrial` 202에서 쓴다.
  6. `DataManager.cs:110`의 `Mathf.Max(1f, …)` 의도를 정한다(지우거나 주석). `MapGenerationDataSO.OnValidate`에 중복 floor 경고를 넣는다.
- **효과**
  - 연결 규칙이 1곳이 되어 약 50줄이 삭제되고, 테스트가 실제 규칙을 검증한다.
  - 시드 하나로 층 전체(배치·웨이브·스폰 위치)가 재현된다.
  - 함정 대체 경로와 보스 경계가 실제 방 크기를 따른다.
  - 엘리트 풀 약 22줄과 방마다 남던 로그 1줄이 사라진다.
  - 전투 방 집합 정의가 4곳에서 1곳으로 준다.
- **작업량**: M
- **선행·주의**: 2단계는 보스 AI 동작을 바꾸므로 `-Suite Combat`도 함께 실행한다.
- **검증**
  - `-Suite Dungeon`
  - `-Suite World`
  - `-Suite Performance`: 시드 907로 2회 로드해 같은 웨이브가 나오는지 항목을 추가한다.
  - `-Suite Combat`: 보스 AI

### B-023 · medium · confirmed — RoomConnectivity.HasRequiredAccess는 실제 생성 규칙과 다른 쌍둥이이고, 테스트는 이 쌍둥이만 검증한다
- **위치**: `Assets/Scripts/Systems/MapGeneration/RoomConnectivity.cs:26-76` (+ `DungeonLayoutPlanner.cs:197`, `Assets/Editor/Map/RoomTilemapCheck.cs:180-193`)
- **문제(왜)**: 생성 규칙이 바뀌어도 검사가 잡지 못하고, 검사 실패가 실제로는 문제없는 배치일 수도 있다. AGENTS.md가 '공용 방 연결 규칙은 RoomConnectivity'라고 안내해 찾는 사람을 오도한다.
- **근거**: 런타임은 '모든 방 도달 + Elite/Boss 종단'이고, 쌍둥이는 '상점·보상만 도달 + bossCount == 1'이다.
- **고치는 법**: 테마 1단계를 적용한다.
- **효과**: 약 50줄이 삭제되고 연결 규칙이 1곳이 된다.
- **작업량**: S

### B-030 · medium · plausible — roomSize(타일맵 로컬 칸, 월드의 2배)를 월드 크기로 쓰는 코드가 남아 있다
- **위치**: `Assets/Scripts/Systems/MapGeneration/RoomInstance.cs:195-202` (+ `World/Traps/TrapArrow.cs:139·174`, `NormalRoomEvent.cs:587`, `EliteRoomEvent.cs`, `MapGenerator.cs:651`)
- **문제(왜)**: TrapArrow는 레이가 문 구멍을 통과하면 방 밖 허공에서 화살을 만든다. 보스 AI의 방 경계는 2배로 크다.
- **근거**: Grid `m_LocalScale 0.5`이고 주석(195-196)도 이를 인정한다. [검증기 보정] 방 트리거와 다수 엘리트 분기는 현재 데이터에서 실제 영향이 없다.
- **고치는 법**: 테마 2단계를 적용한다.
- **효과**: 함정과 보스 AI가 실제 방 크기를 따른다.
- **작업량**: M

### B-072 · low · confirmed — EliteRoomEvent가 층 엘리트 후보 규칙을 다시 구현했고 순서가 MapGenerator와 반대다
- **함께 보고됨**
  - B-102: 폴백이 전역 Random을 쓴다는 점. [검증기 보정] 폴백은 풀이 빌 때만 실행되어 재현성에 실질 영향이 없다.
  - B-123: 엘리트 방마다 컬러 로그
- **위치**: `Assets/Scripts/Systems/MapGeneration/EliteRoomEvent.cs:65-87·283-287` (+ `MapGenerator.cs:452-467`, `SOData/Define/EnemyMinionDataSO.cs:59-60`)
- **문제(왜)**: 후보 규칙을 바꾸면 폴백 경로만 옛 규칙으로 남는다.
- **근거**: 균등 무작위 선택이라 지금 순서 차이는 결과를 바꾸지 않는다.
- **고치는 법**: 테마 3단계를 적용한다.
- **효과**: 약 22줄이 삭제되고 규칙이 1곳(제작실·맵 생성·방 폴백 공통)이 된다.
- **작업량**: S

### B-097 · low · confirmed — 레이아웃은 시드로 재현되지만 웨이브 구성과 스폰 위치는 전역 UnityEngine.Random이다
- **위치**: `Assets/Scripts/Systems/MapGeneration/NormalRoomEvent.cs:380·400·402·408·603·607·725` (+ `MapGenerator.cs:480`, `EliteRoomEvent.cs:213·260`)
- **문제(왜)**: 시드 재현 검사가 지형만 재현한다. `359`·`701`의 `dataManager`에는 null 검사가 없다.
- **근거**: 게임플레이 버그가 아니라 테스트 품질 문제다.
- **고치는 법**: 테마 4단계를 적용하고, `dataManager`는 `Prepare`에서 받아 캐시한다.
- **효과**: 전투 버그를 시드로 재현할 수 있다.
- **작업량**: M

### B-104 · low · confirmed — 방 타입별 역할(전투 방·입장 즉시 이벤트 방) 목록이 여러 곳에 하드코딩되어 있다
- **위치**: `Assets/Scripts/Systems/MapGeneration/RoomInstance.cs:209·340·356·90` (+ `World/Workshop/Runtime/WorkshopTrial.cs:202`)
- **문제(왜)**: 새 방 타입을 추가할 때 한 곳이라도 빠지면 '전투 트리거 없는 전투 방'이 생긴다.
- **근거**: [검증기 보정] 같은 역할 목록은 '약 10곳'이 아니라 4곳이다. 미니맵·보상의 타입별 switch는 별개다.
- **고치는 법**: 테마 5단계를 적용한다.
- **효과**: 정의가 4곳에서 1곳으로 준다.
- **작업량**: S

### B-128 · low · plausible — 층 군집 풀·마릿수 배율 해석이 MapGenerationDataSO 밖에서 서로 다르다
- **위치**: `Assets/Scripts/SOData/Map/MapGenerationDataSO.cs:99·103` (+ `Managers/DataManager.cs:110·139`, `NormalRoomEvent.cs:370·380`, 제작실 `Monsters.Clusters.cs`)
- **문제(왜)**: 배율이 1보다 작은 층에서 예열 수와 실제 스폰 수가 어긋난다.
- **근거**: [검증기 보정] 현재 데이터는 배율 1뿐이다. 'null 섞인 목록' 주장은 틀렸다. 보수적인 예열이 의도일 수 있다.
- **고치는 법**: `Max`를 지우거나 의도를 주석 한 줄로 남긴다.
- **효과**: 예열과 스폰 배율이 일치하거나 의도가 문서화된다.
- **작업량**: S

### B-134 · low · plausible — GetTuningForFloor가 같은 층의 중복 항목을 경고 없이 첫 항목으로 처리한다
- **위치**: `Assets/Scripts/SOData/Map/MapGenerationDataSO.cs:148-156·193`
- **문제(왜)**: 같은 floor가 둘이면 뒤쪽 항목의 편집이 반영되지 않는다.
- **근거**: [검증기 보정] 현재 에셋에는 1·3층만 있고, 제작실의 추가 경로는 이미 가드되어 있다.
- **고치는 법**: `OnValidate`에 중복 경고 한 줄을 넣는다.
- **효과**: 편집이 무시되는 혼란을 저장할 때 잡는다.
- **작업량**: S

---

## T13 이동·물리·피격 대상 조회 일관성 (우선순위 13)

- **무엇을**: Health·Stat·Status 조회 순서를 한 헬퍼로 고정한다. 밀치기를 대상 쪽 수명과 `GetSafeDestination` 판정으로 옮긴다. 플레이어 순간이동을 `TeleportTo` 하나로 모은다. 함정의 Stay 경로에 레이어 필터를 넣는다.
- **왜**: 루트와 자식(`CharacterStatStuff`)으로 나뉜 계층에서 조회 순서가 경로마다 달라, 계층 하나만 바꿔도 일부 경로가 null이 된다. 2026-11-17의 CharacterStat 루트 조회 버그가 이런 경우였다. 밀치기는 벽·구덩이 타일 판정을 건너뛴다. 이동 코드는 한 곳만 rb를 쓰고 나머지는 transform을 쓴다.
- **어떻게**
  1. 호출 0인 `IsEnemyAttacker`·`ResolveStat`·`ResolveHealth`·`MoveOverTime`을 지운다.
  2. `SkillCombatUtil`에 `Find<T>(Component c)`(자기 → 부모 → 자식, 명시적 `== null`) 하나를 두고 인라인 체인을 바꾼다. Stat은 `CharacterHealth.Stat`을 먼저 쓴다.
  3. `PushEnemy` 코루틴은 대상 `BaseEntity`에서 시작한다. 루프의 `CircleCast`는 `GetSafeDestination`으로 바꾼다.
  4. `PlayerController.TeleportTo(Vector2)`(`_rb.position`, `transform.position`, 속도 0)를 만들어 `DoorController`·`MapGenerator`·`WorkshopTrial.cs:192`에서 쓴다.
  5. `TrapSpike.ApplyDamageToCollider` 맨 앞에 레이어 검사 한 줄을 넣는다.
- **효과**
  - 미사용 함수 4개(약 30줄)와 인라인 체인 약 46곳이 함수 하나로 바뀐다. 약 50~70줄이 준다.
  - 밀치기 시간을 데이터로 바꿔도 끊기지 않고, 타일 구멍으로 밀려나는 경로가 사라진다.
  - 이동 규칙이 하나가 된다.
- **작업량**: M
- **선행·주의**: 메모 규칙대로 순간이동·밀치기는 `GetSafeDestination`을 쓴다. 2단계는 피격 핫패스(`CharacterHealth`·`BaseHitBox`)를 건드리므로 별도 커밋으로 나눌 수 있다.
- **검증**
  - `-Suite Combat`: 내부 `CombatMovementCheck` 포함
  - `-Suite Dungeon`
  - 오프라인 컴파일

### B-013 · medium · confirmed — Health/Stat/Entity/Status 조회 체인이 30곳 넘게 순서만 달리 복제되어 있고, 공용 헬퍼는 아무도 쓰지 않는다
- **위치**: `Assets/Scripts/SOData/Define/Skill/SkillCombatUtil.cs:11·20·29·183` (+ `Combat/BaseHitBox.cs` 3곳, `Combat/Projectile.cs:160-162`, `Combat/Boss/BossCombat.cs:37-38`, `Entities/BaseEntity.cs`, `CharacterStatus.cs`, `CharacterHealth.cs:187·257`, `SummonFieldAgent.cs`, `MeleeCombatController.PlayerAttack.cs`, `PlayerSkillController.cs`, `ChargerAIPatternSO.cs`, `MinionActionSkillSO.cs`, `NormalRoomEvent.cs`)
- **문제(왜)**: 경로마다 다른 컴포넌트를 집거나 null이 될 수 있다. 피격 핫패스에서 매번 계층을 탐색한다.
- **근거**: `??` 체인 33곳과 `if (x == null)` 13곳이 있고, `BossCombat`은 자식을 먼저, `BaseHitBox`는 다른 순서로 찾는다.
- **고치는 법**: 테마 1~2단계를 적용한다.
- **효과**: 조회 순서가 하나로 고정된다.
- **작업량**: M

### B-133 · low · plausible — PushEnemy 코루틴을 수명이 짧은 MinionSkillCaster에서 돌려, 시전이 끝날 무렵 명중하면 밀치기가 끊긴다
- **함께 보고됨**: B-164(`DESPAWN_TAIL` 0.25와 데이터 `forceDuration` 0.2가 우연히 맞는다는 점, 구역 충격파 `:313`의 `caster == null` 조기 return)
- **위치**: `Assets/Scripts/SOData/Define/Skill/SkillCombatUtil.cs:210-277` (+ `ConcreteSkills/MinionActionSkillSO.cs:313·347·350·353`, `Entities/Minion/MinionSkillCaster.cs:26-27·83-92·137·202·337`)
- **문제(왜)**: `forceDuration`을 0.25 넘게 올리면 적이 경로 중간에 멈춘다.
- **근거**: [검증기 보정] 실제 데이터에서 밀치기는 `DashDoll_Active` 하나이고, 판정창 맨 끝 0.05초 안에 맞을 때만 잘린다. 되돌려야 할 상태는 원래 없다.
- **고치는 법**: 테마 3단계를 적용한다. 0.2 결합 주석을 지우고, 구역 경로는 미리 계산한 방향을 쓴다.
- **효과**: 밀치기 거리가 일정해진다.
- **작업량**: S

### B-143 · low · plausible — 가시 함정 OnTriggerStay2D에 레이어 필터가 없고 매 물리 스텝 GetComponent를 3번 호출한다
- **위치**: `Assets/Scripts/World/Traps/TrapSpike.cs:83·102-108·193-195` (+ `Core/Layers.cs`)
- **문제(왜)**: 대상 마스크 밖이지만 물리 행렬상 겹치는 레이어가 Stay 경로로 피해를 받는다.
- **근거**: [검증기 보정] Enemy_Flying 레이어를 쓰는 프리팹이 없어 실제 피해자는 없다. 예방 수정이다.
- **고치는 법**: 테마 5단계를 적용한다.
- **효과**: Stay 경로도 Enter와 같은 규칙을 따른다.
- **작업량**: S

### B-170 · low · plausible — PushEnemy가 동적 rb와 에이전트 몸을 transform으로 밀고 지면 타일 검사가 없다
- **위치**: `Assets/Scripts/SOData/Define/Skill/SkillCombatUtil.cs:217·254·258` (+ `Entities/BaseEntity.cs`)
- **문제(왜)**: 콜라이더만 보므로 타일로만 정의된 구멍이나 벽 틈으로 밀 수 있다.
- **근거**: [검증기 보정] '접점 기준이라 벽 안쪽'은 틀렸다. 접점 + 법선×r이 정확히 centroid다. 0.2초 밀치기는 에이전트 재활성(0.25)과 충돌하지 않는다.
- **고치는 법**: 루프 한 스텝을 `GetSafeDestination`으로 바꾼다. rb·에이전트 소유권 변경은 하지 않는다.
- **효과**: 대시와 같은 지면 판정을 쓴다.
- **작업량**: S

### B-171 · low · plausible — 플레이어 순간이동이 보간 rb를 무시하고 transform.position만 쓴다
- **위치**: `Assets/Scripts/Systems/MapGeneration/DoorController.cs:101` (+ `MapGenerator.cs:654·668`, `Player/PlayerController.Movement.cs:444-445`)
- **문제(왜)**: 자동 동기화가 꺼져 있어, 다음 시뮬레이션 전까지 콜라이더가 이전 위치에 있다. 규칙도 갈라져 있다.
- **근거**: [검증기 보정] 문 이동은 암전 중에 일어나 보이는 영향이 없다.
- **고치는 법**: 테마 4단계를 적용한다.
- **효과**: 이동 규칙이 하나가 된다.
- **작업량**: S

---

## T14 입력 경로 정리 (우선순위 14)

- **무엇을**: 레거시 `Input` API 7곳을 Input System으로 바꾸고 `activeInputHandler`를 1로 정리한다. 쓰지 않는 액션과 낡은 액션 이름을 정리한다. 직렬화된 메서드 이름을 검사 단계로 확인한다. 조준 폴백을 살린다.
- **왜**
  - 두 입력 백엔드가 켜져 있다. 'Input System만'으로 바꾸면 툴팁·커서·스킬 조준이 매 프레임 예외를 던진다.
  - 같은 버튼에 액션 두 개가 묶여 있다.
  - 메서드 이름을 바꾸면 그 키가 컴파일 오류 없이 죽는데, 이미 끊긴 호출 1개가 씬에 남아 있다.
- **어떻게**
  1. `SkillCombatUtil.GetAimDir`는 실패하거나 길이가 0이면 `Vector2.zero`를 반환한다. 문서 주석도 고친다.
  2. 레거시 7곳을 `Mouse.current`·`Keyboard.current`로 바꾼 뒤 `activeInputHandler: 1`.
  3. `MapClick`·`ScrollWheel`·`PanDelta`·`PanHold`·`Pouch` 액션과 `OnPouch` 스텁을 지운다. `GemTree → Pouch`, `HandSlot → CharacterInfo`는 메서드와 함께 이름을 바꾸고 프리팹 이벤트를 다시 저장한다.
  4. `-Suite Baseline`(또는 `DesignerInspectorCheck`)에 빌드 씬·프리팹의 `PlayerInput.actionEvents`와 `Button.onClick` 영구 호출을 `GetValidMethodInfo`로 확인하는 단계를 추가한다. VillageScene `Button_SkillSelect`의 끊긴 호출을 지운다.
- **효과**
  - 입력 백엔드가 하나가 된다.
  - 바인딩 충돌 위험 2개가 사라진다.
  - 메서드 이름 변경 회귀를 검사가 바로 잡는다.
  - 원거리 스킬이 설계대로 적 방향으로 폴백한다.
- **작업량**: S
- **선행·주의**: T17의 `MouseManager` 삭제(B-080)를 먼저 하면 레거시 사용처가 하나 준다. 또 `StatusDebugKeys`는 T01에서 지운다.
- **검증**
  - `-Suite Presentation`: 마을 실제 플레이어 프리팹에 키보드·마우스 이벤트
  - `-Suite Combat`
  - `-Suite UIResolution`: 버튼 입력 위치
  - `-Suite Baseline`

### B-050 · low · confirmed — GetAimDir가 0을 반환하지 않아 '마우스가 플레이어 위면 타겟 방향' 폴백이 실행되지 않는다
- **위치**: `Assets/Scripts/SOData/Define/Skill/SkillCombatUtil.cs:49-54` (+ `ConcreteSkills/MinionActionSkillSO.cs:113-116`)
- **문제(왜)**: 포인터를 읽지 못하면 원거리 스킬이 오른쪽으로 나간다.
- **근거**: [검증기 보정] 실제로는 WorldCamera가 null일 때만 생긴다.
- **고치는 법**: 테마 1단계를 적용한다.
- **효과**: 설계된 폴백이 동작한다.
- **작업량**: S

### B-051 · low · confirmed — PlayerInput·Button의 직렬화된 메서드 이름을 검증하는 곳이 없다(끊긴 OpenChangeSkillUI가 씬에 남아 있음)
- **함께 보고됨**: B-062(마을 안내 팝업의 `Button_SkillSelect`가 사라진 메서드를 부르고, `SetActive`로만 닫혀 `NotifyClose`를 건너뛴다)
- **위치**: `Assets/Scenes/VillageScene.unity:4249-4263` (+ `Player Melee.prefab:1080-1244`, `Player/PlayerController.Input.cs:57`, `UI/Common/PopupSystem.cs`, `NPC/VillageDebugLoadout.cs:107-108`)
- **문제(왜)**: 다른 컴포넌트에 있는 메서드(`OnAttackInput` 등)는 이름만 바꿔도 키가 조용히 죽는다.
- **근거**: `m_MethodName: OpenChangeSkillUI`는 활성 .cs에 0건이다. 해석되지 않는 호출은 런타임에 건너뛰므로 크래시는 없다.
- **고치는 법**: 테마 4단계를 적용한다. 버튼은 지우거나 `PopupSystem.HidePopup` 하나로 바꾼다.
- **효과**: 이름 변경 회귀가 검사에서 바로 드러난다.
- **작업량**: S

### B-052 · low · confirmed — 입력 에셋의 미사용 액션 5개와 프리팹 이벤트의 낡은 액션 이름이 실제 키·기능과 다르다
- **위치**: `Assets/PlayerInputSystem.inputactions:82·91·100·109·136` (+ `Player Melee.prefab:1139·1155·1171`, `PlayerController.Input.cs:89-90`)
- **문제(왜)**: 나중에 `MapClick`이나 `PanHold`를 구독하면 평타·우클릭 스킬과 동시에 발동한다. 'GemTree' 같은 낡은 이름이 인스펙터를 읽는 사람을 오도한다.
- **근거**: PlayerInput은 `m_ActionId`로 묶이므로 라벨은 표시용일 뿐이다.
- **고치는 법**: 테마 3단계를 적용한다.
- **효과**: 액션 맵이 실제 조작표와 1:1이 된다.
- **작업량**: S

### B-053 · low · confirmed — 레거시 Input.mousePosition·GetKeyDown과 Input System이 섞여 activeInputHandler=2(Both)에 묶여 있다
- **위치**: `Assets/Scripts/SOData/Define/Skill/SkillCombatUtil.cs:51` (+ `CameraTargetController.cs:52`, `MouseManager.cs:36`, `CommonTooltipUI.cs:192`, `RewardCard.cs:142`, `SkillExplainUI.cs:155`, `StatusDebugKeys.cs:40`, `ProjectSettings.asset:699`)
- **문제(왜)**: 설정을 바꾸면 깨질 줄이 7곳 남아 있다.
- **근거**: 지금 설정에서는 정상 동작한다.
- **고치는 법**: 테마 2단계를 적용한다. `MouseManager`는 T17에서 지운다.
- **효과**: 입력 백엔드가 하나가 된다.
- **작업량**: S

---

## T15 직렬화 데이터·설정 위생 (우선순위 15)

- **무엇을**: 없는 렌더러를 가리키는 URP 항목을 정리한다. SO 에셋에 남은 사라진 필드 키를 일괄 재직렬화로 털어낸다. 같은 키가 두 번 있는 LionMask 패턴을 확정한다. 화면·연출 SO의 Header 묶음을 바로잡는다. 적 패턴 에셋을 제 폴더로 옮긴다.
- **왜**
  - 표시 카메라가 존재하지 않는 렌더러를 요구한다.
  - 감속 30%와 50% 가운데 어느 값이 적용되는지 YAML 로더에 달려 있다.
  - 죽은 키가 DATA 굽기 diff와 리뷰에서 살아 있는 값처럼 보인다.
  - 제작실 '월드 분위기' 묶음에 전투 손맛 칸이 섞여 있다.
- **어떻게**
  1. `UniversalRP.asset`의 두 번째 렌더러 항목과 `PixelFramePresentation.cs:54`의 `SetRenderer(1)` 및 주석을 지운다.
  2. LionMask 패턴: 인스펙터나 제작실 AI 탭에서 지금 로드된 `slowReduction`을 확인해 한 쌍만 남기고, `applySlowOnHit`를 지운다.
  3. `Warrior/Ranged Pattern.asset`을 .meta와 함께 'Enemy AI Patterns'로 옮긴다(GUID 유지).
  4. `MapGenerationDataSO.wallTile`·`shadowTile`을 지운다.
  5. `Assets/SOData`에 `AssetDatabase.ForceReserializeAssets`를 한 번 돌려 별도 커밋으로 남긴다.
  6. `CameraSettingsSO`에 Header만 추가한다(전투 손맛 / 스침·마무리 연출 / 그림자·바람 / 표시 이동 단위). 직렬화와 DATA 키는 바뀌지 않는다.
- **효과**
  - 표시 카메라의 불필요한 2D 렌더러 패스와 경고가 사라진다.
  - 사자탈 둔화 수치가 하나로 확정된다.
  - 죽은 키 약 40줄과 타일 참조 2개가 사라진다.
  - 제작실 화면·연출 묶음이 실제 의미대로 나뉜다.
- **작업량**: S
- **선행·주의**: 재직렬화 커밋에는 동적 TMP 글리프만 바뀐 에셋이 섞이지 않게 한다(AGENTS.md). 6단계는 화면·연출 검사(`SkinUses` 등)에 영향이 없는지 본다.
- **검증**
  - `-Suite ProjectContent`
  - `-Suite RenderBudget`, `-Suite ArtDirection`: URP 렌더러, CameraSettings
  - `-Suite Workshop`: 화면 열기 묶음, `WorkshopPresentationCheck`, `WorkshopMonsterCheck`
  - `-Suite Combat`: LionMask 둔화

### B-021 · medium · confirmed — URP 렌더러 목록의 두 번째 항목이 없는 에셋을 가리키는데 표시 카메라가 SetRenderer(1)로 그 렌더러를 요구한다
- **위치**: `Assets/Settings/UniversalRP.asset:20-21` (+ `Assets/Scripts/Rendering/PixelFramePresentation.cs:52-54`)
- **문제(왜)**: 주석이 전제한 '백버퍼를 지우고 UI만 그리는 경량 렌더러'가 저장소에 없다. URP가 기본 2D 렌더러로 대체하면서 매 프레임 불필요한 패스를 돌거나 경고를 낼 수 있다.
- **근거**: guid `ba6e69114eba6af4585b7b850051b2d9`를 가진 .meta가 없다(커밋 183143a9e). 이 파일을 다시 열어 확인했다.
- **고치는 법**: 테마 1단계를 적용한다. 경량 렌더러가 정말 필요할 때만 새로 만들어 커밋한다.
- **효과**: 모든 클론에서 렌더러 구성이 같아진다.
- **작업량**: S

### B-055 · low · confirmed — 지운 필드 값이 SO 에셋 YAML에 그대로 남아 있다(AI 패턴의 실행 상태 currentState·atkTimer 포함)
- **함께 보고됨**: B-127(`chargeTelegraphOvershoot`, 패턴 에셋 10개의 `pushRadius`, `telegraphWarnColor`)
- **위치**: `Assets/SOData/Minion/MinionData/AI Patterns/Ranged Pattern.asset:15·19` (+ `Champion Minion.asset:18`, Shop/Minion/Growth Reward Registry, `PlayerAttackSoundData.asset`, `ChargerElitePattern.asset:122`, Bone Master 패턴 2개)
- **문제(왜)**: 같은 이름의 필드를 다시 만들면 옛 값이 조용히 되살아난다. 이름만 바꾼 필드였다면 값이 이미 유실됐을 수 있는데, YAML만으로는 구분할 수 없다.
- **근거**: 런타임 영향은 없다.
- **고치는 법**: 테마 5단계를 적용한다.
- **효과**: 이후의 이름 변경과 유실이 diff에 바로 드러난다.
- **작업량**: S

### B-090 · low · confirmed — MapGenerationData.asset에 클래스에 없는 옛 키 12개가 남아 있고 wallTile·shadowTile 필드는 아무도 읽지 않는다
- **위치**: `Assets/SOData/Map/MapGenerationData.asset:17-51` (+ `Assets/Scripts/SOData/Map/MapGenerationDataSO.cs:53-54`)
- **문제(왜)**: DATA 굽기와 제작실이 존재하지 않는 설정을 살아 있는 값처럼 보여 준다. 쓰지 않는 타일 의존이 빌드에 남는다.
- **근거**: `useIsaacStylePlacement`, `spreadingForce`, `corridorStraightLength` 등이 있다. `.wallTile`과 `.shadowTile`을 읽는 곳은 0건이다(B-058과 겹침).
- **고치는 법**: 테마 4~5단계를 적용하고, DATA 문서에 같은 키가 있으면 함께 지운다.
- **효과**: 죽은 설정 14개와 타일 참조 2개가 사라진다.
- **작업량**: S

### B-124 · low · confirmed — CameraSettingsSO의 '월드 분위기' Header 아래에 전투 손맛·HUD 칸이 섞여 제작실 묶음이 틀렸다
- **위치**: `Assets/Scripts/SOData/Define/CameraSettingsSO.cs:47-58` (+ `:90·102` 들여쓰기)
- **문제(왜)**: 제작실 화면·연출은 같은 Header의 칸을 한 묶음으로 보여 준다. 그래서 접촉 넉백 보너스·적 반동·HUD 흔들림·스침·마무리 연출·그림자 칸이 '월드 분위기'에 들어가 있다.
- **근거**: [검증기 보정] 범위가 주장보다 넓다. graze·finalBlow·groundShadow·canopyWind 칸도 섞여 있다.
- **고치는 법**: 테마 6단계를 적용한다.
- **효과**: 데이터 이전 없이 묶음이 의미대로 나뉜다.
- **처리(Phase 3 wave 5, 2026-12-07)**: 완료(X15-8b). Header를 '월드 분위기'(외곽 안개·안개·블룸·가림 안개 크기)·'전투 손맛'·'스침·마무리 연출'·'그림자·바람'으로 나누고 `enemyMotion`·`summonMotion`을 '표시 이동 단위'로 옮겼다. 칸 이름·기본값은 그대로라 DATA 키는 바뀌지 않는다.
- **작업량**: S

### B-125 · low · confirmed — 적용 AI 패턴 에셋이 소환수 폴더에 있고 패턴 에셋에 은퇴한 필드 YAML이 남아 있다
- **위치**: `Assets/SOData/Enemy/Enemy AI Patterns/Enemy Magician Pattern.asset:15-26` (+ `Assets/SOData/Minion/MinionData/AI Patterns/Warrior Pattern.asset`, `Ranged Pattern.asset`)
- **문제(왜)**: 적 패턴을 찾으려면 소환수 폴더를 뒤져야 한다.
- **근거**: Warrior는 GameManager 프리팹과 Monster Doll Melee가, Ranged는 Monster Doll Range가 참조한다.
- **고치는 법**: 테마 3·5단계를 적용한다.
- **효과**: 폴더 구조가 실제 소유와 일치한다.
- **처리(Phase 3 wave 5, 2026-12-07)**: 완료(X15-8c). 두 패턴을 같은 GUID로 `Assets/SOData/Enemy/Enemy AI Patterns`로 옮기고 빈 `SOData/Minion/MinionData` 폴더를 지웠다. 은퇴 필드 YAML은 X15-7 일괄 재직렬화(06ee8373)가 정리했다.
- **작업량**: S

### B-126 · low · confirmed — LionMask 패턴 에셋에 같은 키(slowReduction·slowDuration)가 두 번 있다
- **위치**: `Assets/SOData/Enemy/Enemy AI Patterns/Monster LionMask Pattern.asset:15-17·24-25` (+ `Enemy Magician Pattern.asset`, `Archer Elite Pattern.asset`)
- **문제(왜)**: 감속 30%와 50% 가운데 무엇이 적용되는지 보장되지 않고, 다음 재저장 때 한쪽이 조용히 사라진다.
- **근거**: 커밋 275eb41c4. `DualSplitAIPatternSO`에는 `applySlowOnHit` 필드가 없다. `attackSpeedRampTime`은 살아 있는 키라 지우면 안 되고 코드 주석만 고친다.
- **고치는 법**: 테마 2단계를 적용한다.
- **효과**: 둔화 수치가 텍스트상 하나로 확정된다.
- **작업량**: S
- **처리(Phase 1 X15-6, 2026-12-06)**: Unity가 실제로 읽던 값은 0.5/3이었다(이 에셋의 Unity 검색 색인 아티팩트에 0.5만 있고 0.3이 없다). 15~17줄(applySlowOnHit·slowReduction 0.3·slowDuration 3)을 지우고 0.5/3을 남겼다. Baseline `CaptureAssets`가 같은 객체의 중복 최상위 키를 실패로 본다.

---

## T16 죽은 코드 삭제 — 보상·성장·세이브 (우선순위 16)

- **무엇을**: 퇴역한 보상 경로(변이, 아이템 선택 UI, 손 슬롯, `techIndex`)를 지운다. 쓰이지 않는 장비 상태이상 패시브, 값이 하나뿐인 enum, 코어 슬롯 파괴, 쓰기만 하는 세이브 필드, 보물 시스템, 사용처 없는 공개 API도 지운다. 세이브 JSON 필드는 호환을 위해 남긴다.
- **왜**: 존재하지 않는 경로를 따라가게 만들어 보상·슬롯 규칙을 고칠 때 추론 비용을 키운다. 보물 시스템은 옛 세이브에서 공격력·최대 체력 보너스를 되살린다.
- **어떻게**
  1. `RewardManager.ShowItemSelectionUI`, `NotifyHandSlotSelectionComplete`, `Metamorphosis` case를 지운다. `ProcessNextReward`는 `FinishReward`로 이름만 바꾼다. 이 함수는 클리어 표시와 정지 해제를 맡고 콜백으로도 쓰인다.
  2. `RewardCategory`의 남길 값에 번호를 명시하고 `Metamorphosis`·`Gold`를 지운다. `RoomType`은 MapGeneration 쪽 파일로 옮긴다.
  3. `EquipmentStatusPassive` 경로 전체를 지운다. 대상은 `TryProcEquipmentStatus`, `GetStatus*Bonus`, `SumStatus`, `CharacterHealth.cs:317-326`, 제작실 `Equipment.cs:348` case와 `Passives.cs:26·50-54`, 라벨 442-446, `EquipmentSO.cs:48` 주석이다.
  4. `BuffCondition`/`BuffTrigger` enum과 필드, 라벨 447·451을 지운다.
  5. `ShatterSlot`과 `IsShattered` 조건 5곳, 미사용 질의 4개를 지운다. `SaveData.isShattered`는 읽고 무시한다.
  6. `SaveData.equippedThrowAbilityName`, `evolutionIndex`와 그 쓰기를 지운다. `EquipmentInstance.enhanceLevel`은 프로퍼티로 바꾸고 쓰기 전용 세이브 필드 쓰기를 멈춘다.
  7. 보물 시스템을 퇴역시킨다. `TreasureSO`, `AddTreasure`, `GetTreasureBonus`, `PortalItemStream.cs:29`, `ProjectContentVariants`·`ProjectDataBake`의 보물 처리, DATA/LOCALIZATION 문자열이 대상이다. `SaveData.treasures`는 읽고 무시하고, `SaveCompatibilityCheck` 단언을 바꾼다.
  8. `EliteRewardBox.isSuperEliteBox`와 낡은 툴팁, `AugmentTableSO.TargetsEnemy`, `ActiveAugment.CurrentPenalty`/`HasPendingReward`, `InventoryManager.GetCurrent*`를 지운다.
- **효과**
  - 약 250~300줄이 삭제된다.
  - 피격 경로의 조건 블록 1개가 사라진다.
  - 직렬화 타입 1개(장비 패시브)와 보물 SO 타입이 사라진다.
  - 옛 세이브의 보물 보너스는 더 이상 복원되지 않는다. 밸런스를 맞추기 위한 의도적 단절이다.
- **작업량**: M
- **선행·주의**: T06의 B-109를 먼저 처리한다. `SerializeReference` 데이터가 없는지 `-Suite ProjectContent`로 확인한다. 보물 퇴역 여부는 기획 결정이다.
- **검증**
  - 오프라인 컴파일
  - `-Suite Save`: v2 세이브의 `treasures`·`isShattered`·`quantity` 필드 호환
  - `-Suite ProjectContent`
  - `-Suite Workshop`: 장비 화면 패시브 카드

### B-042 · low · confirmed — RewardManager에 미사용 메서드와 폐지된 Metamorphosis 분기가 남아 있다
- **함께 보고됨**: B-056(`RewardCandidate.techIndex`가 쓰기만 되고 읽히지 않음)
- **위치**: `Assets/Scripts/Systems/Growth/RewardManager.cs:117·174-177·207` (+ `RewardProcessor.cs:18·139·263`)
- **문제(왜)**: 보상 흐름을 추적할 때 가짜 분기를 따라가게 된다.
- **근거**: Metamorphosis를 만드는 곳이 0건이고, 두 메서드도 m_MethodName까지 포함해 참조가 0건이다. [검증기 보정] `ProcessNextReward`는 '로그만 찍는다'는 주장과 달리 실제 종료 처리를 한다.
- **고치는 법**: 테마 1단계를 적용한다.
- **효과**: 약 30줄이 줄어든다.
- **작업량**: S

### B-045 · low · confirmed — BuffCondition·BuffTrigger enum이 값 하나뿐이라 고를 수 없는 설정이다
- **위치**: `Assets/Scripts/SOData/Define/Equipment/EquipmentPassive.cs:130·148-151·162·237-240` (+ `Core/DesignerInspectorLabels.cs:447·451`)
- **문제(왜)**: 선택지가 하나인 드롭다운이 라벨 사전과 DATA 키를 만든다.
- **근거**: [검증기 보정] 필드를 읽는 드라이버 분기는 없고 인스턴스도 0건이다.
- **고치는 법**: 테마 4단계를 적용한다.
- **효과**: 약 10줄이 줄어든다. 동작은 그대로다.
- **작업량**: S

### B-047 · low · confirmed — 장비 상태이상 패시브(EquipmentStatusPassive)와 질의 API가 데이터 0건·호출 0건인데 피격 경로에 남아 있다
- **함께 보고됨**: B-120(제작실 case·경고·라벨·주석까지 포함한 삭제 목록)
- **위치**: `Assets/Scripts/Systems/Growth/EquipmentInventoryManager.cs:348-383` (+ `EquipmentPassive.cs:89·116`, `CharacterHealth.cs:317-326`, 제작실 `Equipment.Passives.cs:18·26·50-54`, `Equipment.cs:348`)
- **문제(왜)**: 주석은 '스킬 타격 없음'이라고 하지만 분류 코드와 맞지 않는다. 누가 Unity 인스펙터로 이 패시브를 붙이면 플레이어 평타에도 발동하는 숨은 동작이 생긴다. `DesignerInspectorLabels`를 런타임에서 쓰는 유일한 곳이기도 하다.
- **근거**: 에셋은 `EquipmentStatPassive` 10개뿐이고, DATA에는 Stat 1·SwapTempo 6·ReactionChase 3만 있다.
- **고치는 법**: 테마 3단계를 적용한다.
- **효과**: 약 90줄이 줄고 T09의 빌드 경계가 단순해진다.
- **작업량**: S

### B-057 · low · confirmed — 코어 슬롯 파괴(shatter)는 호출된 적이 없고, 관련 질의 메서드도 죽어 있다
- **처리(Phase 3 wave 1, 2026-12-07)**: 완료. `CoreSlot.IsShattered`·`Quantity`·`ShatterSlot`과 그 검사 삭제. `SaveData.CoreSlotSaveData`의 `isShattered`·`quantity`는 읽고 무시하게 선언만 남기고 `equippedThrowAbilityName`·`evolutionIndex`는 지웠다.
- **위치**: `Assets/Scripts/Systems/Growth/InventoryManager.cs:432` (+ `:21·23·25·155·242·373·415·443·476·516·565`, `SaveLoad/SaveData.cs:46`)
- **문제(왜)**: 켜지지 않는 슬롯 잠금 조건이 슬롯을 찾는 모든 곳에 섞여 있다.
- **근거**: `git log -S`로 보면 도입 커밋 하나뿐이고, 세이브에는 항상 false만 쓰인다.
- **고치는 법**: 테마 5단계를 적용한다.
- **효과**: 조건 5곳이 단순해지고 메서드 5개가 준다.
- **작업량**: S

### B-075 · low · confirmed — SaveData에 아무도 읽지 않는 필드가 남아 있다
- **위치**: `Assets/Scripts/Systems/SaveLoad/SaveData.cs:50-51` (+ `InventoryManager.cs:478`, `SaveData.cs:38`)
- **문제(왜)**: 세이브 계약이 실제보다 넓어 보이고 던지기 시스템이 살아 있다고 오해하게 만든다.
- **근거**: `equippedThrowAbilityName`은 참조 0건, `evolutionIndex`는 0을 쓰기만 한다. [검증기 보정] `enhanceLevel`은 이유를 적은 의도된 필드이므로 남긴다.
- **고치는 법**: 두 선언과 쓰기 1줄을 지운다. JsonUtility는 모르는 키를 무시하므로 옛 세이브도 안전하다.
- **효과**: 죽은 필드 2개가 사라진다.
- **작업량**: S

### B-108 · low · confirmed — RoomType·RewardCategory enum이 RewardProcessor.cs에 있고, 은퇴한 값과 case가 남아 있다
- **처리(사용자 결정 5, 2026-12-07)**: `RewardCategory`에 번호를 명시(Minion = 0, Treasure = 2, Equipment = 5, Item = 6, MinionEnhance = 7, MinionEvolve = 8)하고 Metamorphosis(1)·Gold(3)를 지웠다(옛 선언 `Legacy/Runtime/Systems/Growth/RewardProcessor.RewardCategory.cs.txt`). `RoomType` 이동은 하지 않았다.
- **위치**: `Assets/Scripts/Systems/Growth/RewardProcessor.cs:6·8` (+ `RewardManager.cs:117·174`)
- **문제(왜)**: `RoomType`을 찾으려면 보상 처리기를 열어야 한다. 죽은 값 때문에 switch마다 빈 case가 생긴다.
- **근거**: [검증기 보정] `Treasure`는 보물 시스템이 세이브에 남아 있어 살아 있다(7단계 결정 전까지).
- **고치는 법**: 테마 2단계를 적용한다.
- **효과**: 약 15줄이 줄고 핵심 enum이 제자리에 놓인다.
- **작업량**: S

### B-111 · low · confirmed — EliteRewardBox는 이름과 달리 보상방 상자이고, isSuperEliteBox 툴팁은 퇴역한 기능을 약속한다
- **처리(Phase 3 wave 1, 2026-12-07)**: 완료. `EliteRewardBox.isSuperEliteBox` 삭제, 소환수 보상 카드 1장 고정(클래스 이름은 그대로).
- **위치**: `Assets/Scripts/Systems/Growth/EliteRewardBox.cs:6·13·20-21·30·66` (+ `EliteRewardBox.prefab:106`)
- **문제(왜)**: 엘리트 방 보상을 찾는 사람이 이 클래스로 오게 된다.
- **근거**: 툴팁은 '던지기 능력/환골탈태/보석'인데, 실제 효과는 카드 수 2/1뿐이고 프리팹 값은 0이다.
- **고치는 법**: 옵션을 지우고 cardCount=1로 둔다. summary와 프롬프트를 고친다. 클래스 이름 변경은 선택이다(.meta 유지).
- **효과**: 오해를 부르는 이름과 틀린 툴팁이 정리된다.
- **작업량**: S

### B-118 · low · confirmed — EquipmentInstance.enhanceLevel은 upgradeStage의 스냅숏 복사본이고, 세이브에는 쓰기만 하는 필드가 쌓여 있다
- **위치**: `Assets/Scripts/SOData/Define/Equipment/EquipmentInstance.cs:8-9` (+ `SaveData.cs:38`, `InventoryManager.cs:478`, `ItemPouch.cs:298`, `RewardProcessor.cs:263`)
- **문제(왜)**: 의미 없는 필드가 세이브 계약을 부풀린다.
- **근거**: [검증기 보정] 패시브는 장착할 때 적용되므로, 프로퍼티로 바꿔도 제작실 live 편집은 다시 장착해야 반영된다.
- **고치는 법**: `public int enhanceLevel => baseData != null ? baseData.upgradeStage : 0;`. 쓰기 전용 필드의 쓰기를 멈추고 JSON 필드는 남긴다.
- **효과**: 사본 필드와 쓰기 전용 대입이 사라진다.
- **작업량**: S

### B-119 · low · confirmed — 사용처 없는 공개 API 묶음(증강·인벤토리·상호작용)
- **처리(Phase 3 wave 1, 2026-12-07)**: 완료. `AugmentTableSO.TargetsEnemy`, `ActiveAugment.CurrentPenalty`·`HasPendingReward`, `CoreSlot.GetCurrentItemData`·`GetCurrentMinionData`, `HasJobInSlots`·`HasMinion` 삭제.
- **위치**: `Assets/Scripts/SOData/Define/Augment/AugmentTableSO.cs:77` (+ `ActiveAugment.cs:31-32`, `InventoryManager.cs:23·25`, `Core/IInteractable.cs`)
- **문제(왜)**: 공개 표면이 실제 계약보다 넓다.
- **근거**: [검증기 보정] `GetCurrentItemData`와 `BuildMinionDisplayData`가 '같은 내용 두 벌'이라는 주장은 과장이다. 한쪽은 그냥 죽은 코드다. `InteractionPrompt`는 T17 B-082에서 다룬다.
- **고치는 법**: 나열한 멤버를 지운다. B-027의 `TakePendingReward`가 `HasPendingReward`를 대체한다.
- **효과**: 약 35줄이 줄어든다.
- **작업량**: S

### B-130 · low · plausible — 은퇴한 보물 시스템이 옛 세이브에서 공격력·최대 체력을 보물 1중첩마다 +100%씩 되살린다
- **처리(사용자 결정 4, 2026-12-07)**: 일부. 보너스만 퇴역하고 세이브 무손실 왕복은 남겼다(A-071 처리 줄). 제작실 생성 경로·에셋은 그대로다.
- **위치**: `Assets/Scripts/Systems/Growth/InventoryManager.cs:551-552` (+ `Entities/CharacterStat.cs:77·103·239-243`, `RewardManager.cs:180·240`, `GrowthRegistrySO.cs`, `Assets/Editor/Gameplay/SaveCompatibilityCheck.cs`, `Systems/Growth/Data/TreasureSO.cs`)
- **문제(왜)**: 지금 게임에서는 얻을 수 없는 보상이 옛 세이브 이어하기로 복원되고, 다음 저장으로 영구화된다. ATK·MAXHP 게터가 불릴 때마다 Dictionary를 순회한다.
- **근거**: `Minion Stat Treasure.asset`은 `effectType 0`, `valuePerStack 1`이다. 보물 후보 생성은 baa106e20에서 Legacy로 옮겨졌다. [검증기 보정] '폭주'는 과장이다. 보물이 들어 있는 세이브(검사 픽스처 등)에서만 복원된다.
- **고치는 법**: 테마 7단계를 적용한다.
- **효과**: 쓰이지 않는 시스템(코드·에셋·제작실 생성 경로)이 사라진다.
- **작업량**: M

---

## T17 죽은 코드 삭제 — 맵·월드·매니저·전투 계약 (우선순위 17)

- **무엇을**: 호출자가 없거나 효과가 없는 코드를 지운다. 대상은 다음과 같다.
  - 맵 생성: 아무것도 그리지 않는 미니맵 타일 코드, 구독자 없는 이벤트, 검사 전용 메서드
  - 매니저·UI·NPC: 죽은 공개 API, 마우스 커서 매니저, 읽히지 않는 `InteractionPrompt`
  - 전투 계약: `DamageInfo`의 은퇴 필드, `SkillSO.ExecuteSkill`
  - 기타: 쓰이지 않는 레이어 분기, `NearestTargetFinder`
- **왜**: 싱글턴 매니저와 런타임 클래스가 퇴역한 흐름을 계속 노출해, 새 코드가 잘못된 경로를 고르게 만든다. 예를 들어 '생성 완료 이벤트가 있다', '패링 반사 경로가 있다', '벽을 무시하는 이동 유틸이 있다'고 오해하게 된다.
- **어떻게**
  1. `MapGenerator.DrawRoomOnMinimap`·`DrawConnectionOnMinimap`·`GetMiniMapTileByType`, 미니맵 타일 필드, `isRevealedOnMinimap`을 지운다. `UpdateMiniMapCameraFocus`는 실제 동작에 맞게 이름을 바꾼다.
  2. `OnMapGenerated`와 측정 단계 '5.OnMapGenerated', `NormalRoomEvent.PrepareSpawnCells`, 빈 UnityEvent 4개, `RoomPrefabDataSO.GetRandomPrefab`을 지운다. `MergeTilesToGlobal`/`EraseTilesFromGlobal`은 Editor 헬퍼로 옮긴다.
  3. 생성 중의 `PlacePlayerAtSpawn`·미니맵 초점 호출은 ContextMenu 재생성 경로로 옮긴다. `UpdateAllRoomDepths`는 지연 계산한다.
  4. `MouseManager`·`MouseCursorManager`·커서 SO 2종과 그 에셋, GameManager 필드를 루트 Legacy에 `.txt`로 보관한다. `PlaytestRegressionCheck.cs:681`도 고친다.
  5. `IInteractable.InteractionPrompt`와 구현 9개, `NPCBase.InteractNPC`, `ShopNPC.ResetStock`을 지운다. `NPCBase.name`은 `displayName`으로 바꾸고 `[FormerlySerializedAs("name")]`를 붙인다.
  6. `DamageInfo.isRedirected`·`isRanged`·`bypassGuard`, `DamageCategory.Parry`, 항상 거짓인 검사 4곳을 지운다. 위치 인자 호출 4곳과 이름 인자 호출 약 30곳도 정리한다.
  7. `SkillSO.ExecuteSkill`을 지우고, `SkillCombatUtil`·AI 패턴의 호출 0 도우미 8개를 지운다.
  8. `Layers.EnemyFlying`과 `BaseEntity` 분기를 지운다. 아군 BaseEntity 계획이 없다면 `NearestTargetFinder`를 거리 비교로 대체한다.
  9. `B-058`·`B-061`의 미사용 게터·필드·공개 API를 지운다. `SoundManager` 클립 칸은 StartScene 값도 함께 지운다.
- **효과**
  - 약 700~800줄이 삭제된다.
  - 파일 6~7개가 사라진다(마우스 4, DialogueTrigger 선택, NearestTargetFinder 조건부).
  - SO 에셋 2개가 사라진다.
  - 적마다 붙은 Update 1개와 매 프레임 레이캐스트 1개가 사라진다.
  - 피해 구조체 필드 3개가 사라진다.
- **작업량**: M
- **선행·주의**: T14(입력)·T11(SoundManager)과 같은 파일이 겹치므로 순서를 맞춘다. AGENTS.md의 퇴역 규칙대로 루트 `Legacy`에 `.txt`와 메타를 보관한다. 새 최상위 폴더를 만들면 거부 규칙도 추가한다.
- **검증**
  - 오프라인 컴파일
  - `-Suite Baseline`: `-CompareTo`에 이전 `asset-inventory.json`
  - `-Suite Combat`
  - `-Suite Dungeon`
  - `-Suite Presentation`
  - `-Suite Performance`: 측정 단계 변경

### B-041 · low · confirmed — DialogueTrigger는 어디에도 붙어 있지 않은데 방 입장마다 전체 계층을 탐색한다
- **위치**: `Assets/Scripts/Systems/MapGeneration/RoomInstance.cs:310·313-316·332` (+ `UI/Dialogue/DialogueTrigger.cs`, `DialogueUI.cs:18`, `Assets/Data/Dialogue/README.md:117`)
- **문제(왜)**: 결과가 항상 null인 탐색을 하고, 죽은 저작 경로가 문서에 남아 있다.
- **근거**: GUID `bb6cd275…`를 참조하는 곳이 없다. [검증기 보정] README가 기획자용 저작 경로로 안내하고 있고 성능 이득은 사실상 없다.
- **고치는 법**: 지운다면 스크립트(.meta 포함), `PlayEntryDialogue`, 호출 2곳, README 절을 함께 정리한다. 남겨도 무방하다.
- **효과**: 약 95줄과 문서 1절이 줄어든다.
- **작업량**: S

### B-043 · low · confirmed — SkillSO → MinionSkillSO → MinionActionSkillSO 3단 계층의 구체 타입은 하나뿐이고, ExecuteSkill 어댑터는 호출되지 않는다
- **함께 보고됨**: B-059(같은 결론)
- **위치**: `Assets/Scripts/SOData/Define/Skill/SkillSO.cs:36·42·50-51`
- **문제(왜)**: 퇴역한 플레이어 Q/E 스킬 계약이 남아 진입점이 둘인 것처럼 보인다.
- **근거**: 호출 0건이다. `SkillSO` 타입은 에디터 검색(`t:SkillSO`), 제작실 캐스트, 라벨 키가 쓰므로 남긴다.
- **고치는 법**: 추상 메서드와 override만 지운다.
- **효과**: 10~20줄이 줄고 진입점이 하나가 된다.
- **작업량**: S

### B-048 · low · confirmed — Enemy_Flying 레이어는 어디에도 쓰이지 않는데 코드와 충돌 매트릭스는 Enemy와 다르게 정의되어 있다
- **위치**: `Assets/Scripts/Core/Layers.cs:23·33` (+ `Entities/BaseEntity.cs:212-218`)
- **문제(왜)**: 이 레이어로 비행 적을 만들면 아군 히트박스·투사체가 맞히지 못하고 플레이어와 물리적으로 밀친다.
- **근거**: layer 20인 오브젝트가 0개다. 매트릭스상 Enemy는 Player를 무시하지만 Enemy_Flying은 Unsteppable만 무시한다.
- **고치는 법**: 지운다. 살린다면 `EnemyMask`와 매트릭스를 맞춘다.
- **효과**: 레이어 함정 1개가 사라진다.
- **작업량**: S

### B-058 · low · confirmed — 읽히지 않는 게터·필드 묶음(직렬화 칸 포함)
- **위치**: `Assets/Scripts/SOData/Map/MapGenerationDataSO.cs:54·123` (+ `DataManager.cs:26`, `MouseManager.cs:19`, `MeleeCombatController.cs:10·144`, `ActiveAugment.cs`, `AugmentTableSO.cs`, `PlayerStateUI.cs`)
- **문제(왜)**: 주석이 존재하지 않는 소비자를 설명하고(`IsInAttackAction`, `TargetsEnemy`), 효과 없는 타일 칸이 인스펙터에 보인다.
- **근거**: 각 이름이 선언 1회뿐이다.
- **고치는 법**: 지운다(shadowTile은 B-090과 함께).
- **효과**: 멤버 약 12개, 오도하는 주석 2개, 직렬화 칸 1개가 사라진다.
- **작업량**: S

### B-060 · low · confirmed — AI 패턴·스킬 유틸·맵 이벤트의 호출 0건 도우미 함수
- **위치**: `Assets/Scripts/SOData/Define/Skill/SkillCombatUtil.cs:11·183` (+ `BossAIPatternSO.cs:191`, `BoneMasterAIPatternSO.cs:677`, `BoneMasterPhase2AIPatternSO.cs`(RingLead 235), `NormalRoomEvent.cs:125`, `PlayerAttackSoundData.cs`(PickAt 48), `MinionSkillCaster.cs:141·595`)
- **문제(왜)**: `MoveOverTime`은 벽을 무시하는 이동 유틸이다. 메모 규칙('순간이동은 GetSafeDestination')과 어긋나 재사용될 위험이 있다.
- **근거**: .cs·.prefab·.unity·.anim 어디에도 선언 1건뿐이다.
- **고치는 법**: 지우고, `AttachVisual`을 언급하는 주석을 고친다.
- **효과**: 도우미 8개가 사라진다.
- **작업량**: S

### B-061 · low · confirmed — 매니저·UI·NPC 쪽 호출자 없는 공개 API와 소리 칸
- **함께 보고됨**: B-081(`GameManager.SetTimeStop`/`IsTimeStopped`. [검증기 보정] owner 기본값이 Gameplay라 'owner 없이 정지'는 틀렸고 죽은 코드라는 점만 맞다)
- **위치**: `Assets/Scripts/Managers/SoundManager.cs:35-36·124` (+ `GameManager.cs:60-66`, `UIPopUpManager.cs:60·196`, `NPCBase.cs:74`, `ShopNPC.cs`, `MainMinionSelectionUI.cs`, `SkillExplainSlotUI.cs`, `DialogueTrigger.cs`, `EntityDirectionIndicator.cs`)
- **문제(왜)**: 퇴역한 흐름(포물선 투척음, 시간 정지 래퍼, 옛 NPC 호출)이 계속 노출된다.
- **근거**: 선언뿐이다. `ParabolaClip`/`PurchaseClip`은 `GameManager.prefab:135-136`과 `StartScene.unity:258…` 양쪽에 직렬화되어 있다.
- **고치는 법**: 지운다. `UIPopUpManager.IsOnBattle`은 private 필드만 남긴다.
- **효과**: 공개 멤버 약 13개와 효과 없는 칸 2개가 사라진다.
- **작업량**: S

### B-080 · low · confirmed — MouseManager·MouseCursorManager·TargetCursorSO가 사실상 죽은 코드인데 매 프레임 레이캐스트를 한다
- **처리(Phase 3 wave 2, 2026-12-07)**: 처리. `MouseManager`·`MouseCursorManager`·`MouseCursorSO`·`DefaultCursorSO`·`TargetCursorSO`와 커서 에셋 2개를 `Legacy/Runtime/Managers/Mouse`·`Legacy/Runtime/SOData/Define`·`Legacy/Assets/SOData/MouseCursor`로 보관하고 `GameManager` 필드·프리팹 Input Systems 자식·`PlaytestRegressionCheck.CheckCursorMaterials`를 지웠다.
- **함께 보고됨**: B-044(abstract SO 계층과 SO 에셋에 런타임 상태를 저장하는 문제, 실제 효과는 아군 외곽선 하나)
- **위치**: `Assets/Scripts/Managers/Mouse/MouseManager.cs:36-38` (+ `MouseCursorManager.cs`, `SOData/Define/MouseCursorSO/TargetCursorSO.cs:8-9·23`, `DefaultCursorSO.cs`, `Assets/SOData/MouseCursor/TargetCursorSO.asset:15`, `GameManager.prefab`)
- **문제(왜)**: `allyLayer`(Army, 7)를 쓰는 오브젝트가 없어 레이캐스트 결과는 늘 비어 있다. 레거시 Input을 쓰고, SO 에셋에 런타임 상태를 쓴다.
- **근거**: 커서 텍스처가 둘 다 `{fileID: 0}`이고 `HoverObject`를 읽는 곳이 없다. `PlaytestRegressionCheck.cs:681`이 TargetCursorSO를 로드한다.
- **고치는 법**: 테마 4단계를 적용한다. 커서 모양이 필요하면 `Cursor.SetCursor` 한 줄짜리 컴포넌트로 충분하다.
- **효과**: 파일 4개(143줄)와 에셋 2개가 사라지고, 매 프레임 비용이 없어진다.
- **작업량**: S

### B-082 · low · confirmed — IInteractable.InteractionPrompt는 아무도 읽지 않는 죽은 계약인데 구현 9개가 하드코딩 문구를 유지한다. NPCBase에도 죽은 API와 Object.name 가리기가 있다
- **처리(Phase 3 wave 1, 2026-12-07)**: 완료. `IInteractable.InteractionPrompt`와 구현 9곳, `NPCBase.InteractNPC`, `ShopNPC.ResetStock` 삭제.
- **함께 보고됨**: B-152(`public new string name`. [검증기 보정] 잘못된 값을 읽는 호출부는 찾지 못했고, 유지보수 위험으로 본다)
- **위치**: `Assets/Scripts/Core/IInteractable.cs:11` (+ `NPC/NPCBase.cs:23·42·74`, `EnhanceShopNPC.cs:31-33`, `ShopNPC.cs:21`, `UI/Common/PopupSystem.cs:20`, `Assets/Editor/UI/InventoryUICheck.cs:345`)
- **문제(왜)**: 화면에 나오지 않는 문구와 비용 계산(`EnhanceShopNPC`의 3단 삼항식)을 계속 작성하고 번역하게 만든다.
- **근거**: 런타임에서 읽는 곳이 0건이다.
- **고치는 법**: 테마 5단계를 적용하고 `InventoryUICheck`는 `HoldSeconds` 조건만 남긴다.
- **효과**: 약 30줄, 인터페이스 멤버 1개, 번역되지 않은 문구 9개가 사라진다.
- **작업량**: S

### B-086 · low · confirmed — NearestTargetFinder: 실제 후보는 플레이어 하나뿐인데 범용 OverlapCircle 탐색을 하고 전역 RNG를 소모한다
- **함께 보고됨**: B-069(스캔 플래그 하나를 위해 적마다 Update가 있다)
- **위치**: `Assets/Scripts/Core/NearestTargetFinder.cs:14·26-34` (+ `BaseAIPatternSO.cs:44`, `BaseEntity.cs:241-244`, `Enemy.prefab:357-361`)
- **문제(왜)**: 결과가 '플레이어가 탐지 범위 안에 있는가'와 같다. 전역 Random 소비가 시드 재현성을 깬다. `CharacterStat`이 자식에 있어 플레이어 사망·무적 필터가 동작하지 않는다.
- **근거**: Army 레이어 오브젝트가 0개이고 호출부는 하나다. 버퍼 주석은 20이라고 하지만 실제 크기는 10이다.
- **고치는 법**: `UpdateTargeting`을 플레이어 거리 비교로 바꾸고 컴포넌트를 지운다. 아군 BaseEntity 계획이 있다면 최소 수정으로 Update만 없앤다(B-069).
- **효과**: 약 95줄과 적마다 붙은 Update 1개가 사라진다. 효과의 핵심은 단순화다.
- **작업량**: M

### B-087 · low · confirmed — DamageInfo에 은퇴한 패링·가드의 죽은 필드가 남아 있고, 위치 기반 bool 인자 15개짜리 생성자가 오용을 부른다
- **처리(Phase 3 wave 2, 2026-12-07)**: `isRedirected`·`isRanged` 삭제됨(필드·생성자 인자·대입, 위치 인자 6개 이상 호출 0곳). `bypassGuard`·`DamageCategory.Parry`는 L4대로 유지.
- **함께 보고됨**: B-054(`isRanged`·`bypassGuard`를 읽는 곳 없음)
- **위치**: `Assets/Scripts/Core/DamageData.cs:74·110-115·127` (+ `CameraManager.cs:51`, `WorldSparkField.cs:157`, `WorldAtmosphere.cs:62`, `CombatHudMotion.cs:36`, `BaseHitBox.cs:268`, `EnemyMagicianAIPatternSO.cs`)
- **문제(왜)**: 항상 false인 필드를 4개 시스템이 검사한다. 인자 순서를 바꾸면 컴파일은 되는데 의미가 틀어진다.
- **근거**: [검증기 보정] 고쳐야 할 위치 인자 호출은 45곳이 아니라 4곳이다.
- **고치는 법**: 테마 6단계를 적용한다. 팩토리 메서드는 만들지 않는다.
- **효과**: 필드 3개, enum 값 1개, 거짓 검사 4개가 사라진다.
- **작업량**: M

### B-098 · low · confirmed — 호출자 없는 공개 API와 테스트 전용 메서드가 런타임 코드에 남아 있다
- **함께 보고됨**
  - B-071: `OnMapGenerated`가 생성 시간 측정에 빈 '5단계'로 찍힌다.
  - B-112: `RoomPrefabDataSO.GetRandomPrefab`이 시드 없는 전역 Random을 쓰는 검사 전용 API다.
- **위치**: `Assets/Scripts/Systems/MapGeneration/NormalRoomEvent.cs:125` (+ `MapGenerator.cs:362·1314-1315`, `RoomInstance.cs:419·577`, `RoomTileTransfer.cs:104-119`, `SOData/Map/RoomPrefabDataSO.cs:16-20`, `Assets/Editor/Map/RoomTilemapCheck.cs:119·148`, `RoomPrefabCheck.cs:60·118·120`)
- **문제(왜)**: 읽는 사람이 '생성 완료 이벤트가 있다'고 오해한다. 테스트 전용 경로가 런타임 경로와 어긋나도 아무도 모른다(41줄 주석은 아직 `MergeTilesToGlobal` 기준이다).
- **근거**: 구독 0건이다. Performance 보고서에 빈 단계가 끼어 있다.
- **고치는 법**: 테마 2단계를 적용한다. `RoomPrefabCheck`는 `GetValidPrefabs(type)`의 Count를 검사한다.
- **효과**: 약 80~100줄이 줄고 테스트가 실제 경로를 검증한다.
- **작업량**: S

### B-105 · low · confirmed — 타일맵 미니맵 그리기(DrawRoomOnMinimap 계열)가 실제로는 아무것도 그리지 않는 죽은 코드다
- **위치**: `Assets/Scripts/Systems/MapGeneration/MapGenerator.cs:975-1065·1070` (+ `RoomInstance.cs:302·327·444-447`, `World/Workshop/Runtime/WorkshopTrial.cs:198`)
- **문제(왜)**: 생성 1단계에서 Ground 타일맵을 비활성화하기 때문에, 방에 들어갈 때 찾을 타일맵이 없다. 할당만 하고 아무 결과가 없다. 약 150줄이 동작하는 것처럼 보여 유지보수자를 오도한다.
- **근거**: `GetComponentsInChildren<Tilemap>()`는 includeInactive=false로 호출된다.
- **고치는 법**: 테마 1단계를 적용한다.
- **효과**: 약 150줄과 방 진입마다 생기던 할당이 사라진다.
- **작업량**: S

### B-145 · low · plausible — 생성 중의 PlacePlayerAtSpawn·미니맵 초점·깊이 BFS는 대부분 헛일이거나 디버그 전용이다
- **위치**: `Assets/Scripts/Systems/MapGeneration/MapGenerator.cs:1247·1287-1294·675-711` (+ `GameManager.cs:264-279·380`)
- **문제(왜)**: 어느 쪽이 진짜 배치인지 추적하기 어렵고 미니맵을 두 번 갱신한다.
- **근거**: [검증기 보정] 플레이 중 ContextMenu로 다시 생성할 때는 이 호출이 실제로 배치한다. 완전한 죽은 코드는 아니다.
- **고치는 법**: 테마 3단계를 적용한다.
- **효과**: 생성 경로가 약 45줄 줄고 배치와 갱신이 각 1회로 명확해진다.
- **작업량**: S

---

## T18 표시 문구·공식의 단일 원본 (우선순위 18)

- **무엇을**: 상태이상 한글 이름, 강화 비용 공식, 고정/비율 능력치 규칙을 각각 원본 한 곳에서 파생시킨다. 소환수 강화 설명과 툴팁을 현재 동작에 맞춘다.
- **왜**
  - 상태이상을 추가할 때 switch를 빠뜨리면 '…적중 시 없음.'으로 조용히 틀린다.
  - 강화 카드에 실제로 오르는 대시 피해(+20%)가 표시되지 않는다.
  - 비용 곡선을 바꾸면 게임과 제작실 표시가 갈라진다.
  - 손으로 옮긴 줄 번호 표가 이미 틀렸다.
- **어떻게**
  1. `MinionStandbyInfusion.StatusLabel`을 `DesignerInspectorLabels.EnumLabel` 한 줄로 바꾼다. T09에서 `EnumLabel`을 런타임 파일로 분리한 뒤 그것을 쓴다.
  2. `MinionEnhance.DescribeNext`에 대시 줄을 추가한다. `:17·:23` 툴팁을 '자동 공격'·'우클릭 스킬'로 고치고 `CurrentLevel`을 지운다.
  3. `ShopRegistrySO.EnhanceCost(level)`을 만들어 `EnhanceShopNPC`와 제작실 장비 화면에서 쓴다.
  4. `ItemAuthoring`의 줄 번호 주석을 지우고, 게터와 `FlatOnlyStats`/`PercentOnlyStats`를 대조하는 에디터 검사를 하나 둔다.
- **효과**
  - 원본이 2벌 이상이던 규칙 4개가 1벌이 된다.
  - 강화 카드 설명이 실제 배율과 일치한다(현재 메인 소환수 7개 모두 해당).
  - 약 20줄이 준다.
- **작업량**: S
- **선행·주의**: T09의 `EnumLabel` 분리를 먼저 한다.
- **검증**
  - `-Suite Workshop`: 아이템·소환수·장비 화면
  - `-Suite Typography`

### B-113 · low · confirmed — 상태이상 한글 이름 switch가 InspectorName을 복제하고, 모르는 값은 조용히 '없음'으로 표시한다
- **위치**: `Assets/Scripts/SOData/Define/Skill/MinionStandbyInfusion.cs:37-50` (+ `Core/CommandData.cs:30-39`, `Core/DesignerInspectorLabels.cs:117`, `MinionDashModifier.cs:69`, `MinionFinisher.cs:75`)
- **문제(왜)**: 새 상태이상(12/04의 Exposed처럼)을 추가할 때 빠뜨리기 쉽다.
- **근거**: 지금은 switch가 enum 값 9개를 모두 다루어 오류가 없다.
- **고치는 법**: 테마 1단계를 적용한다.
- **효과**: 14줄이 줄고 이름의 원본이 enum 하나가 된다.
- **작업량**: S

### B-114 · low · confirmed — 소환수 강화 설명이 대시 배율을 빠뜨리고, 툴팁은 우클릭 스킬을 '스페이스바'라고 적는다
- **함께 보고됨**: B-115(`MAX_LEVEL=1`인데 배열 단계 구조를 쓰고, `CurrentLevel`은 미사용이며 툴팁이 낡았다. 인스펙터·제작실은 라벨이 덮어써서 기획자 화면에는 영향이 없다)
- **위치**: `Assets/Scripts/SOData/Define/Skill/MinionEnhance.cs:17·20-23·50·53·70-81` (+ `RewardProcessor.cs:135`, `MeleeDodgeController.cs:334`, `DesignerInspectorLabels.cs:361-363`)
- **문제(왜)**: 보상방 강화 카드가 실제로 오르는 대시 피해를 알려주지 않는다.
- **근거**: 메인 소환수 에셋 7개 모두 `enhanceSteps` 설명이 비어 있어 자동 문구가 쓰이고, `dashDamageMultiplier`는 1.2다.
- **고치는 법**: 테마 2단계를 적용한다. 배열을 단일 필드로 접는 일은 직렬화가 바뀌므로 필요할 때 한다.
- **효과**: 카드 설명이 실제 배율과 일치한다.
- **작업량**: S

### B-116 · low · confirmed — 강화 비용 공식 2벌과 아이템 등급 가격 기본값 사본
- **위치**: `Assets/Scripts/SOData/Define/Registry/ShopRegistrySO.cs:22·36` (+ `EnhanceShopNPC.cs:128`, 제작실 `Equipment.cs:305-306`, `ItemSO.cs:28`)
- **문제(왜)**: GameManager가 없는 제작실 화면은 레지스트리가 아닌 PRICE 기본값을 보여 줄 수 있다.
- **근거**: 지금은 값이 같다.
- **고치는 법**: 테마 3단계를 적용한다. PRICE 대체 경로는 B-168과 함께 지운다.
- **효과**: 공식 1벌, 가격 표 사본 0개가 된다.
- **작업량**: S

### B-122 · low · confirmed — 능력치가 고정치/비율 중 무엇을 읽는지에 대한 손 복사 규칙이 있고, 줄 번호 표는 이미 틀렸다
- **위치**: `Assets/Scripts/SOData/Define/Item/ItemAuthoring.cs:40-52` (+ `Entities/CharacterStat.cs:88·143`)
- **문제(왜)**: 게터를 바꾸면 제작실 경고가 조용히 틀어진다.
- **근거**: `PHYS_AMP :97`이라고 적혀 있지만 실제는 `:88`이다. [검증기 보정] '4벌'은 과장이다. 표시 단위와 증강 쪽은 다른 지식이라 실제 사본은 1벌이다.
- **고치는 법**: 테마 4단계를 적용한다.
- **효과**: 드리프트가 생기면 검사가 실패한다.
- **작업량**: M

---

## T19 월드·맵 코드 위생(이름·주석·이벤트 계약) (우선순위 19)

- **무엇을**: 전역 알림 델리게이트를 `event`로 바꾼다. 방 진입 경로를 하나의 `Enter()`로 모은다. 이름과 실제 동작이 어긋난 API의 이름을 바꾼다. 낡은 주석을 고친다. 미니맵 아이콘 이름 탐색과 함정 헬퍼의 중복을 정리한다.
- **왜**: `OnPlayerEnteredRoom = X` 한 줄이 카메라 범위, 방 진입 아이템, 현재 방 추적 구독을 한 번에 지울 수 있다. `TryGetGroundLandingPoint`는 착지점을 보정해 줄 것처럼 보이지만 bool 검사일 뿐이다. 주석이 존재하지 않는 경로를 안내한다.
- **어떻게**
  1. `RoomInstance.OnPlayerEnteredRoom`, `InventoryManager.OnMinionUpdated`, `EquipmentInventoryManager.OnEquipmentUpdated`에 `event`를 붙인다. `ViperHandBindingSmokeTest`용으로 `internal Raise…`와 `HasListeners`를 둔다. `OnMapGenerated`는 T17에서 지운다.
  2. `ForceEnter`와 `OnTriggerEnter2D`가 같은 `Enter()`를 부르게 한다.
  3. `TryGetGroundLandingPoint`를 `HasLandingSupport(pos, radius)`로 바꾼다(호출 3곳).
  4. `RoomInstance`의 아이콘 탐색에서 존재하지 않는 Boss·Spawn 이름 변형 분기를 지운다. 나머지는 이름 하나만 남긴다.
  5. `GroundItem`: 주머니가 null이면 `LogError`, 로더는 하나로, 중복 조건은 삭제한다.
  6. `TrapBombBarrel._isTriggered`를 지운다. 'Jar_Active_0' 리터럴은 임포트된 클립 이름을 확인하기 전에는 그대로 둔다.
  7. 낡은 주석 7곳을 고친다.
- **효과**
  - 전역 구독을 덮어쓰는 실수를 컴파일 단계에서 막는다.
  - 오해를 부르는 API 1개의 이름이 바로잡힌다.
  - 약 60~100줄이 삭제된다.
- **작업량**: S
- **선행·주의**: T04의 B-028(Fader 가드)과 같은 방 진입 흐름이다.
- **검증**
  - `-Suite Dungeon`
  - `-Suite World`
  - 오프라인 컴파일
  - `Tools/Necromander/Test Viper Equipment Binding`

### B-092 · low · confirmed — GroundItem에 중복 null 검사와 중복 프리팹 로더가 있고, 주머니가 없을 때도 '최대 중첩' 안내를 띄운다
- **위치**: `Assets/Scripts/World/GroundItem.cs:52-63·178·229-230`
- **문제(왜)**: 씬 구성 오류가 '가득 참'이라는 잘못된 안내에 가려진다. 로더가 둘이라 경로를 바꿀 때 하나를 빠뜨릴 수 있다.
- **근거**: 정상 씬에서는 ItemPouch가 있다.
- **고치는 법**: 테마 5단계를 적용한다.
- **효과**: 약 8줄이 줄어든다.
- **작업량**: S

### B-094 · low · confirmed — 미니맵 아이콘을 이름 문자열 변형 2~3개로 찾는다
- **위치**: `Assets/Scripts/Systems/MapGeneration/RoomInstance.cs:256-285` (+ `UI/MiniMap/UIBasedMiniMap.cs:328-329`)
- **문제(왜)**: 대소문자가 바뀌면 아이콘이 조용히 사라진다. `??`는 Unity fake-null을 무시한다.
- **근거**: [검증기 보정] 'boss'·'BossMinimapIcon'·'spawn' 같은 이름은 어디에도 없어 Boss·Spawn 분기는 이미 아무것도 찾지 못한다.
- **고치는 법**: 테마 4단계를 적용한다. `RoomTypeIcon` 컴포넌트는 아이콘이 늘어날 때 만든다.
- **효과**: 이름 기반 분기가 줄어든다.
- **작업량**: S

### B-095 · low · confirmed — 낡거나 의미 없는 주석이 현재 코드를 잘못 설명한다
- **위치**: `Assets/Scripts/Systems/MapGeneration/RoomInstance.cs:41·108·455` (+ `MapGenerator.cs:751`, `NormalRoomEvent.cs:753`, `RewardRoomEvent.cs:5·29`, `TrapSpike` 클래스 문서)
- **문제(왜)**: AGENTS.md는 '활성 주석은 현재 코드 수정에 필요한 이유만' 남기라고 한다.
- **근거**: 'MergeTilesToGlobal', '// alslaoq', 존재하지 않는 Awake, '입장 시 문을 닫고', '5초 동안 데미지'가 남아 있다.
- **고치는 법**: 지우거나 현재 동작으로 고친다.
- **효과**: 오도하는 주석 7곳이 정리된다.
- **작업량**: S

### B-099 · low · confirmed — TryGetGroundLandingPoint는 이름과 달리 착지 지점을 찾지 않고 입력 좌표를 그대로 돌려준다
- **위치**: `Assets/Scripts/Systems/MapGeneration/MapGenerator.cs:191-195` (+ `SkillCombatUtil.cs:97`, `GroundItem.cs:90`, `Assets/Editor/Combat/CombatMovementCheck.cs:566`)
- **문제(왜)**: 호출자가 보정을 믿고 후보 탐색을 생략하면 낭떠러지·벽 착지 버그가 난다(이동 OOB 이력과 같은 계열).
- **근거**: 지금 버그는 없다.
- **고치는 법**: 테마 3단계를 적용한다.
- **효과**: API가 실제 동작과 일치한다.
- **작업량**: S

### B-146 · low · plausible — 방 진입 경로가 둘로 갈라져 ForceEnter는 OnPlayerEnteredRoom을 쏘지 않는다
- **위치**: `Assets/Scripts/Systems/MapGeneration/RoomInstance.cs:295-311·318-349` (+ `MapGenerator.cs:671`, `ItemPouch.cs`)
- **문제(왜)**: 구독자가 ForceEnter 경로에서 신호를 한 프레임 늦게 받는다.
- **근거**: [검증기 보정] 다음 물리 스텝에 트리거가 이벤트를 쏘고, 중복 호출은 멱등이라 관측된 버그는 없다.
- **고치는 법**: 테마 2단계를 적용한다.
- **효과**: 진입 처리가 한 경로가 된다.
- **작업량**: S

### B-148 · low · plausible — 함정 클립 길이·타격 이벤트 탐색이 TrapSpike와 TrapBombBarrel에 복제되어 있고 중복 상태 플래그가 있다
- **위치**: `Assets/Scripts/World/Traps/TrapSpike.cs:218-244` (+ `TrapBombBarrel.cs:45-46·113-123·216-259`)
- **문제(왜)**: Aseprite 태그 이름이 바뀌면 두 파일을 함께 고쳐야 한다.
- **근거**: [검증기 보정] 'Jar_Active_0'을 상수 하나로 통일하면 폴백 시간으로 조용히 떨어질 수 있다.
- **고치는 법**: 테마 6단계를 적용한다. 헬퍼 통합은 선택이다.
- **효과**: 최대 약 40줄이 줄어든다.
- **작업량**: S

### B-157 · low · plausible — 전역·공용 알림 4개가 event가 아닌 public 델리게이트 필드라 어디서든 =로 구독자를 지울 수 있다
- **함께 보고됨**: B-070(`OnPlayerEnteredRoom`이 같은 파일의 `OnAnyRoomCleared`(event)와 다르다는 점, `DamageEventBus`의 리셋 안전망)
- **위치**: `Assets/Scripts/Systems/MapGeneration/RoomInstance.cs:102-103` (+ `InventoryManager.cs:257·261`, `EquipmentInventoryManager.cs:10`, `MapGenerator.cs:362`, `Assets/Editor/Equipment/ViperHandBindingSmokeTest.cs:39-68`)
- **문제(왜)**: `= X` 한 줄로 카메라·주머니·미니맵 구독이 함께 끊긴다.
- **근거**: 외부에서 덮어쓰는 곳은 0건이다(계약 위생 문제).
- **고치는 법**: 테마 1단계를 적용한다. `DamageEventBus` 리셋은 실제 누수 사례가 없으므로 하지 않는다.
- **효과**: 덮어쓰기와 외부 발행을 컴파일러가 막는다.
- **작업량**: S

---

## T20 매니저 결합 축소(장기) (우선순위 20)

- **무엇을**
  - 주석·필드·중복 호출처럼 사실과 다른 것을 먼저 바로잡는다.
  - 접근 경로와 쓰기 권한을 좁힌다(`GameManager.Instance`를 private set으로).
  - 큰 클래스는 partial 파일로만 나눈다(`MapGenerator.Terrain.cs`).
- **왜**
  - GameManager는 79개 파일, 264줄에서 참조되는 서비스 로케이터다.
  - 같은 인벤토리에 `GameManager.Instance.inventoryManager`와 `InventoryManager.Instance` 두 경로가 있다.
  - Singleton 주석이 실제 초기화 순서를 거꾸로 설명한다.
  - `MapGenerator`(1437줄)는 생성·NavMesh·미니맵·지형 질의·제작실 분기를 모두 맡는다.
  - 다만 두 경로가 어긋나 생긴 실제 버그는 찾지 못했다. 그래서 효과 대비 위험이 큰 대규모 분리는 미룬다.
- **어떻게**
  1. `Singleton.persistAcrossScenes`와 `DontDestroyOnLoad` 분기를 지우고 `Singleton.cs:11-12` 주석을 고친다. `GameManager.cs:242-243`의 중복 `Initialize` 호출을 지운다.
  2. `DataManager` 요약 주석을 '레지스트리 게터 + 층 로딩 때 적·이펙트 사전 준비 풀'로 고친다. `BOSS_MINION_DATA`와 빈 `Initialize`(호출 포함)를 지운다.
  3. `public static GameManager Instance { get; private set; }`(테스트는 internal setter).
  4. `MapGenerator`의 지형 질의를 `MapGenerator.Terrain.cs` partial로 옮긴다. MenuItem은 T09에서 옮긴다. `DumpMapToLog`는 에디터 전용으로 둔다.
  5. `ItemTierRules.Price`의 PRICE 대체 값을 지운다(0 반환, 또는 ShopRegistrySO 직접 로드).
  6. 쓰지 않는 `SceneNames` enum과 `LoadScene(SceneNames)`를 지운다. `GameManager.cs:182`의 BattleScene 이름 판정은 EliteTestScene·BossTestScene에서 의도를 확인하기 전에는 바꾸지 않는다.
- **효과**
  - 주석과 실제 동작이 일치하게 된다.
  - 직렬화 필드 1개, 죽은 게터 1개, 빈 메서드 1개, 중복 호출 2곳, 미사용 enum 1개가 사라진다.
  - 외부에서 싱글턴을 쓰는 경로가 막힌다.
  - MapGenerator의 파일 충돌이 줄어든다.
  - 서비스 로케이터 해체(PlayerLocator, RunFlow 분리)는 asmdef를 분리할 때 함께 판단한다.
- **작업량**: L. 1~3·5~6단계는 S다.
- **선행·주의**: T01~T19 이후에 한다. 구조를 옮기기 전후로 `asset-inventory.json`을 비교한다.
- **검증**
  - `pwsh -NoProfile -File Tools/Invoke-UnityVerification.ps1 -Suite Baseline -CompareTo <이전 asset-inventory.json>`
  - `-Suite Dungeon`
  - `-Suite Combat`
  - `-Suite Save`
  - 오프라인 컴파일

### B-084 · low · confirmed — DataManager는 '순수 데이터 제공'이라고 적혀 있지만 실제로는 적·이펙트 프리웜 풀과 리필 코루틴을 소유한다
- **위치**: `Assets/Scripts/Managers/DataManager.cs:7·26·34-37·50-210` (+ `GameManager.cs:234`)
- **문제(왜)**: 스폰 규칙을 고치려면 '데이터' 클래스를 열어야 하고, 주석이 역할을 거꾸로 설명한다.
- **근거**: `PrewarmEncounter`가 `MeleeDodgeController`까지 조회한다.
- **고치는 법**: 테마 2단계를 적용한다. 분리는 스폰 규칙을 손볼 때 한다.
- **효과**: 주석과 역할이 일치한다.
- **작업량**: S

### B-085 · low · confirmed — 싱글턴 구현이 세 갈래로 섞여 있고, Singleton<T>의 주석과 persistAcrossScenes 옵션이 현실과 맞지 않는다
- **위치**: `Assets/Scripts/Core/Singleton.cs:11-12` (+ `Camera/CameraManager.cs:29-31·82-86`, `Camera/HitStopManager.cs:23`, `GameManager.cs:242-243`, `SceneOptionManager.cs`)
- **문제(왜)**: 초기화 순서 버그가 생기면 추적하기 어렵다. VillageScene처럼 HitStopManager가 없는 씬에서는 AddComponent된 기본값이 쓰인다.
- **근거**: `persistAcrossScenes`가 1인 곳이 없다. Camera와 HitStop은 OnEnable에서 스스로 `Initialize`한다.
- **고치는 법**: 테마 1단계를 적용한다. 수동 싱글턴 22개를 통일하지는 않는다.
- **효과**: 동작 변화 없이 사실관계가 맞는다.
- **작업량**: S

### B-106 · low · confirmed — MapGenerator가 생성·지형 물리 질의·미니맵·디버그 덤프·에디터 메뉴·유틸을 모두 가진 1437줄 신 클래스다
- **함께 보고됨**: B-169(NavMesh 굽기와 제작실 분기까지 포함. [검증기 보정] 지형 질의를 쓰는 파일은 '17개'가 아니라 3개다)
- **위치**: `Assets/Scripts/Systems/MapGeneration/MapGenerator.cs:151-290` (+ `:79-112·494·546·792·935·982·1129`, `SkillCombatUtil.cs:55-154`, `GroundItem.cs:90`, `Assets/Editor/Combat/CombatMovementCheck.cs:515`)
- **문제(왜)**: 생성 로직을 고칠 때마다 이동·스킬 코드가 같은 변경 범위에 들어간다. 검사가 싱글턴을 바꿔 끼워야 한다.
- **근거**: 구체적인 버그는 없다.
- **고치는 법**: 테마 4단계를 적용한다.
- **효과**: 파일 충돌이 줄어든다.
- **작업량**: M

### B-165 · low · plausible — GameManager가 79개 파일에서 참조되는 서비스 로케이터 겸 신 객체이고, 매니저 접근 경로가 이중이다
- **위치**: `Assets/Scripts/Managers/GameManager.cs:13·27-55·78-147·435-441` (+ `InventoryManager.cs:270`, `ItemPouch.cs:45`, `EquipmentInventoryManager.cs`, `Assets/Editor/Combat/CriticalItemsCheck.cs:63·89`, `CombatMovementCheck.cs`)
- **문제(왜)**: 하위 시스템을 GameManager 없이 테스트하거나 다른 어셈블리로 분리할 수 없다. 테스트는 두 경로를 모두 바꿔 끼워야 한다.
- **근거**: [검증기 보정] 두 경로 모두 `InitializeGame` 한 곳에서 같은 순서로 채워진다. 어긋나서 생긴 버그는 찾지 못했다.
- **고치는 법**: 테마 3단계를 적용한다. 나머지 분리는 보류한다.
- **효과**: 외부에서 싱글턴을 쓰는 경로가 막힌다.
- **작업량**: S(3단계). 전체는 L.

### B-168 · low · plausible — ScriptableObject 정의가 MonoBehaviour 매니저 싱글턴을 직접 호출한다
- **위치**: `Assets/Scripts/SOData/Define/Item/ItemSO.cs:42-47` (+ `SkillSO.cs:30-32`, `AugmentTableSO.cs:216`, `MinionActionSkillSO.cs:79·172`, `BoneMasterAIPatternSO.cs:204·571`, `BoneMasterPhase2AIPatternSO.cs:240`, `RewardManager.cs:15`)
- **문제(왜)**: 가격 계산이 '씬에 GameManager가 있는가'에 따라 달라지는 숨은 분기가 있다.
- **근거**: [검증기 보정] `SkillSO`에는 이미 null 가드가 있다. 대체 값 PRICE는 지금 레지스트리 값과 같다.
- **고치는 법**: 테마 5단계를 적용한다. SkillContext 같은 재설계는 하지 않는다.
- **효과**: 가격 원본이 Shop Registry 하나가 된다.
- **작업량**: S

### B-173 · low · plausible — 씬 이름 문자열 리터럴이 33곳에 흩어져 있어, 씬 이름을 바꾸거나 시험 씬에서 돌릴 때 흐름이 조용히 갈라진다
- **위치**: `Assets/Scripts/Managers/GameManager.cs:182` (+ `ProjectVillageData.cs:57`, `WorkshopTrial.cs:149`, `GameOverManager.cs:51·57`, `UI/Menu/SceneLoader.cs:8·88`, `MainMenuManager.cs:14-18`)
- **문제(왜)**: 이름을 바꾸면 컴파일은 되는데 마을 NPC 배치, 시험 종료 판정, DATA 층 설정이 꺼진다.
- **근거**: 씬 이름을 바꿀 계획이 없어 지금 나타나는 버그는 없다.
- **고치는 법**: 테마 6단계를 적용한다. 리터럴을 상수로 모으는 것은 선택이다.
- **효과**: 쓰지 않는 enum과 오버로드가 사라진다.
- **작업량**: S

---

## 삭제 후보 요약

| 무엇 | 파일 | 대략 줄 수 | 근거 |
|---|---|---|---|
| 지도 미니맵 타일 그리기 계열 | `MapGenerator.cs:975-1065·1070`, `RoomInstance.isRevealedOnMinimap` | ~150 | B-105: Ground 타일맵이 생성 1단계에서 꺼져 아무것도 그리지 않는다 |
| 마우스 커서 매니저 4종 + SO 에셋 2 | `Managers/Mouse/*`, `SOData/Define/MouseCursorSO/*` | 143 | B-080: Army 레이어 오브젝트 0, HoverObject를 읽는 곳 0, 커서 텍스처 null |
| VillageDebugLoadout | `NPC/VillageDebugLoadout.cs` + VillageScene 오브젝트 | 197 | B-163: 부모 NPC 비활성, 제작실 시험 지급으로 대체 |
| StatusDebugKeys | `Systems/StatusDebugKeys.cs` + 프리팹 컴포넌트 | 64 | B-014: 제작실 도구막대와 기능 중복, 낡은 주석 |
| EquipmentStatusPassive 경로 | `EquipmentPassive.cs`, `EquipmentInventoryManager.cs:348-383`, `CharacterHealth.cs:317-326`, 제작실 case·경고 | ~90 | B-047: 인스턴스 0, 호출 0, 제작실이 추가 후보에서 제외 |
| DialogueTrigger | `UI/Dialogue/DialogueTrigger.cs`, `RoomInstance.PlayEntryDialogue` | ~95 | B-041: GUID 참조 0(README 갱신 필요) |
| NearestTargetFinder(조건부) | `Core/NearestTargetFinder.cs` | 94 | B-086: 후보가 플레이어 하나뿐(아군 BaseEntity 계획이 없을 때) |
| 보상 퇴역 경로 | `RewardManager.cs:117·174-177·207`, `RewardProcessor` techIndex·PickRandomItem·'None' 채움 | ~50 | B-042·B-107·B-141: 생성처 0·호출 0 |
| 인벤토리 죽은 경로 | `InventoryManager` ShatterSlot·IsShattered 조건·AddMinionOrIncreaseQuantity·Quantity·HasJobInSlots·HasMinion·GetCurrent* | ~60 | B-057·B-109·B-119 |
| 보물 시스템(기획 결정 후) | `TreasureSO`, `AddTreasure`, `GetTreasureBonus`, 제작실·굽기의 보물 처리 | ~80 | B-130: 후보 생성이 이미 Legacy로 퇴역 |
| 미사용 전투 유틸·AI 도우미 | `SkillCombatUtil` 4개, `BossAIPatternSO.StateLastHitEventTime`, BoneMaster 2개, `PickAt`, `AttachVisual` | ~100 | B-013·B-060: 선언 1건뿐 |
| 연결 규칙 쌍둥이 | `RoomConnectivity.PreviewDoorGraph·HasRequiredAccess` | ~50 | B-023: 런타임이 쓰지 않음(검사는 실제 규칙으로) |
| 생성 쪽 죽은 API | `OnMapGenerated`, `PrepareSpawnCells`, `GetRandomPrefab`, 빈 UnityEvent 4 | ~40 | B-098: 구독·호출 0 |
| `_myTiles` 지연 경로 | `RoomInstance.cs:520-565` | ~45 | B-103: 에디터 검사만 사용(나머지는 #if) |
| DamageInfo 은퇴 필드 | `DamageData.cs` isRedirected·isRanged·bypassGuard, `DamageCategory.Parry`(isRedirected·isRanged는 Phase 3 wave 2에서 삭제, bypassGuard·Parry는 L4 유지) | ~20 + 호출부 | B-087: 항상 false |
| InteractionPrompt | `IInteractable` + 구현 9 | ~30 | B-082: 런타임에서 읽는 곳 0 |
| 매니저 죽은 공개 API | SoundManager·GameManager·UIPopUpManager·NPC | ~40 | B-061·B-077 |
| 미사용 게터·필드 | B-058 목록 | ~25 | 선언 1회뿐 |
| 기타 | `SkillSO.ExecuteSkill`, `Layers.EnemyFlying`, `BuffCondition/Trigger`, EliteRoomEvent 풀 중복, SaveData 필드 2, 입력 액션 5 + OnPouch, SceneNames enum, StatusLabel switch, URP 두 번째 렌더러 | ~110 | B-043·B-048·B-045·B-072·B-075·B-052·B-173·B-113·B-021 |

합계는 약 1,500~1,650줄이다(보물·NearestTargetFinder·VillageDebugLoadout 포함).
