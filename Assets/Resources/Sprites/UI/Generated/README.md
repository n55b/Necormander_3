# Generated — 사람이 그린 게 아닌 스프라이트

이 폴더 안의 것들은 **Claude 가 기존 아트에서 기계적으로 파생시켜 만든 파일**이다.
손으로 그린 원본 아트(`../UI.png` 등)는 하나도 건드리지 않았다.

원본은 `ARTIST/UI/Generated/UI_HpbarWhite.aseprite` 이고 `ARTIST/manifest.json` 연결로 Unity가 이 PNG를 동기화한다. 그림은 원본에서 고친다. 참조하는 쪽은
guid 와 Resources 경로로 물기 때문에 `.meta` 의 guid 와 파일 이름을 유지한다.

---

## UI_HpbarWhite.png (164 x 9)

**무엇**: `../UI.png` 의 `UI_Hpbar` 서브스프라이트(빨간 체력바, rect 50,505 164x9)를
형태 그대로 두고 **색만 무채색으로 바꾼 것**.

**왜**: UI `Image.color` 는 텍스처에 **곱셈**이라, 이미 빨간 스프라이트는 어떤 색을 곱해도
밝아지지 않는다(흰색을 곱하면 그대로 빨강). 색을 바꾸려면 무채색 원판이 필요하다.
이게 있으면 `Image.color` 하나로 흰색/파랑/무엇이든 낼 수 있다.

**어떻게**: 픽셀별 상대휘도(0.2126R + 0.7152G + 0.0722B)를 구해, 가장 밝은 픽셀이 255 가
되도록 정규화. 명암 관계(외곽선 < 음영 < 본체 < 하이라이트)는 비율 그대로 보존된다.

| 원본 (RGB) | 역할 | 결과 (무채색) |
|---|---|---|
| 228, 119, 119 | 하이라이트 | 255 |
| 203, 87, 94 | 본체 | 201 |
| 176, 62, 82 | 음영 | 157 |
| 152, 47, 78 | 외곽선 | 128 |

모서리 4px 투명은 그대로 유지.

**임포트 설정**: `../UI.png` 와 동일하게 맞춤 — Point 필터, PPU 32, FullRect 메시
(Filled 이미지에 필수), 압축 없음, 9-slice border (5, 0, 5, 0).

**용도**: 본마스터 머리 위 카운터 게이지(`CounterGaugeBarUI`)가 Image 에 스프라이트가 없을 때 Resources 경로
`Sprites/UI/Generated/UI_HpbarWhite` 로 불러 쓴다. 로딩 화면(`SceneLoader.prefab`)의 진행 바 `Fill` 에도 연결돼 있지만 `SceneLoader` 가 진행 바를 숨긴다.
두 Image 는 `VectorUiImage` 라 실제로는 벡터 판 `ARTIST/UI/Vector/HUD/UI_HpbarWhite.svg` 를 그린다. HUD 보호막 바(`PlayerStateUI` 의 `Field_ShieldBar`)는 이 그림이 아니라 `UI_Kit` 의 `UIKit_SwapFill` 을 쓴다.

**수정**: `ARTIST/UI/Generated/UI_HpbarWhite.aseprite` 를 고치면 Unity가 이 PNG를 다시 만든다. 변환 스크립트는 남아 있지 않다.
`../UI.png` 의 `UI_Hpbar` 가 바뀌면 위 변환을 원본에 직접 반영하고, 벡터 판 SVG 도 따로 고친다.
