# 소환수 애니메이션 설정 설명서

## 위치 이동 그래프

`Assets/SOData/Minion/Main`의 미니언 에셋을 선택한 뒤 `basicAnim`(자동 공격) 또는
`skillAnim`(우클릭 스킬) → `sequence` → 각 태그의 **Movement Curve**를 클릭하면 Unity 곡선 편집기가 열린다.
이 설정은 에셋에 저장되므로 플레이 모드에 들어가지 않아도 편집할 수 있다.

- X축: 해당 태그의 경과 시간, 0=시작 / 1=종료.
- Y축: 이전 위치에서 `offset`까지 이동한 비율, 0=이전 위치 / 1=도착.
- 직선 `(0,0) → (1,1)`: 기존 등속 이동. 초반이 가파르면 빠르게 전진한 후 감속한다.
- `snap`을 켜면 즉시 이동하므로 곡선을 사용하지 않는다. 이전 위치와 `offset`이 같으면 이동이 없다.
- 시작·끝은 0과 1로 고정되고, 범위를 벗어난 값은 제한한다. 타격 이벤트와 태그의 전체 재생 시간은 바뀌지 않는다.

이 그래프는 **인형의 위치 이동**을 조절한다. 스프라이트 프레임의 재생 순서·노출 시간은 기존 Animation Clip/Aseprite 설정을 따른다.

> 소환수의 자동 공격·우클릭 스킬 애니메이션을 연결하는 방법을 설명한다.
> 코드는 아래 두 방식(이벤트·태그)을 모두 받는다. 그림과 에셋 값만 맞추면 된다.
>
> 적(enemy) 공격 애니메이션의 규약은 `BaseEntity.cs` 의 `[애니메이션 작업자 가이드라인]` 참조.
> 소환수도 **같은 이벤트 이름**(`OnHitEvent` / `OnAttackEndEvent`)을 쓴다.

---

## 0. 한눈에: 지금 상태

| 연출 칸 | 재생 시점 | 입력 |
|---|---|---|
| `basicAnim` | 필드에 현현한 활성 소환수의 자동 공격(`SummonFieldAgent` → `MeleeCombatController.CastSummonBasicAttack`) | 없음(주기마다 자동) |
| `skillAnim` | 우클릭 스킬(`PlayerController.OnMinionSkill` → `PlayerSkillController.ExecuteMinionSkill`). 쿨타임 중이거나 살아 있는 적이 없으면 나가지 않는다 | 우클릭 |
| `skillAnim` | Space 교대 때 범위 안에 적이 있고 스왑 전 소환수가 대쉬 공격을 낼 수 없으면 대신 나가는 우클릭 스킬. 쿨타임을 보지도 돌리지도 않는다 | Space |
| `dashAnim` | LShift 대쉬 공격(`MeleeDodgeController.CastPlayerDashAttack`)과 Space 교대 공격(`CastSummonDashAttack`). 판정과 무관한 연출이다 | LShift, Space |

소환수 7종(전사·돌진 인형·얼음 마법사·기사·용사·무사·장수)은 모두 이벤트 방식이다(태그 구조는 1장 (B)).
`ARTIST/SUMMON`의 원본 7개는 두 태그 모두 타격 프레임에 `event:OnHitEvent`가 있다. 남은 애니메이터 작업은 없다. 속도는 4장에서 조절한다.

---

## 1. 타격 시점과 태그 구조

### (A) 타격 시점 — 이벤트 vs 태그

두 방법이 있고 **이벤트가 있으면 이벤트가 이긴다.** 클립에 이벤트가 실제로 박혀 있는지
코드가 검사해서(`MinionSkillCaster.HasEvent`), 없으면 자동으로 태그 방식으로 폴백한다.

| | **이벤트 방식 (권장, 지금 7종 모두)** | **태그 방식 (폴백)** |
|---|---|---|
| 어떻게 | 타격 프레임에 `OnHitEvent`. 판정을 길게 열려면 닫을 프레임에 `OnAttackEndEvent`도 박는다 | "이 태그가 재생되는 동안" 판정 |
| 정확도 | 프레임 단위로 정확 | 태그 전체 구간 = 대략적 |
| 다단히트 | 타수는 `hitCount`가 정한다. `OnHitEvent` 하나가 한 타의 시점이고, 이벤트가 모자라면 남은 타를 마지막 이벤트 뒤에 몰아친다(넘치는 이벤트는 경고와 함께 무시). `OnAttackEndEvent`까지 박으면 두 이벤트 사이에 `hitCount`를 고르게 나눈다 | `hitCount` 를 태그 구간에 균등 배분 |
| 적들 방식 | ✅ 이것 | — |
| 에셋 설정 | `hitEvent: OnHitEvent` | `damageState: <태그이름>` |

**이벤트를 권장하는 이유:** 적 공격 클립이 전부 이 방식이고, 타격이 프레임에 직접 박혀 있어
그림을 다시 타이밍해도 판정이 알아서 따라온다. 2타 공격이면 `hitCount`를 2로 두고 두 타격 프레임에 `OnHitEvent`를 박는다.

### (B) 태그 구조

7종 모두 적들처럼 **태그 하나 + 이벤트**로 통일돼 있다:
```
basicAnim.sequence: [Attack]   (돌진 인형·얼음 마법사는 [Basic])
skillAnim.sequence: [Skill]
  → 타격 프레임 셀에 event:OnHitEvent (2타면 두 프레임에 각각)
  → hitEvent: OnHitEvent, damageState·effectState 비움
```
새 소환수도 이 규칙을 따른다. 코드는 여러 태그를 잇는 시퀀스와 태그 방식(`damageState`)도 받는다.

### (C) 자동 공격과 우클릭 스킬의 그림

`basicAnim`과 `skillAnim`은 각자 `visual`·`sequence`·`duration`을 갖는다. 지금 7종은 두 칸 모두 같은 그림 프리팹을 쓰고 태그만 다르다.
다른 그림을 쓰려면 그 칸의 `visual`만 바꾼다. 두 칸은 서로 독립이다.

---

## 2. Aseprite 에서 이벤트 박는 법

유니티 aseprite 임포터는 **셀(cel)의 user data** 가 `event:` 로 시작하면 그 프레임에
AnimationEvent 를 자동으로 심어준다. (`AsepriteImporter.ExtractEventStringFromCells`)

1. 타임라인에서 **타격 프레임의 셀을 클릭** (프레임 전체가 아니라 레이어가 있는 그 칸)
2. 우클릭 → **Cel Properties** (또는 프레임 우클릭 → Properties)
3. **User Data** 칸에 입력:
   - 타격 프레임: `event:OnHitEvent`
   - 판정을 닫을 프레임(긴 판정일 때만): `event:OnAttackEndEvent`
4. `ARTIST/SUMMON`의 원본을 저장하면 Unity가 `Assets/Resources/Sprites/Minion`으로 동기화하고 다시 임포트한다. **그림을 고쳐 다시 저장해도 유지된다.**

> 셀이 여러 레이어에 걸쳐 있어도 그 프레임에 `event:` user data 가 **하나만** 있으면 된다.
> 중복으로 여러 셀에 적으면 임포터가 HashSet 으로 합쳐 한 번만 심는다.

**주의:** `event:` 로 시작하지 않는 user data 는 무시된다. 오타(`Event:`, `event :`)도 무시된다.

---

## 3. 에셋 필드 레퍼런스

이벤트/태그를 정한 뒤 인스펙터에서 채우는 값. 손으로 YAML 을 만질 필요 없이 인스펙터에서 하면 된다.

> **[2026-12 제작실]** 시간 손잡이(`basicAnim.duration`·`skillAnim.duration`·`dashAnim.clipDuration`)와 게임플레이 수치(`finisher`·`dashModifier`·스킬 에셋 수치, 판정 크기 `hitBoxSize` 포함)는
> **제작실 > 게임 콘텐츠 > 소환수**에서 고치고 DATA에 저장한다(인스펙터에서는 회색). 연출 배선(`visual`, `sequence`의 태그·offset·snap·곡선,
> `damageState`·`hitEvent`·`effectState`·`hitWindowRatio`, 대쉬 클립 이름)과 히트박스 프리팹은 이 안내대로 인스펙터에서 고친다.

> 애니메이션 칸(그림·시퀀스·시간)은 미니언 에셋(`MainMinionDataSO`)의 `basicAnim`(자동 공격)·`skillAnim`(우클릭 스킬)·`dashAnim`(대쉬)에 있다. `finisher`와 스킬 에셋에는 게임플레이 수치만 있다.

### 자동 공격 연출 — 미니언의 `basicAnim` (`MinionAnimSet`)
| 필드 | 뜻 |
|---|---|
| `duration` | **전체 재생 시간(초). 여기가 속도 손잡이.** 올리면 느려지고 내리면 빨라진다. 0 이면 1초로 침. |
| `sequence` | 순서대로 재생할 태그(+태그별 offset). 지금은 `[Attack]`(돌진 인형·얼음 마법사는 `[Basic]`). 여러 태그면 이어 재생한다 |
| `damageState` | (태그 방식) 이 태그가 재생되는 동안 판정. 이벤트 쓰면 비워도 됨 |
| `hitEvent` | (이벤트 방식) 보통 `OnHitEvent`. 클립에 실제로 박혀 있어야 동작 |
| `effectState` | 동시에 겹쳐 재생할 이펙트 태그. 지금 쓰는 소환수는 없다. 없으면 비움 |

**게임플레이 수치는 여전히 `finisher` 섹션**: `hitCount`(타수), `damageMultiplier`, `element`,
`onHitStatus`, `hitBoxSize`(x=사거리 y=폭), `hitBoxPrefab`, `summonAttackDistance`(멈춰 서서 때리는 거리), `spawnOffset`(판정을 앞으로 미는 최소 거리), `knockbackForce` 등.

### 우클릭 스킬 연출 — 미니언의 `skillAnim` (`MinionAnimSet`)
| 필드 | 뜻 |
|---|---|
| `duration` | **전체 재생 시간(초). 속도 손잡이.** 0 이면 1초 |
| `sequence` / `damageState` / `hitEvent` / `effectState` | basicAnim 과 동일 |

**게임플레이 수치는 스킬 에셋(`MinionActionSkillSO`, `Skills/Minion/*.asset`)**: `hitCount`,
`damageMultiplier`, `actionType`, `element`, `onHitStatus`, `useHitBox`, `hitBoxPrefab` 등.

---

## 4. 속도가 안 맞을 때

애니메이션이 너무 빠르거나 느리면 제작실 소환수 화면에서 시전 시간만 고친다.

| 칸 | 제작실 위치 | 0이면 |
|---|---|---|
| `basicAnim.duration` | 자동 공격 탭 › 연출 | 1초 |
| `skillAnim.duration` | 기본 탭 › 스킬 연출 | 1초 |
| `dashAnim.clipDuration` | 대쉬 탭 › 연출 | 클립 원래 길이 |

애니메이션 전체가 이 값에 맞춰 재생 속도를 바꾸고, 타격 시점은 이벤트·태그가 정하므로 판정도 같이 따라온다.
자동 공격은 이 값을 플레이어 공격 속도(`ATKSPD`)로 나눠 쓴다. 우클릭 스킬은 공격 속도와 무관하다.

---

## 5. 자동 공격 판정 위치

자동 공격 판정은 소환수에서 적 쪽 방향으로 회전한다. 소환수는 서 있던 자리에서 때리고 판정만 앞으로 밀린다.
미는 거리는 `spawnOffset`과 `summonAttackDistance + 0.5 - hitBoxSize.x / 2` 중 큰 값이다(`MeleeCombatController.CastSummonBasicAttack`).
세 손잡이 모두 `finisher` 섹션이고 제작실 소환수 화면의 자동 공격 탭에서 고친다.

| 손잡이 | 효과 | 자동 공격 탭 줄 |
|---|---|---|
| `summonAttackDistance` | 소환수가 멈춰 서서 때리는 거리. 판정도 이 거리의 적에게 닿게 밀린다 | 공격 거리 |
| `spawnOffset` | 판정을 앞으로 미는 최소 거리 | 조준 방향 밀기 |
| `hitBoxSize` | x = 사거리(조준 방향 길이), y = 폭 | 판정 폭(x) · 판정 높이(y) |

판정이 적에게 못 미치면 `hitBoxSize.x`나 `spawnOffset`을 올리고, 옆으로 빗나가면 `hitBoxSize.y`를 올린다.
