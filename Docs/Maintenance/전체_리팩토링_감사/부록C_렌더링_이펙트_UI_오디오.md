# 부록 C — 렌더링·셰이더·이펙트·UI·오디오 감사 결과

작성 2026-12-05 · 대상 Unity 6000.0.59f2 · 범위 `Assets/Scripts/Rendering`, `Assets/Scripts/Effect`, `Assets/Scripts/UI`, `Assets/Scripts/Audio`, 관련 셰이더(`Assets/Shaders`, `Assets/Resources/WorldAtmosphere`, `Assets/Resources/UI`)와 프리팹·에셋. 루트 `Legacy/`는 읽지 않았다. 코드는 수정하지 않았다.

이 문서는 반박 검증(1차 코드 반박)을 통과한 발견 155개를 **고칠 단위(테마)**로 묶었다. 각 테마에 무엇을 왜 고치고 어떤 효과가 나는지, 어떻게 검증하는지를 적었다. 각 발견은 해당 테마 절에 심각도 순으로 실었다.

## 1. 집계

### 1.1 입력 발견 155개

| 심각도 | 확인(confirmed) | 개연(plausible) | 미검증(unverified) | 계 |
|---|---:|---:|---:|---:|
| critical | 0 | 0 | 0 | 0 |
| high | 0 | 0 | 0 | 0 |
| medium | 17 | 6 | 0 | 23 |
| low | 75 | 57 | 0 | 132 |
| 계 | 92 | 63 | 0 | 155 |

- **확인**은 검증기가 코드·에셋을 직접 확인한 것이고, **개연**은 코드상으로는 맞지만 실제 발생은 확인하지 못한 것이다. 검증기가 주장 일부를 반박한 경우 항목에 "주장 일부 반박"이라고 적고 반박된 내용을 뺐다.
- 이 영역에는 critical·high가 **없다**. 2차 검증(현재 콘텐츠 도달성)은 critical·high에만 적용되므로 이 영역 항목에는 적용되지 않았다. 3절의 '핵심 위험'은 medium 가운데서 골랐다.
- 의미가 같은 발견 **39개**를 대표 항목에 합쳐 **대표 항목 116개**(medium 20, low 96)가 되었다. 합친 ID는 대표 항목의 "함께 보고됨"에 적었다.

### 1.2 전제 확인: 도메인 리로드가 켜져 있다

`ProjectSettings/EditorSettings.asset`이 `m_EnterPlayModeOptionsEnabled: 1`, `m_EnterPlayModeOptions: 0`이다. 0(None)이면 플레이할 때마다 도메인과 씬을 다시 로드한다. 따라서 "도메인 리로드를 끈 상태에서 정적 캐시나 Instance가 지난 세션 값을 쥐고 있다"는 주장(C-038·C-069·C-134·C-149·C-150의 일부)은 **현재 설정에서는 재현되지 않는다**. 이 항목들은 버그가 아니라 규약 정리로 다룬다(테마 11).

## 2. 테마 요약

| 순위 | 테마 | 최고 심각도 | 대표 항목(함께 보고됨 포함) | 작업량 | 주 검증 |
|---:|---|---|---|---|---|
| 1 | 씬 전환 실패 출구와 새 게임 확인 | medium | C-002(+019), C-011, C-023, C-103 | M | Scene Transition Check, Dungeon, Save |
| 2 | 전투 HUD 표시를 실제 판정과 일치 | medium | C-001(+043), C-008, C-009, C-010, C-053 | S | Combat, Presentation, UIResolution |
| 3 | 플레이어 적중음·연출 소리 단일 경로 | medium | C-015(+006), C-016, C-086(+117), C-090, C-082, C-083 | M | Workshop, CombatPolish, ProjectContent |
| 4 | 미니맵 아이콘·갱신·순간이동 | medium | C-004, C-021, C-055, C-136(+153), C-141 | M | Performance, Dungeon |
| 5 | 배포판 경계 | medium | C-003(+039), C-007(+005), C-050, C-060, C-095 | M | RenderBudget, Baseline |
| 6 | 피격 연출 정확성 | medium | C-013, C-014, C-080, C-088, C-118 | M | CombatPolish, ArtDirection |
| 7 | 대화·팝업 수명 규칙 | medium | C-020, C-066(+027,121), C-057, C-122, C-140, C-142(+143) | S | Presentation, Workshop |
| 8 | 셰이더를 논리 픽셀 기준으로 | medium | C-017(+110), C-091, C-092, C-098 | M | ArtDirection, UIResolution |
| 9 | 툴팁·키워드 단일화 | medium | C-012(+085,137,154), C-071(+067,075), C-123(+129), C-065, C-068, C-119 | M | Typography, UIResolution |
| 10 | 연출 파이프라인 지뢰 제거 | low | C-079, C-113, C-114(+128), C-115, C-116 | S | CombatPolish, Combat |
| 11 | Unity null·정적 상태 규약 | medium | C-022, C-038(+069,134), C-040(+120), C-148, C-149, C-150(+127) | M | 오프라인 컴파일, Workshop, Baseline |
| 12 | 렌더링 성능(측정 먼저) | medium | C-018, C-101(+102,107), C-109(+099) | L | RenderBudget, Performance |
| 13 | 렌더 리그 견고성·책임 분리 | low | C-093(+097), C-094, C-096, C-100(+124,145,147), C-104, C-105, C-106, C-108 | M | Typography, UIResolution, World |
| 14 | 이펙트 상시 비용 | low | C-073, C-089, C-112, C-130 | M | Performance, CombatPolish |
| 15 | 현지화 범위 결정 | low | C-054(+144), C-074, C-126(+151), C-152 | M | Typography |
| 16 | 연출 잔재·중복 정리 | low | C-087(+028), C-029(+035), C-076, C-077, C-078, C-081, C-084, C-111 | M | Workshop, CombatPolish |
| 17 | HUD 잔재 정리 | low | C-037, C-044, C-045, C-046, C-052, C-056, C-138 | S | UIResolution, Presentation |
| 18 | 보상·소환수 선택·상태이상 UI 잔재 | low | C-047, C-048, C-049, C-051(+026), C-059(+036), C-133, C-139 | S | Presentation, CombatPolish |
| 19 | UI 스킨·모션·텍스트 컴포넌트 정리 | low | C-031, C-058, C-061, C-070(+062), C-125, C-131(+146), C-132, C-135 | M | Workshop, UIResolution |
| 20 | SceneLoader·Fader 잔재 정리 | low | C-063(+024,032), C-025, C-034, C-064, C-155 | M | Scene Transition Check, RenderBudget |
| 21 | 주석·이름 정리 | low | C-030, C-033, C-041, C-042, C-072 | S | 오프라인 컴파일, Baseline |

모든 테마에 공통으로 다음을 먼저 확인한다(사용자 검증 주기 결정 2026-11-27): 단계마다 오프라인 컴파일(`dotnet build Assembly-CSharp-Editor.csproj`)과 빠른 스위트 1개, 무거운 Windows 빌드 스위트(RenderBudget 등)는 단계 묶음마다 한 번. DATA를 건드리는 테마(3·16)는 `-Suite ProjectContent`를 함께 돌린다.

## 3. 핵심 위험 15개 (위치 재확인)

이 영역에는 critical·high가 없어 medium 가운데 플레이어 손해와 데이터 손실이 큰 순서로 골랐다. 위치는 이번에 파일을 다시 열어 확인했다(줄이 바뀐 것은 고쳐 적었다).

| ID | 위치(재확인) | 요지 |
|---|---|---|
| C-002 | `Assets/Scripts/UI/Menu/SceneLoader.cs:284-291`, `:295` (해제는 `:312-313`에만) | 씬 준비 실패 시 `_isLoading`이 풀리지 않아 하드락 |
| C-011 | `Assets/Scripts/UI/Menu/MainMenuManager.cs:95` → `Assets/Scripts/Systems/SaveLoad/SaveSystem.cs:76-77` | '새 게임' 한 번에 세이브와 .bak 삭제, 확인 없음 |
| C-001 | `Assets/Scripts/UI/State/PlayerStateUI.cs:466-476` ↔ `Assets/Scripts/Player/PlayerSkillController.cs:193`, `:244-261` | 스왑 게이지 '터뜨리기' 예고가 실제 대상과 다른 적을 봄 |
| C-015 | `Assets/Scripts/Audio/PlayerCombatSoundController.cs:43`, `:100` + `Assets/Scripts/Effect/PolishFeedback.cs:216`, `:228`, `:236` | 적중음 최대 3겹 |
| C-016 | `Assets/Resources/FeedbackCatalog.asset:167`(cue 2), `:209`(sound), `:213`(clips []) | 콤보 막타가 플레이어 피격음 재생 |
| C-004 | `Assets/Scripts/UI/MiniMap/UIBasedMiniMap.cs:327-328`(원 보고 :328) | tr-TR에서 엘리트·증강 방 아이콘 소실 |
| C-008 | `Assets/Scripts/UI/SkillExplain/SkillExplainUI.cs:102`(유일한 RefreshUI), `:159-165` | 열린 설명창이 교대 후에도 옛 정보 |
| C-009 | `Assets/Scripts/UI/Skin/UIPunch.cs:16-20`, `Assets/Scripts/UI/State/PlayerStateUI.cs:508` | 쿨타임 끝마다 활성/대기 칸 크기 리셋 |
| C-010 | `Assets/Scripts/UI/Skin/UIBarMotion.cs:113-123`, `PlayerStateUI.cs:319-322` | 보호막 때문에 거짓 피격·회복 번쩍임 |
| C-003 | `Assets/Scripts/Rendering/PixelArtUpscaleRig.cs:32`, `Assets/Scripts/UI/LightingDebugPanel.cs:29` | 출시판에서 F8 조명 개발 패널이 열리고 공격 입력을 먹음 |
| C-007 | `Assets/Resources/WorkshopCatalog.asset:20-30` | 제작실 전용 TTF 5개(약 22MB)가 모든 배포판에 실림 |
| C-020 | `Assets/Scripts/UI/Dialogue/DialogueUI.cs:685-688` → Finish `:600-623`, `Assets/Scripts/NPC/NPCBase.cs:36-37` | 씬 해제 중 NPC 상호작용 실행 |
| C-023 | `Assets/Scripts/UI/Tool/Fader.cs:275` | 암전 콜백 예외 시 검은 커튼·입력 잠김 |
| C-014 | `Assets/Scripts/Effect/PlayerFeedback.cs:38` | 유도탄 피격 방향 표시가 반대 |
| C-017 | `Assets/Resources/UI/CombatTextInk.shader:47`, `Assets/Resources/WorldAtmosphere/WorldAtmosphere.shader:135`, `Assets/Shaders/Feedback/PixelDitherUI.shader:56-59` | 해상도마다 그림자·블룸·디더 모양이 다름 |

## 4. 테마별 상세

---

### 테마 1 — 씬 전환 실패 출구와 새 게임 확인 (우선순위 1)

- **무엇**: `SceneLoader.FinishWhenReady`의 실패 분기가 로딩 상태를 되돌리고 타이틀 복귀 경로를 주게 한다. `Fader` 암전 콜백 예외를 잡는다. '새 게임'은 세이브가 있으면 확인을 거친다. 층 가림 중 카메라 마스크 저장에 가드를 둔다.
- **왜**: 방 앵커 오류 같은 콘텐츠 결함 하나가 버튼 없는 검은 화면과 모든 씬 이동 거부(하드락)로 이어진다. 제작실 시험에서도 F6 복귀가 막혀 미저장 편집을 잃는다. 문 이동 중 NRE 하나가 검은 커튼과 입력 잠김으로 커진다. 오클릭 한 번에 런 세이브와 백업이 함께 사라진다.
- **어떻게**:
  1. `SceneLoader`에 실패 처리 하나(`Fail(reason)`)를 둔다. `_isLoading = _loadingScene = false`로 되돌리고, 실패 문구와 함께 [타이틀로]를 보이거나 몇 초 뒤 `Load("StartScene")`을 부른다(시험 중이면 `WorkshopTrial.Open()`). `:284-291`, `:295`, 그리고 대기 루프의 '진행률 N초 정지' 감시가 모두 이것을 부른다.
  2. `Fader.cs:275`를 try/catch + `Debug.LogException`으로 감싼다. 호출부가 없는 `waitUntil` 매개변수는 지운다.
  3. `MainMenuManager.OnNewGameButtonClicked`는 `SaveSystem.SaveExists()`가 참이면 기존 `UIPopUpManager` 확인 창을 거친 뒤 실행한다.
  4. `PixelArtUpscaleRig.BeginCamera`는 `coveredCamera != camera`일 때만 `previousMask`를 저장한다.
- **효과**: 하드락 경로 3개(`:291` 실패 분기, `:295` 관리자 소실, 초기화 예외로 인한 무한 대기)와 소프트락 경로 1개(암전 콜백 예외)를 없앤다. 오클릭 데이터 손실 경로 1개를 없앤다. 영구 검은 화면 경로 1개를 차단한다. 변경 규모는 약 30줄이다.
- **작업량**: M
- **선행·주의**: 테마 20(SceneLoader 잔재)보다 먼저 한다. 실패 문구가 `loadingText`를 쓰므로 테마 20에서 `loadingText`를 지우지 않는다.
- **검증**: `Tools > Loading > Run Scene Transition Check`, `-Suite Dungeon`(정상 생성 회귀), `-Suite Save`(새 게임·이어하기). 수동 확인: 방 프리팹 앵커를 일부러 깬 복사본으로 제작실 시험을 돌려 타이틀(또는 제작실) 복귀를 확인한다. 세이브가 있는 상태에서 '새 게임'을 누르면 확인 창이 떠야 한다.

#### C-002 · 씬 준비 실패 시 로딩 화면이 영구히 남고 IsLoading이 true로 굳는다
- **심각도·검증**: medium · 확인
- **함께 보고됨**: C-019(medium · 개연, 초기화 예외 시 메시지 없는 무한 대기)
- **위치**: `Assets/Scripts/UI/Menu/SceneLoader.cs:284-291`, `:295`(해제는 `:311-313`에만). 관련: `Assets/Scripts/Managers/GameManager.cs:272-276`, `Assets/Scripts/Systems/MapGeneration/MapGenerator.cs:1178-1182`·`:1239-1243`, `Assets/Scripts/World/Workshop/Runtime/WorkshopTrial.cs:74-75`
- **문제(왜)**: 방 배치 15회 실패나 문 연결 실패가 `InitializationError`가 되면 실패 분기는 `yield break`만 하고 `_isLoading`·`_loadingScene`을 되돌리지 않는다. 이후 `BeginLoad`(`:92`)와 `WorkshopTrial.Open`이 모두 거부되어 탈출 경로가 없다. 다음 층 체크포인트는 이미 써진 상태다. C-019: `GameManager.Start`(`:253-341`)에는 try/catch가 없다. 그래서 `InitializationError`를 세우지 않는 예외가 나면 문구도 없이 로딩 화면이 입력을 막은 채 끝없이 기다린다.
- **근거**: `yield break; // 실패를 성공처럼 취급해 미완성 씬을 드러내지 않는다.`(`:291`), `if (manager == null) yield break;`(`:295`)
- **고치는 법**: 테마 1의 1단계. 시드가 무작위이므로 [다시 시도]로 같은 씬을 다시 로드하는 선택지도 줄 수 있다.
- **효과**: 생성 실패로 인한 하드락 0건. 시험 중 실패해도 제작실로 돌아온다.
- **작업량**: M

#### C-011 · '새 게임' 한 번 클릭으로 확인 없이 세이브와 백업이 모두 지워진다
- **심각도·검증**: medium · 확인(주장 일부 반박: "씬 로드가 거절돼 세이브만 지워진다" 갈래는 두 씬 이름이 빌드 목록에 있어 성립하지 않는다)
- **위치**: `Assets/Scripts/UI/Menu/MainMenuManager.cs:95`(버튼 연결 `:85-86`) → `Assets/Scripts/Systems/SaveLoad/SaveSystem.cs:76-77`
- **문제(왜)**: 이어하기 세이브가 있어도 '새 게임'을 잘못 한 번 누르면 진행 중인 런과 `.bak`이 함께 영구 삭제된다. StartScene의 버튼에는 확인 창이 연결돼 있지 않다.
- **근거**: `if (!SaveSystem.DeleteSave()) return;` → `File.Delete(path + ".bak"); File.Delete(path);`
- **고치는 법**: `SaveSystem.SaveExists()`가 참이면 기존 `UIPopUpManager` 확인 창을 거친 뒤에만 본문을 실행한다. 삭제 시점을 늦출 필요는 없다.
- **효과**: 오클릭 한 번으로 세이브와 백업을 잃는 경로가 사라진다.
- **작업량**: S

#### C-023 · Fader 암전 콜백에 예외 처리가 없어 실패하면 화면이 검은 채 입력이 잠긴다
- **심각도·검증**: medium · 개연(주장 일부 반박: `waitUntil` 무한 대기 갈래는 호출부가 0건이라 해당 없음)
- **위치**: `Assets/Scripts/UI/Tool/Fader.cs:275`(관련 `:281`, `:291-293`, `:378`). 관련: `Assets/Scripts/Systems/MapGeneration/DoorController.cs:87-88`, `Assets/Scripts/UI/MiniMap/UIBasedMiniMap.cs:838`
- **문제(왜)**: 코루틴 안에서 예외가 나면 그 코루틴만 멈춘다. 그러면 `_running`이 남아 DDOL 커튼이 검은 채 레이캐스트를 막고, `DoorController`의 `ReleasePlayer`(`SetInputBlocked(false)`)는 불리지 않는다. 미니맵·방 진입 코드 어디서든 NRE 하나가 ESC → 메인 메뉴로 나가야만 풀리는 소프트락이 된다.
- **근거**: `onBlackoutCallback?.Invoke();` 뒤의 정리(`_running = null; ... onCompleteCallback?.Invoke();`)가 코루틴 끝에만 있다.
- **고치는 법**: `:275`만 `try { ... } catch (System.Exception e) { Debug.LogException(e); }`로 감싼다. 쓰는 곳이 없는 `waitUntil`은 매개변수째 지운다.
- **효과**: 문 이동·지도 이동 중 예외가 나도 로그만 남고 페이드인과 입력 복구가 이어진다.
- **작업량**: S

#### C-103 · 층 가림 중 cullingMask 0 처리에서 EndCamera가 빠지면 원래 마스크를 영구히 잃는다
- **심각도·검증**: low · 개연(URP는 begin/end를 짝으로 호출하며 재현되지 않았다)
- **위치**: `Assets/Scripts/Rendering/PixelArtUpscaleRig.cs:65-79`(저장 `:70`, 복원 `:77`)
- **문제(왜)**: `BeginCamera` 뒤에 `EndCamera`가 한 번이라도 오지 않으면, 다음 `BeginCamera`가 이미 0인 마스크를 `previousMask`로 저장한다. 그 뒤 `EndCamera`가 0으로 '복원'해 월드 카메라가 영구히 아무것도 그리지 않는다.
- **근거**: `coveredCamera = camera; previousMask = camera.cullingMask; camera.cullingMask = 0;`
- **고치는 법**: `if (coveredCamera != camera) previousMask = camera.cullingMask;`
- **효과**: 드문 렌더 예외 하나가 영구 검은 화면이 되는 경로를 1줄로 차단한다.
- **작업량**: S

---

### 테마 2 — 전투 HUD 표시를 실제 판정과 일치 (우선순위 2)

- **무엇**: 스왑 게이지의 '터뜨리기' 예고를 실제 진입 일격 대상 선택 함수로 판정한다. 열린 설명창이 교대·진화에 다시 그린다. `UIPunch` 기준 스케일, `UIBarMotion` 눈금 변화, 버프 이름을 바로잡는다.
- **왜**: 26/12/04 피드백으로 적 아이콘 강조 대신 넣은 **유일한** 터짐 예고가 실제와 다른 적을 본다. 플레이어는 이 신호를 믿고 8초(DATA `summons.json`) 교대 쿨타임을 쓴다. 나머지 넷도 전투 중 HUD가 틀린 상태를 보여 준다.
- **어떻게**:
  1. `PlayerSkillController.FindEntryStrikeTarget`(`:244-261`)의 우선순위를 '가득 찬 적 > 터뜨릴 수 있는 적 > 가장 가까운 적'으로 바꾼다(`CanBurstFull` 비교 한 줄). `PlayerStateUI.FullBurstReady`는 `dodge.CanCastSummonEntryStrike(incoming) && PlayerSkillController.CanBurstFull(_skillCtrl.FindEntryStrikeTarget(incoming), incoming)`로 바꾸고 HUD 쪽 탐색 루프를 지운다.
  2. `SkillExplainUI`가 열려 있는 동안 `PlayerSkillController.Swapped`와 `InventoryManager.OnMinionUpdated`를 구독해 `RefreshUI`를 부른다. `OnPanelClosed`·`OnDisable`에서 해제한다. 대기 칸은 `PlayerSkillController.StandbySummon`을 쓴다.
  3. `UIPunch.Play`에 `if (_time < 0f) _baseScale = _target.localScale;`를 넣는다.
  4. `UIBarMotion`에 `Rescale(float ratio)`를 추가하고, `PlayerStateUI.RefreshBars`가 분모(denom)가 바뀔 때 호출한다.
  5. 버프 이름은 `passive.label`을 우선한다.
- **효과**: HUD 오표시 버그 5종(+C-043)이 사라진다. `PlayerStateUI`에서 중복 탐색 루프 약 10줄과 장비 타입 분기 2개가 빠진다.
- **작업량**: S
- **선행·주의**: 1단계는 `Assets/Scripts/Player`의 대상 선택 순서를 바꾼다. 같은 거리에서 '가득 찬 적'을 우선하는 동작 변화이므로 `-Suite Combat`로 교대 진입 일격 회귀를 확인한다.
- **검증**: `-Suite Combat`(교대·진입 일격·반응), `-Suite Presentation`(마을 플레이어 입력), `-Suite UIResolution`(슬롯 크기). 제작실 소환수 화면 F6 시험에서 출혈 10스택 원거리 적과 취약 1스택 근거리 적을 함께 놓고 게이지와 실제 터짐을 비교한다. 보호막을 주는 아이템(`ItemPouch`)을 쓴 뒤 HP바 연출을 본다.

#### C-001 · 스왑 게이지의 '터뜨리기 [Space]' 예고가 실제 진입 일격의 대상 선택·반경·발동 조건과 따로 계산된다
- **심각도·검증**: medium · 확인
- **함께 보고됨**: C-043(low · 확인, 죽어 가는 적을 거르지 않음)
- **위치**: `Assets/Scripts/UI/State/PlayerStateUI.cs:466-476`. 관련: `Assets/Scripts/Player/PlayerSkillController.cs:193`(대상 결정), `:244-261`(`FindEntryStrikeTarget`), `Assets/Scripts/Player/MeleeDodgeController.cs:320-323`(`CanCastSummonEntryStrike`), `Assets/Scripts/Entities/CharacterStatus.cs:101`·`:110-113`
- **문제(왜)**: HUD는 스왑 범위 안에 `CanBurstFull`인 적이 **하나라도** 있으면 켜진다. 실제 교대는 `CanCastSummonEntryStrike`를 통과한 뒤 '터뜨릴 수 있는(`CanBurst`, 1스택 이상) 가장 가까운 적'을 친다. 예를 들어 2유닛 거리에 취약 1스택 적 A가 있고 5.5유닛 거리에 출혈 10스택 적 B가 있으면, HUD는 B를 보고 빛나지만 실제로는 A를 친다. B는 A에서 2.5 반경 밖이라 아무것도 터지지 않는다. 진입 일격 배율이 0인 소환수, 숨은(무적) 본마스터, 진입 일격만으로 죽을 저체력 적에게도 켜진다. C-043: HUD 루프는 `IsDead`를 거르지 않아 사망 연출 중인 적에게도 켜진다(실제 선택 `:252-253`은 거른다).
- **근거**: `foreach (var enemy in CharacterStatus.ActiveEnemies) if (enemy != null && (...).sqrMagnitude <= sqr && PlayerSkillController.CanBurstFull(enemy, incoming)) return true;`
- **고치는 법**: 테마 2의 1단계. 반경 안 이웃 적은 예고에서 빠지지만 과소 표시이므로 플레이어가 손해를 보지는 않는다.
- **효과**: '터뜨리기' 표시와 실제 터짐이 같은 함수로 결정된다. 중복 루프 약 10줄을 지운다.
- **작업량**: S

#### C-008 · 스킬 설명창이 열린 채 교대·진화·장비 변경이 일어나도 내용을 다시 그리지 않는다
- **심각도·검증**: medium · 확인
- **위치**: `Assets/Scripts/UI/SkillExplain/SkillExplainUI.cs:102`(유일한 `RefreshUI`), `:159-165`(Update는 스탯만), `:183-184`·`:291`(소환수 출처 둘)
- **문제(왜)**: 창은 Overlay라 전투 중에도 열리고 Space 교대를 막지 않는다(`PlayerController.Input.cs:75-79`). 열린 채 교대·진화·장비 교체를 하면 이전 활성 소환수의 스킬·대기 설명이 남는다. 출처가 `inventory.MainSummon`과 `skillController.MainSummon` 둘이라 교대 프레임에 한 창 안에서 서로 다른 소환수를 보일 수 있다.
- **근거**: `else if (Time.unscaledTime >= _nextStatsRefresh) RefreshPlayerStats();`만 주기 갱신한다.
- **고치는 법**: 테마 2의 2단계. 장비 변경 이벤트가 있으면 같이 구독한다. `:184`의 `1 - ActiveSummonSlot`을 지운다.
- **효과**: 교대·진화·장착 직후 설명이 실제 상태를 보여 준다. 새 헬퍼 없이 기존 `StandbySummon`을 쓴다.
- **작업량**: S

#### C-009 · 스킬 준비 완료 '툭 튀기'가 활성(1.15)/대기(0.9) 소환수 칸 크기를 1.0으로 되돌린다
- **심각도·검증**: medium · 확인
- **위치**: `Assets/Scripts/UI/Skin/UIPunch.cs:16-20`(Bind), `:34`, `:41`. 관련: `Assets/Scripts/UI/State/PlayerStateUI.cs:508`, `Assets/Prefabs/UI/Player State/PlayerStateUI.prefab`(punchTarget = 두 SlotRoot)
- **문제(왜)**: OnEnable 때 기준 스케일 1이 기억되고, 그 뒤 `RefreshSkillIcons`가 칸을 1.15/0.9로 바꾼다. 우클릭 스킬 쿨타임이 끝날 때마다 두 칸 모두 1.0으로 돌아가, 다음 교대 이벤트까지 '어느 소환수가 활성인지' 보여 주는 크기 차이가 사라진다.
- **근거**: `if (_target == target || target == null) return; _target = target; _baseScale = target.localScale;`(처음 한 번만)
- **고치는 법**: `UIPunch.Play`에서 재생 중이 아닐 때 기준을 다시 잡는다(1줄).
- **효과**: 쿨타임마다 생기던 HUD 크기 오류가 사라진다. 같은 `UIPunch`를 쓰는 `UIBarMotion`도 안전해진다.
- **작업량**: S

#### C-010 · 체력바 연출이 보호막 때문에 생긴 비율 변화를 피격/회복으로 오인한다
- **심각도·검증**: medium · 확인
- **위치**: `Assets/Scripts/UI/Skin/UIBarMotion.cs:113-123`. 관련: `Assets/Scripts/UI/State/PlayerStateUI.cs:319-322`
- **문제(왜)**: 분모가 `max(MaxHP, CurHP + shield)`다. 체력이 거의 가득일 때 보호막이 생기면 HP는 그대로인데 빨간 바 비율이 줄어 피격 번쩍임·튀기·피해 잔상이 뜬다. 보호막이 흡수되거나 만료되면 초록 회복 번쩍임이 뜬다. 맞은 순간에 회복 신호를 주는 셈이다. 보호막은 `ItemPouch` 등에서 실제로 생긴다.
- **근거**: `if (v < _last - 0.0005f) { ... Flash(m.hitFlashColor ...); Punch(...); } else if (v > _last + 0.0005f) { if (on) Flash(m.healFlashColor, ...); }`
- **고치는 법**: 테마 2의 4단계(`_last`·`_trail`에 `oldDenom/newDenom`을 곱한다). '보호막 상태가 바뀐 프레임 건너뛰기'로는 부족하다. 흡수 중에는 `shieldSprite.enabled`가 그대로이고, hp+shield가 MaxHP보다 크면 fill이 1로 고정돼 감지하지 못한다.
- **효과**: 보호막 획득·흡수·만료 때의 거짓 피격/회복 연출이 사라진다.
- **작업량**: S

#### C-053 · HUD가 장비 패시브 구체 타입으로 분기해 이름을 하드코딩한다
- **심각도·검증**: low · 확인
- **위치**: `Assets/Scripts/UI/State/PlayerStateUI.cs:446-447`
- **문제(왜)**: 반응 규칙(AGENTS.md)상 UI는 공통 이벤트와 데이터만 읽어야 한다. 그런데 DATA의 label('교대 템포 강화')이 무시되고 HUD에는 '교대 템포'가 뜬다. 패시브 타입을 새로 만들 때마다 HUD를 고쳐야 한다.
- **근거**: `string name = passive is EquipmentSwapTempoPassive ? "교대 템포" : passive is EquipmentReactionChasePassive ? "반응 추격" : ...`
- **고치는 법**: `string name = !string.IsNullOrEmpty(passive.label) ? passive.label : "버프";`(일곱 패시브 모두 label이 이미 채워져 있다)
- **효과**: HUD에서 장비 타입 의존 2개가 빠지고 제작실에서 고친 label이 반영된다.
- **작업량**: S

---

### 테마 3 — 플레이어 적중음·연출 소리 단일 경로 (우선순위 3)

- **무엇**: `PlayerCombatSoundController`의 적 적중음 경로를 지운다. `ComboFinish` 레시피 소리를 바꾼다. `FeedbackRecipe`의 옛 단일 클립 경로를 `SoundClipGroup` 묶음으로 옮긴 뒤 지운다. 소리 난수를 판정 난수와 분리하고, 데이터 주입과 재생 계측을 한 경로로 모은다.
- **왜**: 평타 한 대에 같은 계열 소리 3개가 겹친다. 소환수 마무리·대시도 3겹이다(코드 주석 '세 겹으로 쌓지 않는다'와 모순). 겹친 소리가 프레임당 6개 한도와 같은 클립 동시 재생 한도를 소모해 `EnemyDeath` 같은 중요한 신호가 잘린다. 콤보 막타는 플레이어 피격음을 낸다. 볼륨을 정하는 곳이 두 곳이고 규칙도 다르다. 플레이어 소리는 제작실 재생 기록에 남지 않는다.
- **어떻게**:
  1. `PlayerCombatSoundController`의 `OnDamageReceived`(구독 `:43`·`:54`, 본문 `:86-101`, `lastAreaSound`)를 지운다. `hitClips`(Enemy_Hit_1~4)를 cue 79 `ImpactSound`의 `audio.clips`로 옮긴다.
  2. cue 4 `MaterialHit`의 legacy `sound`를 비우거나 `PolishFeedback.cs:228`에 `playSound: info.minionSource == null`을 붙인다. `MinionSkillCaster.PlayHitSound`는 DashAttack 갈래에서 소리를 내지 않는다. 그래서 `:236`의 조건을 'PlayHitSound가 실제로 소리를 냈는가'(bool 반환)로 바꿔야 소환수 대시 적중이 무음이 되지 않는다.
  3. cue 2 `ComboFinish`의 sound 칸을 비우거나 막타 전용 클립으로 바꾼다(데이터 한 칸).
  4. cue 2·4·79의 legacy sound를 `audio`로 옮긴 뒤 `FeedbackRecipe.sound/volume/pitchVariation`, `nextSound[]`, `PolishFeedback.cs:79-84`, `FeedbackSetup.cs:169`를 지운다. `WorkshopSoundCheck`의 단일 클립 케이스도 함께 정리한다. 강도(intensity)는 시각 전용으로 정한다.
  5. `PlayerAttackSoundData:45`·`:62`의 `Random.Range`를 `PolishFeedback.VisualRange`(System.Random)로 바꾼다. `PickAt`을 지우고 툴팁을 고친다.
  6. `Player Melee.prefab`의 `soundData`에 에셋을 직접 연결한다. `SetSoundData`와 `GameManager.playerAttackSoundData`를 지우고 `UISoundController.SetReady()`를 HUD 분기 밖으로 옮긴다.
  7. `SoundManager.PlaySFXWithPitch`에 `static event Action<AudioClip,float,int> Played` 하나를 두고 `SoundLog`는 그것만 구독한다.
- **효과**: 적중당 재생이 2~3개에서 1개(+무기 강화 1단계 이상이면 재질음)로 준다. 피격음 오인이 없어진다. 소리 경로가 4갈래에서 2갈래(`SoundClipGroup` → `SoundManager`)로 준다. 직렬화 필드 3개와 약 40줄을 지운다. SoundLog 구독이 3개에서 1개로 준다.
- **작업량**: M
- **선행·주의**: 카탈로그 값은 DATA로 덮일 수 있으니 DATA 쪽에서 편집하고 `Tools > DATA 굽기`로 반영한다(C-016은 DATA 덮어쓰기가 없음을 확인했다). 테마 16(연출 잔재)보다 먼저 하면 카탈로그 충돌이 적다.
- **검증**: `-Suite Workshop`(WorkshopSoundCheck 갱신 포함), `-Suite CombatPolish`(적 피격·혼전), `-Suite ProjectContent`(DATA 굽기). 제작실 사운드 화면의 재생 기록 열이나 F7 › 소리 탭에서 평타 1회당 기록이 1줄인지 확인한다.

#### C-015 · 적 타격음이 최대 세 겹으로 겹친다
- **심각도·검증**: medium · 확인(MISS·무적 시 소리 갈래는 효과로 인정되지 않아 기대 효과에서 뺐다)
- **함께 보고됨**: C-006(medium · 확인, 같은 클립을 두 파이프라인에서 재생하고 SoundLog 밖)
- **위치**: `Assets/Scripts/Audio/PlayerCombatSoundController.cs:43`(구독), `:100`(재생). 관련: `Assets/Scripts/Effect/PolishFeedback.cs:216`, `:228`, `:236`, `Assets/Resources/FeedbackCatalog.asset`(cue 4·79), `Assets/SOData/Sound/PlayerAttackSoundData.asset`, `Assets/Scripts/Player/MeleeCombatController.cs:222`, `Assets/Scripts/Player/MeleeDodgeController.cs:338`
- **문제(왜)**: 평타가 적중하면 hitClips(0.3), `MaterialHit`(cue 4, Enemy_Hit_2, tier 1+, playSound 가드 없음), `ImpactSound`(cue 79)이 함께 난다. 소환수 마무리와 대시는 attacker가 플레이어라 `IsPlayerOrOwned`를 통과한다. 그래서 소환수 자기 적중음 + `MaterialHit` + hitClips로 또 3겹이 된다. C-006: `PlaySFX` 직접 경로라 `SoundClipGroup`의 간격·우선순위·SoundLog를 거치지 않는다. 볼륨은 `hitVolume`과 카탈로그 두 곳에 흩어져 있다.
- **근거**: `SoundManager.Instance.PlaySFX(soundData.GetHitClip(), soundData.hitVolume);`(`:100`), `// 소환수는 자기 사운드 세트로 적중음을 낸다. 공통 타격음까지 세 겹으로 쌓지 않는다.`(`PolishFeedback.cs:235`)
- **고치는 법**: 테마 3의 1·2단계.
- **효과**: 적중당 소리가 1개로 준다. SFX 풀과 보이스 한도 소모가 줄어 같은 프레임의 중요한 신호가 덜 잘린다. 적중음이 SoundLog에 잡힌다.
- **작업량**: M

#### C-016 · 콤보 막타(ComboFinish) 연출이 플레이어 피격음(Player_Hit_1)을 재생한다
- **심각도·검증**: medium · 확인
- **위치**: `Assets/Resources/FeedbackCatalog.asset:167`(cue 2), `:182`(minimumTier 1), `:209`(sound guid bfc8eb06…), `:213`(`clips: []`). 관련: `Assets/SOData/Sound/PlayerAttackSoundData.asset:24-25`, `Assets/Scripts/Effect/PolishFeedback.cs:225`
- **문제(왜)**: audio 묶음이 비어 있어 legacy sound가 쓰인다. 무기 강화 1단계 이상에서 콤보 막타가 적을 때리면 플레이어가 맞을 때와 같은 소리가 나서 플레이어가 피격당했다고 오인한다. 위 3겹 위에 4번째로 겹친다.
- **근거**: cue 2의 sound guid가 `playerHurtClips[0]`(Player_Hit_1.wav)과 같다. DATA 덮어쓰기는 없다.
- **고치는 법**: legacy sound를 비우거나 막타 전용 클립(강한 Enemy_Hit 계열)으로 바꾼다.
- **효과**: 피격 신호 오인이 없어지고 막타 타격감 신호가 분리된다.
- **작업량**: S

#### C-086 · FeedbackRecipe에 단일 클립(sound) 경로와 SoundClipGroup(audio) 경로가 공존한다
- **심각도·검증**: low · 확인
- **함께 보고됨**: C-117(low · 개연, 카탈로그 강도가 legacy 경로에만 곱해짐)
- **위치**: `Assets/Scripts/Effect/PolishFeedback.cs:71-85`(legacy `:79-84`, 강도 `:83`). 관련: `Assets/Scripts/Effect/FeedbackCatalog.cs:67-69`, `Assets/Editor/Feedback/FeedbackSetup.cs:168-169`, `Assets/Scripts/World/Workshop/Window/WorkshopSoundCheck.cs:159`
- **문제(왜)**: legacy 경로만 `c.intensity`를 볼륨에 곱하고, `nextSound[]`·`r.interval`로 간격을 거르고, 우선순위가 128로 고정이며, `SoundVariation`(80번)을 쓴다. audio 경로는 강도를 무시하고 자체 간격·우선순위를 쓴다. 강도를 0으로 내리면 legacy 소리 3개만 꺼진다. C-117: legacy를 audio로 옮기기만 해도 강도 슬라이더로 줄던 볼륨이 원래 크기로 돌아간다(현재 카탈로그 intensity는 1이라 지금 체감 차이는 없다). legacy를 쓰는 항목은 2·4·79번 3개뿐이다.
- **고치는 법**: 테마 3의 4단계.
- **효과**: 연출 소리 경로가 하나가 된다. 약 20줄, 직렬화 필드 3개, 실질 기능이 없는 연출 번호(80) 하나를 지운다.
- **작업량**: S

#### C-090 · PlayerAttackSoundData가 게임 판정 난수(UnityEngine.Random)를 쓴다
- **심각도·검증**: low · 확인(결정론 영향은 작다. 회피 판정·드롭 산포 등이 이미 프레임 타이밍에 좌우된다)
- **위치**: `Assets/Scripts/Audio/PlayerAttackSoundData.cs:45`, `:62`, 툴팁 `:11`, `PickAt` `:48-52`. 관련: `Assets/Scripts/World/Workshop/Runtime/WorkshopTrial.cs:141`, `Assets/Scripts/Effect/PolishFeedback.cs:12-14`
- **문제(왜)**: 공격·피격·구르기 소리마다 전역 난수열이 한 칸씩 소모된다. 그래서 같은 시드로 돌린 제작실 시험과 벤치마크도 소리 횟수에 따라 추첨이 달라진다. `PolishFeedback`은 바로 이것을 피하려고 System.Random을 쓴다. 툴팁('0=1타… 순환')은 실제 무작위 선택과 맞지 않고, `PickAt`은 호출부가 없다.
- **고치는 법**: 테마 3의 5단계(2줄). `SoundClipGroup` 이관은 적중음 정리와 함께 할 때만 한다.
- **효과**: 소리가 전역 난수를 소모하지 않는다. 데이터 이관은 필요 없다.
- **작업량**: S(원 평가 M. SoundClipGroup 이관까지 하면 M)

#### C-082 · 플레이어 전투음 데이터 주입과 UI 소리 허용이 HUD 참조 유무에 묶여 있다
- **심각도·검증**: low · 확인
- **위치**: `Assets/Scripts/Audio/PlayerCombatSoundController.cs:120`(SetSoundData), `:46`(Debug.Log). 관련: `Assets/Scripts/Managers/GameManager.cs:288-299`, `Assets/Prefabs/Player Melee.prefab:1527`(`soundData: {fileID: 0}`)
- **문제(왜)**: HUD(`playerStateUI`)를 빼거나 초기화가 앞에서 `yield break`로 끝나면, 플레이어 공격음과 모든 UI 창 소리가 오류 없이 꺼진다. 지금은 모든 씬에 HUD가 있어 드러나지 않는 숨은 순서 의존이다. 씬마다 Debug.Log가 찍히고, 들여쓰기가 깨져 있으며 '①' 주석 머리가 중복된다.
- **고치는 법**: 테마 3의 6단계. `Initialize`는 private Start로 합치고 Debug.Log를 지운다.
- **효과**: 숨은 의존 2개가 없어지고 약 10줄을 지운다.
- **작업량**: S

#### C-083 · 효과음 경로가 4갈래라 제작실 재생 기록(SoundLog)에 플레이어·UI 버튼 소리가 남지 않는다
- **심각도·검증**: low · 확인
- **위치**: `Assets/Scripts/Audio/PlayerCombatSoundController.cs:68`·`:78`·`:100`·`:107`. 관련: `Assets/Scripts/World/Workshop/Runtime/SoundLog.cs:22-25`, `Assets/Scripts/Audio/UISoundSettings.cs:148-161`, `Assets/Scripts/World/Workshop/Window/Content/RoomWorkshopWindow.Sound.cs:29`
- **문제(왜)**: 사운드 화면 '플레이어' 보기에서 고친 소리가 실제로 났는지 재생 기록 열과 F7 소리 탭으로 확인할 수 없다. 반대로 UI 창 열림은 소리가 막혀도 기록된다. 경로마다 계측과 볼륨 정책이 달라 소리 버그 추적이 어렵다.
- **고치는 법**: 테마 3의 7단계. 출처 표기가 필요하면 호출부가 태그를 넘긴다.
- **효과**: 모든 효과음이 한 곳에서 기록되고 SoundLog 구독이 3개에서 1개로 준다.
- **작업량**: S

---

### 테마 4 — 미니맵 아이콘·갱신·순간이동 (우선순위 4)

- **무엇**: 아이콘 탐색을 문화권 독립 비교로 바꾼다. RefreshMap을 증분 갱신하고 닫힌 전체 지도는 열 때 그린다. 전체 지도 색을 직렬화한다. 지도 순간이동은 문 이동과 갱신·입력 규칙을 공유한다. 플레이어 마커를 범위로 고정한다.
- **왜**: 튀르키예어 Windows에서 엘리트·증강 방 아이콘이 사라져 위험한 방을 미리 알 수 없다. 전투 시작·문 이동 프레임마다 방문한 모든 방 UI를 지우고 두 벌로 다시 만든다. 그 비용은 층이 진행될수록 커지고, 이 작업은 Fader 암전 콜백 안에서 돈다.
- **어떻게**:
  1. `UIBasedMiniMap.cs:327-328`을 `name.IndexOf("minimapicon", StringComparison.OrdinalIgnoreCase) >= 0 || ...("minimap_icon", ...)`으로 바꾼다.
  2. `RefreshMap`은 `fullMapContainer`가 비활성이면 dirty만 표시하고 지도를 열 때 그린다. 방 UI는 처음 공개될 때 한 번 만들고, 이후에는 현재 방·색·HUD 확대만 갱신한다. 연결선 키는 `(int,int)` 튜플로 바꾼다. 아이콘은 이름 문자열 대신 `RoomInstance` 직렬화 필드나 마커 컴포넌트로 지정한다.
  3. 전체 지도의 Color32 리터럴을 직렬화 필드로 바꾼다(현재 값을 기본값으로).
  4. `TeleportToRoom`의 `:821-825`를 `MapGenerator.Instance?.UpdateMiniMapCameraFocus(room)`로 바꾼다. 목적지는 문 도착점·스폰 지점을 쓰거나 막힌 곳이면 가까운 빈 칸으로 옮긴다. `DoorController` 패턴(`SetInputBlocked` + `onInterrupted` 해제)을 쓰고, `SceneLoader.IsLoading`이면 거부한다.
  5. 플레이어 마커 좌표에 `Clamp(-0.5, 0.5)`를 적용하고, `GetComponent<RectTransform>()`을 `(RectTransform)` 캐스트로 바꾼다.
- **효과**: 로캘 버그 1개, 지도 이동 규칙 불일치 1개, 마커 이탈 1개가 사라진다. 전투 진입·문 이동 프레임의 Instantiate/Destroy와 문자열 할당이 '바뀐 방 수'에 비례하는 수준으로 준다(`-Suite Performance`로 측정).
- **작업량**: M
- **선행·주의**: 2단계는 테마 1(Fader 예외 처리)을 먼저 해 두면 회귀 중 소프트락 위험이 줄어든다.
- **검증**: `-Suite Performance`(큰 방의 UI 오브젝트 수·생성 시간), `-Suite Dungeon`. 수동 확인: 테스트 코드에서 `CultureInfo.CurrentCulture = new CultureInfo("tr-TR")`로 둔 뒤 엘리트 방 아이콘을 본다. 비전투 방에서 지도 이동 직후 페이드 중 입력이 막히는지 본다.

#### C-004 · 미니맵 방 아이콘 탐색이 현재 문화권 ToLower를 써서 튀르키예어 Windows에서 엘리트·증강 방 아이콘이 사라진다
- **심각도·검증**: medium · 확인
- **위치**: `Assets/Scripts/UI/MiniMap/UIBasedMiniMap.cs:327-328`(재확인: ToLower `:327`, Contains `:328`), 폴백 `:340-345`
- **문제(왜)**: tr-TR·az 문화권에서는 `'I'.ToLower()`가 점 없는 'ı'가 되어 'EliteMiniMapIcon'이 'eliteminimapıcon'이 된다. 폴백은 Shop/EnhanceShop/Reward/Spawn만 다루므로 엘리트·증강 방은 `roomIconSprite`가 null로 남는다. 그 결과 전체 지도와 HUD 미니맵에서 아이콘이 빠진다. RefreshMap(전투 진입·이탈)마다 같은 일이 반복된다.
- **근거**: `string nameLower = sr.gameObject.name.ToLower(); if (nameLower.Contains("minimapicon") || ...)`
- **고치는 법**: 테마 4의 1단계. 전역 문화권을 고정하더라도 키 비교는 Ordinal로 명시한다.
- **효과**: 모든 로캘에서 아이콘이 나온다. RefreshMap마다 방·자식 수만큼 생기던 문자열 할당이 사라진다.
- **작업량**: S

#### C-021 · RefreshMap이 문 이동과 전투 시작·종료 때마다 닫힌 전체 지도까지 통째로 지우고 다시 만든다
- **심각도·검증**: medium · 개연
- **위치**: `Assets/Scripts/UI/MiniMap/UIBasedMiniMap.cs:147-151`, `:185-189`, `:282`, `:323`, `:460-462`. 관련: `Assets/Scripts/Systems/MapGeneration/MapGenerator.cs:1139`, `Assets/Scripts/UI/MiniMap/MapUIManager.cs`
- **문제(왜)**: 전투 시작은 적 스폰과 연출이 몰리는 프레임이다. 그때 방문한 모든 방의 UI(방 판·아이콘·레이더·선)를 지우고 전체 지도와 HUD 두 벌로 다시 만든다. 방마다 비활성까지 포함한 SpriteRenderer 전체(방 아래 스폰된 적 포함)를 훑고 이름마다 문자열을 할당한다. 비용은 방문한 방 수에 선형으로 늘어난다. 문 이동 때는 Fader 암전 콜백 안에서 돌므로 예외가 나면 C-023 경로로 이어진다. 아이콘을 이름('minimapicon')으로 찾으므로 이름을 바꾸면 조용히 깨진다.
- **근거**: `if (isBattle != _lastWasBattle) { RefreshMap(); return; }`, `if (fullMapContainer != null) { ClearContainer(_spawnedFullRooms); DrawRoomsOnContainer(fullMapContainer, ...) }`(열림 여부 확인 없음)
- **고치는 법**: 테마 4의 2단계.
- **효과**: 전투 시작·문 이동 프레임의 GC 할당과 Instantiate·Destroy 스파이크가 줄어든다(실측 전).
- **작업량**: M

#### C-055 · 전체 지도가 인스펙터 색·방 스프라이트를 무시하고 하드코딩 색을 쓴다
- **심각도·검증**: low · 확인
- **위치**: `Assets/Scripts/UI/MiniMap/UIBasedMiniMap.cs:359-369`(`:364` sprite = null, `:365` Color32). 관련: `Assets/Scripts/UI/State/DashCooldownUI.cs:157-160`
- **문제(왜)**: 직렬화 색(`:17-19`)은 비전투 HUD에서만 쓰인다. 기획자가 인스펙터에서 색을 바꿔도 전체 지도는 그대로다. 같은 팔레트가 두 파일의 리터럴에 흩어져 있다. `custom*RoomSprite` 6개는 모두 비어 있어 지금 무시되고 있는 저작 값은 없다.
- **고치는 법**: 테마 4의 3단계. `custom*RoomSprite` 툴팁에는 HUD 전용임을 적는다. 공용 SO로 옮기는 일은 필요할 때 한다.
- **효과**: 인스펙터 값과 실제 표시가 일치한다.
- **작업량**: S

#### C-136 · 지도 클릭 순간이동이 문 이동과 별도 구현이고, 방 중심으로 안전 검사 없이 이동한다
- **심각도·검증**: low · 개연(실제 방 프리팹의 중심이 막혀 있는지는 확인하지 못했다)
- **함께 보고됨**: C-153(low · 개연, 페이드 중 입력 차단·중복 방지·중단 정리 없음)
- **위치**: `Assets/Scripts/UI/MiniMap/UIBasedMiniMap.cs:797`(전투 중 거부), `:800`, `:808`, `:821-825`, `:829`, `:835-838`. 관련: `Assets/Scripts/Systems/MapGeneration/DoorController.cs:68`, `:88`, `:99-113`
- **문제(왜)**: 방 중심은 기둥·구덩이·소품 위일 수 있다. 순간이동은 안전 판정(`SkillCombatUtil.GetSafeDestination`)을 거쳐야 한다는 프로젝트 규칙에서 이 경로만 빠져 있다. 미니맵 갱신(`SetCurrentRoom` + `RefreshMap`)도 직접 반복한다. C-153: 문 이동과 달리 입력 차단·`onInterrupted`·`IsLoading` 검사가 없다. 그래서 지도가 닫힌 뒤 페이드인(0.5초) 동안 걸을 수 있고, 진행 중인 문 페이드나 로딩 중에도 들어갈 수 있다(비전투 방 한정이라 영향은 연출 차이 정도다).
- **고치는 법**: 테마 4의 4단계. 이동 경로 전체를 묶는 추상화는 지금 필요 없다.
- **효과**: 두 방 이동 경로가 갱신·입력 규칙을 공유하고, 콜라이더에 끼는 일을 막는다.
- **작업량**: M

#### C-141 · 미니맵 실시간 마커가 매 프레임 GetComponent를 부르고, 플레이어 마커만 방 범위로 고정하지 않는다
- **심각도·검증**: low · 개연(마스크가 잘라 내는지, 문 밖 위치를 일부러 보여 주는지는 확인하지 못했다)
- **위치**: `Assets/Scripts/UI/MiniMap/UIBasedMiniMap.cs:745-746`, `:753`, `:780-781`, `:787`
- **문제(왜)**: 적 마커는 고정하지만 플레이어는 그대로라 문간·복도에서 플레이어 마커만 미니맵 프레임 밖으로 튄다. RectTransform GetComponent 비용은 미미하다.
- **고치는 법**: 테마 4의 5단계.
- **효과**: 플레이어 마커가 항상 방 프레임 안에 표시된다.
- **작업량**: S

---

### 테마 5 — 배포판 경계 (우선순위 5)

- **무엇**: F8 조명 패널 부착을 개발 심볼 안으로 넣는다. `WorkshopCatalog`의 제작실 전용 TTF를 배포판에서 뺀다. 미사용 DOTween을 제거한다. 벤치마크의 리플렉션을 없애고 심볼 컴파일을 점검한다. 배포 경로의 Debug.Log를 정리한다.
- **왜**: 출시·데모판에서 F8로 조명 개발 패널이 열리고, 열린 동안에는 공격 클릭이 먹힌다. 약 22MB의 원본 글꼴과 741KB의 미사용 플러그인이 모든 배포판에 실린다. 벤치마크는 RenderBudget 빌드 때가 되어서야 깨진 것이 드러난다.
- **어떻게**:
  1. `PixelArtUpscaleRig.cs:32` 한 줄만 `#if UNITY_EDITOR || DEVELOPMENT_BUILD || LEVEL_WORKSHOP`로 감싼다. 클래스 본문은 감싸지 않는다(`PlayerController.Input.cs:49`·`:120`이 심볼 없이 참조하며, `Instance`가 null이면 안전하다).
  2. 두 안 중 하나를 고른다. (a) `WorkshopCatalog.editableFonts`·`FontForInput`·`ReleaseInputFonts`와 `DialogueUI.cs:254` 호출을 `#if UNITY_EDITOR || LEVEL_WORKSHOP`로 감싼다(플레이어 직렬화 레이아웃에서 빠져 의존성에서 제외된다). (b) `IPreprocessBuildWithReport`/`IPostprocessBuildWithReport`로 LEVEL_WORKSHOP이 없는 빌드 동안만 비웠다가 되돌린다. (a)가 작다. 어느 쪽이든 Build Report에서 Galmuri*.ttf가 빠졌는지 확인한다.
  3. `Assets/Plugins/Demigiant`와 `Assets/Resources/DOTweenSettings.asset`(.meta 포함)을 지우고, ProjectSettings의 플랫폼별 DOTWEEN 정의를 뺀다.
  4. `NormalRoomEvent`·`BossRoomEvent`에 internal 접근자를 두고 `PixelRenderBenchmark`의 리플렉션 2곳을 바꾼다. 오프라인 컴파일에 `-define:NECRO_RENDER_BENCH` 변형을 하나 더한다. 클러스터는 `Instantiate` 복제본을 쓴다.
  5. 배포 경로 Debug.Log 5곳을 지우거나 `[Conditional("UNITY_EDITOR")]` 헬퍼로 바꾼다.
- **효과**: 배포판에서 개발 UI와 F8 바인딩, 그로 인한 입력 차단이 사라진다. 배포 크기가 약 22MB(TTF)와 741KB(DOTween)만큼 준다. 벤치마크가 깨지는 것을 일반 컴파일 단계에서 잡는다. 리플렉션 2곳이 사라진다.
- **작업량**: M
- **선행·주의**: (a)안은 `#if` 필드 때문에 에디터와 플레이어의 직렬화 레이아웃이 달라진다. 빌드 로그에 레이아웃 경고가 나오면 (b)안으로 간다. 제작용 Windows 빌드(LEVEL_WORKSHOP)에서 제작실 글 입력이 그대로 동작하는지 확인한다.
- **검증**: `-Suite RenderBudget`(독립 플레이어 빌드와 Build Report), `-Suite Baseline`(`-CompareTo`로 asset-inventory 비교), 오프라인 컴파일(일반 + `NECRO_RENDER_BENCH`). 제작용 빌드는 사용자가 빌드를 요청한 경우에만 만든다(AGENTS.md).

#### C-003 · F8 조명 디버그 패널이 조건부 컴파일 없이 모든 빌드에 붙어 출시판에서도 F8로 열린다
- **심각도·검증**: medium · 확인
- **함께 보고됨**: C-039(low · 확인, 같은 문제를 LightingDebugPanel 쪽에서 본 것)
- **위치**: `Assets/Scripts/Rendering/PixelArtUpscaleRig.cs:25-32`(`:32` AddComponent). 관련: `Assets/Scripts/UI/LightingDebugPanel.cs:29`, `Assets/Scripts/Player/PlayerController.Input.cs:49`·`:120`, `Assets/Scripts/Systems/StatusDebugKeys.cs:24`, `Assets/Scripts/Systems/DPSMeter.cs:5`
- **문제(왜)**: `BeforeSceneLoad` 부트스트랩이 조건 없이 붙여서 일반 배포판과 DEMO_BUILD에서도 F8로 태양·안개·블룸 조정 패널이 열리고, `LightingPreview`가 세션 동안 덮어써진다. 패널이 열려 있으면 `CapturesPointer`가 공격 클릭을 먹는다. `StatusDebugKeys`와 `DPSMeter`는 `#if UNITY_EDITOR || DEVELOPMENT_BUILD`로 막혀 있어 디버그 도구의 경계 기준이 서로 다르다. 툴 사용 가이드도 F8을 개발용 키로 분류한다. 두 파일에는 `#if`가 하나도 없다(재확인).
- **근거**: `output.AddComponent<LightingDebugPanel>();`, `toggle = new InputAction("Lighting debug",InputActionType.Button,"<Keyboard>/f8");`
- **고치는 법**: 테마 5의 1단계.
- **효과**: 출시판에서 디버그 UI와 숨은 입력 바인딩이 사라지고 디버그 도구의 빌드 경계가 하나로 맞춰진다.
- **작업량**: S

#### C-007 · Resources의 WorkshopCatalog가 제작실 전용 원본 TTF 5개(약 22MB)를 모든 배포판에 싣고, 로드되면 통째로 메모리에 올린다
- **심각도·검증**: medium · 확인
- **함께 보고됨**: C-005(medium · 확인, 4개·16MB로 보고됐으나 재확인 결과 5개·약 22MB)
- **위치**: `Assets/Resources/WorkshopCatalog.asset:20-30`(editableFonts 5개). 관련: `Assets/Scripts/World/Workshop/Runtime/WorkshopCatalog.cs:43-44`(FontForInput), `:77`(로드), `Assets/Scripts/World/Workshop/Runtime/ProjectParameters.cs`, `Assets/Scripts/UI/Dialogue/DialogueUI.cs:254`
- **문제(왜)**: source는 Galmuri9/11/7/11-Bold/14.ttf로 합계 21,977,980바이트이고 모두 includeFontData 1이다. `PixelFonts/*.asset`은 같은 TTF를 GUID 문자열로만 가리켜서(`m_SourceFontFile: {fileID: 0}`) 실제 Font 참조는 이 카탈로그뿐이다. Resources 에셋은 참조 그래프째 모든 배포판에 들어간다. 또 DATA에 그림·음원 값이 하나만 생겨도 일반 게임이 `ProjectParameters.Parse → FindAsset → Resources.Load`로 카탈로그를 읽고, 그 순간 글꼴·방 프리팹 전체·타일·조각·주머니 프리팹을 한꺼번에 메모리에 올린다. 런타임(방 템플릿)과 제작실 전용 데이터가 에셋 하나에 섞여 있는 구조다.
- **고치는 법**: 테마 5의 2단계. `pieces`·`paletteCells`·`villageActors`도 같은 방식으로 감쌀 수 있다.
- **효과**: 일반 배포판에서 원본 TTF 약 22MB가 빠지고, 카탈로그를 로드할 때 이 글꼴들이 메모리에 올라가지 않는다. 제작용 빌드는 그대로 동작한다.
- **작업량**: M

#### C-050 · 배포판 경로의 Debug.Log(전체 지도 이동·HUD 초기화)
- **심각도·검증**: low · 확인(주장 일부 반박: `:827`은 '방 이동마다'가 아니라 전체 지도에서 방 버튼을 누를 때만 실행되고, 히치 효과는 과장이다)
- **위치**: `Assets/Scripts/UI/MiniMap/UIBasedMiniMap.cs:827`, `Assets/Scripts/UI/State/PlayerStateUI.cs:195`, `Assets/Scripts/UI/State/DashCooldownUI.cs:86`, `Assets/Scripts/Player/PlayerController.Input.cs:40`(범위 밖), `Assets/Scripts/Audio/PlayerCombatSoundController.cs:46`
- **문제(왜)**: 배포판에서도 문자열 포맷, 스택 수집, 로그 파일 쓰기가 일어난다. 문을 지날 때마다 반복되는 것은 Input Blocked 로그다.
- **고치는 법**: 테마 5의 5단계.
- **효과**: Player.log 크기가 조금 준다.
- **작업량**: S

#### C-060 · DOTween 플러그인이 설치돼 있지만 사용처가 0이고, UI 트윈은 모두 직접 구현돼 있다
- **심각도·검증**: low · 확인
- **위치**: `Assets/Plugins/Demigiant/DOTween/DOTween.dll`(디렉터리 741K), `Assets/Resources/DOTweenSettings.asset`, `ProjectSettings/ProjectSettings.asset:585` 이후의 DOTWEEN 정의. 관련: `Assets/Scripts/UI/Skin/UIPunch.cs:29-36`, `UIOpenMotion.cs:144-162`
- **문제(왜)**: `using DG.Tweening`이나 `DOTween` 참조가 Assets 전체에 0건이다. 쓰지 않는 바이너리가 빌드와 업데이트 관리 대상에 남고, Resources 설정 에셋은 빌드에 포함된다. 'DOTween이 있으니 써도 된다'는 오해로 트윈 방식이 두 갈래가 될 위험이 있다. 현재 직접 구현은 unscaled 처리 등 프로젝트 규칙에 맞게 작고 잘 동작한다.
- **고치는 법**: 테마 5의 3단계.
- **효과**: 의존성 1개와 약 741KB를 덜어 낸다.
- **작업량**: S

#### C-095 · 989줄 벤치마크가 NECRO_RENDER_BENCH에서만 컴파일되고, 리플렉션으로 private 필드명에 의존해 조용히 썩는다
- **심각도·검증**: low · 확인
- **위치**: `Assets/Scripts/Rendering/PixelRenderBenchmark.cs:1`, `:223`, `:278`, `:517`. 관련: `Assets/Editor/Art/PixelBenchmarkBuild.cs:22`
- **문제(왜)**: 일반 개발 흐름(에디터, 오프라인 `dotnet build`)에서는 컴파일되지 않는다. 그래서 API 변경으로 생긴 컴파일 오류가 RenderBudget 빌드 때야 드러난다. private 필드 이름을 바꾸면 컴파일은 되지만 `GetField`가 null을 돌려 측정 중 NRE가 난다. `:517`은 DataManager의 `EnemyClusterSO` 원소를 직접 수정한다(벤치 빌드 메모리에서만이라 디스크 손상은 없다).
- **고치는 법**: 테마 5의 4단계. `NormalRoomEvent.cs:70`에 이미 `SpawnedEnemyCount`가 있어 접근자를 더하기 쉽다.
- **효과**: 벤치마크 깨짐을 일반 컴파일 단계에서 잡고 리플렉션 2곳이 사라진다.
- **작업량**: S

---

### 테마 6 — 피격 연출 정확성 (우선순위 6)

- **무엇**: 적 반동을 연출 파이프라인(`PolishFeedback.ResolvedHit`)으로 옮긴다. 피격 방향은 `hitFrom`을 우선한다. 빙결 spark 색, 다중 드롭 등급 빛, 소환수 연출 색을 바로잡는다.
- **왜**: 게임 감각인 적 반동이 GPU 불꽃 입자 클래스에 들어 있다. 유도탄 피격 방향 표시가 반대를 가리킨다. 희귀 아이템이 두 번째로 떨어지면 등급 신호가 보이지 않는다.
- **어떻게**:
  1. `WorldSparkField.cs:165-171` 블록을 `PolishFeedback.ResolvedHit`으로 옮기고 Debuff·(Phase 3 wave 2에서 삭제된) `isRedirected`·`amount > 0` 조건을 더한다.
  2. `PlayerFeedback.cs:38`을 `info.hitFrom ?? 공격자 위치`로 바꾼다(`CharacterHealth.cs:257`과 같은 규칙).
  3. `ImpactFeedback.cs:312-315`는 RGB를 그대로 두고 알파만 `_sparkColors` 기준으로 바꾼다.
  4. `PolishFeedback.Play:47`의 쿨다운 면제(accent)에 `DropLand`·`RarityGlow`를 더한다.
  5. `PolishFeedback:221-229`의 tier와 tint를 `info.minionSource` 데이터에서 우선해 읽는다.
- **효과**: 연출 버그 4개가 사라진다. `WorldSparkField`가 약 20줄 줄고, 적중당 `GetComponentInParent` 호출이 한 번 준다. 입자 시스템을 바꿔도 반동이 유지된다.
- **작업량**: M
- **선행·주의**: 없음. 1단계 후에는 연출 카탈로그를 꺼도 반동이 꺼지는지 확인한다(의도된 변화).
- **검증**: `-Suite CombatPolish`(적 피격·바닥 보상), `-Suite ArtDirection`(입자). 제작실 몬스터 시험에서 마법사 유도탄 피격 방향을, 엘리트 보상 다중 드롭에서 등급 빛 수를 본다.

#### C-013 · 적 피격 반동(포즈 흔들림)을 GPU 불꽃 입자 클래스가 소유한다
- **심각도·검증**: medium · 확인
- **위치**: `Assets/Scripts/Effect/WorldSparkField.cs:165-171`(Hit `:155-176`). 관련: `Assets/Scripts/Effect/PolishFeedback.cs:217-220`, `Assets/Scripts/Rendering/PixelArtUpscaleRig.cs:31`
- **문제(왜)**: `.Strike(`와 `enemyRecoilPixels`를 쓰는 런타임 코드는 여기 하나뿐이다. 입자 시스템을 바꾸거나 부트스트랩에서 빼면 반동이 사라지고, 반대로 연출 카탈로그를 꺼도 반동은 계속된다. 같은 적중 이벤트에 `OnAttackHitResolved` 구독자가 둘이라 각자 `GetComponentInParent`를 부른다. 적중 위치·방향 계산이 세 벌이고, 공격자와 `hitFrom`이 둘 다 없을 때의 대체 방향도 서로 다르다(`point - Vector2.up`과 `pos - Vector2.right`).
- **고치는 법**: 테마 6의 1단계. `HitGeometry` 헬퍼는 선택 사항이다.
- **효과**: 중복 계산이 3개에서 1개로 준다. 입자를 교체해도 게임 감각이 남는다.
- **작업량**: M

#### C-014 · 플레이어 피격 방향 표시가 hitFrom을 무시하고 공격자 위치만 쓴다
- **심각도·검증**: medium · 확인
- **위치**: `Assets/Scripts/Effect/PlayerFeedback.cs:38`. 관련: `Assets/Scripts/Core/DamageData.cs:118-124`, `Assets/Scripts/Entities/CharacterHealth.cs:257`, `Projectile.cs:35`·`:42`, `TrackingFireball.cs:18`
- **문제(왜)**: 마법사가 오른쪽에 있고 유도탄이 왼쪽에서 맞으면 화면 가장자리 경고가 오른쪽에 뜬다. 공격자가 없는 피해(함정 등)에는 표시가 아예 없다. `DamageData` 주석이 바로 이 경우를 위해 `hitFrom`을 두었다고 설명한다.
- **근거**: `if(info.attacker!=null) FeedbackOverlay.Instance?.Hurt(info.attacker.transform.position-transform.position);`
- **고치는 법**: 테마 6의 2단계.
- **효과**: 투사체·유도탄 방향 표시 오류가 1줄로 사라진다.
- **작업량**: S

#### C-080 · 빙결 대상 타격 이펙트의 불꽃 선(spark) 색이 매 프레임 원래 색으로 덮인다
- **심각도·검증**: low · 확인
- **위치**: `Assets/Scripts/Effect/ImpactFeedback.cs:188`, `:312-315`, SetTint `:133-146`. 관련: `Assets/Scripts/Combat/BaseHitBox.cs:555`, `Slash Impact.prefab:2411`
- **문제(왜)**: `SetTint`는 라인 색만 바꾸고 `RenderVisuals`가 다음 프레임에 캐시된 원래 색으로 되돌린다. 빙결 타격 연출이 일부만 빙결색으로 보인다.
- **고치는 법**: 테마 6의 3단계. `RestoreDefaults`(`:121`)가 이미 spark를 포함한 모든 LineRenderer 색을 복원하므로 배열을 더할 필요가 없다.
- **효과**: 빙결 타격 색이 1줄로 일관된다.
- **작업량**: S

#### C-088 · 한 프레임에 여러 아이템이 떨어지면 첫 아이템만 착지 연출과 희귀도 빛(RarityGlow)을 받는다
- **심각도·검증**: low · 확인
- **위치**: `Assets/Scripts/Effect/FeedbackSurface.cs:25-32`. 관련: `Assets/Scripts/Effect/PolishFeedback.cs:47`, `Assets/Scripts/Systems/Growth/RewardProcessor.cs:99-102`, `FeedbackBurst.cs:178`
- **문제(왜)**: 같은 프레임에 생성된 드롭은 같은 프레임에 Start된다. 두 번째부터는 `DropLand`(interval .06) 쿨다운이나 한도에 막혀 null을 받는다. 그러면 알파 페이드만 하고 `DropLanded`가 불리지 않아 등급 색 빛, Treasure 불꽃, 분위기 Accent가 빠진다. 엘리트·보스 다중 보상에서 실제로 일어난다.
- **고치는 법**: 테마 6의 4단계. 드롭 수는 보상 묶음 크기로 제한되므로 연출이 넘치지 않는다.
- **효과**: 다중 드롭에서도 모든 아이템이 등급 신호를 보인다.
- **작업량**: S

#### C-118 · 플레이어 장비 스킬 적중을 소환수 적중으로 분류한다
- **심각도·검증**: low · 개연(주장 일부 반박: 플레이어 Q/E 장비 스킬 적중은 지금 존재하지 않는다)
- **위치**: `Assets/Scripts/Effect/PolishFeedback.cs:221-222`, `:229`. 관련: `Assets/Scripts/Core/DamageData.cs:65`
- **문제(왜)**: 실제로 남는 문제는 하나다. 교대 직후 나가는 소환수의 대시 적중이, 이미 바뀐 `MainSummon`의 색과 단계로 표시된다.
- **고치는 법**: 테마 6의 5단계. 진입 일격은 `minionSource`가 없으므로 `MainSummon`이 맞다.
- **효과**: 나가는 소환수의 대시 적중에 그 소환수의 색과 단계가 표시된다.
- **작업량**: S

---

### 테마 7 — 대화·팝업 수명 규칙 (우선순위 7)

- **무엇**: 대화 UI가 해체될 때는 콜백을 버리고 `Forget`한다. 팝업 열기 결과에 따라 열림/닫힘 이벤트를 보낸다. 폐기 API를 지우고, 가짜 닫힘 이벤트를 막는다. 상호작용 F 아이콘을 독립 클래스로 뺀다.
- **왜**: 씬 해제 중에 NPC 상호작용이 실행돼 사라지는 씬 위에 상점 창이 열릴 수 있다. 이는 `MainMinionSelectionUI`가 지키는 '해체 때는 Forget' 규칙과 어긋난다. UI 열림/닫힘 소리와 SoundLog 기록이 실제 창 상태와 짝이 맞지 않는다.
- **어떻게**:
  1. `DialogueUI.OnDisable`에서 `_onComplete = null;`을 먼저 한 뒤 `Finish`를 부른다. `Finish`의 패널 닫기는 `!gameObject.activeInHierarchy`면 `UIPopUpManager.Instance?.Forget(panel)`을 쓴다.
  2. `PlayGreeting`도 실패하면 `onComplete`를 부른다(`Play`와 같은 계약).
  3. `PopupSystem.ShowPopup`은 `if (UIPopUpManager.Instance.Open(popupPanel, Layer.Window, onClosed: () => UIEventBus.NotifyClose(npcName))) UIEventBus.NotifyOpen(npcName);`로 바꾸고, `HidePopup`은 `Close`만 한다. `VillageDebugLoadout.CloseWindow`는 열 때 넘긴 루트로 `Close`한다. 그다음 `PopUpUI`·`ClosePopUpUI`·`CloseAll`을 지운다.
  4. `RewardSelectionUI.Hide`는 실제로 열려 있었을 때만 `NotifyClose`를 보낸다.
  5. `PopupSystem`의 F 아이콘 정적 코드를 `InteractionPrompt` 정적 클래스로 옮긴다.
  6. `DialogueTrigger.cs:78-79`의 상점 분기를 지운다.
- **효과**: 해체 중 게임 로직이 실행되는 경로 1개가 사라진다. UI 이벤트 불일치 3종이 없어진다. Obsolete 경고 2건과 메서드 3개(약 13줄), 죽은 분기 3줄을 지운다.
- **작업량**: S
- **선행·주의**: 없음.
- **검증**: `-Suite Presentation`(마을 NPC 상호작용), `-Suite Workshop`(사운드 화면 재생 기록). 수동 확인: 마을 NPC 인사 중 ESC → 옵션 → 메인 메뉴로 나가도 상점이 열리지 않는지, 보상 선택 후 SoundLog의 Reward 닫힘이 1줄인지 본다.

#### C-020 · 대화 UI의 OnDisable이 정상 종료(Finish)를 실행해, 씬 해제 중에 NPC 상호작용 콜백과 창 열기가 일어난다
- **심각도·검증**: medium · 개연
- **위치**: `Assets/Scripts/UI/Dialogue/DialogueUI.cs:685-688` → Finish `:600-623`. 관련: `Assets/Scripts/NPC/NPCBase.cs:35-37`, `Assets/Scripts/UI/Reward/MainMinionSelectionUI.cs:207-216`
- **문제(왜)**: 마을에서 NPC 인사 중에 ESC → 옵션 → 메인 메뉴로 나가거나 상위 오브젝트가 꺼지면, OnDisable 시점에는 NPC가 아직 파괴되지 않아 `this != null`을 통과한다. 그 결과 `Interact`가 실행돼 상점 같은 창을 사라지는 씬 위에 연다. 부모 비활성화 도중 자식에 `SetActive`를 걸면 'GameObject is already being activated or deactivated' 오류가 날 수 있다. `UIPopUpManager`의 onClosed 연쇄도 해체 중에 돈다.
- **근거**: `private void OnDisable() { if (IsPlaying) Finish(); }`, Finish의 `var cb = _onComplete; _onComplete = null; cb?.Invoke();`
- **고치는 법**: 테마 7의 1단계. 콜백만 버리면 되므로 Finish를 둘로 나눌 필요는 없다.
- **효과**: 씬 전환·비활성화 중에 게임 로직이 돌지 않고, 해체 순서 오류 로그가 사라진다.
- **작업량**: S

#### C-066 · NPC 팝업이 Open 거절 여부를 확인하지 않고 열림 소리를 낸다(구식 PopUpUI API 사용)
- **심각도·검증**: low · 확인
- **함께 보고됨**: C-027(low · 확인, Obsolete 호환 API가 호출처 2곳 때문에 남아 있음), C-121(low · 개연, 같은 문제 + VillageDebugLoadout의 맨 위 창 닫기)
- **위치**: `Assets/Scripts/UI/Common/PopupSystem.cs:24-31`(`:28`). 관련: `Assets/Scripts/Managers/UI/UIPopUpManager.cs:226-238`(Obsolete `PopUpUI`·`ClosePopUpUI`), `CloseAll`(호출 0), `Assets/Scripts/NPC/VillageDebugLoadout.cs:146-152`
- **문제(왜)**: 옵션이 열려 있거나 전투 중이거나 Modal/System 창 위라서 열기가 거절돼도 `NotifyOpen` → 열림 소리가 난다. 매니저가 대신 닫으면(Modal 진입·ESC) `NotifyClose`가 오지 않는다. 실제 사용처는 VillageScene의 '마을 안내' NPC 하나라 거절 경로는 드문 엣지다. C-027: `VillageDebugLoadout.CloseWindow`는 자기 창을 끈 뒤 '맨 위 System이 아닌 창'을 닫아서, 순서가 바뀌면 다른 창(주머니 등)이 닫힌다. 마을 디버그 도구라 영향 범위는 좁다. 매 빌드마다 Obsolete 경고가 2건 나온다.
- **고치는 법**: 테마 7의 3단계.
- **효과**: 거절된 열기의 소리와 닫힘 이벤트 누락이 사라지고, Obsolete 경고 2건과 약 13줄을 지운다.
- **작업량**: S

#### C-057 · 범용 대화 트리거가 상점 NPC 종류를 알고 '상점 방문 완료'를 직접 세운다
- **심각도·검증**: low · 확인(DialogueTrigger는 어떤 프리팹·씬에도 붙어 있지 않아 `:78-79`는 죽은 분기다. `RoomInstance.cs:315`가 `GetComponentInChildren<DialogueTrigger>`로 찾지만 지금은 항상 null이다)
- **위치**: `Assets/Scripts/UI/Dialogue/DialogueTrigger.cs:78-79`. 관련: `Assets/Scripts/UI/Shop/ShopPopupUI.cs:138`, `Assets/Scripts/NPC/Shop/InDungeon/EnhanceShopNPC.cs:101`, `Assets/Scripts/Systems/MapGeneration/RoomInstance.cs:89-93`
- **문제(왜)**: 질주 허용이라는 방 규칙이 대화 UI·상점 창·강화 NPC 세 클래스에서 바뀔 수 있는 구조다. 방문 완료는 이미 `ShopPopupUI.OnClosed`와 `EnhanceShopNPC.CloseSelection`이 세운다.
- **고치는 법**: 테마 7의 6단계(`began` 변수 포함). 새 추상화는 필요 없다.
- **효과**: DialogueTrigger에서 상점·방 의존이 빠지고 죽은 분기 3줄이 사라진다.
- **작업량**: S

#### C-122 · PopupSystem이 NPC 팝업과 모든 IInteractable의 전역 F 아이콘을 함께 맡는다
- **심각도·검증**: low · 개연(주장 일부 반박: UISoundSettings에 '마을 안내' 창 항목이 원래 없고 일치 항목이 없으면 기본음으로 돌아가므로 '매핑이 말없이 끊긴다'는 과장이다)
- **위치**: `Assets/Scripts/UI/Common/PopupSystem.cs:14-16`, `:20`, `:55-130`. 관련: `Assets/Scripts/NPC/NPCBase.cs:23`, `Assets/Scripts/Player/PlayerController.Interaction.cs:66`
- **문제(왜)**: 플레이어 상호작용 아이콘(정적 상태, `Resources.LoadAll`, 매 프레임 `GetComponentsInChildren`)이 NPC 팝업 컴포넌트 안에 있다. 팝업을 지우거나 옮기면 모든 상호작용 F 아이콘이 따라 깨진다.
- **고치는 법**: 테마 7의 5단계. 고유 UI 소리가 필요해지면 그때 `[SerializeField] string uiSoundKey`를 더한다.
- **효과**: 책임이 분리된다. 소리 동작은 바뀌지 않는다.
- **작업량**: M

#### C-140 · DialogueUI.Play와 PlayGreeting의 완료 콜백 계약이 다르다(인사말 경로는 콜백을 버림)
- **심각도·검증**: low · 개연(현재 호출부가 미리 막고 있어 잠복 상태)
- **위치**: `Assets/Scripts/UI/Dialogue/DialogueUI.cs:201-207`, `:231`. 관련: `Assets/Scripts/NPC/NPCBase.cs:35`, `WorkshopVillageEditor.cs:104`
- **문제(왜)**: 다른 호출자가 `PlayGreeting`을 쓰면, 인사 뒤에 실행될 NPC `Interact`가 조용히 사라진다.
- **고치는 법**: 테마 7의 2단계(또는 둘 다 bool 반환).
- **효과**: 대화 API 계약이 하나가 된다.
- **작업량**: S

#### C-142 · RewardSelectionUI.Hide가 열려 있지 않아도 항상 닫힘 이벤트를 쏜다
- **심각도·검증**: low · 개연(현재 Reward 닫힘 클립이 비어 있어 소리는 나지 않는다. 남는 영향은 가짜 이벤트다)
- **함께 보고됨**: C-143(low · 개연, 씬 시작 Awake마다 가짜 닫힘, 창 키가 문자열 리터럴)
- **위치**: `Assets/Scripts/UI/Reward/RewardSelectionUI.cs:49`(Awake → Hide), `:123-125`. 관련: `Assets/Scripts/Systems/Growth/RewardManager.cs:91`, `:147`, `Assets/Scripts/Audio/UISoundController.cs:44`, `Assets/Scripts/Audio/UISoundSettings.cs:16-30`
- **문제(왜)**: 씬 로드와 보상 완료(`:147`에서 이미 한 번 닫힘) 때마다 가짜 'Reward' 닫힘이 UISoundController와 SoundLog로 간다. 닫힘 소리를 넣는 순간 중복 재생이 된다. 창 키("Reward", "HandSlot" 등)가 리터럴로 흩어져 있어 오타가 컴파일 때 잡히지 않는다. `MainMinionSelectionUI`는 `_open` 가드로 이 문제를 피한다.
- **고치는 법**: 테마 7의 4단계. 창 키를 상수로 모으는 일은 별도 정리로 둔다.
- **효과**: 가짜 닫힘 이벤트가 사라진다.
- **작업량**: S

---

### 테마 8 — 셰이더를 논리 픽셀 기준으로 (우선순위 8)

- **무엇**: 피해 숫자 잉크 그림자, 블룸, 태양 하이라이트, 디더 페이드의 오프셋을 논리 픽셀(640×360) 기준으로 바꾼다. 죽은 셰이더 계산을 지우고 노이즈·디더·팔레트 조회를 공용 include로 모은다.
- **왜**: Frame RT가 창 해상도를 따른다(1080p에서 논리 1px = 장치 3px). 그래서 장치 픽셀 단위 셰이더는 해상도마다 모양이 달라지고, 에디터 기본 창에서 튜닝한 값이 배포 해상도에서는 다르게 보인다. AGENTS.md의 "UI 원본 1픽셀은 논리 화면 1픽셀" 원칙과도 어긋난다.
- **어떻게**:
  1. `CombatTextInk.shader`: `float4 _MainTex_TexelSize;`를 선언하고 `:47`을 `pixel = _MainTex_TexelSize.xy`로 바꾼다. 비트맵 아틀라스 1텍셀이 논리 1px이라 `PadInk` 여백과 기준이 같아진다.
  2. `WorldAtmosphere.shader`: `float logical = _ScaledScreenParams.y / 360.0;`을 구해 PixelBloom에 `px * logical`을 넘기고 SunHighlight의 stepUV에도 곱한다(artwork 샘플 uv는 그대로).
  3. `PixelDitherUI.shader`: `PixelDitherThreshold(floor(i.vertex.xy / (_ScreenParams.y / 360.0)) / pixelSize)`로 바꾸고 `Dither Screen Fade.mat`의 `_PixelSize`를 1로 내린다. `FeedbackDistortion`의 반올림은 그대로 둔다.
  4. `PixelArtIntegerUpscale.shader:39-41`을 지우고 `CameraSettingsSO.cs:28` 툴팁을 실제 역할(프레임 표시·팔레트 페이드)로 고친다.
  5. `Noise.hlsl` 하나로 노이즈 4벌을 합치고, `PixelArtIntegerUpscale`이 `PixelDither.hlsl`을 include한다. `AtmospherePlane.hlsl`의 `Swatch()`를 공용 include로 옮겨 팔레트 좌표 인라인을 대체한다. PPU 32에는 `CameraSettingsSO.assetsPPU`와 짝이라는 주석만 단다.
- **효과**: 640×360부터 4K까지 7개 Game View 크기에서 그림자·블룸·디더의 논리 폭이 같아진다. 셰이더 약 40줄과 죽은 계산 3줄을 지운다. 팔레트 좌표 하드코딩이 여러 곳에서 1곳으로 준다.
- **작업량**: M(1~4는 S, 5는 효과별 시각 확인 때문에 M)
- **선행·주의**: 노이즈 상수가 효과마다 조금씩 달라 합치면 질감이 바뀐다. 효과별로 캡처를 비교한다. 테마 12(분위기 패스 최적화)는 같은 `WorldAtmosphere.shader`를 고치므로 이 테마 뒤에 한다.
- **검증**: `-Suite ArtDirection`(픽셀 밀도·분위기·글자 모션), `-Suite UIResolution`(7개 크기), `-Suite RenderBudget`(블룸 비용 변화가 없는지). 결과는 [렌더링 검수 결과](../픽셀아트_렌더링_검수.md)의 캡처와 비교한다.

#### C-017 · 효과 셰이더 일부가 논리 픽셀이 아니라 장치 픽셀 단위로 계산돼 창 해상도마다 모양이 달라진다
- **심각도·검증**: medium · 확인
- **함께 보고됨**: C-110(low · 개연, PixelDitherUI 디더 크기와 FeedbackDistortion 반올림. 왜곡 쪽은 point 샘플이라 목적이 달성돼 제외)
- **위치**: `Assets/Resources/UI/CombatTextInk.shader:47-49`. 관련: `Assets/Resources/WorldAtmosphere/WorldAtmosphere.shader:135`(PixelBloom `:79`·`:88`, SunHighlight `:122-126`), `Assets/Shaders/Feedback/PixelDitherUI.shader:56-59`, `Assets/Material/Feedback/Dither Screen Fade.mat:33`, `Assets/Scripts/UI/Text/TMPTextEffectPlayer.cs:56-57`, 대조 `Assets/Shaders/PixelArt/PixelVectorShape.shader:133`
- **문제(왜)**: (1) 피해 숫자 잉크 그림자는 `PadInk`가 논리 1px 여백을 주는데 셰이더는 장치 1px만 민다. 그래서 1080p에서는 1/3 논리 픽셀짜리 테두리가 되고, 4K에서는 사실상 보이지 않는다. (2) 블룸 커널과 태양 하이라이트 림도 장치 픽셀 단위라 1080p에서 3배, 4K에서 6배 좁게 보인다. (3) 페이드 디더 점은 `_PixelSize 3`이 1080p에만 맞는다. 640×360 Game View에서는 논리 3px 덩어리, 4K에서는 0.5px 잡음이 된다.
- **근거**: `float2 pixel = fwidth(i.uv);`(`:47`), `float2 px = rcp(_ScaledScreenParams.xy);`(`WorldAtmosphere.shader:135`), `clip(coverage - PixelDitherThreshold(i.vertex.xy / pixelSize));`
- **고치는 법**: 테마 8의 1~3단계.
- **효과**: 해상도와 무관하게 같은 논리 폭이 나와 저작 해상도와 배포 해상도의 차이가 없어진다.
- **작업량**: S

#### C-091 · PixelArtIntegerUpscale은 더 이상 업스케일하지 않고 쓰이지 않는 계산이 남아 있다
- **심각도·검증**: low · 확인
- **위치**: `Assets/Shaders/PixelArt/PixelArtIntegerUpscale.shader:39-41`, `:42`, `:44`. 관련: `Assets/Scripts/Rendering/PixelFramePresentation.cs:84-86`, `CameraSettingsSO.cs:28`
- **문제(왜)**: `centerUV`는 계산만 하고 쓰지 않는다. `:42`는 `input.uv`로 샘플하고 `:44`에서 `pixel`을 다시 덮어쓴다. 실제로는 1:1 합성과 팔레트 페이드만 하는데, 클래스(`PixelArtUpscaleRig`)와 셰이더 이름, 툴팁은 '정수 확대'라 다음 작업자가 업스케일 경로가 있다고 오해한다.
- **고치는 법**: 테마 8의 4단계. 셰이더 이름 변경은 선택이다.
- **효과**: 죽은 3줄을 지우고 이름과 동작이 맞는다.
- **작업량**: S

#### C-092 · 해시·값 노이즈 4벌, 4×4 Bayer 디더 2벌 중복
- **심각도·검증**: low · 확인
- **위치**: `Assets/Shaders/PixelArt/OcclusionMist.hlsl:9-23`, `Assets/Resources/WorldAtmosphere/AtmospherePlane.hlsl:15-23`, `Assets/Resources/WorldAtmosphere/EdgeMist.shader:18-30`, `Assets/Resources/WorldAtmosphere/FloorTravelBackdrop.shader:33-46`, `Assets/Shaders/Feedback/PixelDither.hlsl:4-9` vs `PixelArtIntegerUpscale.shader:45-46`
- **문제(왜)**: 같은 value noise가 미세하게 다른 상수로 네 번 구현돼 안개·가장자리 안개·층 전환 배경의 질감이 따로 논다. 하나를 고쳐도 나머지는 그대로다.
- **고치는 법**: 테마 8의 5단계.
- **효과**: 셰이더 약 40줄을 지우고 노이즈 질감 조정 지점이 하나가 된다.
- **작업량**: S

#### C-098 · PPU 32, 팔레트 16×9 좌표, 640/360이 여러 셰이더에 하드코딩되어 있다
- **심각도·검증**: low · 확인(주장 일부 반박: 640/360은 C#에서도 const이고, PPU는 `[WorkshopReadOnly]`라 바꾸려면 아트 전체를 다시 임포트해야 한다. 실제 비용은 팔레트 좌표 인라인이다)
- **위치**: `Assets/Resources/WorldAtmosphere/WorldDepthPlanes.shader:46`·`:51`·`:52`·`:93`, `WorldAtmosphere.shader:138-139`·`:198`·`:200`, `AtmospherePlane.hlsl:24-26`(Swatch), 팔레트 좌표 인라인 `Assets/Shaders/PixelArt/OcclusionMist.hlsl:44`, `Assets/Shaders/UI/HealthLiquid.shader:39-40`, `PixelArtIntegerUpscale.shader:49-50`, `EdgeMist.shader:55`, `Assets/Resources/WorldAtmosphere/WorldSparks.shader:55`. 관련: `CameraSettingsSO.cs:27`
- **문제(왜)**: 팔레트 색 위치를 바꾸면 파일 6개를 손으로 맞춰야 한다. 하나를 빠뜨리면 그 효과만 다른 색을 쓴다.
- **고치는 법**: 테마 8의 5단계(Swatch 공용화). 640/360은 그대로 둔다.
- **효과**: 팔레트 위치 변경이 한 곳에서 끝난다.
- **작업량**: M

---

### 테마 9 — 툴팁·키워드 단일화 (우선순위 9)

- **무엇**: 키워드 호버는 `KeywordTooltipController` 하나로 통일한다. 공용 툴팁의 키워드 덧붙이기는 하이라이터와 같은 판정을 쓰게 한다. 프리팹의 죽은 키워드 배선을 지운다. 툴팁에 소유자 개념을 두고, 위치 갱신과 하이라이터에 캐시를 둔다.
- **왜**: 같은 '키워드 설명 보이기'가 세 방식(이벤트, 매 프레임 폴링, 부분 문자열 덧붙이기)으로 구현돼 판정이 서로 다르다. 하나를 고치면 나머지 둘이 어긋난다. 상관없는 트리거가 꺼지면서 다른 출처의 툴팁을 닫는다.
- **어떻게**:
  1. 먼저 `KeywordTooltipController`에 `PixelViewport.PointerForCanvas`·`CanvasCamera` 변환과 선택적 viewport 마스크를 넣는다. 지금은 `eventData.position`을 그대로 쓰므로, 그대로 갈아끼우면 보상 카드의 스크롤 밖 링크 차단과 640×360 좌표 변환이 사라진다.
  2. `RewardCard.descText`에 컨트롤러를 붙이고 `Update`·`ShowKeywordTooltip`·`ResolveLocalizedString`을 지운다. `TooltipData`에 localizedTitle·localizedDescription을 넘겨 `WaitForCompletion`을 없앤다.
  3. `CommonTooltipUI.cs:158-174`의 덧붙이기는 KeywordDictionary의 경계 판정(또는 텍스트의 `<link>` ID)과 `entry.badgeColor`를 쓴다.
  4. `CommonTooltipUI.prefab`에서 `KeywordTooltipController`, 빈 `LocalizeStringEvent`, `LocalizedSkillText`를 지우고 `LocalizedSkillText.cs`를 지운다. 지역화 람다는 `s => descriptionText.text = KeywordHighlighter.ApplyTags(s, keywordDictionary)`로 바꾼다.
  5. `CommonTooltipUI.Show(data, owner)`/`Hide(owner)`(현재 소유자일 때만 닫음)를 만들고, 창 전체 닫기와 씬 이탈은 `HideAll`로 한다.
  6. `UpdatePosition`은 마우스 위치와 패널 rect 크기가 그대로면 건너뛴다.
  7. KeywordDictionary에 로케일별 캐시를 두고 `SelectedLocaleChanged`에서 무효화한다.
  8. `Tooltip.name`·`price`와 `NPCBase.name`을 `title`·`caption`·`displayName`으로 바꾸고 `[FormerlySerializedAs]`로 기존 값을 보존한다.
- **효과**: 키워드 판정 규칙이 3개에서 1개로 준다. 약 60줄과 파일 1개(31줄), 프리팹 컴포넌트 3개를 지운다. 엉뚱한 출처가 툴팁을 끄는 유형의 버그가 사라지고, 툴팁 표시 중 마우스가 멈춰 있으면 프레임 할당이 0이 된다.
- **작업량**: M
- **선행·주의**: 1단계 없이 2단계를 하면 보상 카드 회귀가 난다. 8단계는 프리팹 3개와 씬 값을 `FormerlySerializedAs`로 보존한다.
- **검증**: `-Suite Typography`(라벨·언어 선택), `-Suite UIResolution`(버튼 입력 위치). 수동 확인: 보상 카드 키워드 호버(스크롤 밖 링크 무시), 설명창 키워드, 언어를 영어로 바꾼 뒤 툴팁.

#### C-012 · 키워드 툴팁이 세 군데에서 따로 구현돼 있고 판정이 서로 다르다(링크 vs 부분 문자열)
- **심각도·검증**: medium · 확인
- **함께 보고됨**: C-085(low · 확인, 같은 3중 구현), C-137(low · 개연, RewardCard 매 프레임 폴링·동기 대기), C-154(low · 개연, 키워드 호버 시 WaitForCompletion — 키워드 ID가 바뀔 때만 호출되고 `m_PreloadBehavior` 1이라 대개 즉시 반환, 실제 프레임 튐은 미확인)
- **위치**: `Assets/Scripts/UI/Common/CommonTooltipUI.cs:158-174`. 관련: `Assets/Scripts/UI/Reward/RewardCard.cs:134-194`(폴링 `:142`·`:145`, 대기 `:186-193`), `Assets/Scripts/UI/Common/KeywordTooltipController.cs:29-71`, `Assets/Scripts/Localization/KeywordHighlighter.cs:37-39`
- **문제(왜)**: 덧붙이기는 단순 `Contains`라 하이라이터가 일부러 피한 부분 일치('충격파' 속 '격파')에도 반응한다. 또 첫 키워드 하나만 붙이고, 색이 `#E24B4A`로 하드코딩돼 있고, 현지화되지 않은 원문 `data.description`을 검사한다. `RewardCard`는 키워드 설명을 description으로 넘기므로 덧붙이기 검사를 다시 거쳐 다른 키워드 설명이 꼬리로 붙을 수 있다. 호버 감지 두 벌은 좌표 변환도 다르다(`PointerForCanvas` vs `eventData.position`).
- **근거**: `if (... data.description.Contains(keyword)) { descriptionText.text += $"\n\n<color=#E24B4A>[{kTitle}]</color>\n{kDesc}"; break; }`
- **고치는 법**: 테마 9의 1~3단계.
- **효과**: 판정 규칙 1개, 약 60줄 감소, 보상 카드의 매 프레임 링크 검사와 동기 대기 제거.
- **작업량**: M

#### C-071 · CommonTooltipUI 프리팹의 키워드 배선은 셋 중 둘이 죽어 있고, 지역화 설명은 키워드 하이라이트를 건너뛴다
- **심각도·검증**: low · 확인
- **함께 보고됨**: C-067(low · 확인, KeywordTooltipController가 raycast 차단으로 동작 불가하고 닫힐 때 Hide 재진입), C-075(low · 확인, LocalizedSkillText는 연결된 이벤트가 발화하지 않는 죽은 컴포넌트)
- **위치**: `Assets/Scripts/UI/Common/CommonTooltipUI.cs:63-66`(`blocksRaycasts = false`), `:122-128`. 관련: `Assets/Prefabs/UI/Hand Slot Selection/CommonTooltipUI.prefab:143-164`('Desc Text'), `:322-343`(빈 LocalizeStringEvent), `Assets/Scripts/Localization/LocalizedSkillText.cs`, `KeywordTooltipController.cs:80-85`
- **문제(왜)**: 패널이 레이캐스트를 막아 'Desc Text'의 KeywordTooltipController는 포인터 이벤트를 받지 못한다. 그런데 OnDisable은 툴팁이 닫힐 때마다 Hide를 다시 부른다(C-067). 루트의 LocalizeStringEvent는 테이블 이름과 키가 비어 있어 발화하지 않으므로 LocalizedSkillText는 동작하지 않는다(C-075). 런타임 람다는 하이라이터를 거치지 않아 지역화 설명에 `<link>`와 색 태그가 붙지 않는다.
- **고치는 법**: 테마 9의 4단계. SkillExplainUI.prefab의 KeywordTooltipController 두 개는 유지한다.
- **효과**: 죽은 컴포넌트 3개와 파일 1개(31줄)를 지운다. 지역화 키워드 설명도 일반 설명과 같은 하이라이트를 받는다.
- **작업량**: S

#### C-123 · 공용 툴팁에 소유권이 없어 아무 트리거의 OnDisable/Exit가 다른 출처의 툴팁을 끈다
- **심각도·검증**: low · 개연(실제 순서 재현은 확인하지 못했다. PouchUI·SkillExplainUI 등은 창 전환 때 의도적으로 Hide를 부른다)
- **함께 보고됨**: C-129(low · 개연, 같은 문제)
- **위치**: `Assets/Scripts/UI/Common/SkillTooltipTrigger.cs:33-44`. 관련: `KeywordTooltipController.cs:39-40`·`:73-85`, `RewardCard.cs:151`·`:196-202`, `CommonTooltipUI.cs:182-186`
- **문제(왜)**: 설명창의 키워드 라벨이나 HUD 스킬 아이콘 트리거 하나가 꺼지면 그 트리거가 띄운 적 없는 툴팁(예: 보상 카드 키워드 설명)까지 닫힌다. 반대로 KeywordTooltipController와 RewardCard는 같은 링크면 다시 띄우지 않으므로, 남이 닫은 뒤 같은 링크 위에 마우스가 있어도 툴팁이 돌아오지 않는다.
- **고치는 법**: 테마 9의 5단계.
- **효과**: 엉뚱한 출처가 툴팁을 끄는 버그 유형이 사라진다. 변경은 약 10줄이다.
- **작업량**: S

#### C-065 · Tooltip.name과 NPCBase.name이 new로 Object.name을 가리고, price 칸은 '분해 중' 진행 문구에 쓰인다
- **심각도·검증**: low · 확인
- **위치**: `Assets/Scripts/UI/Common/Tooltip.cs:6-7`. 관련: `Assets/Scripts/NPC/NPCBase.cs:23`, `Assets/Scripts/World/GroundItem.cs:224`, `PixelRenderBenchmark.cs:826`
- **문제(왜)**: 정적 타입에 따라 `.name`이 GameObject 이름이 되기도 하고 TMP·표시 문자열이 되기도 해서, 형 변환 하나로 의미가 바뀐다. price라는 이름은 실제 용도(보조 상태 문구)와 다르다.
- **고치는 법**: 테마 9의 8단계.
- **효과**: Object.name 은닉 2곳이 없어지고 호출부 약 10곳의 의미가 분명해진다.
- **작업량**: S

#### C-068 · 공용 툴팁이 떠 있는 동안 매 프레임 GC 할당과 위치 재설정이 일어난다
- **심각도·검증**: low · 확인(주장 일부 반박: '여기만 레거시 Input'은 틀렸다. RewardCard·SkillExplainUI·MouseManager·CameraTargetController도 쓴다. 입력 API 교체는 프로젝트 전반 문제라 범위에서 뺐다)
- **위치**: `Assets/Scripts/UI/Common/CommonTooltipUI.cs:73-79`, `:192`, `:195`, `:205`
- **문제(왜)**: 마우스가 멈춰 있어도 툴팁이 보이는 동안 `CalculateRelativeRectTransformBounds`가 매 프레임 배열을 할당하고, position 쓰기로 캔버스가 다시 배치된다.
- **고치는 법**: 테마 9의 6단계. bounds는 `tooltipPanel.rect`로 계산한다.
- **효과**: 마우스가 멈춰 있으면 프레임당 할당과 RectTransform 쓰기가 0이 된다.
- **작업량**: S

#### C-119 · KeywordHighlighter가 호출할 때마다 사전 전체를 다시 번역하고 사전·정렬·정규식을 새로 만든다
- **심각도·검증**: low · 개연(주장 일부 반박: 항목 7개, UI를 열 때만 호출되므로 할당은 무시할 수준이다. KeywordDictionary null 원소 NRE 주장은 맞지 않다)
- **위치**: `Assets/Scripts/Localization/KeywordHighlighter.cs:21-46`. 관련: `KeywordDictionary.cs:33`, `SkillExplainUI.cs`, `RewardCard.cs`
- **문제(왜)**: 실제 위험은 첫 호출의 `GetLocalizedString` 동기 로드 정도다. 캐시가 없어 언어를 바꿨을 때 반영 시점이 불명확하다.
- **고치는 법**: 테마 9의 7단계.
- **효과**: 첫 열림의 동기 로드 위험이 줄고 언어 변경 반영 시점이 명확해진다. 할당 감소는 체감되지 않는다.
- **작업량**: S

---

### 테마 10 — 연출 파이프라인 지뢰 제거 (우선순위 10)

- **무엇**: cue 배열 크기를 enum 최대값으로 계산한다. LowHealth 레시피 누락 시의 NRE를 막고 디더 전역값 갱신 지점을 하나로 모은다. PlayerFeedback의 상태 추적을 초기화하고 early return 위로 옮긴다. 전투 피드백 구독을 정적 초기화로 옮긴다.
- **왜**: 연출 번호를 하나 추가하는 순간 플레이어 공격 피해가 들어가지 않게 되는 지뢰가 있다(`ResolvedHit`가 `CharacterHealth.ApplyDamage` 안에서 try 없이 동기 실행된다). 로딩 직후와 입력 차단 해제 직후에는 거짓 '준비됨' 신호가 난다.
- **어떻게**:
  1. `PolishFeedback.cs:15-16`을 `static readonly int CueCount = Enum.GetValues(typeof(FeedbackCue)).Cast<int>().Max() + 1;` 기반으로 바꾼다.
  2. `FeedbackOverlay.cs:157`의 LowHealth 레시피를 루프 밖에서 한 번 구하고 null이면 `Color.clear`를 쓴다. 디더 전역값 갱신은 PolishFeedback 카탈로그 로드와 제작실 적용 콜백 한 곳으로 모으고 `ScreenCurtain.LateUpdate`를 지운다. 이때 제작실 실시간 편집 반영 경로가 살아 있는지 확인한다. 셰이더 키는 `Shader.PropertyToID`로 캐시한다.
  3. `PlayerFeedback.OnEnable`에서 `charges`·`ready`를 현재 값으로 초기화하고 그 프레임은 비교를 건너뛴다. 상태 갱신을 `:62` early return 위로 옮기고 `Play`만 건너뛴다. `:82-84`와 `minionReady`를 지운다.
  4. `PolishFeedback`에 `[RuntimeInitializeOnLoadMethod(SubsystemRegistration)]` 정적 초기화를 두고 `ResolvedHit`·`Killed`를 한 번만 구독한다(해제 후 재구독). `PlayerFeedback`에는 플레이어 전용 신호만 남긴다.
- **효과**: 전투 피해 경로를 깨는 잠재 지뢰 1개, 매 프레임 NRE 가능성 1개, 거짓 신호 2종이 사라진다. 죽은 분기 3줄을 지운다.
- **작업량**: S
- **선행·주의**: 4단계는 도메인 리로드가 켜져 있다는 전제(1.2절) 위에서 정적 구독이 플레이마다 다시 설정된다.
- **검증**: `-Suite CombatPolish`, `-Suite Combat`. 수동 확인: 씬 로드 직후 첫 프레임에 DashReady 연출이 없는지, 대화 중 대시 후 해제했을 때 DashEnd가 몰려 나오지 않는지 본다.

#### C-079 · PlayerFeedback이 스폰 직후 '대시 준비'·'스킬 준비' 신호를 잘못 내고, 소환수 준비 분기는 죽은 코드다
- **심각도·검증**: low · 확인
- **위치**: `Assets/Scripts/Effect/PlayerFeedback.cs:13-14`, `:16-24`(OnEnable에 초기화 없음), `:76-77`, `:80-81`, `:82-84`
- **문제(왜)**: 씬을 로드하거나 플레이어를 스폰한 첫 LateUpdate에서 `charges`가 0이고 `ready`가 false다. 그래서 실제로 충전된 일이 없는데도 DashReady·SkillReady 연출과 화면 펄스가 나간다. `:82`의 `basicReady=false`는 상수라 그 아래 분기는 실행되지 않는다.
- **고치는 법**: 테마 10의 3단계.
- **효과**: 로딩 직후의 거짓 준비 신호와 죽은 코드가 없어진다.
- **작업량**: S

#### C-113 · cue별 쿨다운 배열 크기가 마지막 enum 값(LastEnemyImpact)에 묶여 있어 새 cue를 추가하면 피해 적용이 중단된다
- **심각도·검증**: low · 개연(지금은 실패하지 않는 잠재 지뢰)
- **위치**: `Assets/Scripts/Effect/PolishFeedback.cs:15-16`, `:47`, `:52`, `:79-80`. 관련: `Assets/Scripts/Effect/FeedbackCatalog.cs:40`, `Assets/Scripts/Combat/DamageEventBus.cs:55-58`, `Assets/Scripts/Entities/CharacterHealth.cs:237`
- **문제(왜)**: FeedbackCue 뒤에 105번 같은 값을 추가하면 Play·PlaySound에서 IndexOutOfRangeException이 난다. Play는 ResolvedHit 안에서 불리고, ResolvedHit는 `ApplyDamage :237`에서 try 없이 동기 실행된다. 그래서 그 뒤의 쉴드·방어·HP 차감이 통째로 건너뛰어져 플레이어 공격 피해가 들어가지 않는다. 'LastEnemyImpact'라는 이름이 배열 크기 표식이라는 사실이 드러나지 않는다.
- **근거**: `private static readonly float[] next = new float[(int)FeedbackCue.LastEnemyImpact + 1];`
- **고치는 법**: 테마 10의 1단계(또는 `Dictionary<FeedbackCue,float>`).
- **효과**: 연출 번호를 추가해도 전투 피해 경로가 깨지지 않는다.
- **작업량**: S

#### C-114 · FeedbackOverlay가 LowHealth 항목이 없으면 매 프레임 NRE가 나고, 디더 전역값을 두 곳에서 매 프레임 갱신한다
- **심각도·검증**: low · 개연(주장 일부 반박: ScreenCurtain이 DDOL로 매 프레임 같은 값을 써서 '오버레이 없는 씬에서 반영 안 됨'은 대부분 성립하지 않고, SetGlobalFloat 비용은 무시할 수준이다. 두 벌의 위치 계산은 의도된 설계다)
- **함께 보고됨**: C-128(low · 개연, '하는 일은 딱 하나'라는 ScreenCurtain이 디더 전역값을 갱신하는 숨은 결합)
- **위치**: `Assets/Scripts/Effect/FeedbackOverlay.cs:117`, `:157`. 관련: `Assets/Scripts/UI/Common/ScreenCurtain.cs:62`, `Assets/Scripts/Effect/PolishFeedback.cs:25`
- **문제(왜)**: 카탈로그에서 40번(LowHealth) 항목이 빠지면 `:157`이 평상시(hurt ≤ low)마다 NRE를 던져 Update가 중단되고, 획득·회복 표시도 함께 멈춘다. 디더 갱신 지점이 두 곳이라 디더 버그를 추적할 때 원인을 찾기 어렵다. 이 폴링은 제작실 DATA 실시간 편집을 반영하려는 의도로 보인다.
- **근거**: `var color=hurt>low?hurtRecipe.color:catalog.Find(FeedbackCue.LowHealth).color;`
- **고치는 법**: 테마 10의 2단계.
- **효과**: 레시피 누락 시 오버레이가 멈추지 않고, 숨은 의존 1개가 없어진다.
- **작업량**: S

#### C-115 · 전역 전투 피드백(ResolvedHit·Killed) 구독이 PlayerFeedback의 활성 상태에 묶여 있다
- **심각도·검증**: low · 개연(정상 플레이 중 플레이어가 비활성인 상태로 적이 죽는 경로는 확인하지 못했다)
- **위치**: `Assets/Scripts/Effect/PlayerFeedback.cs:19-20`, `:27-28`. 관련: `Assets/Scripts/Effect/PolishFeedback.cs:251-262`, `InventoryManager.cs:337`(RewardOrigin)
- **문제(왜)**: 적 처치음, 처치 위치(보상을 떨어뜨릴 위치), 모든 타격 연출이 플레이어 오브젝트의 한 컴포넌트가 켜져 있을 때만 동작한다. PlayerFeedback이 없는 시험 장면에서는 조용히 빠지고, 둘이면 두 번 나간다.
- **고치는 법**: 테마 10의 4단계.
- **효과**: 전투 피드백과 보상 위치가 플레이어 컴포넌트의 생명주기와 무관하게 동작한다.
- **작업량**: S

#### C-116 · 입력이 막힌 동안 PlayerFeedback이 대시·충전·스킬 준비 상태를 갱신하지 않는다
- **심각도·검증**: low · 개연(대시 도중 입력이 막히는 경로는 확인하지 못했다. DashEnd는 '엉뚱한 위치'가 아니라 늦게 발동한다)
- **위치**: `Assets/Scripts/Effect/PlayerFeedback.cs:62`(early return), `:77`, `:81`, `:90`
- **문제(왜)**: 대시 중 대화·컷신으로 입력이 막히면 `dashing`이 true로 남아, 풀린 첫 프레임에 DashEnd(소리 포함)가 늦게 난다. 막힌 동안 충전이 오르면 풀린 직후 DashReady·SkillReady가 몰려 뜬다.
- **고치는 법**: 테마 10의 3단계에서 함께 처리한다.
- **효과**: 입력 차단 전후의 연출 오발이 사라진다.
- **작업량**: S

---

### 테마 11 — Unity null·정적 상태 규약 (우선순위 11)

- **무엇**: `GetComponent<T>() ?? AddComponent<T>()`를 `TryGetComponent`로 바꾼다. 정리 코드가 없는 수제 싱글턴에만 해제를 넣는다. 실패를 기억하는 캐시 플래그를 리셋한다. 팔레트 경로·조회 함수를 하나로 모은다. 정적 타일맵 집합을 씬 언로드 때 비우고, PouchUI Instance의 소유를 확인한다.
- **왜**: C#의 `??`는 UnityEngine.Object의 가짜 null을 보지 않아 에디터와 빌드의 동작이 달라질 수 있다. 정적 캐시와 Instance 정리 규칙이 클래스마다 다르다. 단, 1.2절대로 도메인 리로드가 켜져 있어 '플레이 세션 사이에 낡은 정적 값이 남는다'는 주장은 지금은 재현되지 않는다. 이 테마의 효과는 규약 통일과 설정 변경에 대한 대비다.
- **어떻게**:
  1. 21곳(git grep 기준, 원 보고 24곳)을 `if (!x.TryGetComponent(out T c)) c = x.gameObject.AddComponent<T>();`로 일괄 치환한다. 같은 이유로 `colorConfig ??=` 같은 Unity 객체 null 병합도 쓰지 않는다.
  2. OnDestroy 해제가 없는 수제 싱글턴(UISoundController 등)에만 해제를 더한다. `ScreenCurtain`은 지금처럼 스스로 DontDestroyOnLoad하는 수제 싱글턴으로 둔다(Phase 4 wave 4에서 `Singleton<T>`의 `persistAcrossScenes`를 지웠다). HitStopManager·SceneLoader·BossCounterPipsUI는 그대로 둔다.
  3. `StatusEffectPalette._sharedResolved`와 `BaseHitBox._colorConfigLoaded`에 SubsystemRegistration 리셋을 더해 다른 캐시(StatusRules·UISoundSettings·WorldFloorMask·PolishFeedback.Reset)와 규약을 맞춘다.
  4. 팔레트 경로 상수 하나(예: `WorldAtmosphere.PalettePath`)를 두고 8곳이 참조한다. `TextMotionLibrary.PaletteColor`를 유일한 CPU 조회 함수로 두고 `FloorPortalGraphic.TravelColor`·`WorkshopUI.PaletteAt`가 이를 쓴다.
  5. `CameraRoomBounds.Init`에 `SceneManager.sceneUnloaded` 구독을 더해 `compressed.Clear(); current = null;`(`SpriteGroundContacts.cs:21-25`와 같은 방식).
  6. `PouchUI.Awake`는 `if (Instance == null) Instance = this;`로 바꾸고, IsOpen 변경은 `Instance == this`일 때만 한다.
- **효과**: 에디터·빌드 동작 차이 위험 21곳이 사라진다. 팔레트 경로가 8곳에서 1곳으로 준다. 중복 조회 약 20줄과 생명주기 보일러플레이트 약 20줄을 지운다. 미리보기 주머니가 게임 주머니의 입력 차단을 바꾸는 경로가 사라진다.
- **작업량**: M
- **선행·주의**: 1단계는 기계적 치환이지만 21곳이 Rendering·UI 밖(MapGenerator·Projectile·GroundItem 등)에도 있다. 한 커밋에 모으되 스위트를 넓게 돌린다.
- **검증**: 오프라인 컴파일, `-Suite Workshop`(제작실 아이템 화면 주머니 미리보기와 실제 V키), `-Suite Presentation`, `-Suite Baseline`.

#### C-022 · `GetComponent<T>() ?? AddComponent<T>()` 패턴이 Unity 객체 null 판정을 우회한다
- **심각도·검증**: medium · 개연(Unity 6 에디터에서 GetComponent가 가짜 null 객체를 실제로 돌려주는지는 확인하지 못했다)
- **위치**: `Assets/Scripts/UI/State/HudMotionElement.cs:53`, `Assets/Scripts/UI/State/PlayerStateUI.cs:146`, 프로젝트 전체 21곳(git grep)
- **문제(왜)**: `??`는 UnityEngine.Object의 `== null` 오버로드를 쓰지 않는다. 에디터의 가짜 null 객체를 '있음'으로 보고 AddComponent를 건너뛰면, 이후의 순수 C# 멤버 대입이 예외 없이 죽은 객체에 들어간다. 그러면 HUD 모션이 에디터에서만 조용히 빠질 수 있다. 두 HUD 컴포넌트는 프리팹 참조가 0이라 항상 이 런타임 추가 경로를 탄다.
- **근거**: `var item = target.GetComponent<HudMotionElement>() ?? target.gameObject.AddComponent<HudMotionElement>();`
- **고치는 법**: 테마 11의 1단계. 가능하면 프리팹에 미리 붙여 AddComponent 경로를 없앤다.
- **효과**: 에디터와 빌드의 동작 차이 위험이 사라진다.
- **작업량**: S

#### C-038 · 효과 팔레트 로드가 같은 경로 문자열로 8곳에 복제되어 있고, 두 곳은 픽셀을 영구 캐시한다
- **심각도·검증**: low · 확인(주장 일부 반박: 도메인 리로드가 켜져 있어 '다음 재생에서 옛 색'은 재현되지 않는다. 팔레트 png가 isReadable 1이라 '읽기 불가 시 매 프레임 Load·포털 NRE'도 현재 데이터에서는 성립하지 않는다)
- **함께 보고됨**: C-069(low · 확인, CPU 조회 3벌 — 버그 주장은 반박됨), C-134(low · 개연, 정적 캐시 리셋 부재)
- **위치**: `Assets/Scripts/UI/Text/TextMotionLibrary.cs:57-72`. 관련: `Assets/Scripts/World/Workshop/Window/WorkshopUI.cs:437-448`, `Assets/Scripts/UI/Menu/FloorPortalGraphic.cs:25-30`, `Assets/Scripts/Effect/WorldSparkField.cs:122`, `Assets/Scripts/Player/PlayerOcclusionMist.cs:44`, `Assets/Scripts/Rendering/FrameEdgeMist.cs:31`, `Assets/Scripts/Rendering/PixelFramePresentation.cs:64`, `Assets/Scripts/Rendering/WorldAtmosphere.cs:86`, `Assets/Scripts/UI/Text/CombatTextBurstField.cs:42`
- **문제(왜)**: AGENTS.md에서 효과 기준 색은 necrohanderPalette 하나다. 그런데 경로가 8곳에 흩어져 있어 이름이나 위치를 바꾸면 일부만 고쳐지고, 나머지는 조용히 fallback 색으로 바뀐다. '왼쪽 위 원점' 조회가 세 구현에 따로 복사돼 있고 실패 처리도 다르다(TextMotionLibrary는 매 호출 재시도, FloorPortalGraphic은 검사 없음).
- **고치는 법**: 테마 11의 4단계. 리셋 메서드는 도메인 리로드 설정을 바꿀 때 함께 넣는다.
- **효과**: 경로 변경이 한 곳에서 끝나고 중복 조회 약 20줄이 준다. 고쳐지는 버그는 없다.
- **작업량**: S

#### C-040 · CameraRoomBounds의 static 타일맵 집합과 현재 방이 층 이동마다 파괴된 객체를 쌓는다
- **심각도·검증**: low · 확인
- **함께 보고됨**: C-120(low · 개연, '현재 방' 추적 두 갈래 — 실제로는 두 출처가 섞이지 않는다는 반박)
- **위치**: `Assets/Scripts/Managers/Camera/CameraRoomBounds.cs:19-20`, `:29`, `:93`, `:133-137`. 관련: `Assets/Scripts/Rendering/SpriteGroundContacts.cs:21-25`, `ImpactCameraOffset.cs:71-80`, `MapGenerator.cs:294`·`:391`
- **문제(왜)**: 층을 이동할 때마다 파괴된 방 타일맵 래퍼가 집합에 남아 런 동안 늘어나고, `current`가 파괴된 RoomInstance를 붙잡는다. 층마다 수십 개라 비용은 미미하고, `TryCurrent`는 Unity null 비교라 기능 문제는 없다. C-120: ImpactCameraOffset은 범위 기능이 꺼졌거나 current가 null일 때만 MapGenerator.CurrentRoom을 쓰므로 두 출처를 섞지 않는다.
- **고치는 법**: 테마 11의 5단계. 현재 방 출처 통합은 선택이다.
- **효과**: 런 안에서 파괴된 타일맵 래퍼가 남지 않는다. 체감되는 효과는 없다.
- **작업량**: S

#### C-148 · PouchUI가 Instance를 무조건 덮어쓰고, OnDisable이 소유 확인 없이 전역 IsOpen을 끈다
- **심각도·검증**: low · 개연(제작실 아이템 화면 미리보기와 실제 게임 PouchUI가 같은 세션에 공존하는지는 확인하지 못했다)
- **위치**: `Assets/Scripts/UI/Pouch/PouchUI.cs:40`, `:51`, `:54-58`, `:61`. 관련: `Assets/Scripts/World/Workshop/Window/Content/RoomWorkshopWindow.Items.cs:592`, `PlayerController.Input.cs:49`·`:96`, `PlayerController.Interaction.cs:6`
- **문제(왜)**: 정적 IsOpen은 공격·상호작용 차단에 쓰는 전역 상태다. 두 번째 PouchUI(제작실 미리보기)가 생기거나 꺼지면 실제 주머니가 열려 있어도 IsOpen이 false가 되고, Instance가 미리보기를 가리킨다. 미리보기가 파괴되면 OnDestroy가 Instance를 null로 만들어 V키가 먹지 않을 수 있다.
- **고치는 법**: 테마 11의 6단계(두 줄).
- **효과**: 미리보기나 추가 인스턴스가 게임 주머니의 열림 상태와 입력 차단을 바꾸지 않는다.
- **작업량**: S

#### C-149 · Resources 1회 로드 캐시의 '실패 기억' 플래그가 플레이 시작 때 초기화되지 않는다
- **심각도·검증**: low · 개연(도메인 리로드가 켜져 있어 현재는 재현되지 않는다)
- **위치**: `Assets/Scripts/UI/Text/StatusEffectPalette.cs:133`, `:154-157`. 관련: `Assets/Scripts/Combat/BaseHitBox.cs:17`
- **문제(왜)**: 첫 로드가 실패하면 영구히 null을 돌려준다. 같은 종류의 다른 캐시는 SubsystemRegistration에서 비우는데 이 둘만 빠져 규약이 어긋난다.
- **고치는 법**: 테마 11의 3단계.
- **효과**: 캐시 리셋 규약이 프로젝트 전체에서 같아진다.
- **작업량**: S

#### C-150 · 싱글턴을 20여 가지로 직접 구현했다
- **심각도·검증**: low · 개연(주장 일부 반박: 대표 예 HitStopManager는 OnDisable 해제와 SubsystemRegistration 리셋이 이미 있다. 도메인 리로드가 켜져 있어 세션 간 누수는 없다. '약 120줄 감소'는 과장이다)
- **함께 보고됨**: C-127(low · 개연, 범위 안 싱글턴 4개의 수제 구현과 BossHPBarUI 중복 방지 부재 — 씬당 하나라 공존 경로는 미확인)
- **위치**: `Assets/Scripts/Managers/Camera/HitStopManager.cs:21`. 관련: `Assets/Scripts/Core/Singleton.cs:14-39`, `Assets/Scripts/Audio/UISoundController.cs:26`, `Assets/Scripts/UI/Common/BossHPBarUI.cs:26-30`, `Assets/Scripts/UI/Common/ScreenCurtain.cs:41-56`, `Assets/Scripts/UI/Menu/SceneLoader.cs:58-68`, `BossCounterPipsUI.cs:28`
- **문제(왜)**: 같은 생명주기 규칙(중복 파괴, OnDestroy에서 null, DDOL)이 클래스마다 다른 방식으로 흩어져 있어, DontDestroyOnLoad 중복 시 동작이 일관되지 않다.
- **고치는 법**: 테마 11의 2단계.
- **효과**: 생명주기 보일러플레이트 약 20줄이 줄고 중복 인스턴스 처리가 하나로 맞춰진다.
- **작업량**: M

---

### 테마 12 — 렌더링 성능, 측정 먼저 (우선순위 12)

- **무엇**: 월드 분위기 패스에서 논리 격자로 양자화되는 항을 640×360 RT에 한 번만 계산한다. 정렬·그림자·가림 안개의 층 전체 순회를 줄인다. 커스텀 스프라이트 셰이더를 SRP Batcher와 호환되게 한다.
- **왜**: 세 항목 모두 코드상으로는 맞지만 **실측이 없다**(개연). 특히 C-018은 GPU 비용이 해상도 제곱에 비례하는 구조라서 RenderBudget의 하드웨어별 편차를 설명할 유력한 후보다.
- **어떻게**:
  0. 먼저 `-Suite RenderBudget`(4K·내장 GPU)으로 분위기 패스의 GPU 비중을, `-Suite Performance`로 `PixelRenderBenchmark`의 worldEntries 대비 LateUpdate ms를 측정한다. 의미 있는 값이 나온 항목만 진행한다.
  1. (C-018) SourceGlow·MistCell·CloudBank·SkyAccess를 논리 해상도 RT에 그리고, 합성 패스는 그것을 point 샘플로 읽는다. artwork·블룸·SunHighlight만 장치 해상도에서 계산한다.
  2. (C-101) GroundShadowField의 화면 밖 판정을 SampledGround 거리 컷오프로 바꾼다. 부족하면 `hasChanged` 기반 생략과 정적/동적 분리 정렬을 더한다. 문자열 SetGlobal·SetFloat는 `static readonly int` 속성 ID로 캐시한다(`PixelVectorShape.cs:9-15` 방식).
  3. (C-109) `_FieldTileAtlas`·`_MistUnlit`·`_OcclusionFog*`를 각 패스의 `UnityPerMaterial`로 옮긴다(모든 패스에서 같은 레이아웃). MPB로만 바꾸는 `_OcclusionFog*`는 Properties에서 빼 전역·MPB 전용으로 둔다. Frame Debugger의 'SRP Batcher: not compatible' 사유로 확인한다.
- **효과**(측정으로 확인된 경우): 1440p 분위기 패스 프래그먼트가 약 1/16로 준다. 정적 소품이 90%라면 세 루프의 대상 수가 약 1/10로 준다. 타일맵 SetPass가 준다. 측정 전에는 기대값일 뿐이다.
- **작업량**: L
- **선행·주의**: 테마 8 뒤에 한다(같은 `WorldAtmosphere.shader`). 시각 회귀 위험이 크므로 단계마다 ArtDirection 캡처를 비교한다.
- **검증**: `-Suite RenderBudget`, `-Suite Performance`, `-Suite ArtDirection`, `-Suite CombatPolish`(혼전 성능).

#### C-018 · 월드 분위기·깊이 평면이 표시 해상도의 모든 픽셀에서 무거운 전체 화면 패스를 돌린다(결과는 논리 픽셀로 양자화)
- **심각도·검증**: medium · 개연
- **위치**: `Assets/Resources/WorldAtmosphere/WorldAtmosphere.shader:134-139`(PixelBloom `:83-90`, MistCell `:107-111`, 광원 `:47-67`). 관련: `Assets/Scripts/Rendering/WorldAtmosphere.cs:89`·`:96`·`:97`, `AtmospherePlane.hlsl:7-14`, `WorldDepthPlanes.shader`, `Assets/Settings/Renderer2D.asset:61`, `PixelFramePresentation.cs`
- **문제(왜)**: 전체 화면 평면 3장이 PixelBloom 25탭, MistCell 최대 12회 루프 × 2샘플, 광원 8개 × SkyAccess 3샘플, 구름 샘플 다수를 계산한다. 그런데 `:138`이 `floor(i.world * 32)`로 대부분의 항을 논리 픽셀로 양자화한다. 1440p는 약 370만, 4K는 약 830만 프래그먼트로, 640×360(23만) 대비 16~36배의 같은 계산을 되풀이하고, 같은 논리 픽셀 안의 3×3~6×6 장치 픽셀은 거의 같은 값을 낸다.
- **고치는 법**: 테마 12의 0·1단계.
- **효과**: 측정으로 확인되면 GPU p95를 해상도와 거의 무관하게 만들 수 있다.
- **작업량**: L

#### C-101 · 층 전체의 정렬 대상을 매 프레임 전부 샘플·비교하고 화면 밖 대상까지 bounds를 계산한다
- **심각도·검증**: low · 개연(worldEntries 측정값이 Logs·Docs에 없다)
- **함께 보고됨**: C-102(low · 개연, GroundShadowField 메시 재구성과 WorldAtmosphere 문자열 속성 — 비용은 마이크로초 수준), C-107(low · 개연, WorldDepthOrder 전체 Sort — ApplyWorldOrder는 값이 같으면 쓰지 않으므로 '전체 재기록'은 과장)
- **위치**: `Assets/Scripts/Rendering/WorldDepthOrder.cs:68-96`. 관련: `Assets/Scripts/Rendering/GroundShadowField.cs:76-98`, `:143-149`, `:159-188`, `WorldAtmosphere.cs`(LateUpdate `:149-203`), `Assets/Scripts/Core/YSortableObject.cs:62-74`, `Assets/Scripts/Player/PlayerOcclusionMist.cs`
- **문제(왜)**: 방 프리팹 하나에 중첩 오브젝트가 100개 이상이고(Room_Augment.prefab: PrefabInstance 158개), 층의 방들이 끝까지 활성 상태로 남는다. 그래서 정렬·그림자·가림 안개 세 시스템이 매 프레임 층 전체를 대상으로 TransformPoint·bounds·Round를 반복한다. 역전이 하나라도 있으면 전체를 Sort한다. 그림자 메시는 매 프레임 처음부터 다시 만든다.
- **고치는 법**: 테마 12의 0·2단계.
- **효과**: 정적 소품 비율이 90%라면 세 루프의 대상 수가 약 1/10로 준다(측정 필요).
- **작업량**: M

#### C-109 · WorldPixelSprite·PixelFeedbackSprite가 머티리얼 속성을 UnityPerMaterial 밖에 선언해 SRP Batcher와 호환되지 않는다
- **심각도·검증**: low · 개연
- **함께 보고됨**: C-099(low · 개연, 같은 문제와 TreeCanopyLit. 혼전 CPU p95 8.9ms에 측정할 만한 변화는 기대하기 어렵다는 검증 의견)
- **위치**: `Assets/Shaders/PixelArt/TilePixelGrid.hlsl:3-4`. 관련: `Assets/Shaders/PixelArt/OcclusionMist.hlsl:3-6`, `Assets/Resources/WorldAtmosphere/WorldPixelSprite.shader:6-8`(Properties), `:75`, `:87-89`(CBUFFER에 `_Color`만), `:154-322`(URP Sprite-Lit 3패스 포크), `Assets/Shaders/Feedback/PixelFeedbackSprite.shader:5`·`:33`, `Assets/Shaders/PixelArt/TreeCanopyLit.shader`, `UniversalRP.asset:72`(`m_UseSRPBatcher: 1`)
- **문제(왜)**: 머티리얼 속성이 CBUFFER 밖에 있으면 그 셰이더는 SRP Batcher 비호환으로 처리된다. 타일맵(WorldTilePixels.mat), 가림 안개 변형 머티리얼, 피드백 스프라이트가 SRP 배칭에서 빠진다. 원본 Sprite-Lit-Default가 '레이아웃을 ifdef하지 말라'고 둔 계약을 이 확장이 깼다. 또한 WorldPixelSprite는 URP 템플릿 포크라 URP 업그레이드를 따라가지 못한다.
- **고치는 법**: 테마 12의 3단계.
- **효과**: 렌더 스레드 SetPass 비용이 준다(크기는 측정 필요).
- **작업량**: S

---

### 테마 13 — 렌더 리그 견고성·책임 분리 (우선순위 13)

- **무엇**: 렌더 리그가 하던 UI 호버 주입을 UI 쪽으로 옮기고(정책은 유지), 바인딩되지 않은 Overlay 캔버스를 자동으로 바인드한다. PixelText 루프에 null 가드를 두고, 기본 크기를 결정적으로 만든다. SceneGround를 명시적 출처로 고르고, 잔재 멤버와 중복 표를 정리한다.
- **왜**: 화면 출력 클래스가 UI 포커스 정책을 숨겨 주입하고, 새 UI는 바인더를 기억해야 한다는 숨은 계약이 있다. 라벨 하나의 결함이 텍스트 시스템 전체로 번질 수 있다. 같은 프리팹의 글꼴 크기가 실행 순서에 따라 달라질 수 있고, SceneGround 선택이 계층 순서에 우연히 의존한다.
- **어떻게**:
  1. `PixelArtUpscaleRig.cs:87-101`의 폴링 블록을 `UIHoverMotion` 파일의 `RuntimeInitializeOnLoadMethod` + 정적 틱으로 옮긴다(동작 불변). `allSelectableCount`가 바뀔 때만 스캔한다. `UIChrome.Button`에서는 UIHoverMotion이 덮어쓸 highlighted/selected/pressed 스프라이트 지정을 빼고 disabledSprite는 남긴다. 생성 지점마다 붙이는 방식은 새 컨트롤이 빠질 위험이 있어 권하지 않는다.
  2. 같은 틱에서 `renderMode == Overlay && canvas != presentation.Canvas`인 루트 캔버스를 찾으면 `BindCanvas`를 부르고 개발 빌드에서 경고한다.
  3. `PixelText.PrepareForRender` 첫 줄을 `if (text == null || !text.isActiveAndEnabled) return;`으로 바꾼다.
  4. `logicalSize` 0인 라벨 61개에 값을 명시하고, 0 경로는 에디터 경고로 바꾼다(또는 preferredPixels 계산에서 애니메이션·줌 성분을 뺀다).
  5. `WorldPixelAlignment`는 MapGenerator가 있으면 `globalGroundTilemap`을, 없으면 RoomInstance 하위를 제외한 첫 'Ground'에서 break한다. 정렬 기준 tilemap도 같은 Ground로 통일한다.
  6. `MembershipVersion` 3줄을 지우고, `contactSeatPixels`를 const로 바꾸고, `MissingGlyphs`를 `#if UNITY_EDITOR || LEVEL_WORKSHOP`로 감싼다.
  7. 글꼴 크기 표를 PixelText에 하나 두고 PixelTypographyCheck가 참조한다.
  8. `PixelActorMotion:52`·`:171`을 `PixelViewport.WorldUnitsPerPixel`로 바꾼다.
- **효과**: 숨은 계약 2개(호버 주입 위치, Overlay 캔버스)가 드러난다. 텍스트 시스템의 장애 전파 경로 1개를 차단하고, 글꼴 크기의 비결정성과 계층 순서 의존 1개를 없앤다. 약 10줄을 지우고 중복 표 3개를 정리한다.
- **작업량**: M
- **선행·주의**: 1·2단계는 동작을 바꾸지 않는 이동이다. 4단계는 라벨 61개의 크기가 현재 '우연히' 결정된 값과 달라질 수 있으니 Typography 결과를 비교한다.
- **검증**: `-Suite Typography`(라벨 크기·아틀라스), `-Suite UIResolution`, `-Suite World`(SceneGround·안개 마스크), `-Suite ArtDirection`, `Tools > 제작실 > 자동 점검`(제작실 버튼 호버).

#### C-093 · 죽은·잔재 멤버(MembershipVersion, 쓰이지 않는 직렬화 칸, 릴리스에 들어가는 제작실 전용 API)
- **처리(Phase 3 wave 1, 2026-12-07)**: 완료. `WorldDepthOrder.MembershipVersion` 삭제.
- **심각도·검증**: low · 확인(주장 일부 반박: `CanvasToGamePoint`의 `screen`은 false 분기에서 실제로 쓰이고, `OutputSize`는 에디터 패널이 쓴다)
- **함께 보고됨**: C-097(low · 확인, GroundShadowField.contactSeatPixels는 런타임 AddComponent로만 생겨 직렬화 값이 조절되지 않는다)
- **위치**: `Assets/Scripts/Rendering/WorldDepthOrder.cs:21`·`:30`·`:60`. 관련: `Assets/Scripts/Rendering/GroundShadowField.cs:11-12`(읽는 곳 `:173`), `WorldAtmosphere.cs:81`, `Assets/Scripts/Rendering/PixelText.cs:177-189`(MissingGlyphs)
- **문제(왜)**: `MembershipVersion`은 증가만 하고 읽는 곳이 없다. `contactSeatPixels`는 툴팁이 아티스트 조절값처럼 보이지만, 컴포넌트가 AddComponent로만 생겨 저장될 에셋이 없다. 플레이 중 인스펙터에서 바꾼 값은 사라지고 항상 1.5로 돌아간다(C-097). `MissingGlyphs`는 제작실 창에서만 쓰는데 배포판에 컴파일된다.
- **고치는 법**: 테마 13의 6단계. 조절이 필요하면 그때 CameraSettingsSO로 옮긴다.
- **효과**: 약 10줄 삭제, 가짜 조절 칸 1개 제거, 배포판 경계 정리.
- **작업량**: S

#### C-094 · 픽셀 글꼴 크기 표(Micro·Small·Body·Emphasis·Large)가 4곳에 중복
- **심각도·검증**: low · 확인
- **위치**: `Assets/Scripts/Rendering/PixelText.cs:159-174`. 관련: `Assets/Editor/UI/PixelFontAssetBuilder.cs:29-33`, `PixelTypographyCheck.cs:21`, `Assets/Editor/Map/WorkshopBuild.cs:75-77`
- **문제(왜)**: 단계를 추가하거나 바꾸면 런타임 선택, 아틀라스 굽기, 검사, 카탈로그 중 하나만 바뀌어 글리프 누락이나 잘못된 아틀라스 선택이 생긴다.
- **고치는 법**: 테마 13의 7단계. 굽기 쪽은 원본 폰트명이 추가로 필요하므로 같은 표에 폰트명 칸을 넣을 때만 합친다.
- **효과**: 글꼴 단계 정의가 한 곳으로 모인다.
- **작업량**: S

#### C-096 · 월드 유닛/픽셀 계산이 PixelViewport.WorldUnitsPerPixel을 두고 따로 인라인돼 있다
- **심각도·검증**: low · 확인
- **위치**: `Assets/Scripts/Rendering/PixelActorMotion.cs:52`, `:171`. 관련: `PixelViewport.cs:41-48`
- **문제(왜)**: 지금은 사실상 같은 값이지만, 줌이나 렌즈 처리가 바뀌면 한쪽만 고쳐져 액터 반동과 정렬 스냅이 서로 다른 픽셀 크기를 쓰게 된다. `WorldPixelAlignment.cs:47`은 다른 식이라 제외한다.
- **고치는 법**: 테마 13의 8단계.
- **효과**: 픽셀 크기 정의가 한 곳으로 모인다.
- **작업량**: S

#### C-100 · 렌더 리그가 0.2초마다 모든 Selectable에 UIHoverMotion을 몰래 붙이고, 그 Awake가 저작된 버튼 전환을 덮어쓴다
- **심각도·검증**: low · 개연(주장 일부 반박: AGENTS.md의 '선택과 호버는 같은 윤곽' 규칙에 따른 **의도된 전역 정책**이다. 주입 전 하이라이트 틴트가 남는다는 주장과 fallback 동안 매 프레임 BindScene 한다는 주장(C-145)은 틀렸다. 성능 이득은 거의 없다)
- **함께 보고됨**: C-124(low · 개연), C-145(low · 개연), C-147(low · 개연) — 모두 같은 폴링 주입을 다른 관점에서 본 것
- **위치**: `Assets/Scripts/Rendering/PixelArtUpscaleRig.cs:87-101`(원 보고 `:89`). 관련: `Assets/Scripts/UI/Skin/UIHoverMotion.cs:5`, `:29-40`, `Assets/Scripts/UI/Skin/UIChrome.cs`
- **문제(왜)**: 화면 출력 담당 클래스(Rendering 폴더)가 UI 스킨 정책을 전역으로 주입하므로, 프리팹과 인스펙터에 단서가 없다. 빼고 싶은 버튼(제작실 표, 디버그 패널)을 제외할 방법도 없다. `UIChrome.Button`의 highlighted/selected/pressed 스프라이트 지정은 덮어써져 의미가 없다.
- **고치는 법**: 테마 13의 1단계.
- **효과**: 동작 변화 없이 렌더 리그에서 UI 정책이 빠지고, 숨은 결합의 위치가 드러나며, 효과 없는 전이 지정 3개가 사라진다.
- **작업량**: M

#### C-104 · 런타임에 생긴 Overlay 캔버스는 BindCanvas를 직접 부르지 않으면 게임 프레임 RawImage 아래에 깔려 보이지 않는다
- **심각도·검증**: low · 개연(현재 깨진 사례는 없다)
- **위치**: `Assets/Scripts/Rendering/PixelFramePresentation.cs:39-41`, `:57-60`. 관련: `PixelArtUpscaleRig.cs:81-82`, `:135-136`, `Assets/Scripts/UI/Tool/CanvasCameraBinder.cs`
- **문제(왜)**: 새 프리팹에 루트 Overlay 캔버스를 두고 씬 중간에 Instantiate하면 프레임 이미지 뒤에 그려져 화면에 아무것도 나오지 않는다. 오류 로그도 없다. 새 UI마다 바인더를 기억해야 하는 숨은 계약이다.
- **고치는 법**: 테마 13의 2단계.
- **효과**: '안 보이는 캔버스' 버그 유형이 없어지고 CanvasCameraBinder를 손으로 붙일 필요가 없어진다.
- **작업량**: S

#### C-105 · PixelText.Prepare 루프에 보호가 없어 라벨 하나의 예외가 그 프레임의 나머지 모든 라벨 크기 갱신을 막는다
- **심각도·검증**: low · 개연(TMP 컴포넌트만 따로 Destroy하는 경로는 확인하지 못했다)
- **위치**: `Assets/Scripts/Rendering/PixelText.cs:76-84`, `:91-92`. 관련: `PixelArtUpscaleRig.cs:43`
- **문제(왜)**: TMP 컴포넌트만 파괴되고 PixelText가 남은 오브젝트가 하나라도 있으면 매 프레임 MissingReferenceException이 나서 HashSet 순회가 끊긴다. 증상(일부 라벨 크기 이상)과 원인(다른 라벨)이 떨어져 있어 추적이 어렵다.
- **고치는 법**: 테마 13의 3단계.
- **효과**: 라벨 하나의 결함이 전체 텍스트 시스템 장애로 번지지 않는다(1줄).
- **작업량**: S

#### C-106 · PixelText의 기본 크기(logicalSize 0)가 처음 준비될 때의 순간 배율·줌으로 영구 고정된다
- **심각도·검증**: low · 개연(첫 렌더가 애니메이션과 겹치고 NearestSize 경계를 넘을 만큼 배율이 커야 한다. 실제 발생은 확인하지 못했다)
- **위치**: `Assets/Scripts/Rendering/PixelText.cs:106-109`. 관련: TryGrid `:207-212`, OnEnable `:36-45`, `Assets/Scripts/UI/Skin/UIPunch.cs`
- **문제(왜)**: logicalSize 0인 라벨(프리팹·씬에 61개)이 처음 그려지는 순간 부모가 UIPunch·슬롯 배율 애니메이션 중이거나, 월드 라벨이 방별 카메라 범위로 줌된 방에서 처음 나타나면 그 순간 값으로 비트맵 크기가 정해지고 끝까지 유지된다. 같은 프리팹이라도 10px·12px처럼 다른 크기가 될 수 있다.
- **고치는 법**: 테마 13의 4단계.
- **효과**: 같은 라벨의 글꼴 크기가 실행 순서와 무관하게 결정된다.
- **작업량**: S

#### C-108 · SceneGround를 이름 'Ground'의 마지막 일치로 고르므로 계층 순서가 바뀌면 방 프리팹의 Ground 타일맵이 잡힐 수 있다
- **심각도·검증**: low · 개연
- **위치**: `Assets/Scripts/Rendering/WorldPixelAlignment.cs:25-31`. 관련: `WorldAtmosphere.cs:132`, `RoomInstance.cs:444`, `MapGenerator.cs:1332`, `SceneLoader.cs:248`, `Room_Augment.prefab:2496`
- **문제(왜)**: BattleScene에서는 GameManager 루트(인덱스 4)가 Map/Grid/Ground(인덱스 11)보다 앞에 있어 우연히 전역 Ground가 '마지막'이 된다. 루트 순서가 바뀌거나 방 인스턴스를 Map 아래로 옮기면, 방 생성 중 BindScene이 곧 비활성될 방 Ground를 잡는다. 그러면 WorldFloorMask·WallContactShadows·ImpactCameraOffset 폴백이 엉뚱한 타일맵을 써서 층 전체의 안개 마스크, 문 장벽, 입자 충돌이 틀어진다.
- **고치는 법**: 테마 13의 5단계.
- **효과**: 계층 순서에 따라 깨지는 숨은 의존이 없어진다.
- **작업량**: S

---

### 테마 14 — 이펙트 상시 비용 (우선순위 14)

- **무엇**: 걷기 먼지를 풀링한다. 화면 밖의 FeedbackSurface를 끈다. 피해 이벤트 핫패스의 계층 탐색을 없앤다. 층 이동 Dust의 최악 크기에 상한을 둔다.
- **왜**: 플레이 내내 가장 잦은 이벤트(걸음)마다 Instantiate·Destroy와 GC가 생기고, 층 전체의 풀·횃불 수백 개가 매 프레임 Update를 돈다. 혼전 성능 예산을 상시 깎아 먹는 비용이다.
- **어떻게**:
  1. `AutoDestroyEffect`는 수명이 끝나면 `SetActive(false)` 후 `SceneEffectPool`에 반납하고, `BodyAnimationEventRelay:70`은 Take한다. 클립 길이는 Awake에서 한 번 캐시한다.
  2. `FeedbackSurface`의 Foliage·Ambient·Portal 종류에 `OnBecameVisible`/`OnBecameInvisible`로 enabled를 토글한다(드롭 연출 중에는 끄지 않는다). 또는 RoomInstance가 UpdateTileAnimationScope와 같은 범위 밖에서 끈다.
  3. `CameraManager.cs:60`은 같은 파일 OnHit(`:53`) 방식처럼 플레이어 Health 참조와 직접 비교한다. Unity 객체에 `?.`를 쓰지 않도록 테마 21의 `GameManager.Player`를 쓴다.
  4. `FloorPortalDust` 생성에 긴 변 128텍셀 상한을 둔다.
- **효과**: 걷는 동안 Instantiate/Destroy가 0회가 되고 GC 할당이 사라진다. 층당 Update 호출이 수백에서 화면 안 수십으로 준다. 피해 이벤트 핫패스의 계층 탐색이 사라지고, Dust 최악 정점 수가 약 99% 낮아진다.
- **작업량**: M
- **선행·주의**: 3단계는 테마 21(GameManager.Player)과 함께 하면 편하다.
- **검증**: `-Suite Performance`, `-Suite CombatPolish`(혼전 성능), `-Suite Presentation`(마을 걷기 먼지), 층 이동은 `-Suite RenderBudget`의 TravelStage.

#### C-073 · CameraManager가 모든 피해 이벤트마다 GetComponentInParent<PlayerController>를 호출한다
- **심각도·검증**: low · 확인(제안됐던 'CharacterHealth의 캐시된 IsPlayer 플래그'는 존재하지 않는다)
- **위치**: `Assets/Scripts/Managers/Camera/CameraManager.cs:60`(구독 `:33`). 관련: `CharacterHealth.cs`, `DPSMeter.cs`
- **문제(왜)**: 혼전에서 출혈·중독 틱까지 포함해 피해 이벤트가 초당 수백 건이 되면, 그때마다 계층을 위로 탐색하지만 결과는 거의 항상 false다. 개별 비용은 작다.
- **고치는 법**: 테마 14의 3단계.
- **효과**: 피해 이벤트 핫패스에서 계층 탐색이 사라진다.
- **작업량**: S

#### C-089 · 걷기·대시 먼지 이펙트가 걸음마다 Instantiate와 Destroy를 반복한다(준비 큐는 소비만 되고 반납되지 않음)
- **심각도·검증**: low · 확인
- **위치**: `Assets/Scripts/Effect/AutoDestroyEffect.cs:12-14`. 관련: `Assets/Scripts/Player/BodyAnimationEventRelay.cs:70-71`, `Assets/Scripts/Managers/DataManager.cs:69`, `:167-183`, `:194`, `Assets/Scripts/Effect/SceneEffectPool.cs`
- **문제(왜)**: DataManager의 준비 큐는 적 소환용 설계라 반납 경로가 없다. 그래서 먼지는 꺼내 쓴 뒤 수명이 끝나면 Destroy되고, 리필 코루틴이 몇 프레임 뒤에 다시 Instantiate한다. 걸음마다 Animator 프리팹 생성·파괴 1회씩과 `animationClips` 배열 복사(GC)가 생긴다.
- **고치는 법**: 테마 14의 1단계.
- **효과**: 걷는 동안 Instantiate/Destroy 0회, GC 할당 제거.
- **작업량**: S

#### C-112 · FeedbackSurface가 층 전체의 풀·횃불 수백 개에서 매 프레임 Update를 돈다
- **심각도·검증**: low · 개연(측정 없음)
- **위치**: `Assets/Scripts/Effect/FeedbackSurface.cs:57-87`(`:65`, `:67`, `:68`). 관련: `Grass_0.prefab`(17개 방 파일에 261개 배치), `Grass_1.prefab`(18개 파일 253개), `Torchlight.prefab`(14개 파일 33개), `MapGenerator.cs:713`(RetireFloorRooms)
- **문제(왜)**: 층의 방이 층이 끝날 때까지 활성이라 인스턴스마다 매 프레임 GameManager 조회와 position 읽기를 한다. 대부분 `visibleDistance`(12) 밖이라 곧바로 return하지만, 수백 번의 네이티브→매니지드 Update 호출 비용은 혼전 여부와 무관하게 상시 든다.
- **고치는 법**: 테마 14의 2단계. 정적 레지스트리는 필요 없다.
- **효과**: 층당 Update 호출이 크게 준다. `-Suite Performance`로 측정한다.
- **작업량**: M

#### C-130 · 층 이동 연출 도중(0.24초 지점) 포즈 캡처가 한 프레임에 몰리고, Dust 메시는 최악의 경우 약 92만 정점까지 커진다
- **심각도·검증**: low · 개연(실제 입력은 플레이어·소환수 스프라이트 범위라 보통 수천 쿼드다)
- **위치**: `Assets/Scripts/UI/Menu/FloorPortalGraphic.cs:116`(`:76-103`). 관련: `FloorPortalActor.cs:23-26`, `:33-34`, `:44-76`, `FloorPortalDust.cs:11-25`
- **문제(왜)**: 연출이 이미 그려지는 도중에 RT 할당, 메시 생성, 씬 전체 검색, Dust 메시 생성이 한 프레임에 겹친다. 포즈 경계에 큰 스프라이트(같은 정렬 레이어의 이펙트 자식 등)가 들어가면 Dust가 텍셀마다 쿼드를 만들어 수십 개 Graphic과 수십만 정점으로 커진다(이론상 최악 640×360 = 230,400쿼드).
- **고치는 법**: 테마 14의 4단계. 캡처 시점을 앞당기는 것은 포즈가 달라지지 않는지 확인한 뒤에만 한다.
- **효과**: Dust 정점 수의 최악 상한이 약 99% 낮아진다.
- **작업량**: M

---

### 테마 15 — 현지화 범위 결정 (우선순위 15)

- **무엇**: 영어 지원 범위를 먼저 정한다. 지원한다면 HUD·상점·튜토리얼·게임오버 리터럴을 StringTable로 옮긴다. 피해 숫자의 표시 문구와 분기 키를 분리한다. 로케일 판정 실패를 기록한다.
- **왜**: 옵션에서 영어를 고를 수 있는데 전투 HUD, 상점, 주머니, 설명창, 튜토리얼, 강화 상점이 한국어로 남는다. 게임 클리어 문구는 한국어 로캘에서도 영어('GameClear!')다. 단, '코드 리터럴이라 아틀라스에서 글리프가 빠진다'는 주장은 성립하지 않는다(`PixelFontAssetBuilder.CollectCharacters`가 `Assets/Scripts`의 .cs 글자를 수집한다).
- **어떻게**:
  0. 결정: 영어를 지원하지 않는다면 옵션의 언어 선택을 숨기는 것으로 끝낸다.
  1. 지원한다면 `TutorialQuestPanelController` StageLines, `GameOverManager`(직렬화 `TMP_Text` + `LocalizedString` Clear/Over 2개로 Find·리터럴 제거), `EnhanceShopNPC`·`MinionSelectNPC`, `PlayerStateUI:426-429`, `SkillExplainUI:188`·`:281`, `ShopPopupUI:169`, `ShopPopupSlot:65`, `PouchUI:164`를 Loc.T 키로 옮긴다. 콘텐츠 SO 문자열 번역 계획과 함께 세운다.
  2. `CharacterHealth:267-268`에서 popupText가 popupStr을 덮지 않게 한다(popupText는 DPSMeter가 쓰므로 유지). 호출 0인 `TriggerDamagePopup`을 지운다. 분류 키는 최소 `internal const string`으로 두 파일이 공유하고, 가능하면 `PopupKind` enum으로 바꿔 표시 문구는 스포너에서 테이블 키로 해석한다.
  3. `DialogueTableSO:187` catch에서 `Debug.LogException`을 한 번만 남긴다.
- **효과**: (지원 시) 튜토리얼·클리어·강화 상점·HUD 문구 약 50개가 번역 경로에 들어간다. 문구 번역이 연출 분기를 깨지 않는다. 콘텐츠 SO 문자열이 남아 있는 한 효과는 부분적이다.
- **작업량**: M
- **선행·주의**: 번역 범위는 사용자가 결정한다. 문구를 추가하면 `Tools > UI > Rebuild Pixel Font Atlases`로 `Assets/Resources/PixelFonts`를 갱신한다(AGENTS.md).
- **검증**: `-Suite Typography`(언어 선택·피해 숫자·라벨), `-Suite CombatPolish`(피해 숫자 색).

#### C-054 · HUD·상점·주머니·설명창 문구가 코드의 한국어 리터럴이라 영어 로케일에서 번역되지 않는다
- **심각도·검증**: low · 확인(주장 일부 반박: 프로젝트 전체 상태다. 한국어 리터럴이 있는 UI 스크립트가 45개이고 콘텐츠 SO 문자열도 미번역이라 이 파일들만 고치면 효과가 부분적이다)
- **함께 보고됨**: C-144(low · 개연, 같은 문제. 글리프 누락 주장은 성립하지 않고, 인용된 EMPTY_ 상수는 호출 0인 SetEmpty에서만 쓰인다)
- **위치**: `Assets/Scripts/UI/State/PlayerStateUI.cs:426-429`. 관련: `SkillExplainUI.cs:188`·`:281`, `ShopPopupUI.cs:169`, `ShopPopupSlot.cs:65`, `PouchUI.cs:164`, `MainMinionSelectionUI.cs:146`, `SkillExplainSlotUI.cs:55-56`, `OptionManager.cs:99`
- **문제(왜)**: 영어를 골라도 이 화면들이 한국어로 남는다. 문구를 바꿀 때마다 코드 수정과 컴파일이 필요하다. '[Space]' 같은 키 표기는 입력 맵과 연결되지 않는다.
- **고치는 법**: 테마 15의 0·1단계.
- **효과**: 범위 결정 전에는 부분적이다.
- **작업량**: M

#### C-074 · 플레이어에게 보이는 문구가 로컬라이제이션을 우회해 코드에 한국어(일부 영어)로 하드코딩돼 있다
- **심각도·검증**: low · 확인(글리프 문제는 원래 없다)
- **위치**: `Assets/Scripts/Managers/UI/TutorialQuestPanelController.cs:35-81`. 관련: `Assets/Scripts/Managers/GameOverManager.cs:33-35`, `EnhanceShopNPC.cs:57-58`·`:87`·`:192-195`, `MinionSelectNPC.cs:113`
- **문제(왜)**: 영어 로캘에서 튜토리얼 전체와 강화 상점 말풍선이 한국어로 나오고, 게임 클리어 문구는 한국어 로캘에서도 영어로 저작 문구를 덮어쓴다. `Find("Text (TMP)")`는 프리팹 계층 이름이 바뀌면 조용히 실패한다.
- **고치는 법**: 테마 15의 1단계.
- **효과**: 튜토리얼·클리어·강화 상점의 번역 공백이 해소되고 이름 탐색 1곳이 사라진다.
- **작업량**: M

#### C-126 · 피해 숫자 분류가 매직 문자열 프로토콜이다("MISS"/"Shield"/"Combo"/popupText)
- **심각도·검증**: low · 개연(주장 일부 반박: popupText는 `DPSMeter.cs:98-107`이 피해 출처·스킬 이름으로 쓰므로 지우면 안 된다. feedbackComboFinish를 켜는 경로는 popupText를 ""로 두므로 '콤보 스타일을 잃는다'는 지금 일어나지 않는다. 이 문자열을 번역하는 경로도 지금은 없다)
- **함께 보고됨**: C-151(low · 개연, 표시 문자열 "MISS"/"Shield"를 로직 키로 함께 씀)
- **위치**: `Assets/Scripts/UI/Text/FloatingTextSpawner.cs:78`, `:87-88`, `:92-100`. 관련: `Assets/Scripts/Entities/CharacterHealth.cs:165`, `:248`, `:266-270`, `:416`(TriggerDamagePopup, 호출 0), `Assets/Resources/UI/CombatText.asset`
- **문제(왜)**: 같은 문자열이 화면 문구이면서 색·글자 모션 프리셋을 고르는 키다. CharacterHealth, FloatingTextSpawner, CombatText.asset의 style id 세 곳이 오타 하나 없이 맞아야 하고 컴파일러가 잡지 못한다. 누군가 "MISS"를 '빗나감'으로 바꾸면 회피 색과 Miss 모션이 일반 피해로 떨어진다.
- **고치는 법**: 테마 15의 2단계.
- **효과**: 문구 현지화와 연출 분기가 분리되고 죽은 메서드 4줄이 사라진다. 지금 화면에 보이는 변화는 없다.
- **작업량**: M

#### C-152 · DialogueTableSO.CurrentLocaleCode의 빈 catch가 모든 예외를 삼킨다
- **심각도·검증**: low · 개연(SelectedLocale이 어떤 경우에 예외를 던지는지는 확인하지 못했다)
- **위치**: `Assets/Scripts/UI/Dialogue/DialogueTableSO.cs:187`(`:178-192`)
- **문제(왜)**: 의도는 Localization 초기화 전 예외를 조용히 넘기는 것이지만, 형식 없는 catch라 설정 누락이나 패키지 오류도 기록 없이 fallbackLocale이 된다. '영어로 바꿨는데 대사가 한국어' 문제를 추적할 단서가 없다.
- **고치는 법**: 테마 15의 3단계.
- **효과**: 로케일 판정 실패가 로그에 남는다.
- **작업량**: S

---

### 테마 16 — 연출 잔재·중복 정리 (우선순위 16)

- **무엇**: 재생 코드가 없는 연출 번호를 은퇴 표시하고 가드 연출 잔재를 지운다. 풀링 이펙트의 Release/Prewarm과 틴트 처리를 정적 헬퍼로 모은다. RenderGraph 전용 프로젝트의 호환 경로, VisualSquashStretch의 죽은 API, 이중 스위치, 타입·씬 이름 결합을 정리한다.
- **왜**: 디자이너가 제작실에서 고쳐도 아무 효과가 없는 연출 항목이 6개 더 있고, 쓰지 않는 오디오가 로딩 때 디코딩된다. 풀 규칙 3벌과 틴트 4벌은 한 곳만 고쳐지기 쉽다. 두 스위치가 AND로 걸려 한쪽만 켜면 아무 일도 일어나지 않는다.
- **어떻게**:
  1. `PolishFeedback`의 `guardCue`·`guardBursts`를 지우고(enum 값은 데이터 호환을 위해 유지), MinionReady(26)·MinionReturn(28)·ProjectileTrail(42)·HomingTrail(43)·ReflectedTrail(46)·ProjectileReflect(97)를 `RetiredCues`에 더한다. Prewarm은 은퇴 번호를 건너뛴다.
  2. `SceneEffectPool<T>`에 `Release(inst, source, cap)`·`PrewarmOne` 정적 메서드 두 개, `EffectTint.Snapshot/Restore/Apply` 정적 헬퍼 하나를 둔다. 상속 계층은 만들지 않는다(Spawn 초기화가 클래스마다 다르다).
  3. `FeedbackDistortionFeature.cs:70-80`의 Execute·scratch·Dispose를 지운다.
  4. `VisualSquashStretch`의 PlayGuard·Squash()·DematerializeWithin·기본 'Guard' 펄스를 지우고 주석을 고친다. Play에서 이름이 맞는 펄스가 없으면 에디터 경고를 한 번 남긴다.
  5. `EnemyMinionDataSO`에 `FeedbackCue deathCue = EnemyDeath` 칸을 두고(사자탈만 SplitDeath) Killed가 이를 쓴다. 상자 상태 이름은 `Animator.StringToHash` 상수로 둔다.
  6. `ExistingEnabled` 검사 4곳(CameraManager `:163-164`·`:170-171`, HitStopManager `:52`·`:81`)을 지우고, 기존 연출 표의 CameraShake·HitStop 행을 숨긴다(enum 항목은 직렬화 때문에 유지).
  7. 제작실 화면·연출에서 decisive cue(BossDeath·LastEnemyImpact)의 shape·count 칸을 읽기 전용으로 두고 '코드가 정함' 안내를 붙인다.
  8. `WorldSparkField:279`의 씬 이름 비교를 WorldAtmosphere 쪽 야외 bool로 바꾼다.
- **효과**: 효과 없는 연출 항목 6개를 추가로 은퇴시켜(총 9개) 로딩 디코딩을 줄인다. 풀·틴트 중복 약 80줄, 호환 경로 12줄, Squash API 약 10줄, 가드 잔재 약 6줄을 지운다. 스위치가 효과마다 1개가 되고, AI 패턴·씬 이름 결합이 1개씩 사라진다.
- **작업량**: M
- **선행·주의**: 테마 3 뒤에 한다(FeedbackRecipe 소리 칸 정리와 카탈로그 충돌 방지). 5·7단계는 제작실 칸을 바꾸므로 `WorkshopMonsterCheck`·`WorkshopPresentationCheck`도 갱신한다.
- **검증**: `-Suite Workshop`(화면·연출, 몬스터 화면), `-Suite CombatPolish`, `-Suite ArtDirection`, `-Suite ProjectContent`.

#### C-087 · 재생하는 코드가 없는 연출 번호와 항상 false인 분기가 남아 있다
- **처리(Phase 3 wave 3, 2026-12-07)**: 수정됨(C-028 함께). 퇴역 연출 번호 10개(26·28·42·43·46·80·82·83·97·99)를 `DesignerInspectorLabels.RetiredCues`에 모으고 `FeedbackCatalog.asset`의 칸을 지웠다. `FeedbackSetup`의 누락 보충·`RequireCatalog`는 퇴역 번호를 건너뛰고(남은 칸이 있으면 `-Suite World` 실패), `PolishFeedback`의 `guardCue`·`guardBursts`는 지웠다. 제작실 처치음·시전음 고르기 목록에서도 퇴역 번호는 빠진다. 열거형 번호는 유지.
- **심각도·검증**: low · 확인
- **함께 보고됨**: C-028(low · 확인, 은퇴한 가드 연출 PerfectGuard* 전용 예산 분기)
- **위치**: `Assets/Scripts/Effect/PlayerFeedback.cs:82-84`. 관련: `Assets/Scripts/Effect/PolishFeedback.cs:11`, `:42`, `:49-51`, `:57`, `:70`, `Assets/Scripts/Core/DesignerInspectorLabels.cs:52-56`(RetiredCues)
- **문제(왜)**: 위 6개 번호는 Assets/Scripts 런타임 어디서도 재생되지 않아, 제작실에서 고쳐도 게임이 바뀌지 않는다. RetiredCues는 가드 3개만 숨긴다. 검증기 기준으로 로딩 때 쓰지 않는 효과음 4개(28·82·97·99번)를 PCM으로 풀어 메모리를 차지한다. `guardCue`·`guardBursts` 카운터는 재생되지 않는 큐 때문에 매 재생 판단에 끼어 예산 규칙을 읽기 어렵게 한다(C-028).
- **고치는 법**: 테마 16의 1단계. PlayerFeedback `:82-84`는 테마 10(C-079)에서 지운다.
- **효과**: 죽은 분기 약 14줄을 지우고 효과 없는 항목 6개를 추가로 숨긴다.
- **작업량**: S

#### C-029 · 풀링 이펙트 3종(PooledHitEffect·ImpactFeedback·FeedbackBurst)이 Spawn·Prewarm·Release·색 복원을 각자 복붙했다
- **심각도·검증**: low · 확인(주장 일부 반박: 이중 반환 가드·상한의 '어긋남'은 대부분 의도된 것이다. FeedbackBurst 상한은 `Catalog.simultaneousBursts`라 의미가 다르다)
- **함께 보고됨**: C-035(low · 확인, 같은 3벌 래퍼 + 틴트 루틴 4벌)
- **위치**: `Assets/Scripts/Effect/ImpactFeedback.cs:77`(Spawn), `:96`, `:112-117`, `:66-72`, `:133-146`. 관련: `PooledHitEffect.cs:21-27`, `:60`, `:83`, `:106-122`, `FeedbackBurst.cs:55-75`, `Assets/Scripts/Combat/BaseHitBox.cs:577`, `SceneEffectPool.cs`
- **문제(왜)**: 풀 규칙, FollowTarget LateUpdate, 색 스냅샷·복원이 세 클래스와 BaseHitBox.TintEffect에 따로 들어 있다. 반납 시 색 미복원이나 깊이 그룹 해제 누락 같은 풀 버그를 고칠 때 한 곳만 고쳐지기 쉽다. PooledHitEffect의 1초 상수는 실제 클립 길이와 무관한 안전망이다.
- **고치는 법**: 테마 16의 2단계. 1초 상수에는 안전망이라는 주석만 단다.
- **효과**: Release·Prewarm 중복 약 40줄과 색 처리 중복 약 40줄이 준다. 동작은 바뀌지 않는다.
- **작업량**: M

#### C-076 · 야외 입자 종류를 씬 이름 문자열로 정하고 매 프레임 문자열 키로 셰이더 값을 쓴다
- **심각도·검증**: low · 확인(성능 주장은 측정할 만한 비용이 아니라 뺐다)
- **위치**: `Assets/Scripts/Effect/WorldSparkField.cs:279`, `:297-310`. 관련: `Assets/Scripts/Effect/ParticleLibrary.cs:22-26`, `WorldAtmosphere.cs`
- **문제(왜)**: 씬 이름을 바꾸거나 새 야외 씬을 추가하면 마을 낙엽·꽃가루가 조용히 먼지로 바뀐다. 분위기 정보는 이미 WorldAtmosphere가 갖고 있다. 예산 세 개 중 하나만 데이터라 설정 위치가 섞여 있다.
- **고치는 법**: 테마 16의 8단계. PropertyToID 캐시와 예산 통일은 선택이다.
- **효과**: 씬 이름 결합이 사라진다.
- **작업량**: S

#### C-077 · VisualSquashStretch는 문자열 키로 펄스를 찾고 은퇴한 Guard와 쓰지 않는 API를 유지한다
- **처리(Phase 3 wave 1, 2026-12-07)**: 완료. `PlayGuard`·`Squash()`·`DematerializeWithin` 삭제, 기본 펄스에서 'Guard' 제외, 요약 주석 수정. 프리팹 9개의 'Guard' 행은 무해한 데이터로 남는다.
- **심각도·검증**: low · 확인
- **위치**: `Assets/Scripts/Effect/VisualSquashStretch.cs:138`(`:143-144`). 관련: `:4`(주석), `:29`, `:78`, `:152`, `:158`, `Assets/Scripts/Entities/BaseEntity.cs`, `PlayerController.Movement.cs`, `MinionSkillCaster.cs:169`
- **문제(왜)**: `:4` 주석은 'UnityEvent에서 Play(이름)으로 호출'이라고 하지만 프리팹·씬·anim·controller 어디에도 직렬화된 호출이 없다. PlayGuard·Squash()·DematerializeWithin은 호출부가 0이다. 컴포넌트를 쓰는 프리팹 9개 가운데 8개에 'Guard' 펄스가 직렬화돼 있다. 이름을 잘못 쓰면 조용히 아무 일도 일어나지 않는다.
- **고치는 법**: 테마 16의 4단계. enum 전환은 MinionSkillCaster의 "Appear" 때문에 범위가 커 하지 않는다.
- **효과**: 약 10줄을 지우고 오타를 에디터에서 일찍 잡는다.
- **작업량**: S

#### C-078 · 연출 코드가 특정 AI 패턴 타입을 검사해 사망 효과음을 고른다
- **심각도·검증**: low · 확인(사자탈 단일 사례라 실제 유지 비용은 작다)
- **위치**: `Assets/Scripts/Effect/PolishFeedback.cs:262`. 관련: `:199`(`IsName("Chest_Open")`), `Assets/Scripts/Entities/CharacterHealth.cs:228`
- **문제(왜)**: 새 분열형 적을 다른 패턴 클래스로 만들거나 사자탈을 복제하면 사망음 규칙이 따라가지 않는다. 제작실 몬스터 화면에서 바꿀 수 없다. CharacterHealth의 감속은 패턴 SO 자체의 수치를 읽으므로 타입 검사가 비교적 정당하다.
- **고치는 법**: 테마 16의 5단계.
- **효과**: AI 패턴 타입 결합 1곳이 사라지고 사망음을 데이터에서 정한다.
- **작업량**: S

#### C-081 · RenderGraph 전용 프로젝트에 호환 모드 Execute 경로와 RTHandle이 남아 있다
- **처리(Phase 3 wave 1, 2026-12-07)**: 완료. `[Obsolete] Execute`·RTHandle·Dispose 경로 삭제(렌더 그래프 전용, 호환 모드 꺼짐 확인).
- **심각도·검증**: low · 확인
- **위치**: `Assets/Scripts/Effect/FeedbackDistortionFeature.cs:70-80`(`:58` scratch). 관련: `Assets/UniversalRenderPipelineGlobalSettings.asset:151`(`m_EnableRenderCompatibilityMode: 0`)
- **문제(왜)**: 호환 모드가 꺼져 있어 Execute는 호출되지 않는다. 그런데도 읽는 사람은 두 경로가 모두 살아 있다고 보고 함께 고치게 된다.
- **고치는 법**: 테마 16의 3단계.
- **효과**: 약 12줄을 지운다.
- **작업량**: S

#### C-084 · 카메라 반동과 히트스톱을 켜고 끄는 스위치가 두 카탈로그 표에 하나씩 있다
- **심각도·검증**: low · 확인
- **위치**: `Assets/Scripts/Managers/Camera/CameraManager.cs:170-171`. 관련: `:163-164`, `:182-183`, `Assets/Scripts/Managers/Camera/HitStopManager.cs:52`, `:81`
- **문제(왜)**: 한 효과에 '번호별 효과(73·74)'와 '기존 연출(CameraShake·HitStop)' 두 체크가 AND로 걸려 있다. 제작실에서 한쪽만 켜면 아무 일도 일어나지 않고, 어느 표가 원인인지 화면에서 알 수 없다. 히트스톱 세기는 FeedbackCue.HitStop.intensity에, 차단은 ExistingFeedbackCue.HitStop에 있어 설정이 둘로 흩어져 있다.
- **고치는 법**: 테마 16의 6단계. enum 항목을 지워야 한다면 남은 항목에 명시 값을 먼저 고정한다.
- **효과**: 켜고 끄는 기준이 효과마다 하나가 된다.
- **작업량**: S

#### C-111 · '데이터로 정하는' 연출이 실제로는 연출 번호(cue)별 코드 분기에 흩어져 있다
- **심각도·검증**: low · 개연(대부분 특정 연출의 고유 동작을 코드가 맡는 의도된 설계다)
- **위치**: `Assets/Scripts/Effect/FeedbackBurst.cs:285`(`:285-286`). 관련: `:102-103`, `:189-203`, `:271`, `:344`, `FeedbackOverlay.cs:65-66`, `:70`
- **문제(왜)**: 실제 비용은 하나다. BossDeath·LastEnemyImpact는 `RenderFinisher`로 가서 shape를 무시하므로, 제작실에서 이 칸을 바꿔도 결과가 기대와 다르다. 마무리 일격 박자(.12/.17/.39초)와 개수는 튜닝할 수 없다.
- **고치는 법**: 테마 16의 7단계. 박자 데이터화는 튜닝 요청이 생겼을 때 한다.
- **효과**: 무시되는 칸 때문에 생기는 혼동이 사라진다. 코드는 바뀌지 않는다.
- **작업량**: S(원 평가 M)

---

### 테마 17 — HUD 잔재 정리 (우선순위 17)

- **무엇**: PlayerStateUI·DashCooldownUI·SkillExplainSlotUI·CounterGaugeBarUI의 빈 훅, 미사용 필드, 중복 갱신 로직, 이름 탐색, 이중 흔들림을 정리한다.
- **왜**: 같은 계산이 3~4벌이라 하나만 고치면 모드별 표시가 달라진다. 빈 메서드가 매니저와 HUD를 결합시켜 오해를 만든다. 피격 흔들림을 조절하는 곳이 두 곳이다.
- **어떻게**: 각 항목의 '고치는 법'대로 한다. 순서는 C-044 → C-045 → C-046 → C-037 → C-138 → C-056 → C-052 순으로 하고, C-052는 프리팹을 건드리므로 마지막에 한다.
- **효과**: 약 100줄(DashCooldownUI 약 50, PlayerStateUI 약 15, SkillExplainSlotUI 약 15, CounterGaugeBarUI 약 15)을 지운다. HUD의 상시 프레임 할당과 이름 문자열 의존 1곳이 사라지고, 피격 흔들림 조절 지점이 하나가 된다.
- **작업량**: S
- **선행·주의**: 테마 2(같은 PlayerStateUI) 뒤에 한다.
- **검증**: `-Suite UIResolution`, `-Suite Presentation`, `-Suite Combat`(본마스터 카운터 게이지), `-Suite Typography`.

#### C-037 · HUD가 매 프레임 ActiveEventBuffs 반복자를 할당하고, 버프가 켜져 있으면 매 프레임 문자열을 만든다
- **심각도·검증**: low · 확인(버프가 없으면 문자열은 할당되지 않고, SetText는 바뀌었을 때만 호출된다. 할당 크기는 작다)
- **위치**: `Assets/Scripts/UI/State/PlayerStateUI.cs:443`, `:450-451`. 관련: `Assets/Scripts/Systems/Growth/EquipmentInventoryManager.cs:36`
- **문제(왜)**: yield 반복자는 호출할 때마다 열거자 객체를 할당해 전투 중이 아니어도 매 프레임 GC가 생긴다. 버프가 켜져 있으면 표시 숫자는 1초에 한 번 바뀌는데도 문자열은 매 프레임 만든다.
- **고치는 법**: EquipmentInventoryManager에 Count와 인덱서(또는 리스트에 복사해 주는 API)를 둔다. 표시값(버프 이름과 CeilToInt 값)이 바뀌었을 때만 문자열을 만든다.
- **효과**: HUD에서 상시 발생하던 프레임당 할당이 사라진다.
- **작업량**: S

#### C-044 · PlayerStateUI의 빈 훅·미사용 필드와 UIPopUpManager의 중복 닫기 호출
- **처리(Phase 3 wave 1, 2026-12-07)**: 완료. `PopUpStateUI`·`CloseStateUI`·`SkillSlotUI.ArrowImage`·`SkillChangeButton`·`_hpFillImages`와 `UIPopUpManager`의 호출·`IsOnBattle` 삭제. 전투 진입의 지도 닫기 중복 호출도 지웠다(전체 지도도 Window라 `CloseWhere`가 닫는다).
- **심각도·검증**: low · 확인
- **위치**: `Assets/Scripts/UI/State/PlayerStateUI.cs:199-200`. 관련: `:38-39`, `:91-95`, `:103`, `Assets/Scripts/Managers/UI/UIPopUpManager.cs:270-278`
- **문제(왜)**: `PopUpStateUI`·`CloseStateUI`는 빈 메서드인데 UIPopUpManager `:271`·`:278`에서만 호출돼 '전투 진입 시 HUD가 무언가 한다'는 오해를 만든다. `:270` `CloseWhere(Window)` 직후 `:272` `CloseMapUI`는 중복이다(무해한 no-op). ArrowImage·SkillChangeButton·`_hpFillImages`는 사용처가 0이다. 옛 `FormerlySerializedAs` 이름이 칸 번호와 맞지 않는다.
- **고치는 법**: 빈 훅과 호출부, 중복 CloseMapUI, 미사용 필드를 지운다. 슬롯은 `summonSlot1/2`나 배열로 이름을 바꾼다(`FormerlySerializedAs`는 한 번만).
- **효과**: 약 15줄과 매니저↔HUD 결합 1개가 사라진다.
- **작업량**: S

#### C-045 · DashCooldownUI: 같은 갱신 로직 3벌, 부수효과 없는 캐시, 호출 없는 공개 API
- **처리(Phase 3 wave 1, 2026-12-07)**: 완료(삭제만). `SetDashIcon`·`dashIcon`·`_lastCharges`·초기화 로그 삭제. 갱신 한 벌로 합치기는 하지 않았다.
- **심각도·검증**: low · 확인
- **위치**: `Assets/Scripts/UI/State/DashCooldownUI.cs:173-176`. 관련: `:9-15`(낡은 주석), `:86`(Debug.Log), `:94`(SetDashIcon, 호출 0), `:102-106`(매 프레임 재시도), `:131-133`(월드 pip에 한 벌 더), `:166-237`, `:197-200`
- **문제(왜)**: UpdateMeleeMode·UpdateBasicMode·ForceRefresh(와 UpdateWorldPips)가 같은 fill/pip 계산을 반복해, 하나만 고치면 모드별 표시가 달라진다. `_lastCharges` 분기는 비교 뒤 아무 일도 하지 않는다. 주석의 'ChargeText'는 존재하지 않는 필드다.
- **고치는 법**: (cur, max, fill)을 구하는 함수 하나와 `Apply(cur, max, fill)` 하나로 합친다. `_lastCharges`·`SetDashIcon`·낡은 주석·Debug.Log를 지우고, 초기화는 플레이어 준비 시점에 한 번 한다.
- **효과**: 277줄 가운데 약 50줄이 준다.
- **작업량**: S

#### C-046 · 설명 칸 스크롤 계층을 런타임에 생성하고(프리팹에 없음), SetEmpty는 쓰이지 않는다
- **처리(Phase 3 wave 1, 2026-12-07)**: 완료(삭제만). `SkillExplainSlotUI.SetEmpty`·`EMPTY_*` 삭제.
- **심각도·검증**: low · 확인(런타임 생성은 SmoothWheelScroll.Attach와 같은 의도된 패턴이라 버그가 아니다)
- **위치**: `Assets/Scripts/UI/SkillExplain/SkillExplainSlotUI.cs:32`(`:32-53`). 관련: `:8`, `:55-56`, `:81`, `SkillExplainUI.cs:78-80`
- **문제(왜)**: 확실한 정리 대상은 호출 0인 `SetEmpty`, `EMPTY_TITLE`·`EMPTY_DESCRIPTION`, 퇴역한 기능을 가리키는 `:8` 주석('플레이어 스킬(Q/E/R)')이다.
- **고치는 법**: 그 셋만 지운다. 스크롤 계층을 프리팹에 굽는 것은 선택이다.
- **효과**: 약 15줄(죽은 빈 상태 경로)을 지운다.
- **작업량**: S

#### C-052 · HUD 피격 흔들림이 두 시스템(UIShaker와 CombatHudMotion)으로 같은 RectTransform을 동시에 움직인다
- **심각도·검증**: low · 확인(위치 드리프트 주장은 성립하지 않는다)
- **위치**: `Assets/Scripts/UI/Tool/UIShaker.cs:122`(`:55`). 관련: `Assets/Scripts/UI/State/HudMotionElement.cs:85`, `:88`, `CombatHudMotion.cs:43`, `PlayerStateUI.prefab`(BG_HPBar 12px·0.3초, Panel_Skill 6px), `MiniMap.prefab`(Image_MiniMap), `CharacterHealth.cs:287`
- **문제(왜)**: 한 번 피격에 흔들림 두 개가 겹치고 세기를 조절하는 곳도 두 곳이다. 미니맵은 '고정(Pinned)'으로 등록해 놓고 UIShaker가 흔들어 의도와 모순된다.
- **고치는 법**: BG_HPBar(필요하면 세 프리팹 모두)에서 UIShaker를 떼고, HP바 피격 반응은 CombatHudMotion 하나로 둔다. 사용처가 0이 되면 UIShaker.cs와 ShakeSignal을 지운다. ShopPopupSlot의 흔들기는 독립된 대상이라 건드리지 않는다.
- **효과**: HP바 피격 흔들림을 조절하는 곳이 `hudMotionStrength` 하나로 준다.
- **작업량**: M

#### C-056 · 보스 카운터 게이지 UI가 비어 있는 프리팹 연결을 런타임 탐색과 Resources 폴백으로 메우고, 매 프레임 회전을 무조건 쓴다
- **심각도·검증**: low · 확인(보스 1마리 한정이라 성능 효과는 거의 없고, transform.root 오탐 시나리오는 지금 성립하지 않는다)
- **위치**: `Assets/Scripts/UI/HP/WorldTransform/CounterGaugeBarUI.cs:28`(`:27-28`). 관련: `:36`, `:80`, `Boss Bone Master.prefab:91-93`, `WorldHPBar.cs:36`
- **문제(왜)**: 탐색과 폴백이 예외 처리가 아니라 정상 경로가 됐다. 직립 코드는 WorldHPBar와 중복이다.
- **고치는 법**: 프리팹에 root·fillImage·gauge를 연결하고 탐색과 Resources 폴백을 지운다(없으면 경고만). 직립은 WorldHPBar처럼 가드한다.
- **효과**: 프리팹 연결이 명시되고 약 15줄이 정리된다.
- **작업량**: S

#### C-138 · PlayerStateUI가 HUD 자식과 컴포넌트를 런타임에 복제·추가해 프리팹이 실제 HUD를 보여 주지 않는다
- **심각도·검증**: low · 개연(주장 대부분 반박: 버프 줄은 아이콘 아트가 나오기 전까지 쓰는 임시 처리라고 주석에 적혀 있다. 640×360 논리 캔버스라 해상도가 바뀌어도 겹치지 않는다. UI 스타일 '쓰는 곳' 대조는 UISkinPart만 본다)
- **위치**: `Assets/Scripts/UI/State/PlayerStateUI.cs:456`. 관련: `:146`, `:372`, `:432-433`, `:459`, `:487`, `:510`, `:518`, `:530`
- **문제(왜)**: 실제 비용은 `:510` `transform.Find("Text (TMP)")` 이름 탐색이 오브젝트 이름을 바꾸면 조용히 깨진다는 점이다.
- **고치는 법**: keyLabel을 `SkillSlotUI`의 직렬화 필드로 옮긴다. 버프 줄은 아이콘 아트가 나오면 프리팹 칸으로 바꾼다.
- **효과**: 이름 문자열 의존 1곳이 사라진다.
- **작업량**: S(원 평가 M)

---

### 테마 18 — 보상·소환수 선택·상태이상 UI 잔재 (우선순위 18)

- **무엇**: 참조가 0인 보상 Surface 3종, 아무것도 하지 않는 플레이어 상태이상 터미널, 허수아비의 중복 피해 숫자 스포너를 지운다. 소환수 스킬 이름 폴백을 하나로 모으고, 상태이상 팔레트 기본값과 아이콘 반납을 바로잡는다.
- **왜**: 죽은 코드가 에디터 메뉴 예외(UIKit 적용 메뉴 NRE 3건)와 잘못된 문서를 만든다. 허수아비 변형에 팔레트 없는 스포너가 하나 더 붙어 경고·순서 의존이 생긴다.
- **어떻게**: 각 항목의 '고치는 법'대로 한다. 프리팹 변경(Player Melee, Enemy Scarecrow, RewardSelectionUI 관련)은 `.meta`·GUID를 유지한다.
- **효과**: 약 200줄과 파일 5개를 지운다. 에디터 UIKit 메뉴 예외 3건이 사라지고, 허수아비 경고의 원인이 없어지며, 피해 색의 원본이 팔레트 하나가 된다.
- **작업량**: S
- **선행·주의**: C-059의 `colorConfig ??=` 제안은 Unity 객체에 `??`를 쓰는 것이라 테마 11 규약에 맞게 `if (colorConfig == null)`로 쓴다.
- **검증**: `-Suite Presentation`(마을 허수아비), `-Suite CombatPolish`(바닥 보상·UI 대기 연출), `-Suite Combat`(상태이상 아이콘), `-Suite UIResolution`(보상 카드).

#### C-047 · 보상 Surface 3종이 죽은 코드이고, 에디터 UIKit 메뉴는 없는 컴포넌트를 건드려 예외를 낸다
- **처리(Phase 3 wave 1, 2026-12-07)**: 완료. `RewardPixelSurface`·`RewardCardSurface`·`RewardSkipSurface`를 `Legacy/Runtime/UI/Reward`로 퇴역, `RewardSkipButton`은 빈 `Button` 표식(같은 GUID).
- **심각도·검증**: low · 확인
- **위치**: `Assets/Scripts/UI/Reward/RewardSkipButton.cs:9`. 관련: `RewardPixelSurface.cs`(44줄), `RewardCardSurface.cs`(16줄), `RewardSkipSurface.cs`(69줄), `Assets/Editor/UI/UIKitApply.cs:158`, `:183`, `:470`, `Assets/Prefabs/UI/InventoryUI_README.md:66`, `UIHoverMotion.cs:87`
- **문제(왜)**: 세 Surface는 프리팹·씬 GUID 참조가 0이라 RewardSkipButton `:9` 분기는 항상 false다. UIKit 적용 메뉴('3 보상 카드 적용', '6 HUD 보완·소환수 선택창 적용')를 다시 실행하면 `GetComponent<...>()`가 null이라 `.enabled`에서 NRE로 중단된다. README는 존재하지 않는 컴포넌트를 안내한다.
- **고치는 법**: 세 Surface 클래스와 RewardSkipButton의 override를 지운다(UIHoverMotion `:87`의 마커 판정 때문에 RewardSkipButton 클래스 자체는 빈 Button 파생으로 남긴다). UIKitApply의 세 줄을 지우고 README를 고친다.
- **효과**: 약 140줄과 3파일이 사라지고 에디터 메뉴 예외가 없어진다.
- **작업량**: S

#### C-048 · 시작 소환수 설명(Describe)을 UI 클래스가 조립하고 NPC 쪽에도 같은 조립이 중복된다
- **심각도·검증**: low · 확인(주장 일부 반박: `MainMinionDataSO.ResolveTitle`은 '소환수 제목' 폴백이라 다른 개념이다. 합치면 [우클릭] 줄에 소환수 이름이 스킬 이름으로 나온다)
- **위치**: `Assets/Scripts/UI/Reward/MainMinionSelectionUI.cs:145`. 관련: `Assets/Scripts/NPC/MinionSelectNPC.cs:82`, `MainMinionDataSO.cs:127-130`, `SkillExplainUI.cs:188`
- **문제(왜)**: skillName이 빈 새 스킬은 보상 카드에 내부 에셋 파일명이 노출된다. 도메인 텍스트 규칙이 UI 클래스의 static에 있어 다른 화면이 UI 클래스에 의존한다.
- **고치는 법**: `MinionSkillSO`에 `DisplayName => string.IsNullOrEmpty(skillName) ? name : skillName` 하나를 두고 두 곳에서 쓴다. Describe를 MainMinionDataSO로 옮기는 것은 선택이다.
- **효과**: 스킬 이름 폴백 중복이 2곳에서 1곳으로 준다.
- **작업량**: S

#### C-049 · MainMinionSelectionUI: 호출 없는 공개 메서드, 매니저가 이미 하는 창 닫기 중복, 2칸 하드코딩
- **처리(Phase 3 wave 1, 2026-12-07)**: 완료. `MainMinionSelectionUI.ToggleReadOnly`·`OnSlotSelected` 삭제.
- **심각도·검증**: low · 확인
- **위치**: `Assets/Scripts/UI/Reward/MainMinionSelectionUI.cs:83`. 관련: `:44`(ToggleReadOnly), `:84`, `:173`, `:211`(OnSlotSelected, index 무시), `UIPopUpManager.cs:129-130`, `SkillExplainUI.cs:184`
- **문제(왜)**: `ToggleReadOnly`·`OnSlotSelected`는 .cs/.prefab/.unity 어디서도 참조되지 않는다. 인자를 무시하는 공개 메서드는 UnityEvent 연결 시 오해를 부른다. `:83-84`의 직접 닫기는 Modal 처리와 겹치지만 UIPopUpManager가 null일 때의 대비책이다. `1 - slot`은 2칸 게임에서 무해하다.
- **고치는 법**: 미사용 메서드 2개만 지운다. 직접 닫기 2줄은 매니저가 항상 있다는 것을 확인한 뒤에만 지운다. OtherSlot 헬퍼는 선택이다.
- **효과**: 약 8줄이 줄고 UI 간 결합 2개가 사라진다.
- **작업량**: S

#### C-051 · Debuff UI: 아무것도 하지 않는 플레이어 터미널, 죽은 분기, 자체 풀
- **처리(Phase 3 wave 2, 2026-12-07)**: 처리. `Base_DebuffUITerminal`·`PlayerDebuffTerminal`을 `Legacy/Runtime/UI/Debuff`로 퇴역, `CharacterStatus.debuffTerminal`은 `EnemyDebuffTerminal`을 직접 받는다. `DebuffIcon.SetTriggeredState`(발동 전 모습 분기)를 지웠다.
- **심각도·검증**: low · 확인
- **함께 보고됨**: C-026(low · 확인, abstract 기반 + no-op PlayerDebuffTerminal. CharacterStatus `?.` 위험 주장은 정상 경로가 없어 성립하지 않고, DebuffPool(26줄)은 유지)
- **위치**: `Assets/Scripts/UI/Debuff/DebuffIcon/DebuffIcon.cs:70`(`:70-81`). 관련: `:27`, `:52-56`, `Assets/Scripts/UI/Debuff/PlayerDebuffTerminal.cs:6-8`, `Define/Base_DebuffUITerminal.cs:10`, `Panel_Debuff.cs:16`, `DebuffPool.cs`, `CharacterStatus.cs:363`, `:444`, `:530`
- **문제(왜)**: `SetTriggeredState(true)`가 유일한 호출이라 else 분기(검은 테두리·어둡게)는 실행되지 않는다. bool 인자가 두 상태가 있는 것처럼 오도한다. 구현이 하나뿐인 추상 계층과 빈 본문 컴포넌트가 Player Melee.prefab에 붙어 있다. Initialize마다 Outline을 GetComponent·AddComponent한다.
- **고치는 법**: else 분기와 bool 인자를 지우고 Initialize에서 발동 표시를 바로 적용한다. Base_DebuffUITerminal과 PlayerDebuffTerminal(.meta 포함)을 지우고 `CharacterStatus.debuffTerminal` 타입을 `EnemyDebuffTerminal`로 바꾼다. Player Melee.prefab에서 컴포넌트를 빼고 필드를 비운다(`CombatMovementCheck.cs:212`는 이미 EnemyDebuffTerminal을 넣는다). Hitstun 숨김 데이터화와 풀 교체는 선택이다.
- **효과**: 약 35줄과 2파일을 지우고 플레이어 프리팹의 no-op 컴포넌트 1개를 뺀다.
- **작업량**: S

#### C-059 · FloatingTextSpawner의 대체 색과 아군 분기는 죽은 경로이고, 허수아비 변형에는 같은 컴포넌트가 하나 더 붙어 있다
- **처리(Phase 3 wave 1, 2026-12-07)**: 완료. `FloatingTextSpawner`의 Army 색 분기·`GetDefaultDamageColor`, `StatusEffectPalette.allyHitColor`, `Enemy Scarecrow.prefab`의 중복 `FloatingTextSpawner` 삭제.
- **심각도·검증**: low · 확인
- **함께 보고됨**: C-036(low · 확인, 피해 숫자마다 ToString, 팔레트가 없으면 상태이상 팝업마다 LogWarning)
- **위치**: `Assets/Scripts/UI/Text/FloatingTextSpawner.cs:81-84`. 관련: `:78`, `:107-120`, `:140`, `Assets/Prefabs/Enemy/Enemy Scarecrow.prefab:164-167`(m_AddedComponents), `:185-193`(`colorConfig: {fileID: 0}`), `Enemy.prefab:1553`, `CharacterStat.cs:292`
- **문제(왜)**: 플레이어와 소환수에는 스포너가 없어 Army 분기와 allyHitColor에 도달하지 않는다. 대체 색 표는 팔레트와 이미 어긋났다(Burst 누락). 허수아비 변형은 팔레트 없는 두 번째 스포너를 같은 GameObject에 추가한다. C-036은 마을 허수아비에 상태이상을 걸 때마다 `:140` 경고가 찍힌다고 봤고, C-059 검증은 `CharacterStat.cs:292`가 첫(원본) 스포너만 Initialize한다고 봤다. **경고가 실제로 찍히는지는 두 검증이 엇갈린다.** 어느 쪽이든 원인은 추가된 스포너다. 피해 숫자 ToString 할당은 미미하다.
- **고치는 법**: Enemy Scarecrow.prefab에서 추가된 FloatingTextSpawner를 지운다. `if (colorConfig == null) colorConfig = StatusEffectPalette.Shared;`로 통일하고 GetDefaultDamageColor와 Army 분기를 지운다.
- **효과**: 약 20줄과 죽은 컴포넌트 1개를 지운다. 피해 색의 원본이 팔레트 하나가 되고 경고 스팸의 원인이 사라진다.
- **작업량**: S

#### C-133 · StatusEffectPalette의 코드 기본 항목이 에셋과 어긋났고, 글자 팔레트에 슈퍼아머 오버레이 머티리얼까지 들어 있다
- **심각도·검증**: low · 개연(런타임은 Resources 에셋을 쓰므로 새 에셋을 만들거나 Reset할 때만 문제다. 슈퍼아머 칸 혼재는 파일 주석이 인정한 설계 선택이다)
- **위치**: `Assets/Scripts/UI/Text/StatusEffectPalette.cs:64-78`. 관련: `:116-128`, `:168-178`, `Assets/Resources/StatusEffectPalette.asset`
- **문제(왜)**: 새 에셋을 만들거나 Reset하면 반응 상태 두 개(BleedBurst·Exposed)의 글자가 사라진다.
- **고치는 법**: 기본 entries 배열에 두 줄만 에셋 값대로 추가한다. 책임 분리와 Loc 전환은 이 항목의 범위 밖이다.
- **효과**: Reset이나 새 에셋에서도 반응 상태 글자가 나온다.
- **작업량**: S(원 평가 M)

#### C-139 · 상태이상 아이콘 풀이 적 아래로 재부모되어 적과 함께 파괴되고, DebuffPool.Instance를 null 검사하지 않는다
- **심각도·검증**: low · 개연(누수가 아니라 재사용이 줄 뿐이고, Instantiate 비용은 원래 있던 수준이다)
- **위치**: `Assets/Scripts/UI/Debuff/Panel_Debuff.cs:24`(`:24-25`, `:36`). 관련: `DebuffPool.cs:17`, `CharacterStatus.cs:409`, `MonsterDeathHandler.cs:314`
- **문제(왜)**: 상태이상이 남은 채 적이 파괴되면 아이콘도 함께 파괴되어 풀이 계속 준다. DebuffPool이 없는 씬에서는 첫 상태이상에서 NRE가 난다.
- **고치는 법**: Panel_Debuff의 OnDisable에서 activeIcons를 전부 Push로 반납하고 비운다. DebuffPool.Instance가 null이면 아이콘을 생략한다.
- **효과**: 혼전 중 Instantiate가 조금 준다.
- **작업량**: S

---

### 테마 19 — UI 스킨·모션·텍스트 컴포넌트 정리 (우선순위 19)

- **무엇**: 가짜 조절값(startScale), 미니맵 디자인을 퇴행시키는 낡은 스킨 도구 경로, 중간 단계 enum, 중복 갱신 경로를 지운다. 포커스 색을 상수 하나로 모으고, 부착 순서와 창 닫힘에 견고하게 만든다.
- **왜**: 기획자가 설정 화면에서 바꿔도 효과가 없는 칸이 있고, 에디터 버튼 하나로 현재 미니맵 디자인이 이중 테두리로 퇴행할 수 있다. 상점 카드가 어긋난 채 남는 작은 버그가 있다.
- **어떻게**: 각 항목의 '고치는 법'대로 한다. C-125(스프라이트 스킨 은퇴)는 L이라 이 테마에서는 하지 않고 방향만 기록한다.
- **효과**: 약 90줄과 파일 2개를 지운다. 가짜 조절값 1개가 사라지고, 포커스 색 원본이 6곳에서 1곳으로 준다. 상점 카드 어긋남 버그 1개가 사라지고 에디터 SO의 죽은 구독이 0이 된다.
- **작업량**: M(C-125 제외 시 S)
- **선행·주의**: C-061 이름 변경은 `[FormerlySerializedAs("scaleCurve")]`로 UISkinSettings 에셋 값을 보존한다. 제작실 UI 스타일 화면과 SkinUses 표도 확인한다.
- **검증**: `-Suite Workshop`(화면·연출 › UI 스타일, SkinUses 대조), `-Suite UIResolution`, `-Suite Typography`. 수동 확인: 골드 부족 상태에서 구매를 누른 직후 상점을 닫고 다시 연다.

#### C-031 · 상점 카드 흔들기가 창 닫힘으로 끊기면 카드 내용이 최대 8px 어긋난 채 남는다
- **심각도·검증**: low · 확인
- **위치**: `Assets/Scripts/UI/Shop/ShopPopupSlot.cs:85`, 복귀 `:88`(원 보고 `:87`). 관련: `ShopPopupUI.cs:149-155`, `UIOpenMotion.cs:147`, `:161`
- **문제(왜)**: 골드가 부족할 때 구매를 누르고 약 0.11초 안에 F나 Esc로 상점을 닫으면 코루틴이 멈춰 복귀 줄이 실행되지 않는다. 슬롯은 재사용되고 Refresh는 위치를 되돌리지 않으므로 다음에 열어도 카드 내용이 어긋나 보인다. UI 원본 1픽셀이 논리 1픽셀이라 몇 픽셀만 밀려도 눈에 띈다.
- **고치는 법**: OnDisable에서 `_shake`를 멈추고 null로 만든 뒤 anchoredPosition을 `Vector2.zero`로 되돌린다.
- **효과**: 상점을 다시 열 때 카드 배치가 항상 원위치다.
- **작업량**: S

#### C-058 · TextEffectType enum은 태그 이름을 프리셋 id 문자열로 바꾸는 중간 단계일 뿐이다
- **처리(Phase 3 wave 1, 2026-12-07)**: 완료. 파서가 태그 이름(첫 글자 대문자)을 `range.preset`에 바로 넣고 `TextEffectType`·`TextEffectRange.type`을 지웠다. `WorkshopPresentationCheck` 13도 `range.preset`만 읽는다.
- **심각도·검증**: low · 확인
- **위치**: `Assets/Scripts/UI/Text/TextEffectParser.cs:10`(`:10-18`). 관련: `:26`, `:48`, `:97`, `TMPTextEffectPlayer.cs:131`, `WorkshopPresentationCheck.cs:231`, `Assets/Resources/UI/TextMotion.asset`
- **문제(왜)**: enum의 InspectorName은 직렬화되는 곳이 없어 표시되지 않는다. `Enum.TryParse` 다음에 다시 `ToString()`으로 문자열이 된다. 새 단축 태그를 추가하려면 정규식 2곳, enum, TextMotion.asset의 프리셋 id를 함께 맞춰야 한다.
- **고치는 법**: 파서가 태그 이름을 대문자 시작으로 바꿔 `range.preset`에 바로 넣고, TextEffectType과 `range.type`을 지운다(WorkshopPresentationCheck도 수정). 정규식의 태그 목록은 상수 하나로 공유한다.
- **효과**: 약 12줄을 지우고 태그 추가 수정 지점이 4곳에서 2곳으로 준다.
- **작업량**: S

#### C-061 · 창 열림 연출의 '시작 크기'(startScale)와 '크기 변화 곡선'이 실제 크기에 쓰이지 않는 가짜 조절값이다
- **심각도·검증**: low · 확인
- **위치**: `Assets/Scripts/UI/Skin/UIOpenMotion.cs:187`(`:187-196`). 관련: `UISkinSettings.cs:196-199`, `:206-207`, `UIOpenMotion.cs:41`
- **문제(왜)**: UI 스킨 설정이나 제작실 UI 스타일에서 '시작 크기'를 바꿔도 화면에 변화가 없다. '크기 변화 곡선'은 실제로는 위치 이동 곡선인데 이름과 툴팁이 다른 동작을 설명한다.
- **고치는 법**: startScale을 지우고 scaleCurve를 offsetCurve로 바꾼다(`[FormerlySerializedAs("scaleCurve")]`, 라벨 '위치 변화 곡선'). 픽셀 격자 때문에 스케일 연출을 뺀 것이라면 그 사실을 주석 한 줄로 남긴다.
- **효과**: 죽은 조절값 1개를 없애고 이름이 틀린 조절값 1개를 바로잡아, 설정 화면이 실제 동작과 일치한다.
- **작업량**: S

#### C-070 · UIKeepOnTop/UIChildrenWatcher는 어느 에셋도 쓰지 않으며, 이를 붙이는 낡은 스킨 도구는 미니맵 RoundedPlate 틀 위에 스프라이트 틀을 다시 얹는다
- **처리(Phase 3 wave 1, 2026-12-07)**: 완료. `UIKeepOnTop`·`UIChildrenWatcher`를 `Legacy/Runtime/UI/Skin`으로 퇴역.
- **심각도·검증**: low · 확인
- **함께 보고됨**: C-062(low · 확인, 같은 죽은 코드. '서로 다투며 연쇄 콜백' 위험은 도구가 부모당 1개만 붙여 추측이다)
- **위치**: `Assets/Scripts/UI/Skin/UIKeepOnTop.cs`(36줄). 관련: `UIChildrenWatcher.cs`(9줄), `Assets/Editor/UI/UISkin/UISkinApplyTool.cs:193-205`, `:360`, `UISkinSettingsEditor.cs`, `UIBasedMiniMap.cs:531-535`
- **문제(왜)**: 두 GUID는 프리팹·씬·에셋 참조가 0이다. 'Tools/UI 스킨/인게임 UI 프리팹에 스킨 붙이기'(UISkinSettingsEditor 버튼으로도 실행)를 누르면 MiniMap.prefab에 MiniMapFrame 스프라이트 틀과 UIKeepOnTop이 추가돼, 현재의 둥근 단색 틀(AGENTS.md의 RoundedPlate 방향)과 이중 테두리가 된다.
- **고치는 법**: 두 파일을 루트 Legacy로 옮긴다(AGENTS 규칙대로 실행 경로 밖 `.txt`로, 메타데이터도 텍스트로 보관). UISkinApplyTool의 SkinMiniMap과 onTop 매개변수를 지운다.
- **효과**: 2파일·45줄을 지우고 도구 한 번에 미니맵 디자인이 퇴행하는 경로를 막는다.
- **작업량**: S

#### C-125 · 패널 모양을 정하는 시스템 4개가 겹치고, UISkinRole 20개 중 5개는 사용처가 없다
- **심각도·검증**: low · 개연(제작실 SkinUses가 이 5개를 이미 미사용으로 표시해 노출 비용은 작다. 5개는 OptionSceneSkinTool·UISkinApplyTool이 참조해 지금은 지울 수 없다)
- **위치**: `Assets/Scripts/UI/Skin/UISkinSettings.cs:127`(`:127-152`). 관련: `:5-27`, `:81-104`, `UISkinPart.cs`, `UIChrome.cs:7`, `RoundedPlate.cs`, `VectorUiImage.cs`, `RoomWorkshopWindow.Presentation.cs:49-54`
- **문제(왜)**: '창 바탕'을 바꾸려면 스프라이트 스킨, UIChrome SO, 벡터 카탈로그, RoundedPlate 중 어느 경로인지부터 알아내야 한다. 역할을 하나 늘리려면 enum, 필드, switch, 제작실 SkinUses 표까지 4곳을 고쳐야 한다.
- **고치는 법**: enum과 switch는 그대로 둔다. AGENTS 방향(RoundedPlate·VectorUiImage)으로 이관이 끝나면 UISkinPart·UISkinApplyTool·OptionSceneSkinTool과 함께 스프라이트 스킨을 은퇴시킨다.
- **효과**: 장기적으로 UISkinPart(94줄), 스킨 필드 약 60줄, UISkinApplyTool을 지울 수 있다.
- **작업량**: L

#### C-131 · TitleCrystalBall에 같은 갱신을 하는 경로가 4개 있다
- **처리(Phase 3 wave 2, 2026-12-07)**: 완료(C-146 포함). `TitleCrystalBall`의 Subscribe/Unsubscribe·OnValidate와 SO `Changed`·`OnValidate`를 지웠다. 갱신 경로는 Play의 Update와 에디터의 EditorTick·`TitleCrystalBallEditor` 직접 호출 둘이다.
- **심각도·검증**: low · 개연
- **함께 보고됨**: C-146(low · 개연, Refresh가 비활성 상태에서도 SO Changed를 구독하고 OnDestroy에서 풀지 않음 — 에디터 엣지, 재현하지 않음)
- **위치**: `Assets/Scripts/UI/Menu/TitleCrystalBall.cs:94`(`:94-106` Subscribe). 관련: `:68-75`(EditorTick), `:87-92`(OnDestroy), `:123-126`(Refresh), `:135-163`(Update, `:138`), `:241-244`(OnValidate), `Assets/Scripts/SOData/Define/TitleCrystalBallSettingsSO.cs:73`·`:76`·`:87`, `Assets/Editor/UI/TitleCrystalBallEditor.cs:67`·`:120`·`:130-133`
- **문제(왜)**: 런타임에는 Update가 매 프레임 Apply하므로 Changed 구독이 필요 없다. 에디터에서는 EditorTick의 dirty 카운트 폴링이 인스펙터·Undo·OnValidate 변경을 모두 잡는다. 유일한 ResetToDefaults 호출부도 Refresh를 직접 부른다. 같은 일을 네 방식으로 해서 어느 경로가 실제로 그리는지 추적하기 어렵다. C-146: 꺼진 컴포넌트를 인스펙터에서 고치면 구독만 하고 해제할 기회가 없어, 씬을 닫은 뒤 다음 설정 수정 때 MissingReferenceException이 날 수 있다.
- **고치는 법**: Update와 EditorTick만 남기고 Subscribe/Unsubscribe/_subscribed, OnValidate, SO의 Changed 이벤트를 지운다. 그러면 C-146도 함께 사라진다.
- **효과**: 두 파일에서 약 30줄을 지우고 갱신 경로가 2개로 준다. SO에 남는 죽은 구독이 0이 된다.
- **작업량**: S

#### C-132 · UI 포커스·테두리 색이 6개 파일에 숫자로 박혀 있다
- **심각도·검증**: low · 개연(지금은 모든 곳의 값이 같아 실제로 어긋난 색은 없다)
- **위치**: `Assets/Scripts/UI/Skin/RoundedPlate.cs:37`(`:17` rim). 관련: `VectorUiImage.cs:257`, `Assets/Scripts/UI/Pouch/PouchSlotUI.cs:31`, `DashCooldownUI.cs:157-158`, `ControlFocusRing.cs:12`
- **문제(왜)**: '선택과 호버는 같은 윤곽에서 표시한다'(AGENTS.md)는 규칙의 핵심 색이 코드 상수로 흩어져 있다. 하나만 빠져도 포커스 색이 섞인다.
- **고치는 법**: RoundedPlate에 `internal static readonly Color32 FocusInk = new(255,237,196,255), RimInk = new(119,132,134,255);`를 두고 5곳이 참조한다. 제작실에서 조절할 필요가 실제로 생기면 그때 UISkinSettings로 옮긴다.
- **효과**: 색 원본이 6곳에서 1곳으로 준다(이 수정만으로 제작실에서 조절할 수 있게 되지는 않는다).
- **작업량**: S

#### C-135 · TMPTextEffectPlayer가 VectorUiInlineIcons를 Awake에서만 찾아, 아이콘 컴포넌트가 나중에 붙으면 비트맵 아이콘이 다시 보인다
- **심각도·검증**: low · 개연(정상 경로에서는 아이콘이 먼저 붙어 Awake가 찾는다)
- **위치**: `Assets/Scripts/UI/Text/TMPTextEffectPlayer.cs:31`(`:28-32`). 관련: `:245-257`, `VectorUiInlineIcons.cs:58`, `:64-68`, `TutorialQuestPanelController.cs:138-139`, `PixelText.cs:91-92`
- **문제(왜)**: 효과 플레이어가 먼저 붙는 순서가 되면 Capture가 알파 255 기준을 복사한 뒤 아이콘 쪽이 알파를 내리므로, 매 프레임 Pose가 비트맵 스프라이트를 되살린다. 벡터 아이콘과 비트맵이 이중으로 그려지고 타이핑 효과에서 숨겨야 할 아이콘이 먼저 보인다.
- **고치는 법**: Pose의 `:245` 앞에 `if (inlineIcons == null) TryGetComponent(out inlineIcons);` 한 줄을 넣는다.
- **효과**: 컴포넌트 부착 순서와 관계없이 아이콘이 한 번만 그려진다.
- **작업량**: S

---

### 테마 20 — SceneLoader·Fader 잔재 정리 (우선순위 20)

- **무엇**: SceneLoader의 읽히지 않는 직렬화 필드와 쓰이지 않는 진입점, Fader의 미사용 모드와 신호 방송, 효과 없는 프리팹 줄, 가짜 코루틴을 지운다. 층 이동 중 로딩 우선순위 설정을 필요한 구간에만 둔다.
- **왜**: 로딩 화면이 팔레트 페이드로 바뀐 뒤 남은 칸들이 인스펙터를 읽는 사람을 오도한다(툴팁이 약속하는 '유지 시간 조절'은 효과가 0). Fader 391줄 가운데 절반 가까이가 쓰이지 않는 경로라 화면 전환 버그를 고칠 때 읽을 분량만 늘린다.
- **어떻게**: 각 항목의 '고치는 법'대로 한다. C-155는 먼저 측정한다.
- **효과**: Fader 약 100~150줄, SceneLoader 약 15줄, 직렬화 필드 4개, 프리팹 오브젝트 2개 이상, CaptureAsync 6줄을 지운다. 씬 전환 진입점이 2개에서 1개로 준다. (측정으로 확인되면) 층 이동의 검은 화면 시간이 준다.
- **작업량**: M
- **선행·주의**: 테마 1 뒤에 한다. `loadingText`(실패 문구)와 `Progress`/`SetProgress`(에디터 로딩 검사 `SceneLoadingTools`가 씀)는 남긴다.
- **검증**: `Tools > Loading > Run Scene Transition Check`, `-Suite RenderBudget`(TravelStage), `-Suite Dungeon`(층 이동), `-Suite Save`.

#### C-063 · SceneLoader에 읽히지 않는 직렬화 필드와 쓰이지 않는 진입점이 남아 있다
- **처리(Phase 3 wave 2, 2026-12-07)**: 처리. `SceneLoader`의 `loadingBackGround`·`loadingSprites`·`progressFill`·`SceneNames`·`LoadScene` 두 벌과 프리팹 LoadingBackGround·LoadingProgress/Fill을 지웠다. 씬 전환 입구는 `SceneLoader.Load` 하나(C-024 포함).
- **심각도·검증**: low · 확인
- **함께 보고됨**: C-024(low · 확인, 진행 막대·배경·문구가 항상 숨겨진 죽은 UI), C-032(low · 확인, loadingSprites·waitChangeDelay 미사용)
- **위치**: `Assets/Scripts/UI/Menu/SceneLoader.cs:22`. 관련: `:8`(SceneNames), `:25-26`(waitChangeDelay와 툴팁), `:87-88`(LoadScene 두 개), `:118-120`(Show가 숨기기만), `Assets/Resources/UI/SceneLoader.prefab:195-199`, `Assets/Scripts/UI/Menu/MainMenuManager.cs:42`, `:105`, `:110`
- **문제(왜)**: `loadingSprites`·`waitChangeDelay`는 읽는 코드가 없다. 툴팁은 '모든 초기화가 끝난 뒤 로딩 화면을 유지할 실시간 초'를 약속하지만 값을 바꿔도 아무 효과가 없어 기획자를 속인다. `loadingSprites`는 Resources 프리팹이 불필요한 텍스처를 빌드에 끌어들이게 한다. 진행률은 계산(GameManager.LoadingProgress, MapGenerator.GenerationProgress 20여 곳)만 하고 표시하지 않는다(C-024). 진입점이 두 개라 MainMenuManager가 인스턴스를 캐시하고 IsLoading을 중복 검사한다.
- **고치는 법**: loadingSprites, waitChangeDelay, loadingBackGround, progressFill과 프리팹의 해당 오브젝트(Show의 SetActive 두 줄 포함), SceneNames enum, LoadScene 두 개를 지운다. MainMenuManager는 `SceneLoader.Load(name)`만 호출하고 `sceneLoader` 필드를 없앤다. Progress는 internal로 낮춘다.
- **효과**: 코드 약 15줄, 직렬화 필드 4개, 프리팹 오브젝트 2개 이상을 지우고 씬 전환 진입점이 하나가 된다.
- **작업량**: S

#### C-025 · Fader가 UI/스프라이트/화면 3모드와 FadeSignal 방송을 갖췄지만 인스턴스는 화면 커튼 1개뿐이다
- **처리(Phase 3 wave 2, 2026-12-07)**: 처리. `Fader`는 화면 커튼 전용이다(UI/Sprite 모드·신호 방송·인자 없는 FadeOut/FadeIn 삭제).
- **심각도·검증**: low · 확인
- **위치**: `Assets/Scripts/UI/Tool/Fader.cs:167`. 관련: `:22-27`, `:115`, `:138-146`, `:153`, `:186-`, `:245`, `Assets/Scripts/UI/Menu/SceneLoader.cs:107`, `Assets/Prefabs/UI/ScreenFadeCanvas.prefab`
- **문제(왜)**: Fader GUID는 ScreenFadeCanvas.prefab에만 있고 그것은 FullScreen 모드라 신호를 듣지 않는다. 그래서 FadeSignal 리스너가 0개이고, `Fader.cs:245`와 `SceneLoader.cs:107`의 Fire는 받는 쪽이 없다. UI/Sprite 모드, OnSignal, SignalAction도 쓰이지 않는다. 기획자가 코드 없이 연출을 얹게 하려는 확장점이었지만 쓴 곳이 없다.
- **고치는 법**: Mode의 UI/Sprite 분기, Signal.Listen/Fire와 OnSignal, SignalAction 열, fadeInOnEnable·deactivateOnFadeOutComplete를 지운다. FadeSignal enum과 신호별 Row(지속시간 선택)는 남긴다.
- **효과**: 쓰이지 않는 모드와 방송 경로 약 100~150줄이 빠진다.
- **작업량**: M

#### C-034 · 화면 페이드가 두 계통(셰이더 전역 vs Fader 커튼)이고 커튼의 씬/층 설정 줄은 동작하지 않는다
- **처리(Phase 3 wave 2, 2026-12-07)**: 처리. `ScreenFadeCanvas`의 동작하지 않던 2·3번 줄을 지웠다(방이동 줄만 남음).
- **심각도·검증**: low · 확인
- **위치**: `Assets/Scripts/UI/Menu/SceneLoader.cs:137`(`:133-152`). 관련: `Fader.cs:167`, `ScreenFadeCanvas.prefab`(signal 2·3 줄), `DoorController.cs:78`, `:88`, `UIBasedMiniMap.cs:835`, `Assets/Scripts/UI/Tool/FadeSignal.cs`
- **문제(왜)**: 씬·층 전환은 SceneLoader의 팔레트 페이드가, 방 이동은 CanvasGroup 커튼이 맡아 지속시간·곡선·색 조절 위치가 둘이다. 기획자가 프리팹의 signal 2/3 줄(0.5초, hold 0.2, 검정)을 고쳐도 아무 변화가 없다. FadeSignal·Fader 문서 주석도 실제 경로와 다르다.
- **고치는 법**: ScreenFadeCanvas.prefab의 signal 2/3 Reaction을 지운다. FadeSignal.cs의 씬전환·층이동 주석은 'SceneLoader가 방송만 하고 화면은 SceneLoader 팔레트 페이드(fadeSeconds)가 가린다'로 고친다. 계통 통일은 설정할 곳이 헷갈린다는 실제 보고가 나오면 그때 다룬다.
- **효과**: 기획자가 효과 없는 줄을 고치는 일이 사라지고 주석이 실제 경로와 맞는다. 코드 동작은 바뀌지 않는다.
- **작업량**: S

#### C-064 · FloorPortalGraphic.CaptureAsync는 동기 호출을 감싼 가짜 코루틴이다
- **처리(Phase 3 wave 2, 2026-12-07)**: 처리. `FloorPortalGraphic.CaptureAsync`를 지우고 `SceneLoader`가 `Capture(PolishFeedback.Player)`를 바로 부른다.
- **심각도·검증**: low · 확인
- **위치**: `Assets/Scripts/UI/Menu/FloorPortalGraphic.cs:105`(`:105-109`). 관련: `SceneLoader.cs:184`
- **문제(왜)**: 이름은 비동기인데 실제로는 동기다. 클로저 할당과 코루틴 한 프레임 처리만 늘고, 읽는 사람은 캡처가 여러 프레임에 걸친다고 오해한다. 에디터 검사들은 이미 동기 Capture를 직접 쓴다.
- **고치는 법**: CaptureAsync를 지우고 SceneLoader에서 동기 `FloorPortalGraphic.Capture(...)`를 부른다. 인자는 Unity 객체에 `?.`를 쓰지 않도록 테마 21의 `GameManager.Player`를 쓴다.
- **효과**: 약 6줄과 오해를 부르는 API 1개가 사라진다.
- **작업량**: S

#### C-155 · 층 이동의 가려진 로딩 구간에서 백그라운드 로딩 우선순위를 낮춰 로딩만 길어진다
- **심각도·검증**: low · 개연(측정 없음)
- **위치**: `Assets/Scripts/UI/Menu/SceneLoader.cs:160`(`:160-164`). 관련: `:189-201`, `:209`, `:222-224`, `PixelArtUpscaleRig.cs:67-71`, `MapGenerator.cs:1332`
- **문제(왜)**: 층 이동에서 스트리밍과 방 생성은 3초 포탈 연출과 방 퇴역이 끝난 뒤, 즉 `FloorIsCovered = true`로 화면이 단색일 때 시작한다. 그런데 `ThreadPriority.Low`와 비동기 인스턴스 통합 2ms 설정이 LoadAndReveal 전체에 걸려, 끊김이 보이지 않는 구간에서 로딩만 느리게 한다.
- **고치는 법**: 설정을 포탈 연출 루프(`:189-201`) 동안만 적용하고 `FloorIsCovered = true` 직후 원래 값으로 되돌린다. 또는 RenderBudget으로 효과를 측정한 뒤 제거한다.
- **효과**: 층 이동 로딩 시간이 줄 수 있다. `-Suite RenderBudget`의 TravelStage로 측정한다.
- **작업량**: S

---

### 테마 21 — 주석·이름 정리 (우선순위 21)

- **무엇**: 존재하지 않는 타입·필드·키를 안내하는 주석과 문서를 고친다. 죽은 메서드와 분기를 지우고, 오해를 부르는 이름(handtest.png, playerSkillInventoryManager)을 바꾸며, 플레이어 접근자를 GameManager로 옮긴다.
- **왜**: AGENTS.md 규칙상 활성 주석은 현재 코드 수정에 필요한 이유만 담아야 한다. 틀린 안내는 AI 검색과 사람 모두를 잘못된 위치로 보낸다. 이름만 테스트용인 활성 에셋은 정리 작업에서 지워지기 쉽다.
- **어떻게**: 각 항목의 '고치는 법'대로 한다. 에셋 이름 변경은 `.meta`를 함께 옮겨 GUID를 유지한다.
- **효과**: 틀린·낡은 안내 약 10곳이 정리되고, 죽은 메서드·분기 약 25줄을 지운다. 활성 에셋 오삭제 위험 1개가 사라진다.
- **작업량**: S
- **선행·주의**: C-042의 README 수정은 C-047(RewardCardSurface 삭제)과 함께 한다. C-072가 원래 제안한 'SceneNames enum으로 씬 이름 모으기'는 C-063이 그 enum을 지우므로 하지 않는다(필요하면 `const string` 클래스로 한다).
- **검증**: 오프라인 컴파일, `-Suite Presentation`(손 스프라이트 클립), `-Suite Baseline`(`-CompareTo`로 asset-inventory 비교).

#### C-030 · 카메라 조준 기울임(SetAiming)은 호출하는 곳이 없어 마우스 분기 전체가 죽은 코드다
- **처리(Phase 3 wave 1, 2026-12-07)**: 완료. `CameraTargetController`의 조준 모드(`SetAiming`·`isAiming`·`leanWeight`·`maxOffset`·`_targetOffset`·기즈모) 삭제.
- **심각도·검증**: low · 확인
- **위치**: `Assets/Scripts/Managers/Camera/CameraTargetController.cs:25`, `:52`
- **문제(왜)**: isAiming을 켜는 경로가 없어 `:52` 분기와 maxOffset 같은 직렬화 칸이 쓰이지 않는다. 그런데도 레거시 Input 사용처로 남아 입력 백엔드 정리를 막고, 조준하면 카메라가 기운다는 잘못된 인상을 준다.
- **고치는 법**: SetAiming, isAiming 분기, 관련 칸을 지우고 LateUpdate는 플레이어 추종만 남긴다. 필요해지면 Input System 조준 헬퍼로 다시 만든다.
- **효과**: 죽은 분기와 레거시 입력 사용처가 하나씩 준다.
- **작업량**: S

#### C-033 · 플레이어 접근 보일러플레이트가 흩어져 있고, 기존 헬퍼 PolishFeedback.Player는 12곳만 쓴다
- **심각도·검증**: low · 확인(주장 일부 반박: 직접 가드는 약 24곳(53곳 아님)이다. PlayerStat() 위치는 `Assets/Scripts/Systems/Growth/EquipmentInventoryManager.cs:50`, `Assets/Scripts/Systems/Growth/ItemPouch.cs:197`이다)
- **위치**: `Assets/Scripts/Effect/PolishFeedback.cs:184`
- **문제(왜)**: null 가드 형태가 제각각이고, 연출 클래스(PolishFeedback)가 플레이어 접근의 사실상 공용 진입점이 되어 의존 방향이 거꾸로다.
- **고치는 법**: GameManager에 `public static PlayerController Player => Instance != null ? Instance.PLAYERCONTROLLER : null;`을 두고 PolishFeedback.Player가 이를 가리킨다. 직접 가드한 곳은 손이 갈 때 바꾼다.
- **효과**: 가드가 점진적으로 한 줄로 준다. 테마 14·20의 `?.` 사용을 피하는 데도 쓴다.
- **작업량**: S

#### C-041 · handtest.png는 이름만 테스트용이고, 실제로는 플레이어 손 포즈의 첫 항목이자 애니메이션 클립 6개가 쓰는 활성 에셋이다
- **심각도·검증**: low · 확인
- **위치**: `Assets/Resources/PlayerHandPoses.handposes:1`. 관련: `Assets/Resources/Sprites/Player/handtest.png`, `Assets/Editor/Equipment/HandPoseImporter.cs`, Player_AnimClip_Attack_Light1·Attack_Light2·Attack_Medium·Dashf·Idle·Run.anim
- **문제(왜)**: 'test'라는 이름 때문에 정리 작업에서 지워지기 쉽다. 지우면 플레이어 평타·대쉬·이동 클립의 손 스프라이트가 사라진다.
- **고치는 법**: `.meta`와 함께 의미 있는 이름(예: `Hand_Default.png`)으로 옮기고 handposes 첫 줄의 경로를 고친다. GUID가 유지되므로 클립은 그대로 연결된다.
- **효과**: 잘못 삭제될 위험이 사라진다.
- **작업량**: S

#### C-042 · 낡은 주석·문서가 존재하지 않는 타입과 필드를 안내한다
- **처리(Phase 3 wave 2, 2026-12-07)**: 처리(Signal 부분). `Signal.cs` 요약이 버스 사용자를 `ShakeSignal` 하나로 적는다.
- **심각도·검증**: low · 확인
- **위치**: `Assets/Scripts/UI/Tool/Signal.cs:8`(`:8`, `:10`). 관련: `Assets/Scripts/UI/State/DashCooldownUI.cs:10`, `PlayerStateUI.cs:22-23`, `Assets/Scripts/UI/SkillExplain/SkillExplainSlotUI.cs:8`, `Assets/Prefabs/UI/InventoryUI_README.md:66`
- **문제(왜)**: 'FadeKind'라는 타입은 없고(실제는 FadeSignal), '카메라 쉐이크 신호'는 구현이 없다. DashCooldownUI의 'ChargeText'는 존재하지 않는 필드다. README는 쓰이지 않는 RewardCardSurface에서 카드 색을 조절하라고 안내한다. ArrowImage(스킬 교체 UI)와 '플레이어 스킬(Q/E/R)'은 퇴역 기능 안내다.
- **고치는 법**: Signal.cs:8-10은 'FadeSignal과 ShakeSignal', '둘(페이드/UI쉐이크)'로 고친다. DashCooldownUI 요약은 pip 표시 설명으로 바꾼다. README:66은 실제 색 지정 위치로 바꾼다. ArrowImage와 Q/E/R은 C-044·C-046에서 필드·주석과 함께 정리한다.
- **효과**: 틀린 안내 3곳과 낡은 안내 2곳이 정리된다.
- **작업량**: S

#### C-072 · 코드와 어긋난 주석과 죽은 GameManager 멤버가 남아 있다
- **처리(Phase 3 wave 1, 2026-12-07)**: 일부 완료. `GameManager.SetTimeStop`·`IsTimeStopped` 삭제.
- **심각도·검증**: low · 확인
- **위치**: `Assets/Scripts/Managers/UI/UIPopUpManager.cs:9`. 관련: `:32`, `Assets/Scripts/Core/CommandData.cs:22`, `:160-164`, `Assets/Scripts/Managers/GameManager.cs:39`, `:60-66`
- **문제(왜)**: UIPopUpManager 주석은 지도가 M키라고 하지만 실제로는 Tab(`MapToggle=<Keyboard>/tab`)이다. CommandData는 '5종'이라 하지만 상태이상은 9종이고, '지금은 빙결만 띄운다'와 달리 코드는 `Freeze || Bleed || Vulnerable`이다. SetTimeStop/IsTimeStopped는 호출처가 0이다. `playerSkillInventoryManager`의 실제 타입은 EquipmentInventoryManager라 장비 관련 코드를 찾을 때 검색에서 빠진다.
- **고치는 법**: 주석을 현재 동작으로 고치고 SetTimeStop/IsTimeStopped를 지운다. `playerSkillInventoryManager`는 `[FormerlySerializedAs]`를 붙여 `equipmentInventory`로 바꾼다.
- **효과**: 죽은 메서드 2개(약 7줄)를 지우고 오도하는 주석 5곳을 정리한다.
- **작업량**: S

---

## 5. 삭제 후보

근거가 확인된 것만 적었다. 줄 수는 대략값이다. "조건부"는 앞선 테마의 작업이 끝나야 지울 수 있다는 뜻이다.

| 대상 | 파일 | 약 줄 수 | 근거 |
|---|---|---:|---|
| 보상 Surface 3종 + RewardSkipButton override + UIKitApply 3줄 | `Assets/Scripts/UI/Reward/RewardPixelSurface.cs`, `RewardCardSurface.cs`, `RewardSkipSurface.cs`, `RewardSkipButton.cs:9`, `Assets/Editor/UI/UIKitApply.cs:158`·`:183`·`:470` | 135 | 세 GUID가 프리팹·씬 참조 0, `:9` 분기 항상 false, UIKitApply 줄은 NRE를 낸다(C-047) |
| UIKeepOnTop·UIChildrenWatcher + 스킨 도구 onTop 경로 | `Assets/Scripts/UI/Skin/UIKeepOnTop.cs`, `UIChildrenWatcher.cs`, `Assets/Editor/UI/UISkin/UISkinApplyTool.cs:193-205`·`:360` | 60 | GUID 참조 0, 유일한 사용처가 미니맵을 퇴행시키는 도구 경로(C-070). Legacy에 .txt로 보관 |
| Base_DebuffUITerminal + PlayerDebuffTerminal | `Assets/Scripts/UI/Debuff/Define/Base_DebuffUITerminal.cs`, `PlayerDebuffTerminal.cs` | 24 | 구현 하나뿐인 추상 계층 + 세 메서드 모두 빈 본문(C-051) |
| DebuffIcon 발동 상태 else 분기 | `Assets/Scripts/UI/Debuff/DebuffIcon/DebuffIcon.cs:70-81` | 12 | `SetTriggeredState(true)`가 유일한 호출(C-051) |
| DOTween 플러그인과 설정 에셋 | `Assets/Plugins/Demigiant/`, `Assets/Resources/DOTweenSettings.asset`, ProjectSettings DOTWEEN 정의 | 0(바이너리 약 741KB) | .cs에서 DG.Tweening·DOTween 참조 0건(C-060) |
| LocalizedSkillText + CommonTooltipUI 프리팹의 죽은 키워드 컴포넌트 3개 | `Assets/Scripts/Localization/LocalizedSkillText.cs`, `Assets/Prefabs/UI/Hand Slot Selection/CommonTooltipUI.prefab` | 31 | 루트 LocalizeStringEvent의 테이블·키가 비어 발화 0, 패널 blocksRaycasts=false로 KeywordTooltipController 이벤트 0(C-071) |
| Fader UI/Sprite 모드와 신호 방송 | `Assets/Scripts/UI/Tool/Fader.cs` | 120 | 인스턴스는 FullScreen 1개, FadeSignal 리스너 0(C-025) |
| SceneLoader 죽은 필드·enum·진입점 + CaptureAsync | `Assets/Scripts/UI/Menu/SceneLoader.cs:8`·`:22`·`:25-26`·`:87-88`·`:118-120`, `Assets/Resources/UI/SceneLoader.prefab`, `Assets/Scripts/UI/Menu/FloorPortalGraphic.cs:105-109` | 21 | 읽는 코드 0, 호출부 0, CaptureAsync는 동기 호출 래퍼(C-063·C-064) |
| ScreenFadeCanvas signal 2/3 Reaction 줄 | `Assets/Prefabs/UI/ScreenFadeCanvas.prefab` | 0(프리팹 2줄 묶음) | FullScreen 커튼은 신호를 듣지 않아 효과 없음(C-034) |
| FeedbackDistortionFeature 호환 Execute | `Assets/Scripts/Effect/FeedbackDistortionFeature.cs:58`·`:70-80` | 12 | `m_EnableRenderCompatibilityMode: 0`이라 호출되지 않음(C-081) |
| 가드 연출 예산 분기 + PlayerFeedback 소환수 준비 분기 | `Assets/Scripts/Effect/PolishFeedback.cs:11`·`:42`·`:49-51`·`:57`·`:70`, `Assets/Scripts/Effect/PlayerFeedback.cs:82-84` | 10 | PerfectGuard* 재생 코드 없음, `basicReady=false` 상수(C-087·C-079) |
| VisualSquashStretch 죽은 API와 Guard 펄스 | `Assets/Scripts/Effect/VisualSquashStretch.cs:29`·`:78`·`:152`·`:158` | 10 | 직렬화·코드 호출 0건(C-077) |
| 미사용 연출 소리 경로(조건부: 2·4·79번 이관 후) | `Assets/Scripts/Effect/FeedbackCatalog.cs:67-69`, `PolishFeedback.cs:79-84`, `Assets/Editor/Feedback/FeedbackSetup.cs:169` | 20 | legacy sound를 쓰는 항목이 3개뿐(C-086) |
| PlayerStateUI 빈 훅·미사용 필드 | `Assets/Scripts/UI/State/PlayerStateUI.cs:38-39`·`:103`·`:199-200`, `UIPopUpManager.cs:271`·`:272`·`:278` | 15 | 빈 메서드, 사용처 0(C-044) |
| DashCooldownUI 죽은 캐시·API·로그 | `Assets/Scripts/UI/State/DashCooldownUI.cs:86`·`:94`·`:173-176`·`:197-200` | 15 | 부수효과 없는 분기, 호출 0(C-045). 3벌 합치기까지 하면 약 50줄 |
| SkillExplainSlotUI 빈 상태 경로 | `Assets/Scripts/UI/SkillExplain/SkillExplainSlotUI.cs:55-56`·`:81` | 15 | SetEmpty 호출 0(C-046) |
| UIPopUpManager Obsolete API(조건부: 호출처 2곳 이관 후) | `Assets/Scripts/Managers/UI/UIPopUpManager.cs:226-238`, CloseAll | 13 | 호출처 PopupSystem·VillageDebugLoadout 2곳, CloseAll 호출 0(C-066) |
| GameManager SetTimeStop/IsTimeStopped | `Assets/Scripts/Managers/GameManager.cs:60-66` | 7 | 호출처 0(C-072) |
| CameraTargetController 조준 분기 | `Assets/Scripts/Managers/Camera/CameraTargetController.cs:25`·`:52` 주변 | 15 | SetAiming 호출 0(C-030) |
| MainMinionSelectionUI 미사용 공개 메서드 | `Assets/Scripts/UI/Reward/MainMinionSelectionUI.cs:44`·`:211` | 4 | .cs·.prefab·.unity 참조 0(C-049) |
| TitleCrystalBall 구독 경로와 SO Changed | `Assets/Scripts/UI/Menu/TitleCrystalBall.cs:94-106`·`:241-244`, `TitleCrystalBallSettingsSO.cs:73`·`:76`·`:87` | 30 | Update·EditorTick이 같은 갱신을 이미 함(C-131) |
| TextEffectType enum | `Assets/Scripts/UI/Text/TextEffectParser.cs:10-18`·`:26` | 12 | 문자열 왕복 중간 단계(C-058) |
| CharacterHealth.TriggerDamagePopup | `Assets/Scripts/Entities/CharacterHealth.cs:416` | 4 | 호출부 0(C-126) |
| FloatingTextSpawner 대체 색·Army 분기 + 허수아비 추가 스포너 | `Assets/Scripts/UI/Text/FloatingTextSpawner.cs:81-84`·`:107-120`, `Assets/Prefabs/Enemy/Enemy Scarecrow.prefab:164-167` | 20 | 플레이어·소환수에 스포너 없음, 추가 스포너는 팔레트 없음(C-059) |
| 죽은 셰이더 계산·잔재 멤버 | `Assets/Shaders/PixelArt/PixelArtIntegerUpscale.shader:39-41`, `Assets/Scripts/Rendering/WorldDepthOrder.cs:21`·`:30`·`:60` | 6 | centerUV 미사용, MembershipVersion 읽는 곳 없음(C-091·C-093) |
| UIOpenMotion startScale | `Assets/Scripts/UI/Skin/UISkinSettings.cs:196-197`, `UIOpenMotion.cs:41` | 3 | 읽는 코드 없음(C-061) |
| PlayerAttackSoundData.PickAt | `Assets/Scripts/Audio/PlayerAttackSoundData.cs:48-52` | 5 | 호출부 0(C-090) |
| DialogueTrigger 상점 분기 | `Assets/Scripts/UI/Dialogue/DialogueTrigger.cs:78-79` | 3 | 컴포넌트가 어떤 에셋에도 붙어 있지 않고 방문 완료는 상점 창이 이미 세움(C-057). 파일 전체(90줄)는 `RoomInstance.cs:315`가 찾는 훅이라 남긴다 |
| CounterGaugeBarUI 탐색·폴백(조건부: 프리팹 연결 후) | `Assets/Scripts/UI/HP/WorldTransform/CounterGaugeBarUI.cs:27-28`·`:36` | 15 | 프리팹 연결이 비어 탐색이 정상 경로가 됨(C-056) |

## 6. 검증 방법 정리

| 바뀌는 것 | 실행할 것 | 볼 것 |
|---|---|---|
| 씬 전환·로딩·세이브(테마 1·20) | `Tools > Loading > Run Scene Transition Check`, `-Suite Save`, `-Suite Dungeon` | 실패 분기 후 타이틀 복귀, 새 게임 확인 창, 층 이동 |
| HUD·플레이어 입력(테마 2·17) | `-Suite Combat`, `-Suite Presentation`, `-Suite UIResolution` | 교대 진입 일격 대상, 슬롯 크기, 7개 Game View 크기 배치 |
| 소리·연출 카탈로그·DATA(테마 3·16) | `-Suite Workshop`, `-Suite CombatPolish`, `-Suite ProjectContent` | WorkshopSoundCheck·화면·연출 검사, 혼전 성능, DATA 굽기 왕복 |
| 미니맵·이펙트 상시 비용(테마 4·14) | `-Suite Performance`, `-Suite CombatPolish` | 큰 방 UI 오브젝트 수·생성 시간, BattleScene 시드 907 로그 |
| 배포판 경계(테마 5) | `-Suite RenderBudget`, `-Suite Baseline -CompareTo <이전 asset-inventory.json>`, 오프라인 컴파일(+`NECRO_RENDER_BENCH`) | Build Report의 Galmuri*.ttf·DOTween 제외, 에셋 인벤토리 차이 |
| 셰이더·렌더링(테마 8·12·13) | `-Suite ArtDirection`, `-Suite UIResolution`, `-Suite RenderBudget`, `-Suite World` | 논리 픽셀 폭, GPU/CPU p95, SceneGround·안개 마스크 |
| 글꼴·툴팁·현지화(테마 9·13·15) | `-Suite Typography`, `Tools > UI > Rebuild Pixel Font Atlases` | 라벨 크기, 아틀라스, 언어 선택, 피해 숫자 |
| 정적 상태·null 규약(테마 11) | 오프라인 컴파일, `-Suite Workshop`, `-Suite Presentation`, `-Suite Baseline` | 제작실 주머니 미리보기와 실제 V키, 에디터 HUD 모션 |
| 제작실 화면 칸 변경(테마 16·19) | `Tools > 제작실 > 자동 점검 (Self Check)`, `-Suite Workshop` | 화면 열기 묶음(ScreenChecks)의 그리기 실패·글리프·넘침, SkinUses 대조 |

모든 명령은 `pwsh -NoProfile -File Tools/Invoke-UnityVerification.ps1 -Suite <이름>` 형식이다. Windows 실행 빌드 갱신은 사용자가 빌드를 요청한 경우에만 한다(AGENTS.md). 새 게임과 일부 런 테스트는 저장 데이터를 바꿀 수 있으니 격리 프로젝트에서 돌린다.
