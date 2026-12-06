# Legacy

교체되거나 더 이상 쓰지 않는 코드·에셋·도구·문서를 보관한다. 이 폴더는 프로젝트 루트에 있어 Unity의 에셋·스크립트·패키지 탐색 범위 밖이다.

## AI와 검색에서 제외

이 목차(`Legacy/README.md`)만 읽는다. 하위 폴더는 다음 장치가 막는다.

| 장치 | 범위 |
| --- | --- |
| `.claude/settings.json`의 하위 폴더별 `Read(/Legacy/<폴더>/**)` 거부 | Claude Code의 Read·Grep·Glob. 경로가 `/`로 시작해 설정 파일 기준 프로젝트 루트에 고정된다. `Read(/Legacy/*/**)` 한 줄로 쓰면 README까지 막히므로 폴더마다 적는다. **새 최상위 폴더를 만들면 규칙을 한 줄 추가한다.** 빠지면 `Invoke-UnityVerification.ps1`이 모든 스위트 시작 전에 실패한다 |
| `.rgignore`의 `/Legacy/` | rg 기반 검색 |
| `AGENTS.md` | 보관 이력을 요청한 경우에만 읽는다는 지시 |

`git grep`이나 스크립트로 참조를 스캔할 때는 `':!Legacy'`를 넣어 제외한다. 보관 이력이 필요하면 사용자가 거부 규칙을 잠시 풀거나 파일을 직접 연다.

이름에 Legacy가 들어 있지만 **활성인 폴더**가 있다. 막거나 옮기지 않는다.

- `Assets/Prefabs/Map/Objects/Legacy`: 방 프리팹과 제작실 카탈로그가 참조
- `Assets/Resources/Sprites/Tile/Legacy`: `ARTIST/manifest.json`과 접지점 굽기가 사용
- `ARTIST/LEGACY`: 현재 씬이 쓰는 그림

## 보관 규칙

- `Tools/Invoke-UnityVerification.ps1`이 막는 실행 확장자(`.cs .dll .exe .asmdef .asmref .shader .shadergraph .compute .ps1 .cmd .bat .sh .py .js .mjs .ts .lua`)는 `.txt`를 붙여 보관한다. 원래 확장자로 두면 모든 검증 스위트가 실패한다.
- Unity 메타데이터는 `.meta.txt`로 보관한다. `.unity`·`.prefab`·`.asset`·`.mat`도 일관성을 위해 `.txt`를 붙인다. png·aseprite·svg는 그대로 둔다.
- 코드 일부만 떼어 보관할 때는 원래 파일 경로를 딴 `.txt`에 원래 위치와 커밋을 적는다.
- 항목을 추가하면 아래 표에 원래 경로, 보관 사유, 대체 위치를 적는다.

## 목록

| 경로 | 보관 대상 | 현재 작업 위치 |
| --- | --- | --- |
| `Editor/UI` | 초기 TMP 일괄 변환과 1006 레이아웃 초기화. 상점 팝업 프리팹 빌더(`ShopPopupUIBuilder`, Tools/Shop/Build Shop Popup Prefab)와 UI 캔버스 설정 1~3(`UICanvasSetupTool`) — 다시 실행하면 손으로 꾸민 프리팹·캔버스 설정을 덮어쓴다. 2026-12 6f6ecf06 병합 때 보관. 글자 모션 미리보기(`TextMotionPreview`, 옛 Sunyunie 글자 모션 탭의 프리셋 미리보기·한 프레임·영문·모션 감소·[프리셋 복제]·[번역 문구와 프리셋 ID 검사]). 2026-12-02 퇴역. 기능 대조는 [이관 계획 부록 F](../Docs/Maintenance/제작도구_인게임_이관과_레거시_정리_계획.md#부록-f-화면연출사운드-도구-대조표). UI 렌더러 정리 `UILitRendererTool`(Tools/UI Canvas Setup 4~7), 주머니 프리팹 저작 `StackedInventoryEditor`, `InventoryUISetup`의 저작 메뉴 둘(`InventoryUISetup.Apply.cs.txt`, Tools/UI/0928/Apply …). 2026-12-02 B-3. UI 스킨 일괄 붙이기 `UISkinApplyTool`(Tools/UI 스킨/인게임 UI 프리팹에 스킨 붙이기, UI 스킨 설정 인스펙터의 '스킨 다시 붙이기' 버튼)과 `OptionSceneSkinTool`(Tools/UI 스킨/옵션 씬에 스킨 붙이기, `SheetPath`로 묶임), 결과가 프리팹·씬에 저장된 일회용 UI 키트 적용 `UIKitApply`(Tools/UI/UI 키트/…) — 다시 실행하면 UI 키트 그림을 옛 UI_Panel 스킨으로 덮거나 중간에 실패해 dirty 씬을 남긴다. 2026-12-05 퇴역(감사 D2-005·D2-020·D2-055) | 런타임 `PixelUiTypography`, Sunyunie Panel, `HudLayoutChecks`. 상점 팝업은 `Resources/UI/ShopPopupUI.prefab`을 직접 편집, UI 렌더러 정리 도구는 없다(런타임 `UISpriteUnlit.mat`은 Resources에 남김). 인벤토리 검증은 `Tools/UI/0928/Validate inventory UI`(`InventoryUISetup.Validate`). 글자 모션은 제작실 > 게임 콘텐츠 > 화면·연출 > 글자(미리보기 열 ▶), ID 검사는 `-Suite Workshop`의 `WorkshopPresentationCheck` 13. UI 스킨 역할은 프리팹에 `UISkinPart`(Add Component > UI 스킨 > 스킨 이미지)를 직접 붙이고 값은 제작실 > 게임 콘텐츠 > 화면·연출 > UI 스타일, UI 키트 배치는 프리팹·씬 값이 기준 |
| `Editor/Map` | 초기 미니맵·지형 설정 도구. 번역·플레이어 5값 기준선 추출(`ProjectContentBaseline.cs.txt`, 격리 복사본에서 Unity 번역 표와 플레이어 프리팹 값을 `LOCALIZATION/STRINGS`·`BALANCE/PLAYER` 문서로 내보내던 호출자 없는 도구). 2026-12-01 퇴역 | 커밋된 프리팹과 프로젝트 설정, `RoomTilemapCheck`, `MapColliderCheck`, `MiniMapCheck`. 번역 기준선 DATA는 이미 커밋돼 있고, 플레이어 공통 규칙은 키가 없으면 프리팹 값이 기준이다(`ProjectPlayerTuning.Default`) |
| `Editor/Gameplay` | 성장 레지스트리 전체 재스캔(`GrowthRegistryEditor`, `GrowthRegistrySO.RefreshRegistry`와 `specialAbilities`), 소환수 관리의 상태이상 공통 수치 열기·대기 효과 빈 소환수 채우기 메뉴. 2026-11-26 퇴역. 상점 목록 전체 재스캔(`ShopRegistrySO.RefreshRegistry`, `ShopRegistrySO.RefreshRegistry.txt`). 2026-11-28 퇴역. 소환수 관리 창(`MinionManagerWindow`, Tools/기획/소환수 관리)과 같은 파일의 애니메이션 미리보기(`MinionAnimPreviewer`), `MinionManagerWindow.cs.txt`. 2026-12-01 퇴역. 기능 대조는 [이관 계획 부록 D](../Docs/Maintenance/제작도구_인게임_이관과_레거시_정리_계획.md#부록-d-소환수-관리-창-대조표). 튜토리얼 완료 기록 메뉴(`TutorialMenuTools`, Tools/기획/플레이테스트/튜토리얼 다시 보기·건너뛰기). 2026-12-02 퇴역(부록 F). 장비 아이콘 경로 검사가 든 호출자 없는 검사 `AugmentRewardCheck`(장비 아이콘과 함께, 2026-12-02 B-1. 사용자 결정 '부르는 곳 없는 검사 4개 보관') | `Tools/기획/레지스트리 새로고침`(`RegistryMenuTools`), 레벨 제작실 > 게임 콘텐츠 > 상태이상, 상점 진열은 제작실 > 게임 콘텐츠 > 아이템. 소환수는 제작실 > 게임 콘텐츠 > 소환수, 공통 규칙은 > 플레이어, 실황·활성 칸 바꾸기는 시험 도구막대 **소환수** 패널, 애니메이션 확인은 소환수 화면 F6 시험. 튜토리얼 완료 기록은 제작실 게임 콘텐츠 허브 **플레이테스트** 카드. 장비 획득·패시브는 `-Suite Workshop`의 `WorkshopEquipmentCheck`·`-Suite Save` |
| `Editor/Items` | 아이템 편집기(`ItemDatabaseWindow`, Tools/기획/아이템 편집기)와 그 공용 그리기(`ItemEditorGUI`)·생성(`ItemCreation`)·인스펙터(`ItemSOEditor`). 2026-11-28 퇴역. 기능 대조는 [이관 계획 부록 B](../Docs/Maintenance/제작도구_인게임_이관과_레거시_정리_계획.md#부록-b-아이템-편집기-대조표) | 제작실 > 게임 콘텐츠 > 아이템 |
| `Editor/Enemy` | 몬스터 편집기(`EnemyEditorWindow`, Tools/기획/몬스터 편집기)와 화면(`EnemyEditorPanel`·`EnemyAssets`·`NewEnemyPopup`). 2026-12-01 퇴역. 기능 대조는 [이관 계획 부록 C](../Docs/Maintenance/제작도구_인게임_이관과_레거시_정리_계획.md#부록-c-몬스터-편집기-대조표) | 제작실 > 게임 콘텐츠 > 몬스터 |
| `Editor/Equipment` | 장비 편집기(`EquipmentEditorWindow`, Tools/기획/장비 편집기)와 화면(`EquipmentEditorPanel`·`EquipmentAssets`·`NewEquipmentPopup`, 헬퍼 `Header`·`DrawSprite`·`FindReferences` 포함). 2026-12-02 퇴역. 기능 대조는 [이관 계획 부록 E](../Docs/Maintenance/제작도구_인게임_이관과_레거시_정리_계획.md#부록-e-장비-편집기-대조표) | 제작실 > 게임 콘텐츠 > 장비, 시험 도구막대 **장비** 패널. 새 손 모양은 Unity의 `Assets/Editor/Equipment`(`HandPoseImporter`, `Tools/Necromander/… Viper …`) |
| `Editor/Audio` | 사운드 테스트 툴(`SoundTestWindow`, Tools/기획/사운드 테스트 툴: 오브젝트 소리·UI 소리·게임 행동·전체 음원 탭, 재생 기록), 애니메이션과 함께 듣기(`SoundAnimPreview`), 사운드 세트 인스펙터(`EntitySoundSetEditor`, [사운드 테스트 툴에서 열기]). 오브젝트 소리를 프리팹의 `EntitySoundSet.sounds`에서 소리 프로필 SO로 옮기면서 2026-12-02 퇴역. 기능 대조는 [이관 계획 부록 F](../Docs/Maintenance/제작도구_인게임_이관과_레거시_정리_계획.md#부록-f-화면연출사운드-도구-대조표) | 제작실 > 게임 콘텐츠 > 사운드(보기 오브젝트·UI·게임 행동·플레이어·전체 음원, 원본은 소리 프로필 `Assets/SOData/Sound/Entities`), 소환수별 소리는 소환수 기본 탭 '소리 프로필', 시험 중 재생 기록은 튜닝 F7 › 소리 |
| `Editor/Combat` | 상태이상 편집기(`StatusEffectEditorWindow`, Tools/기획/상태이상 편집기). 2026-11-27 퇴역. 기능 대조는 [이관 계획 부록 A](../Docs/Maintenance/제작도구_인게임_이관과_레거시_정리_계획.md#부록-a-상태이상-편집기-대조표) | 레벨 제작실 > 게임 콘텐츠 > 상태이상 |
| `Editor/Feedback` | 부르는 곳 없는 연출 검사 셋(`FeedbackValidation`·`ExistingFeedbackValidation`(실행하면 카탈로그를 바꿈)·`GameplayFeedbackChecks`), 기존 연출 Catalog 연결 메뉴(`ExistingFeedbackCatalogEditor.Setup.cs.txt`, Tools/연출/기존 연출을 Catalog에 연결). 2026-12-02 B-3, 사용자 결정 | `HealingFeedbackValidation`(Baseline·Presentation), `Tools/연출/전체 연출 배선 검증`(`FeedbackSetup.Validate`), FeedbackCatalog 인스펙터 '기존 연출 연결 목록 새로고침', 소환수 진화 계열은 `Tools/Village/Verify Minion Evolution Line` |
| `Editor/Localization` | 대화 UI 셋업 메뉴 1(프리팹 만들기)·3(씬에 배치)(`DialogueSetupTools.CreateAndPlace.cs.txt`). 2026-12-02 B-3, 사용자 결정 | `Assets/Prefabs/UI/Dialogue/DialogueUI.prefab` 직접 편집, 메뉴 2·4 |
| `Rendering` | 이전 확대 셰이더와 렌더링 개편 전 구현(카메라 충격, 전투 연출, 층 포털 메시, 지면 그림자, 플레이어 가림, 글자 모션, 나무 바람, 글꼴, 벡터 이펙트, 월드 깊이·효과). 같은 파일이던 `ARTIST/LEGACY/EFFECT/Shadow.aseprite` 사본은 2026-12-02 삭제(보관본과 blob 같음) | `PixelArtIntegerUpscale.shader`와 `Assets/Scripts/Rendering`·`Effect` |
| `Shaders` | 층 강착 원반 셰이더 | 현재 층 전환 연출 |
| `Runtime/Player` | Unity 참조가 없는 이동 코드 백업. `PlayerController`의 옛 1스택 대쉬(`PlayerController.OldDash.cs.txt`: dashSpeed·dashDuration·dashCooldown, `DashCooldown`·`DashCooldownProgress`, Movement의 StartDash·EndDash·TryStartDodge 폴백, `DashCooldownUI`의 기본 1스택 모드, 프리팹 값 15/0.2/1)와 Idle/Walk 상태 패턴(`PlayerAnimationState`·`IdleState`·`WalkState`, 스크립트와 메타). MeleeDodgeController가 있는 Player Melee에서는 닿지 않던 경로. 2026-12-06 퇴역(감사 X18-5·X18-8) | `PlayerController`, `PixelActorMotion`. 대쉬는 `MeleeDodgeController`(정리 `StopDash`·`CancelDash`), 이동 그래프 `PlayerController.dashMovementCurve`. 걷기/대기 모션은 `PlayerController.SetWalkingAnim` |
| `Runtime/Actors` | 참조가 없고 스크립트가 제거된 이전 상태 에셋 | `Assets/Scripts/Entities`와 적 AI 패턴 |
| `Runtime/Map` | 배치 중 방을 생성하던 이전 격자형 던전 구현 | `DungeonLayoutPlanner`, `DungeonLayout`, `MapGenerator` |
| `Runtime/Map/*.PhysicsSpread.cs.txt` | 맵 물리 확산 배치와 그린 복도 연결 경로(`useIsaacStylePlacement=false`). `MapGenerator`의 비격자 본문·복도 연결·통로 길이 기록, `RoomInstance`의 Rigidbody2D·`CleanupPhysics`, `MapGenerationDataSO`의 전환 스위치와 펼치기·복도 조절값. 2026-11-26 퇴역 | 격자 배치(`DungeonLayoutPlanner` → `MapGenerator.IsaacStyleGenerationSequence`) |
| `Runtime/Map/CorridorPainter.cs.txt` | 꺾인 복도 칠하기 `CorridorPainter`(같은 파일의 `PriorityQueueCustom` 포함, 스크립트와 메타). 물리 확산 퇴역 뒤 passages 검사용으로 남겼으나 그 검사가 `Workshop`으로 보관돼 참조가 없어졌다. 2026-12 퇴역 | 격자 배치의 출입구 지형(`MapGenerator.CarveDoorEntrance`, `RoomAnchor`) |
| `Runtime/Rewards/RewardProcessor.TreasureCandidates.cs.txt` | 호출자 없는 카테고리별 보상 후보 생성 `RewardProcessor.GenerateCandidatesByCategory`와 `GetValidTreasures`. `GetValidTreasures`는 보물(`TreasureSO`) 보상 후보를 만드는 유일한 코드였다. 2026-11-26 퇴역 | 보물 지급(`RewardManager`의 Treasure 분기)·세이브 복원(`GrowthRegistrySO.ResolveSavedTreasure`)과 `Minion Stat Treasure.asset`은 남김. 보물을 후보로 내는 경로는 지금 없다 |
| `Runtime/Combat` | 붙은 프리팹이 없던 공격 예고 판정 `TelegraphHitbox`와 마법사 원형 장판 `EnemyMagicianCircleAttack`(스크립트와 메타). 2026-11-26 퇴역 | `BaseHitBox`. 궁수 엘리트를 되살리면 포격도 `BaseHitBox` 경로를 쓴다 |
| `Runtime/LocalizedSkillText.cs.txt` | 키워드 하이라이트 콜백 `LocalizedSkillText`(스크립트와 메타). `CommonTooltipUI.prefab` 루트의 테이블·키가 빈 `LocalizeStringEvent`에만 연결돼 한 번도 발화하지 않았고, 같은 프리팹 'Desc Text'의 `KeywordTooltipController`는 패널의 blocksRaycasts=false로 이벤트를 받지 못했다. 세 컴포넌트를 프리팹에서 지우고 2026-12-06 퇴역(감사 X24-15, C-071·C-075) | 키워드 링크는 `KeywordHighlighter.ApplyTags`, 호버 툴팁은 텍스트에 붙인 `KeywordTooltipController`(보상 카드 설명·`SkillExplainUI`), 공용 툴팁의 키워드 부록은 `KeywordHighlighter.FirstKeyword` |
| `Runtime/RightClick` | 우클릭 데이터 시스템(패링·카운터·가드 `RightClickDataSO`·`RightClickConfig`·`RightClickIconFactory`, PlayerPrefs 해금·선택 `RightClickUnlockState`, `SOData/RightClick` 에셋 6개). 2026-11-26 퇴역 | 우클릭은 소환수 스킬(`MinionSkill` → `PlayerSkillController.ExecuteMinionSkill`) |
| `UI` | 버튼 밑줄 호버·컨트롤 강조(스크립트, 설정 SO, 에디터) | `UIChrome`, `RoundedPlate`, `VectorUiImage` |
| `Art/UI/Vector` | 이전 UI 벡터 원본 SVG와 매니페스트 | `ARTIST/UI/Vector` |
| `Art/SUMMON/Skeleton` | 아래 `Assets/Resources/Sprites/Minion/Skeleton` 행 스켈레톤 시트의 Aseprite 원본 7(`ARTIST/SUMMON/Skeleton`). 2026-12-02 B-1 | `ARTIST/SUMMON`의 소환수 원본 |
| `ArtDensity/Tiles` | 픽셀 밀도 개편 전 타일 원본과 출력 | `ARTIST`의 현재 타일 원본 |
| `Assets` | 반딧불 환경 이펙트 프리팹·머티리얼 | 현재 월드 분위기 입자(`WorldAtmosphere`) |
| `Assets`(B-1, 2026-12-02. 원래 경로를 딴 하위 폴더) | 외부 참조 0 에셋: 촛불 애니(`Animations/Candle`), 옛 대시 연기(`Prefabs/Effect/Movement/Effect_Smog`·`Material/Pixel_Smog_Particle_Shader`·`Animations/Effect/Smog`), 이동 이펙트 애니(`Animations/Player/PlayerMoveEffect`), 해태 대체 사망 클립 `AnimClip_HaeTae_Die`(컨트롤러는 Aseprite `Dead` 태그 클립. 해태 재빌드 뒤 이 파일이 Assets에 다시 생기면 태그가 사라졌다는 뜻), 자리표시 스킬 프리팹 5(`Area Skill`·`Target Skill`·`Self Skill`·`Front Skill Hitbox`·`Skill Triangle Hitbox`), 고아 이펙트 프리팹 2(`Effect_EnemyFullCharge`·`GreenBurnParticle`), 고아 머티리얼·셰이더 그래프 5(`Hit_Flash_Effect`·`Flash_Effect`·`Burn_Effect`·`Emission-Sprite-Lit`·`TeleportPoofEffect_mat`), `Scenes/MapDesign` 부속 2(씬은 남김), 물 타일 24(`Water_{0,1,2}_*`·`Water_Under_*`), 장비 아이콘 4(`Resources/Sprites/UI/Equipment Icons`), 빈 폴더 메타 7. 되살릴 때 `.txt`를 떼고 메타와 함께 원래 경로로 | 이펙트는 `FeedbackCatalog`, 물가는 `Water_Between_*` 6개와 `FieldShore.terrainbrush`, 장비 아이콘은 `EquipmentSO.icon`(지금 `Temp_Icon`) |
| `Assets/Animations/Character/Skeleton`, `Assets/Resources/Sprites/Minion/Skeleton` | 던지기 시대 스켈레톤 아트(오버라이드 6·클립 36·출력 시트 7). 2026-12-02 B-1(L5). 함께: `ARTIST/manifest.json` 7항목과 `SpriteGroundContacts.json` 시트 7개 삭제, `Pixel_SuperArmor_Shader.mat`·`PickUpOutline.shadergraph`의 `_MainTex` 기본값 비움 | 지금 소환수는 `Assets/Resources/Sprites/Minion`의 소환수 시트 |
| `Assets/Animations/Player` | 패링 애니메이션 `Player_AnimClip_Parry`·`Parry_Success`. `Player_Animator.controller`의 고립 상태 2개와 함께 2026-11-26 퇴역 | `Player_Animator.controller` |
| `Assets/Scenes` | 방 생성 시험 씬 `Scene For Room Gen test.unity.txt`(2026-12-02 B-2) | 제작실 방 편집, `BattleScene` |
| `Data/Dialogue` | CSV 대사 원본과 작업 안내 | `DATA/DIALOGUE`와 제작실 대사 편집 |
| `Tools` | 일회성 기록 추출 스크립트. 젬 시대 번역 도구 `Localization`(`translate_gems.py.txt`·`extract_strings.py.txt`와 입력·출력 `Data`, 2026-12-02 B-2) | 보관 기록. 번역은 `Assets/Settings/Localization`의 문자열 표와 `DATA/LOCALIZATION/STRINGS` |
| `History` | 과거 프롬프트·선호 기록, 플레이 테스트 변경 기록, 날짜별 작업 보고 | `AGENTS.md`와 기능별 사용 안내 |
| `Workshop` | 방 DATA 덮어쓰기(`ProjectRooms`), 공유 묶음·작업 공간(`WorkshopPackage`), Git 충돌 화면(`ProjectGitReview`, Git 명령 함수만 `ProjectGit`으로 남김), 제작실 QA 검사(`WorkshopPlayerCheck`, `WorkshopPlayModeCheck`, `ProjectRoomVerification`), 프리팹 가져오기(`WorkshopRoomImport`), 방 DATA 굽기·자동 재기준(`ProjectRoomBake`, `ProjectRoomRebase`, 2026-11-28 인게임 이관 브랜치 병합 때 보관), 방 DATA를 함께 굽는 굽기 왕복 검사(`ProjectBakeRoundTrip`, `ProjectBakeRoundTripCheck`, 같은 날 두 번째 병합 때 보관), 관련 검증 스크립트와 두 PC 검수표. 병합 때 팀원이 이 파일들에 한 수정도 보관본에 들어 있다 | 방은 Unity 에디터 제작실에서 프리팹으로 저장(`WorkshopPrefabs`), 검사는 `Tools > 제작실 > 자동 점검`과 같은 점검에 상태이상·아이템 화면 검사를 잇는 `-Suite Workshop`. 굽기 왕복 검사는 되살리지 않고 `ProjectDataBakeCheck` 케이스로 대신한다 |
| `History/Docs` | 옛 설계·조사 문서(젬·던지기 은퇴 기록, 소환수 구조, 리팩터 인계, 2026-10-26 레거시·조절값 점검, 렌더링 이전 코드 사본). 2026-11-26 `Docs/Archive`에서 옮김. `Docs/Audio`의 미니언 사운드 후보·1차 음량 조정(`사운드_음량_조정.txt`·`AudioMixLevels.json`)·전체 음원 목록(`History/Docs/Audio`)과 `Docs/Feedback/연출_조절_안내.txt`의 2026-10-27~10-30 날짜별 기록(`연출_조절_기록_2026-10.txt`). 2026-12-02 옮김. `Docs/Guides/기획자_인스펙터_안내.txt`의 2026-10-26 검증·추가 점검 기록(`기획자_인스펙터_검증기록_2026-10-26.txt`). 2026-12-03 옮김. `Docs/Guides/MINION_ANIMATION_GUIDE.md`의 2026-07-23 애니메이션 필드 이사 기록과 옛 필드명 대응(`소환수_애니메이션_필드_이사_기록_2026-07.txt`). 2026-12-03 옮김. 끝난 계획·메모 3개(`UI_글꼴_개선_계획.md`, `벡터_이펙트_개선_계획.md`, `ItemPouch.md`). 2026-12-02 B-2. 현행 규칙은 툴 사용 가이드 '픽셀 글꼴 아틀라스'·'벡터 이펙트'와 `InventoryUI_README.md`로 옮김. `DATA/README.md`의 이관 당시 검수 상태와 구현 순서·통과 기준(`DATA_이관_검수와_구현_순서.md`). 2026-12-03 | `Docs/Guides`, `Docs/Maintenance`. 사운드 안내는 `Docs/Audio`의 남은 셋과 출처 `AudioSources.json`, 음원 목록은 제작실 사운드 › 전체 음원 |
| `History/Localization` | 지운 번역 키 257개의 원문 `번역_키_보관_2026-12-03.txt`(한 줄에 표·키·id·ko·en). UI Text Table 28(`Skill_Player*` 14·`MinionReaction_*` 14), Reward Text Table 229(`Gem_*` 60·`Default_Root_Gem_*` 2·`UniqueEffect_*` 88·`Synergy_*` 35·`Throw * Ability_*` 14·`Throw Effect Treasure_*` 2·`Skill_Player*` 14·`MinionReaction_*` 14). 젬·던지기·옛 플레이어 스킬이 퇴역한 뒤 참조 0. 2026-12-03 표(Shared Data·ko·en)와 DATA 덮어쓰기 514파일에서 지움(사용자 결정). 되살릴 때 같은 id로 표에 다시 넣는다 | `Assets/Settings/Localization`의 문자열 표와 `DATA/LOCALIZATION/STRINGS`, 제작실 글 > UI·보상 번역 |
| `History/Screenshots` | 참고 스크린샷. 2026-11-26 `Docs/Screenshots`, `Claude outputs`에서 옮김 | — |
