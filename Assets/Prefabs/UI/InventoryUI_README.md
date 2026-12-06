# C / V / 미니언 습득 UI

현재 UI 구조는 프리팹에 저장되어 있습니다. 게임 중에는 데이터와 표시 상태를 갱신하고, 주머니 아이템 셀만 보유 종류 수에 맞춰 생성합니다. 창 그림은 UI_Panel·UI_Kit 스프라이트이고, 벡터 매니페스트에 등록된 그림(UI_Panel_6, UI_Panel_Red_Half 등)은 `VectorUiImage`가 `ARTIST/UI/Vector`의 벡터 면으로 그립니다. 생성형 아트는 사용하지 않습니다.

## C · 플레이어 정보

`SkillExplainUI.prefab / LoadoutPanel`

- `StatsPanel`: 왼쪽 정보창(220×480). C로 독립 토글, 전투 중에도 시간을 멈추지 않습니다.
- `StatsPanel/Summary/Icons`: 장착 아이콘. HorizontalLayoutGroup으로 가운데 정렬하며 비어 있는 아이콘 칸은 숨깁니다.
- `StatsPanel/PlayerStats/Rows`: 18개 스탯 행. 상단 피벗, 상하좌우 안쪽 여백 12, VerticalLayoutGroup 간격 0, 행 높이 18입니다. 두 번째 `Guard` 행은 가드 제거 뒤 직렬화 호환으로만 남아 실행 중 숨기므로 17행이 보입니다.
- 각 행의 `Label` / `Value`: 이름과 실제 수치. 앵커 66%에서 두 열을 나눕니다. 수치는 기존처럼 0.2초마다 갱신합니다.
- 각 행의 `SkillTooltipTrigger`: 제목·설명을 수정하는 곳. 같은 행의 Image가 마우스 판정을 받으므로 글자와 별도의 투명 영역을 수동 배치할 필요가 없습니다. 행을 옮기면 툴팁도 따라갑니다.
- 루트 `SkillExplainUI > 스탯 행`: 스탯 종류와 수치 글자 연결. 행 순서를 바꿔도 이 연결로 값이 유지됩니다.
- `StatsPanel/ExpandButton`: 상세 펼침/접힘. C를 닫으면 접힌 상태로 초기화됩니다.
- `DetailsPanel/Equipment`, `Guard`: 왼쪽 장비·대기 소환수 정보. `Guard`는 옛 이름이 남은 대기 소환수 칸(`standbySummonSlot`)으로, 필드에 없는 소환수의 설명과 Space로 교대한 뒤 낼 현현 효과(`[교대 후]`)를 표시합니다.
- `DetailsPanel/MinionPanel`: 오른쪽 하나의 장식 프레임 안에 Minion / SpaceSkill / Finisher / Dash를 배치합니다. Minion은 필드에 현현한 활성 소환수와 현현 효과, SpaceSkill은 이름과 달리 우클릭 스킬, Finisher는 자동 공격, Dash는 대쉬 공격입니다.
- C와 V는 함께 열 수 있고, 펼친 C 상세는 V보다 앞에 표시됩니다. F5 디버그 정보는 별도입니다.

## V · 아이템 주머니

`PouchUI.prefab / PouchWindow`

- 저작 Canvas 기준은 960×540이며 게임은 640×360에서 렌더한다. 접힌 C는 x=-460~-240, V는 x=-224~460. 간격 16, 위아래 높이 480으로 맞춥니다.
- `InventoryPanel`: 흰 장식 테두리. 정렬 탭은 왼쪽·위 16 안쪽에 둡니다.
- `InventoryPanel/ItemArea`: 어두운 목록 바탕. 좌우·아래 여백 16, 위 48. 흰 테두리를 가리지 않습니다.
- `InventoryPanel/ItemScroll`: 목록 바탕보다 4 더 안쪽. Viewport/RectMask2D가 아이템 표시 범위를 제한합니다.
- `ItemScroll/Viewport/Content`: GridLayoutGroup. 6열, 칸 52×52, 간격 6, 내부 패딩 4. 종류가 많아지면 세로 스크롤됩니다.
- `PouchItemSlot.prefab`: 공통 아이템 칸·아이콘·수량·선택 테두리.
- `ItemDetails`: 오른쪽 상세. 아이콘, 이름, 등급, 보유 수량, 개당/총 효과, 다음 중첩 효과, 설명을 표시합니다.
- 보유 종류/칸 수 제한은 없으며 아이템별 최대 중첩은 유지합니다. 아이템 버리기·분해·시너지 패널은 사용하지 않습니다.
- 겹침·스크롤·선택·해상도 검사는 `Tools/UI/Inventory/Check stacked pouch and render`로 다시 돌립니다.

## 스프라이트·색 교체

`UISkinPart`가 붙은 Image는 UI 스킨 설정(`Assets/Resources/UI/UISkinSettings.asset`, 제작실 게임 콘텐츠 > 화면·연출 > UI 스타일)의 역할 값으로 칠해지므로 Source Image만 바꾸면 설정값으로 덮어써집니다. 역할이 없는 Image는 프리팹의 Source Image를 바로 바꿉니다. 역할별 사용처는 UI 스타일에서 역할을 고르면 '쓰는 곳'에 나옵니다.

- C: `DetailsPanel`은 큰 창, `Equipment`·`Guard`·`MinionPanel`은 C·V 장식 패널(`UIKit_BoxPlate`), `Summary/Icons`의 칸은 작은 아이콘 칸 역할입니다.
- V: 정렬 탭 `Face`, `ItemDetails`의 `Divider`·`IconFrame`, `PouchItemSlot` 루트·`Selection`만 역할을 씁니다. `PouchWindow`(UIKit_VPanel), `InventoryPanel`·`ItemDetails`(UI_Panel_6), `ItemArea`(UI_Panel_Red_Half)는 역할 없이 프리팹 Source Image를 씁니다. `주머니 목록 바탕` 역할은 쓰는 곳이 없습니다.
- 테두리는 Sliced/9분할, 그림 픽셀 굵기는 스킨의 `테두리 굵기 배율`로 조절합니다.
- 크기·위치는 위 프리팹의 RectTransform/피벗/앵커/레이아웃 그룹에서 편집합니다.
- 현재 프리팹의 배선과 640×360 미리보기는 Unity의 `Tools > UI > Checks`에서 확인합니다.

### 주머니(V) 교체 대상

| 프리팹 / 자식 | 교체 대상 |
| --- | --- |
| PouchUI / PouchWindow | 전체 주머니 배경·테두리 |
| PouchWindow / InventoryPanel | 흰 장식 테두리 (역할 없음, Source Image) |
| InventoryPanel / ItemArea | 테두리 안쪽 어두운 목록 바탕 (역할 없음, Source Image) |
| PouchWindow / ItemDetails | 상세정보 배경 |
| InventoryPanel / Sort0~2 / Face | 정렬 버튼 |
| ItemDetails / IconFrame, Backing | 상세 아이콘 테두리·바탕 |
| PouchItemSlot / 루트 Image, Backing | 개별 칸 테두리·바탕 |
| PouchItemSlot / Selection | 선택 표시 자리. 실행 중 선택하면 이 Image를 끄고 공용 선택 윤곽(`ControlFocusRing`)을 그립니다. |

- `PouchItemSlot.prefab` 한 곳을 수정하면 목록의 모든 칸에 적용됩니다.
- 슬롯의 Backing과 Selection은 칸 크기에 맞춰 늘어나고, 수량은 오른쪽 아래에 고정됩니다. 아이콘과 텍스트는 배경 아트와 별도 오브젝트입니다.
- 테두리를 늘릴 그림은 Sprite Editor에서 Border를 잡고 해당 Image의 Type을 Sliced로 바꿉니다. 원색 그대로 표시하려면 Image Color를 흰색으로 맞춥니다.
- 슬롯의 frameImage(루트 Image)는 `PouchSlotUI`가 흰색으로 되돌리므로 원색 그대로 보이고, 칸에는 등급 색을 입히지 않습니다(등급은 상세에 표시). 선택한 칸과 정렬 버튼은 `ControlFocusRing` 윤곽으로 표시합니다.
- 아이템 Icon과 상세 Icon은 ItemSO.icon을 표시하는 자리입니다. 공통 장식 그림을 넣는 곳이 아닙니다.
- PouchUI/PouchSlotUI의 연결 필드와 ScrollRect·Viewport·Content는 유지합니다. 장식 Image는 Raycast Target을 끄고 버튼의 입력용 Image는 유지합니다.

## 미니언 선택

마을 NPC의 세 후보와 던전 보상은 `Reward Selection/RewardSelectionUI.prefab`에 있습니다. `RewardCard 1.prefab`에서 초상화, 이름, 설명의 여백을 편집합니다. 카드 바탕은 그 안 `Kit Card` 이미지의 UI 키트 그림(원본 `ARTIST/UI/UI_Kit.aseprite`)입니다. 설명이 길면 카드 안에서 휠로 스크롤합니다. 휠 한 칸은 설명 한 줄이고 약 0.1초에 걸쳐 미끄러집니다(`SmoothWheelScroll`, 상점·주머니·스킬 설명도 같은 부품). 이 부품이 ScrollRect의 Scroll Sensitivity를 실행 중 0으로 바꾸므로 프리팹의 감도 값은 휠에 쓰이지 않습니다. 시작 소환수 이름과 스킬 문구는 한글·영문 Reward Text Table에 있습니다.

바닥에서 소환수를 줍거나 교체할 때는 `Hand Slot Selection/HandSlotSelectionUI.prefab`을 사용합니다. 빈 슬롯에는 후보 카드를 클릭해 장착합니다. 두 칸이 차면 현재 카드를 클릭해 교체할 슬롯을 바꾸고, 가운데 비교 영역에 포인터를 올려 두 상세 설명을 읽을 수 있습니다. 교체와 건너뛰기는 각각 1초 홀드입니다.
