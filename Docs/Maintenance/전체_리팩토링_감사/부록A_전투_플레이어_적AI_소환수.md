# 부록 A. 전투·플레이어·적 AI·소환수 — 리팩토링 감사 정리

- 작성: 2026-12-05, 기준 커밋 `84510c46`. 코드는 수정하지 않았다. 루트 `Legacy/`는 읽지 않았다.
- 범위: `Assets/Scripts`의 전투(Combat), 엔티티(Entities), 플레이어(Player), 적 AI 패턴(SOData/AIPatterns, SOData/Define/AIPatternSO), 소환수(Entities/Minion). 그리고 이 영역과 맞닿은 제작실 칸.
- 입력: 반박 검증을 통과한 발견 221건(A-001~A-221). 반박 검증은 1차가 코드 반박이고, critical/high는 2차로 현재 콘텐츠 도달성까지 본다.
- 정리 결과: 같은 문제를 다른 관점에서 본 75건은 대표 항목에 '함께 보고됨'으로 합쳤다. 남은 대표 146건은 고칠 단위인 테마 28개(한 테마 = 한 커밋)로 묶었다.
- 검증 상태 표기: **확인됨(confirmed)** = 검증기가 코드와 데이터에서 직접 확인했다. **개연(plausible)** = 코드상으로는 맞지만, 실제로 일어나는지(현재 데이터·플레이 경로)는 확인하지 못했다. **미검증(unverified)** = 검증기가 실패한 것으로, 이 부록에는 0건이다. '도달성 confirmed'는 high 항목에 대해 2차 검증이 현재 콘텐츠에서 재현 경로를 확인했다는 뜻이다.
- 효과 칸의 줄 수와 호출 횟수는 코드를 읽어 추정한 값이다. 측정값이 아니다. 성능 효과는 해당 검증 스위트로 측정해야 확정된다.

## 1. 집계

### 1.1 심각도 × 검증 상태 (입력 221건 전체)

| 심각도 | 확인됨(confirmed) | 개연(plausible) | 미검증 | 합계 |
|---|---:|---:|---:|---:|
| critical | 0 | 0 | 0 | 0 |
| high | 9 | 0 | 0 | 9 |
| medium | 31 | 13 | 0 | 44 |
| low | 113 | 55 | 0 | 168 |
| 합계 | 153 | 68 | 0 | 221 |

- 합친 뒤 대표 항목은 146건이다: high 5 · medium 37 · low 104. 함께 보고된 항목은 75건이다.
- 분류(입력 기준): bug 58, dead-code 29, performance 27, duplication 21, lifecycle 15, structure 15, timing 12, coupling 10, over-engineering 8, data-contract 8, naming-docs 7, error-handling 4, config-infra 4, build-boundary 2, unity-serialization 1.

### 1.2 테마 요약 (우선순위 순)

| 우선 | 테마 | 최고 심각도 | 대표 / 전체 | high·medium·low | 작업량 | 주요 검증 |
|---:|---|---|---:|---|---|---|
| 1 | [T01 적 공격 취소·넉백 때 NavMeshAgent 복구를 한 곳으로](#t01) | high | 5 / 13 | 5·1·7 | M | Combat, CombatPolish |
| 2 | [T02 플레이어 무적의 소유권 분리](#t02) | high | 3 / 4 | 2·0·2 | M | Combat, Presentation |
| 3 | [T03 플레이어 입력 콜백과 차단 게이트 정리](#t03) | high | 7 / 10 | 1·3·6 | M | Combat, Presentation, UIResolution, Scene Transition Check |
| 4 | [T04 일반 적 AI 판단과 선딜 타이밍 바로잡기](#t04) | high | 4 / 4 | 1·3·0 | M | Combat, Workshop, ProjectContent |
| 5 | [T05 에디터와 빌드의 동작 차이 제거(가짜 null·조건부 컴파일)](#t05) | medium | 4 / 7 | 0·4·3 | M | Combat, CombatPolish, RenderBudget, Workshop, 오프라인 컴파일 |
| 6 | [T06 상태이상과 반응 규칙의 일관성](#t06) | medium | 7 / 8 | 0·2·6 | M | Combat, Workshop, Typography |
| 7 | [T07 CharacterHealth의 피해·회복·사망 처리 버그](#t07) | medium | 6 / 7 | 0·3·4 | S | Combat, Save, CombatPolish, Typography |
| 8 | [T08 히트박스 적중 콜백과 아군 히트박스 판정](#t08) | medium | 4 / 6 | 0·2·4 | S | Combat, CombatPolish, Workshop, ArtDirection |
| 9 | [T09 회피 대쉬 수명을 한 벌로(취소 경로 추가·옛 대쉬 퇴역)](#t09) | medium | 5 / 9 | 0·1·8 | M | Combat, Presentation, Workshop, Scene Transition Check |
| 10 | [T10 플레이어 애니메이션 잠금과 평타 취소 정리](#t10) | medium | 7 / 9 | 0·1·8 | M | Combat, Presentation, Workshop |
| 11 | [T11 NavMesh 영역 마스크와 착지 판정 통일](#t11) | medium | 4 / 5 | 0·4·1 | M | Dungeon, World, Combat |
| 12 | [T12 '지금 있는 방' 찾기 단일화](#t12) | medium | 4 / 8 | 0·5·3 | M | Dungeon, Combat, Performance |
| 13 | [T13 적 레지스트리 수명과 이벤트 팬아웃](#t13) | medium | 3 / 6 | 0·1·5 | S | Combat, CombatPolish, Workshop |
| 14 | [T14 소환수 필드 에이전트와 시전자 견고화](#t14) | medium | 8 / 12 | 0·2·10 | L | Combat, CombatPolish, Workshop, ProjectContent |
| 15 | [T15 투사체 판정](#t15) | medium | 4 / 4 | 0·1·3 | M | Combat, CombatPolish |
| 16 | [T16 본마스터 동작 버그와 핫패스](#t16) | medium | 8 / 13 | 0·4·9 | M | Combat, CombatPolish |
| 17 | [T17 적 고유 효과의 데이터화(브레인 타입 검사 제거)](#t17) | medium | 1 / 3 | 0·1·2 | M | ProjectContent, Workshop, Combat |
| 18 | [T18 소리 경로 일원화](#t18) | medium | 3 / 3 | 0·2·1 | M | Workshop, ProjectContent, CombatPolish |
| 19 | [T19 엘리트 차저 돌진 루프와 핫패스 정리](#t19) | medium | 6 / 11 | 0·1·10 | M | Combat, Workshop |
| 20 | [T20 보스 피해 경로와 BossCombat 판정](#t20) | low | 4 / 6 | 0·0·6 | M | Combat, CombatPolish |
| 21 | [T21 제작실에 노출된 무효·오해 AI 칸 정리](#t21) | medium | 4 / 6 | 0·1·5 | M | Workshop, ProjectContent, Combat, 자동 점검 |
| 22 | [T22 본마스터 공통 기반과 죽은 로직 정리](#t22) | medium | 8 / 9 | 0·1·8 | L | Combat, Workshop, ProjectContent, 오프라인 컴파일 |
| 23 | [T23 CharacterHealth 구조 정리](#t23) | medium | 7 / 9 | 0·1·8 | L | Combat, CombatPolish, Typography, Save, 오프라인 컴파일 |
| 24 | [T24 시각 피드백의 색 경로와 빙결 VFX](#t24) | low | 3 / 6 | 0·0·6 | S | CombatPolish, ArtDirection |
| 25 | [T25 레이어 마스크와 플레이어 조회를 상수로](#t25) | low | 2 / 6 | 0·0·6 | S | Combat, CombatPolish, 오프라인 컴파일 |
| 26 | [T26 전투 핫패스의 로그와 할당 줄이기](#t26) | low | 7 / 10 | 0·0·10 | M | CombatPolish, Performance, RenderBudget |
| 27 | [T27 전투·플레이어 죽은 코드 퇴역](#t27) | low | 7 / 8 | 0·0·8 | M | Save, Baseline, Combat, 오프라인 컴파일 |
| 28 | [T28 적 AI 죽은 코드와 궁수 엘리트 퇴역](#t28) | low | 11 / 19 | 0·0·19 | M | Combat, Baseline, Workshop, ProjectContent, 오프라인 컴파일 |

## 2. 가장 시급한 위험 (critical/high)

이 영역에는 critical이 없다. high 9건은 같은 문제끼리 합치면 5건이다. 아래 위치는 기준 커밋에서 파일을 다시 열어 줄 번호를 확인한 것이다.

1. **A-001 — 돌진 중 피격으로 취소된 돌진 인형(Dash_Doll, ChargerAIPatternSO)의 NavMeshAgent가 영구히 꺼져 다시 추격하지 못한다 (함께 보고: A-005, A-009)**
   - 위치: Assets/Scripts/SOData/AIPatterns/ChargerAIPatternSO.cs:283 (agent.enabled=false; 복구 :378은 루틴이 끝까지 돌 때만 실행, OnAttackCancelled :49는 예고만 정리) + Assets/Scripts/Entities/BaseEntity.cs:584 (CancelAttack이 StopCoroutine만 함), :645 (ApplyKnockback은 이미 꺼진 에이전트를 다시 켜지 않음)
   - 심각도·검증: high · confirmed (도달성 confirmed)
   - 왜 위험한가: 플레이어 평타나 소환수 자동 공격(피니셔의 causesHitstun 기본값 true)이 돌진 중인 Dash_Doll을 맞히면, 에이전트가 꺼진 채 남는다. 그 뒤로 플레이어가 사거리 밖에 있으면 그 자리에 영원히 서 있고, 행동불가 동안에는 속도도 0으로 잡히지 않아 미끄러진다. 방 클리어가 늦어지고 전투 흐름이 깨지는 일이 흔히 재현된다.
   - 고치는 법: BaseEntity.CancelAttack에서 `_runtimeBrain.OnAttackCancelled(this)` 뒤에, 살아 있고 에이전트가 꺼져 있으면 SamplePosition(에이전트 areaMask) → 위치 보정 → enabled=true, isStopped=false, 속도 0을 한다. 넉백은 CancelAttack 뒤에 다시 끄므로 충돌하지 않는다. (T01)
   - 효과: 모든 브레인에서 돌진이 끊겨도 추격을 재개한다. 새 브레인에도 자동으로 적용된다.
2. **A-004 — 경직 없이 걸린 빙결·기절이 진행 중인 적 공격 코루틴을 끊지 않아, 얼어붙은 적이 그대로 때린다 (함께 보고: A-007)**
   - 위치: Assets/Scripts/Entities/BaseEntity.cs:261 (행동불가 분기가 에이전트 정지와 Stun 재생만 하고 CancelAttack을 부르지 않음) + Assets/Scripts/SOData/Define/AIPatternSO/BaseAIPatternSO.cs:202-224 (선딜 타임아웃 1.0/2.0초 뒤 ExecuteBasicAttack을 무조건 호출)
   - 심각도·검증: high · confirmed (도달성 confirmed)
   - 왜 위험한가: 얼음 마법사의 우클릭, 장비 proc, 아이템, 제작실 부여로 선딜 중인 적을 얼리면, 화면에는 Stun 모션이 보이지만 최대 2초 뒤 근접 판정·투사체·장판이 실제로 나간다. 플레이어가 CC를 믿고 들어갔다가 피해를 입는 확정 버그다. 빙결이 끝나도 IsAttacking이 true라 후딜 동안 Stun 클립이 남는다.
   - 고치는 법: BaseEntity.Update의 행동불가 분기에서 Play("Stun") 앞에 `if (IsAttacking) CancelAttack();`를 한 줄 넣는다. 순서가 중요한데, CancelAttack이 Idle을 재생하기 때문이다. (T01)
   - 효과: 빙결·기절 중 적의 타격이 0회가 된다. 모든 상태이상 부여 경로가 경직 플래그와 상관없이 같은 결과를 낸다.
3. **A-002 — 경직·빙결 중에 방향키를 바꾸면 이동 입력이 사라져, 키를 누른 채로 멈춰 선다**
   - 위치: Assets/Scripts/Player/PlayerController.Input.cs:60 (`if (!HasLivingInputTarget || IsCCed) { moveInput = Vector2.zero; return; }`). 재읽기는 :35의 SetInputBlocked(false)에만 있다.
   - 심각도·검증: high · confirmed (도달성 confirmed)
   - 왜 위험한가: Move는 Value 액션이라 키 상태가 바뀔 때만 콜백이 온다. 피격 경직(0.245초)이나 빙결 중에 방향을 더하거나 바꾸면 그 콜백이 버려진다. CC가 풀려도 새 콜백이 오지 않아, W+D를 누르고 있는데 캐릭터가 서 있다. 근접전에서 매우 자주 겪는 조작감 버그다.
   - 고치는 법: OnMove에서 `|| IsCCed`만 지운다. CC 중 정지와 방향 고정은 PlayerController.Movement.cs가 이미 맡는다. (T03)
   - 효과: CC가 풀리는 즉시, 지금 누르고 있는 방향으로 움직인다.
4. **A-003 — 무적(Invincible)이 소유자 없는 bool 하나라, 피격 무적과 대쉬 무적이 서로를 일찍 해제한다 (함께 보고: A-006)**
   - 위치: Assets/Scripts/Entities/CharacterHealth.cs:56 (bool 하나), :148 (`if (isDead || invincible) return false;`) + Assets/Scripts/Player/PlayerController.cs:235·268 (피격 무적 켜기·끄기) + Assets/Scripts/Player/MeleeDodgeController.cs:190·418 (대쉬 무적 켜기·끄기)
   - 심각도·검증: high · confirmed (도달성 confirmed)
   - 왜 위험한가: 피격 뒤 1초 무적 동안 대쉬하면, 대쉬가 끝날 때(EndDash) 무적이 꺼진다. 그래서 깜빡이는 동안 무적으로 보이지만 실제로는 맞는다. 반대로 피격 코루틴이 끝나면서 대쉬 중의 무적을 끌 수도 있다. 그러면 그레이즈 보상, BossCounterGauge처럼 Invincible을 읽는 판정이 틀린다.
   - 고치는 법: CharacterHealth에 소유자별 잠금 카운트를 두고 `Invincible => invincible || _invulnerableLocks > 0`으로 바꾼다. 잠금 API로 옮기는 것은 피격 코루틴과 대쉬뿐이다. (T02)
   - 효과: 무적 구간이 합집합으로 보장된다. 깜빡이는 동안 피격 0건.
5. **A-008 — 원거리 적이 사격 직후 '후퇴 중'이라고 오판해, 남은 추격 경로를 따라 플레이어 쪽으로 걸어간다**
   - 위치: Assets/Scripts/SOData/Define/AIPatternSO/BaseAIPatternSO.cs:77 (retreatPathFinished가 남은 추격 경로의 remainingDistance로 계산됨) + :86 (isStopped=false) + Assets/Scripts/Combat/EnemyAIDecisions.cs
   - 심각도·검증: high · confirmed (도달성 confirmed)
   - 왜 위험한가: Monster Doll Range(사거리 8)는 7.8 거리에서 쏜다. 쏜 뒤 플레이어가 7 안에 있으면 remainingDistance(약 7)가 0.5보다 커서 '후퇴 경로 진행 중'으로 판정된다. 그래서 플레이어의 옛 위치까지 걸어간 다음에야 후퇴 지점을 고른다. 이 일이 사격할 때마다 반복된다.
   - 고치는 법: `retreatPathFinished = withinRetreatRange && (_chasePathTarget != null || (!agent.pathPending && agent.remainingDistance < fleeArrivalDistance))`로 바꾸고, EnemyAIDecisionCheck에 케이스를 더한다. (T04)
   - 효과: 원거리 적이 후퇴 첫 프레임부터 반대 방향으로 물러난다.

## 3. 읽는 법

- 테마 절은 우선순위 순서로 놓았다. 각 절은 무엇·왜·어떻게·효과·작업량·선행·검증을 먼저 적고, 그 아래에 소속 발견을 심각도 순(같은 심각도 안에서는 확인됨 먼저, 그다음 ID 순)으로 싣는다.
- 발견 항목의 형식: `ID · 심각도 · 검증 상태 — 제목`, 그 아래에 위치 · 문제(왜) · 근거 · 검증 메모 · 고치는 법 · 효과 · 작업량. 근거와 검증 메모는 감사 원문을 줄인 것이라 끝이 '…'로 잘린 것이 있다.
- '함께 보고됨'은 같은 결함을 다른 스윕이 본 항목이다. 고치는 법은 대표 항목을 따른다. 아래에 붙인 짧은 설명은 그 항목이 더한 관점이다.
- 작업량: S = 한두 시간 안의 국소 수정, M = 여러 파일 또는 반나절, L = 하루 이상이거나 직렬화·DATA 이관이 함께 필요, XL = 여러 날.

## 4. 테마별 상세

<a id="t01"></a>
### T01. 적 공격 취소·넉백 때 NavMeshAgent 복구를 한 곳으로

- **우선순위** 1 · **최고 심각도** high · **작업량** M · **포함** 대표 5건 + 함께 보고됨 8건 = 13건 (high 5 · medium 1 · low 7 / 확인됨 8 · 개연 5)
- **무엇을 바꾸나**: BaseEntity.CancelAttack을 꺼 둔 에이전트를 되살리는 단일 지점으로 만든다. 행동불가(CC) 분기는 진행 중인 공격을 취소하고, 넉백 재활성 코루틴은 마지막 넉백의 만료 시각까지 기다린다. CanExecuteAI는 사망을 직접 확인한다. 엘리트 차저의 OnAttackCancelled는 꺼 둔 에이전트와 스케줄러 페이즈를 되돌린다.
- **왜(지금의 비용·위험)**: StopCoroutine은 코루틴에 남은 복구 코드를 실행하지 않는다. 그래서 돌진 인형(ChargerAIPatternSO)이 돌진 중 피격으로 취소되면 NavMeshAgent가 영구히 꺼진다. 그 적은 남은 전투 내내 추격하지 않고 서 있으며, 그만큼 방 클리어가 늦어진다. 경직 없이 걸린 빙결·기절은 BaseEntity.Update의 행동불가 분기가 공격 코루틴을 끊지 않는다. 그래서 Stun 모션을 보이는 적이 선딜이 끝나면 근접 판정·투사체·장판을 실제로 낸다. 이 문제는 얼음 마법사 우클릭, 장비 proc, 제작실 부여 경로에 모두 해당한다. 넉백이 연달아 들어오면 첫 넉백이 0.25초 뒤 에이전트를 켜서, 두 번째 넉백 도중 최대 2유닛 순간이동한다.
- **어떻게**:
  1. BaseEntity.CancelAttack에서 `_runtimeBrain.OnAttackCancelled(this)` 다음에 복구 코드를 넣는다. 조건은 살아 있고, 에이전트가 꺼져 있고, 넉백 중(`Time.time < _knockbackExpiry`)이 아닐 때다. 복구는 에이전트 areaMask로 SamplePosition → 위치 보정 → `enabled = true`, `isStopped = false`, 속도 0 순서로 한다. ApplyKnockback은 CancelAttack 뒤에 에이전트를 다시 끄므로 충돌하지 않는다.
  2. BaseEntity.Update 행동불가 분기(261줄)에서 `Play("Stun")` 앞에 `if (IsAttacking) CancelAttack();`을 넣는다. CancelAttack이 Idle을 재생하므로 반드시 Stun 재생보다 앞에 둔다.
  3. ReenableAgentAfterKnockback의 고정 WaitForSeconds를 `while (Time.time < _knockbackExpiry) yield return null;`로 바꾼다. 그러면 연장된 넉백이 끝날 때 에이전트를 한 번만 켠다.
  4. CanExecuteAI 첫 줄에서 IsDead를 확인하고 BoneMasterController의 같은 오버라이드를 지운다. 프리팹의 behavioursToDisable 배선에 기대지 않는다.
  5. EliteChargerAIPatternSO.OnAttackCancelled에서 돌진 뒤 꺼진 에이전트를 RestoreAgentAfterDash로 되살린다. 특수 패턴을 끊었을 때만 `_scheduler.ResetBasicPhase(Time.time)`을 부른다.
- **효과**: high 2종을 없앤다: 차저 영구 정지(A-001·A-005·A-009)와 얼어붙은 적의 타격(A-004·A-007). 넉백 경합(medium A-017과 함께 보고된 low 2건), 사망 AI 정지의 프리팹 배선 의존(A-110 외 2건), 엘리트 취소 복구 누락(A-192·A-217)도 함께 정리한다. 에이전트를 끄고 켜는 소유 지점은 CancelAttack과 넉백 두 곳으로 줄어든다. 넉백마다 생기던 WaitForSeconds 할당이 사라진다. 앞으로 새 브레인이 돌진 중 에이전트를 꺼도 취소하면 자동으로 복구된다.
- **선행·주의**: 가장 먼저 한다. SamplePosition에 넘길 영역 마스크는 T11의 규칙(agent.areaMask)과 같게 쓴다. BoneMaster.ApplyGroggy와 Charger의 자초 기절은 이미 IsAttacking을 내리므로, 2단계와 충돌하지 않는지 확인한다.
- **검증**: -Suite Combat(EnemyAIDecisionCheck 상태 전환, BoneMasterCombatCheck, 돌진 엘리트 특수기 선택과 코루틴 중단 시 전조 정리), -Suite CombatPolish(혼전 피격·넉백). BattleScene에서는 두 가지를 직접 본다. Dash_Doll의 돌진을 평타로 끊고 사거리 밖으로 물러났을 때 다시 추격하는지, 그리고 선딜 중인 적을 빙결 현현으로 얼렸을 때 피해가 0인지.

#### A-001 · high · 확인됨(confirmed), 도달성 confirmed — 돌진 인형(Dash_Doll)이 돌진 중 피격으로 취소되면 NavMeshAgent가 영구히 꺼져 다시 추격하지 못한다

- **위치**: `Assets/Scripts/SOData/AIPatterns/ChargerAIPatternSO.cs:283` (+관련: `Assets/Scripts/Entities/BaseEntity.cs`, `Assets/Scripts/SOData/Define/AIPatternSO/BaseAIPatternSO.cs`, `Assets/Scripts/SOData/AIPatterns/EliteChargerAIPatternSO.cs`)
- **분류**: lifecycle (출처 스윕: `sweep-stateflags:sweep,sweep-timing:sweep,enemy-ai:runtime`)
- **문제(왜)**: 돌진 중인 Dash_Doll을 플레이어 평타나 소환수 자동공격(피니셔 causesHitstun 기본 true)이 맞히면 에이전트가 꺼진 채 남는다. 이후 플레이어가 사거리 6 밖에 있으면 그 자리에 영원히 서 있다. 다음 돌진도 `wasAgentEnabled=false`라 복원하지 않는다. 행동불가 동안 BaseEntity.cs:271 `(_agent == null || _agent.enabled)` 조건 때문에 속도도 0으로 잡히지 않아 돌진 관성으로 미끄러진다. 방 클리어가 늦어지거나 전투 흐름이 깨지는 일이 흔히 재현된다.
- **근거**: ChargerAIPatternSO.cs:278-283 `bool wasAgentEnabled = agent != null && agent.enabled; ... agent.enabled = false;`. 복원은 루틴 끝 370-379 `if (wasAgentEnabled && agent != null) { ... agent.enabled = true; ...}`에서만 한다. 취소 훅 49-54 OnAttackCancelled는 ClearChargeTelegraph와 BossAttackIndicator.Stop만 부른다. BaseEntity.CancelAttack(584-)은 StopCoroutine으로 루틴을 끊는다. ApplyKnockback도 643-646 `if (_agent != null && _a…`
- **검증 메모**: 인용이 모두 맞다. ChargerAIPatternSO.cs:276-283에서 agent.enabled=false로 끄고, 복원은 370-379에서 루틴이 끝까지 진행될 때만 한다. OnAttackCancelled(49-54)는 예고만 치운다. BaseEntity.CancelAttack(584-)은 ActiveAttackCoroutine을 StopCoroutine한다(이 코루틴은 BaseAIPatternSO.cs:120에서 등록된다). ApplyKnockback(643-646)은 에이전트가 이미 꺼져 있으면 다시 켜지 않는다. Nav…
- **고치는 법**: 브레인마다 따로 고치지 말고 공용 취소 지점에서 한 번에 고친다. BaseEntity.CancelAttack에서 `_runtimeBrain.OnAttackCancelled(this)` 다음 줄에 다음을 넣는다: `if (_agent != null && !_agent.enabled && (Health == null || !Health.IsDead)) { if (NavMesh.SamplePosition(transform.position, out var h, 2f, NavMesh.AllAreas)) transform.position = h.position; _agent.enabled = true; if (_rb) _rb.linearVelocity = Vector2.zero; }`. ApplyKnockback은 CancelAttack 뒤에 에이전트를 다시 끄고 0.25초 뒤 복원을 예약하므로 넉백과도 충돌하지 않는다. 이 수정으로 일반 차저, 엘리트 차저 등 모든 브레인이 함께 고쳐진다.
- **효과**: 돌진이 피격으로 끊겨도 에이전트가 복원돼 추격을 재개한다. 현재는 끊긴 뒤 사거리 약 5.8 밖의 플레이어를 끝까지 쫓지 않고 제자리에 서 있다가, 사거리 안에 들어올 때만 돌진한다. 수정 뒤에는 행동불가 동안 속도 0 처리도 다시 적용된다.
- **작업량**: S
- **함께 보고됨**:
  - **A-005** · high · 확인됨(confirmed), 도달성 confirmed — 돌진 중 경직된 일반 차저는 NavMeshAgent가 영구히 꺼진 채 남는다. 위치 `Assets/Scripts/SOData/AIPatterns/ChargerAIPatternSO.cs:49`. 더한 관점: 1. 플레이어 기본 공격(MeleeCombatController.PlayerAttack.cs: `causesHitstun: true, knockbackForce: 2f`)이 돌진 중인 차저에 맞는다. 2. CancelAttack이 돌진 코루틴을 멈춰 :370의 복구 블록에 도달하지 못한다. 3. ApplyKnockback은 에이전트가 이미 꺼져 있어 재활성을 예약하지 않는다. 4. 결과적으로 에이전트가 영구히 꺼진다. 추격(OnFollow)이 멈추고, 다음 돌진도 `wasAgentEnabled=false`로 시작해 다시는 복구하지 않는다. 사거리 안에서만 돌진하는 고정 포탑이 된다.  덧붙여: - OnAttackCancelled는 :328 `rb.linearVelocity = chargeDir * chargeSpeed`를 0으로 돌리지 않는다. 넉백이 없는 경직이면 돌진 속도 그대로 미끄러진다. - BaseEntity.cs:271은 에이전트가 꺼져 있으면 CC 중에도 속도를 0으로 만들지 않는다. - 반대 순서도 문제다. 넉백 0.25초 안에 돌진이 시작되면 ReenableAgentAfterKnockback이 돌진 도중 에이전트를 켜 버린다.
  - **A-009** · high · 확인됨(confirmed), 도달성 confirmed — 돌진 중 피격된 Dash_Doll(Charger)의 NavMeshAgent가 영구히 꺼진 채 남는다. 위치 `Assets/Scripts/Entities/BaseEntity.cs:643`. 더한 관점: Dash_Doll이 돌진하는 동안 플레이어 평타나 소환수 마무리 일격에 맞으면 CharacterHealth.ApplyDamage가 CancelAttack을 부르고 돌진 코루틴이 멈춘다. 이때 에이전트는 이미 꺼져 있다. 이어지는 ApplyKnockback은 `_agent.enabled`가 false라서 다시 켜는 코루틴을 시작하지 않는다. 다른 복구 경로도 없다(전체 grep 결과 agent.enabled=true는 Charger:378, EliteCharger:972, BaseEntity:667뿐). 그 뒤로 NavAgent는 항상 null이라 추적 이동이 멈추고 다음 돌진도 wasAgentEnabled=false가 되어 계속 꺼진 채다. 일반 전투에서 자주 생기는 '제자리에 굳는 적' 버그다.

#### A-004 · high · 확인됨(confirmed), 도달성 confirmed — 경직 없이 걸린 빙결·기절이 진행 중인 적 공격 코루틴을 끊지 않아, 얼어붙은 적이 그대로 때린다

- **위치**: `Assets/Scripts/Entities/BaseEntity.cs:261` (+관련: `Assets/Scripts/SOData/Define/AIPatternSO/BaseAIPatternSO.cs`, `Assets/Scripts/Entities/CharacterHealth.cs`, `Assets/Scripts/SOData/Define/Skill/ConcreteSkills/MinionActionSkillSO.cs`, `Assets/Scripts/Systems/Growth/EquipmentInventoryManager.cs`, `Assets/Scripts/Entities/CharacterStatus.cs`)
- **분류**: bug (출처 스윕: `sweep-stateflags:sweep,entities-minion:design`)
- **문제(왜)**: 얼음 마법사의 우클릭 스킬로 선딜 중인 적을 얼리면 화면에는 빙결된 적과 Stun 모션이 보인다. 그런데 공격 코루틴은 계속 돌아 최대 2초 뒤 근접 판정, 투사체(RangedAIPatternSO), 장판(EnemyMagicianAIPatternSO)을 실제로 낸다. 선딜에 띄운 예고 히트박스도 자기 DelayRoutine으로 혼자 활성화된다. 빙결이 끝나도 IsAttacking이 true라 CanExecuteAI가 막혀 있어, 남은 후딜 동안 Stun 클립이 남는다. 플레이어가 상태이상 CC를 믿고 들어갔다가 피해를 입는 확정 버그다.
- **근거**: BaseEntity.cs:261 `if (_stats != null && _stats.Status != null && _stats.Status.IsActionBlocked)` 분기는 에이전트를 세우고 279 `_animator.Play("Stun");`만 하고 return한다. 공격 코루틴은 멈추지 않는다. BaseAIPatternSO.cs:202-203 `float timeout = 2.0f; while (!entity.HasFiredHitEvent && timeout > 0f)`에서 Stun 클립 때문에 OnHitEvent가 오지 않아도 타임아웃 뒤 224 `ExecuteBasicAttack(entity);`가 실행된다. CancelAttack은 CharacterHealth.cs:185-192의 `inf…`
- **검증 메모**: 인용 코드는 실제 자리에 있다. BaseEntity.cs:261-289 차단 분기는 에이전트 정지와 Stun 재생만 하고 return한다. BaseAIPatternSO.cs:199-224는 2초 타임아웃 뒤 ExecuteBasicAttack을 무조건 부르고, 그 경로의 BaseEntity.ExecuteAttack(530)·ExecuteLegacyDamage에는 IsActionBlocked 가드가 없다. CharacterStatus.ApplyStatus(302-371)에는 취소 코드도, BaseEntity가 구독할 이벤트도 없다. C…
- **고치는 법**: BaseEntity.Update 차단 분기에서 Stun을 재생하기 전에 `if (IsAttacking) CancelAttack();`를 한 줄 넣는다. CancelAttack이 Idle을 재생하므로 반드시 Stun 재생보다 앞이어야 한다. 이 위치는 자초한 기절도 잡는다. 그래도 ChargerAIPatternSO는 기절 전에 IsAttacking=false로 만들고, BoneMaster.ApplyGroggy는 자체 정리를 하므로 충돌하지 않는다.
- **효과**: 빙결·기절 중 적 타격 0회. 상태이상 경로(스킬·장비 proc·아이템·제작실 부여)가 경직 플래그 없이도 같은 결과를 낸다.
- **작업량**: S
- **함께 보고됨**:
  - **A-007** · high · 확인됨(confirmed), 도달성 confirmed — 경직 없이 건 빙결·기절은 진행 중인 적 공격을 취소하지 못한다(얼어붙은 적이 그대로 때림). 위치 `Assets/Scripts/SOData/Define/AIPatternSO/BaseAIPatternSO.cs:203`. 더한 관점: 얼음 마법사 우클릭으로 공격 준비 중인 적을 얼려도 다음 일이 일어난다. ① 근접 적의 바닥 예고 히트박스는 예정 시각에 그대로 터진다. ② 원거리 인형은 기절 모션 상태에서 2초 뒤 화살을 쏜다. ③ 차저는 조준과 돌진을 계속해 플레이어에게 피해를 준다(ChargerAIPatternSO.cs:314-363 루프가 매 프레임 rb.linearVelocity를 넣음). 장비 상태이상 발동(CharacterHealth.cs:319-326 TryProcEquipmentStatus)도 같은 경로다. 플레이어가 보기에 '얼린 적이 때린다'.

#### A-017 · medium · 확인됨(confirmed) — 넉백마다 NavMeshAgent를 껐다가 0.25초 뒤 SamplePosition 후 다시 켬(혼전 휩쓸기 1회에 수십 회)

- **위치**: `Assets/Scripts/Entities/BaseEntity.cs:645` (+관련: `Assets/Scripts/Entities/CharacterHealth.cs`)
- **분류**: performance (출처 스윕: `sweep-perf:sweep`)
- **문제(왜)**: 에이전트를 켜고 끌 때마다 크라우드 등록 해제·재등록과 NavMesh 재매핑이 일어난다. 이는 비싼 연산이다. - 넉백이 붙은 공격이 적 20마리를 맞히면 같은 프레임에 20회 비활성화가 일어나고, 0.25초 뒤 20회의 SamplePosition과 재활성화가 몰린다. 코루틴과 WaitForSeconds 할당도 20개씩 생긴다. - 0.25초 안에 두 번째 넉백이 오면 새 코루틴이 시작되지 않는다. 그래서 첫 코루틴이 두 번째 넉백 도중에 에이전트를 켜고 위치를 스냅해 넉백이 끊긴다.
- **근거**: - L643-646 `if (_agent != null && _agent.enabled) { _agent.enabled = false; StartCoroutine(ReenableAgentAfterKnockback(0.25f)); }` - L659 `yield return new WaitForSeconds(delay);` - L663 `UnityEngine.AI.NavMesh.SamplePosition(transform.position, out ..., 2.0f, ...)` - L665 `transform.position = navHit.position;` - L667 `_agent.enabled = true;`
- **검증 메모**: BaseEntity.cs:643-646, 657-670의 코드는 인용과 같다. 연속 넉백이 끊기는 경로를 직접 따라갔다. 두 번째 넉백이 0.25초 안에 오면 _agent.enabled가 이미 false여서 새 코루틴이 시작되지 않는다. 그러면 첫 코루틴이 원래 시각에 에이전트를 다시 켠다. 그 순간부터 (a) updatePosition 기본값 true인 에이전트가 transform을 다시 잡고, (b) 경직 중이면 Update L271의 `_agent.enabled` 조건이 참이 되어 _rb.linearVelocity=0으로 넉백…
- **고치는 법**: 에이전트를 끄지 않는 방식으로 재작성하는 대신, ReenableAgentAfterKnockback의 고정 대기를 `while (Time.time < _knockbackExpiry) yield return null;`로 바꾸는 것이 가장 작은 근본 수정이다(이미 연타 시 Max로 연장되는 만료 시각을 기다린다). WaitForSeconds 할당도 함께 사라진다.
- **효과**: 0.25초 안에 이어지는 두 번째 넉백이 끝까지 적용되고, 마지막 넉백이 끝난 뒤에만 에이전트가 다시 켜진다.
- **작업량**: M
- **함께 보고됨**:
  - **A-176** · low · 개연(plausible) — 연속 넉백 시 첫 넉백의 에이전트 재활성 코루틴이 두 번째 넉백 도중 NavMeshAgent를 켜고 위치를 최대 2유닛 스냅함. 위치 `Assets/Scripts/Entities/BaseEntity.cs:643`. 더한 관점: 다단히트·빠른 연타로 0.25초 안에 넉백이 두 번 들어오면 첫 코루틴이 두 번째 넉백 도중 에이전트를 켜서 밀림이 끊기고, NavMesh 밖으로 밀린 적은 최대 2유닛 순간이동한다. 방향 표시 만료 시각과 에이전트 복귀 시각이 따로 계산된다.
  - **A-181** · low · 개연(plausible) — 넉백 재활성 코루틴이 넉백이 겹치는 경우를 처리하지 못하고 NavMesh 밖에서 isStopped를 호출한다. 위치 `Assets/Scripts/Entities/Entities/BaseEntity.cs:657`. 더한 관점: 0.25초 안에 두 번째 넉백이 오면 첫 예약이 그대로 실행되어 두 번째 넉백으로 미끄러지는 중에 에이전트가 켜지고, 위치가 스냅되며 넉백이 잘린다. SamplePosition에 실패하면(2유닛 밖으로 밀림) NavMesh 밖에서 enabled=true와 isStopped=false가 호출되어 경고가 쏟아진다. 클래스 주석이 막으려던 바로 그 상황이다. CharacterHealth:192와 BaseEntity:634가 CancelAttack을 한 타격에 두 번 부르는 것도 같은 흐름이다.

#### A-110 · low · 확인됨(confirmed) — 죽은 적의 AI 차단이 프리팹 직렬화 참조(behavioursToDisable)에만 기대고 CanExecuteAI는 IsDead를 보지 않는다

- **위치**: `Assets/Scripts/Entities/Enemy/EnemyController.cs:7` (+관련: `Assets/Scripts/Entities/BaseEntity.cs`, `Assets/Scripts/Entities/Enemy/MonsterDeathHandler.cs`, `Assets/Scripts/Entities/Enemy/BoneMasterController.cs`)
- **분류**: lifecycle (출처 스윕: `enemy-ai:runtime`)
- **문제(왜)**: 새 적 프리팹이 Enemy.prefab 변형이 아니거나 컴포넌트를 갈아끼우면, 사망 후 시체 파괴까지 1초 동안 브레인이 돌며 텔레그래프를 띄우고 피해를 준다(BoneMaster에서 실제로 발생한 사례).
- **근거**: BaseEntity.cs:324-339 CanExecuteAI는 enabled·IsAttacking·IsActionBlocked만 검사한다. MonsterDeathHandler.cs:92-93 `foreach (var behaviour in behavioursToDisable) ... behaviour.enabled = false;`(Enemy.prefab:558-559 항목 1개). BoneMasterController.cs:279-283은 프리팹에서 EnemyController가 제거되어 참조가 null이 되자 `if (Health != null && Health.IsDead) return false;` 오버라이드로 따로 막았다.
- **검증 메모**: BaseEntity.cs:324-339의 CanExecuteAI는 IsDead를 보지 않는다. MonsterDeathHandler.cs:92-93은 직렬화된 behavioursToDisable만 끈다. Boss Bone Master.prefab:112는 data[0]을 null(fileID 0)로 덮어쓰고, BoneMasterController.cs:279-283이 같은 문제를 따로 막는다. 현재 데이터에서 다른 적은 Enemy.prefab 변형이라 실제 버그는 없다. 배선에 기대는 구조라 앞으로 생길 수 있는 결함이다.
- **고치는 법**: 보스의 IsDead 검사를 BaseEntity.CanExecuteAI로 올리고 BoneMasterController의 오버라이드를 삭제한다.
- **효과**: 사망 후 AI 실행을 데이터 배선과 무관하게 차단, 오버라이드 1개 삭제
- **작업량**: S
- **함께 보고됨**:
  - **A-137** · low · 확인됨(confirmed) — 본마스터 프리팹의 사망 시 끌 컴포넌트 참조가 비어 있고, 코드 오버라이드가 이를 덮음. 위치 `Assets/Scripts/Entities/Enemy/BoneMasterController.cs:279`. 더한 관점: 다른 적은 MonsterDeathHandler가 사망 때 컨트롤러를 끄지만, 본마스터만 프리팹 참조가 비어 있어 컨트롤러 Update가 계속 돈다. 데이터 결함을 코드 우회와 주석이 덮고 있으므로, 다른 보스 프리팹에서 같은 결함이 나도 발견되지 않는다. '1초 시체 피해' 주석 일부는 MonsterDeathHandler.Die가 이미 StopAllCoroutines를 부르므로 낡았다.
  - **A-214** · low · 개연(plausible) — BaseEntity.CanExecuteAI가 사망을 보지 않아, 사망 후 AI 정지를 프리팹의 behavioursToDisable 배선에 맡긴다. 위치 `Assets/Scripts/Entities/BaseEntity.cs:329`. 더한 관점: MonsterDeathHandler.Die는 fallbackDelay(1초) 뒤에야 오브젝트를 파괴한다. 새 적 프리팹(제작실의 몸 프리팹 교체, 분열체, 새 보스)이 behavioursToDisable을 빠뜨리면 시체가 1초 동안 Execute를 돌며 새 공격 코루틴을 시작한다. 실제로 BoneMaster에서 한 번 발생해 개별 우회로 막았다. 프리팹 배선이라 검사 도구로 잡기 어렵다.

#### A-192 · low · 개연(plausible) — 엘리트 OnAttackCancelled가 꺼 둔 NavMeshAgent·Animator 배속·스케줄러 페이즈를 복구하지 않음

- **위치**: `Assets/Scripts/SOData/AIPatterns/EliteChargerAIPatternSO.cs:1264`
- **분류**: lifecycle (출처 스윕: `boss-ai:runtime`)
- **문제(왜)**: 지금은 슈퍼아머(999999)라 살아 있는 상태의 취소가 사실상 사망 경로뿐이다. 하지만 '모두 풀기'가 아닌 ClearStatus 경로나 향후 경직 허용 변형에서 돌진 도중 취소되면 에이전트가 꺼진 채 남아 엘리트가 영구히 제자리에 멈춘다. 끊긴 특수 패턴 뒤에는 8초 타이머가 리셋되지 않아 즉시 다음 특수가 나간다.
- **근거**: L1264-1290 OnAttackCancelled는 코루틴 정지, 패턴 오브젝트·라벨 정리, `rb.linearVelocity = Vector2.zero`, `_isBusy = false`만 한다. 일반 돌진·패턴1은 L862-869에서 `agent.enabled=false`를 하고, 정상 종료 때만 RestoreAgentAfterDash(L963-978)로 되살린다. 특수 패턴의 `_scheduler.ResetBasicPhase`는 RunSpecialPattern의 finally(L1024-1025)에만 있어 StopCoroutine으로 끊으면 실행되지 않는다. L891-895 사망 분기는 에이전트 복구 없이 `yield break`한다.
- **검증 메모**: L1264-1290은 인용한 그대로다. 하지만 Animator 배속은 이미 복구된다. 호출자인 BaseEntity.CancelAttack(L584-610)이 브레인 훅 다음에 `_animator.speed = 1f`와 ResetAnimationState를 실행한다. CancelAttack을 부르는 곳은 CharacterHealth:192(!hasSuperArmor일 때만), BaseEntity.ApplyKnockback:634(HasSuperArmor면 return), MonsterDeathHandler:96(사망)이다. 엘리트는 …
- **고치는 법**: OnAttackCancelled에서 돌진이 끝나 agent가 꺼진 상태로 남았으면 RestoreAgentAfterDash를 부르고, 특수 패턴 코루틴을 끊었을 때만 `_scheduler.ResetBasicPhase(Time.time)`을 호출한다. Animator.speed는 BaseEntity.CancelAttack이 이미 되돌리므로 추가하지 않는다.
- **효과**: 살아 있는 상태에서 취소되는 변형(경직 허용 등)을 만들 때 엘리트가 제자리에 멈추는 일을 막는다. 현재 플레이에는 영향이 없다.
- **작업량**: S
- **함께 보고됨**:
  - **A-217** · low · 개연(plausible) — 적 '행동 중' 개념이 브레인마다 다른 플래그·코루틴 핸들로 흩어져, CancelAttack이 일부만 정리하고 finally에 기대는 코드가 섞여 있다. 위치 `Assets/Scripts/SOData/Define/AIPatternSO/AIPatternSO.cs:39`. 더한 관점: 새 패턴을 만들 때마다 '에이전트 끄기, Animator.speed 바꾸기, 히트박스·예고 생성, 상태 잠금'의 짝 복구를 OnAttackCancelled·OnDisable·finally 세 곳에 손으로 써야 한다. 하나를 빠뜨리면 이번 감사의 Dash_Doll 에이전트 고착, BoneMaster 1초 시체 공격(이미 수정), 페이즈 전환 고착(이미 수정)과 같은 부류의 버그가 반복된다. 엘리트 차저는 현재 슈퍼아머(999999) 덕에 취소 경로가 사망뿐이라 가려져 있을 뿐이다. 게이지가 깨지면 에이전트가 꺼진 채 남는다.

<a id="t02"></a>
### T02. 플레이어 무적의 소유권 분리

- **우선순위** 2 · **최고 심각도** high · **작업량** M · **포함** 대표 3건 + 함께 보고됨 1건 = 4건 (high 2 · medium 0 · low 2 / 확인됨 3 · 개연 1)
- **무엇을 바꾸나**: CharacterHealth.Invincible 단일 bool에 소유자별 잠금(정수 카운트 또는 HashSet<object>)을 더한다. 잠금 API로 옮기는 것은 피격 무적 코루틴과 회피 대쉬뿐이다. 사망하면 깜빡임 코루틴을 멈춘다. 깜빡임 간격에는 하한을 두고 시간 기준 루프로 바꾼다.
- **왜(지금의 비용·위험)**: 피격 무적(PlayerController.cs:235·268)과 대쉬 무적(MeleeDodgeController.cs:190·418)이 같은 bool을 켜고 끈다. 피격 경직 0.245초가 풀린 뒤 대쉬하면, 대쉬가 끝날 때 남은 피격 무적도 꺼진다. 그래서 깜빡이는 동안 무적으로 보이지만 실제로는 맞는다. 순서가 반대면 대쉬 중에 무적이 꺼진다. 그러면 그레이즈 보상, 보스 카운터 게이지처럼 Invincible을 읽는 판정이 틀린다. 사망한 뒤에도 깜빡임 코루틴이 알파를 1로 덮어 사망 색을 지운다. 간격이 0 이하이면 무적이 끝나지 않는다.
- **어떻게**:
  1. CharacterHealth에 `int _invulnerableLocks`와 `AddInvulnerable()`·`RemoveInvulnerable()`를 두고, getter를 `invincible || _invulnerableLocks > 0`으로 바꾼다.
  2. PlayerController.InvincibilitySequence와 MeleeDodgeController의 대쉬 시작·종료를 잠금 API로 바꾼다. 보스 연출, BoneMaster.SetHidden 같은 나머지 대입은 그대로 둔다.
  3. OnDeath를 구독해 `_invincibilityCoroutine`을 멈춘다.
  4. 깜빡임 간격에 `[Min(0.01f)]`를 달고, 루프를 `while (Time.time < end)`로 바꾼다.
- **효과**: high 1종(A-003·A-006)을 없앤다. 무적 구간이 두 소유자 구간의 합집합으로 보장되어 깜빡이는 동안 맞는 일이 없어진다. low 2건(사망 후 색 덮어쓰기 A-059, 간격 0일 때 무한 무적 A-171)도 함께 고친다.
- **선행·주의**: T09가 대쉬 취소 경로(CancelDash)에서 같은 잠금 API를 쓰므로 T02를 먼저 한다. 옛 대쉬 경로(PlayerController.Movement.cs:384·399)는 T09에서 지우므로 여기서는 손대지 않는다.
- **검증**: -Suite Combat(조작감·공격 타이밍), -Suite Presentation(마을의 실제 플레이어 프리팹에 키보드·마우스 이벤트). 직접 확인할 것: 피격 직후 LShift로 대쉬했을 때, 대쉬가 끝난 뒤 남은 깜빡임 동안 피해가 들어오지 않는지. 사망 화면 색이 유지되는지.

#### A-003 · high · 확인됨(confirmed), 도달성 confirmed — 무적(Invincible)이 소유자 없는 단일 bool이라 피격 무적과 대쉬 무적이 서로를 조기 해제한다

- **위치**: `Assets/Scripts/Entities/CharacterHealth.cs:56` (+관련: `Assets/Scripts/Player/PlayerController.cs`, `Assets/Scripts/Player/MeleeDodgeController.cs`, `Assets/Scripts/Entities/Enemy/BoneMasterController.cs`, `Assets/Scripts/Combat/AttackGraze.cs`, `Assets/Scripts/Combat/Boss/BossCombat.cs`)
- **분류**: bug (출처 스윕: `sweep-stateflags:sweep`)
- **문제(왜)**: (1) 피격 직후 깜빡이는 1초 무적 중에 대쉬하면 0.2초 뒤 EndDash가 Invincible=false로 만든다. 남은 깜빡임 동안 플레이어는 무적처럼 보이지만 실제로는 맞는다. 화면과 판정이 어긋난다. (2) 무적이 끝나기 직전에 대쉬하면 피격 코루틴 종료가 대쉬 중에 무적을 꺼 버린다. 레이어 기반 판정은 막아 주지만 Invincible을 보는 경로(그레이즈 보상 AttackGraze:28, BossCounterGauge:85, CharacterHealth:148)는 대쉬 무적을 잃는다. BoneMaster도 SetHidden(false)가 페이즈 전환 무적을 덮어쓸 수 있는 같은 구조다.
- **근거**: CharacterHealth.cs:56 `public bool Invincible { get { return invincible; } set { invincible = value; } }`. 쓰는 곳은 다음과 같다. PlayerController.cs:235 `stat.Health.Invincible = true;`와 268 `stat.Health.Invincible = false;`(피격 1초 무적 코루틴). MeleeDodgeController.cs:190 `_player.Stat.Health.Invincible = true; // 대쉬 무적`과 418 `_player.Stat.Health.Invincible = false;`. 죽은 경로인 PlayerController.Movement.cs:384/39…
- **검증 메모**: CharacterHealth.cs:56은 단일 bool이다. PlayerController.cs:231-270의 InvincibilitySequence(1초, Player Melee.prefab invincibilityDuration: 1)와 MeleeDodgeController.cs:190/418이 같은 값을 쓰고 끈다. 피격 경직은 0.245초다(CharacterHealth:261 Hitstun). 경직이 풀리면 CanStartGameplayAction이 열려 대쉬가 가능하다. 그 대쉬의 EndDash(약 0.2~0.3초 뒤)가…
- **고치는 법**: Invincible의 쓰기를 소유자별로 나눈다. 가장 작은 수정은 CharacterHealth에 `int _invulnerableLocks`(또는 HashSet<object>)와 Add/Remove를 두고 `Invincible => invincible || _invulnerableLocks > 0`로 두는 것이다. 피격 코루틴과 대쉬만 Add/Remove로 바꾸고, 나머지 대입 사이트는 그대로 둔다.
- **효과**: 무적 구간이 합집합으로 보장된다. 깜빡임 중 피격 0건. 그레이즈와 보스 판정이 같은 진실을 본다.
- **작업량**: M
- **함께 보고됨**:
  - **A-006** · high · 확인됨(confirmed), 도달성 confirmed — 하나의 무적 bool을 대시·피격·보스가 공유해, 대시 종료가 피격 무적을 끊는다. 위치 `Assets/Scripts/Player/MeleeDodgeController.cs:418`. 더한 관점: 1. 피격되면 1초 무적이 걸린다. 2. 그 1초 안에 대시하면 EndDash가 `Invincible=false`를 써서 남은 피격 무적이 즉시 사라진다. 3. 결과적으로 대시 직후 연속 피격(다단 판정, 투사체 연사)을 그대로 맞는다.  반대 경우도 있다. 대시 중 다른 경로가 false를 쓰면 대시 무적이 사라진다. 보스의 SetHidden(false)·페이즈 전환처럼 쓰는 쪽이 셋 이상이라, 순서에 따라 '투명 무적'이나 '무적 소실'이 생기는 구조다.

#### A-059 · low · 확인됨(confirmed) — 피격 무적 깜빡임 코루틴이 사망 후에도 돌고, 모든 자식 SpriteRenderer의 알파를 1로 덮어써 다른 색 연출과 충돌한다

- **위치**: `Assets/Scripts/Player/PlayerController.cs:237` (+관련: `Assets/Scripts/Entities/CharacterVisualFeedback.cs`)
- **분류**: lifecycle (출처 스윕: `sweep-stateflags:sweep`)
- **문제(왜)**: 마지막 피격으로 죽으면 시체가 1초 동안 깜빡이고, 끝에서 알파를 1로 되돌려 사망 연출의 페이드나 색을 덮을 수 있다. 피격마다 모든 자식(손·무기·방향 표시기·그림자 보조 렌더러까지)을 수집해 원래 알파가 1이 아닌 렌더러도 1로 만든다. 색 작성자가 셋이라 마지막에 쓴 쪽이 이긴다.
- **근거**: PlayerController.cs:237 `GetComponentsInChildren(false, _invincibilityRenderers);`, 252-254 `c.a = isVisible ? 1.0f : 0.2f; sr.color = c;`, 260-265 마지막에 `finalC.a = 1.0f;`. 사망 시 Update(274)는 `visualSquash?.ResetVisual(); StopLocomotion(); return;`만 하고 `_invincibilityCoroutine`은 멈추지 않는다. CharacterVisualFeedback(FlashRoutine, SetBaseColor, PlayDeathVisual)도 같은 `_sr.color`를 쓴다.
- **검증 메모**: PlayerController.cs:237/252-254/260-265와 Update 274의 사망 분기가 코루틴을 멈추지 않는다는 점은 인용대로다. 경로도 따라갔다. CharacterHealth.cs:264 OnDamageTaken가 HandleDamageTaken(226-227)에서 깜빡임을 시작하고, 이어 384 OnDeath가 CharacterVisualFeedback.PlayDeathVisual(124-131)에서 _sr.color=(0.3,0.3,0.3,0.7)을 칠한다. 그 뒤 코루틴이 알파를 1/0.2로 덮어써 사망색…
- **고치는 법**: PlayerController에서 stat.Health.OnDeath를 구독해 `if (_invincibilityCoroutine != null) { StopCoroutine(_invincibilityCoroutine); _invincibilityCoroutine = null; }`만 해도 된다(알파 복원은 PlayDeathVisual이 이미 색을 칠하므로 불필요). MPB 이관은 별개 리팩터.
- **효과**: 사망 시 사망 색(알파 0.7)이 깜빡임에 덮이지 않는다.
- **작업량**: S

#### A-171 · low · 개연(plausible) — 피격 무적 깜빡임 간격이 0 이하이면 무적이 끝나지 않는다

- **위치**: `Assets/Scripts/Player/PlayerController.cs:247`
- **분류**: bug (출처 스윕: `player-combat:runtime`)
- **문제(왜)**: 인스펙터에서 0을 넣으면 elapsed가 늘지 않아 루프가 영원히 돌고 Invincible=true가 해제되지 않는다(플레이어 영구 무적). 실수 한 번으로 밸런스 검증이 무의미해진다.
- **근거**: PlayerController.cs:26 `[SerializeField] private float invincibilityBlinkInterval = 0.1f;`(Min 없음), :243-247 `var wait = new WaitForSeconds(blinkInterval); while (elapsed < duration) { elapsed += blinkInterval; ...`
- **검증 메모**: PlayerController.cs:26(Min 없음)과 :241-257 루프(elapsed += blinkInterval)를 확인했다. 0이면 무한 루프로 영구 무적이 되고, 아주 작은 양수에서도 WaitForSeconds가 최소 1프레임이라 무적 시간이 크게 늘어난다. 다만 이 칸은 프리팹 값 0.1이고 제작실 DATA(ProjectPlayerTuning)에 노출되지 않아, Unity 인스펙터에서 직접 잘못 입력해야만 생긴다.
- **고치는 법**: 필드에 `[Min(0.01f)]`를 달고, 루프를 `float end = Time.time + invincibilityDuration; while (Time.time < end)` 같은 시간 기준으로 바꾼다.
- **효과**: 설정 실수로 생기는 영구 무적 경로가 없어진다.
- **작업량**: S

<a id="t03"></a>
### T03. 플레이어 입력 콜백과 차단 게이트 정리

- **우선순위** 3 · **최고 심각도** high · **작업량** M · **포함** 대표 7건 + 함께 보고됨 3건 = 10건 (high 1 · medium 3 · low 6 / 확인됨 4 · 개연 6)
- **무엇을 바꾸나**: OnMove의 CC 조기 반환을 지우고, 일시정지 중 눌린 공격 입력을 해제한다. 상호작용 차단에 CC를 넣고, 로딩 중에는 Esc와 Tab을 막는다. SetInputBlocked는 소유자 플래그로 바꾸고, 소환수 연계 조준은 입력 시점의 방향으로 고정한다.
- **왜(지금의 비용·위험)**: Move는 Value 액션이라 키 상태가 바뀔 때만 콜백이 온다. 경직·빙결 중에 방향키를 바꾸면 그 콜백이 버려진다. 그래서 CC가 풀려도 키를 누른 채 서 있게 된다. 근접전에서 매우 자주 재현되는 조작감 버그다. 모달의 '꾹 눌러 확정'은 왼쪽 버튼을 누른 채 창을 닫는다. 그래서 창이 닫히자마자 평타가 연타된다. 입력 차단 bool 하나를 대화·문·씬 로더·GameManager 등 여섯 곳이 덮어쓴다. 그래서 한 소유자가 풀면 다른 소유자의 차단도 함께 풀린다. 로딩 중 Esc는 옵션 씬을 하나 더 열어 층 이동 경로를 바꾼다.
- **어떻게**:
  1. Input.cs:60에서 `|| IsCCed`만 지운다. CC 중 정지와 방향 고정은 Movement.cs가 이미 맡는다.
  2. OnAttackInput의 해제 조건에 `PlayerController.IsGameplayPaused`를 더한다.
  3. InteractionBlocked에 `IsCCed`를 더한다.
  4. SceneOptionManager.OpenOptionScene과 지도 열기의 첫 줄에 `SceneLoader.IsLoading` 가드를 둔다.
  5. SetInputBlocked(owner, on)을 HitStopManager.PauseOwner 같은 비트 플래그로 바꾼다. 호출처마다 자기 비트만 켜고 끈다.
  6. RunSummonLink를 호출하는 쪽에서 입력 순간의 조준 방향을 계산해 넘긴다.
  7. A-053(행동 상태 기계)은 전면 도입하지 않는다. 확인된 경합만 T02·T09처럼 소유자 단위로 고친다. 같은 문제가 다시 생기면 그때 상태 기계를 검토한다.
- **효과**: 입력 유실(high A-002)과 모달 뒤 자동 평타(medium A-012)가 없어진다. 차단 소유자 경합(A-048·A-203·A-207)과 로딩 중 Esc·Tab 오동작(A-056·A-208)이 사라진다. 상호작용과 연계 조준의 low 2건도 고친다. 차단을 바꿀 때 호출처마다 한 줄씩만 고치면 된다.
- **선행·주의**: SetInputBlocked 호출처를 모두 확인한다(대화·문·씬 로더·GameManager 등). PlayerInput 프리팹에 직렬화된 메서드명(OnMove 등)은 바꾸지 않는다. 대쉬 정지는 T09의 CancelDash와 함께 묶는다.
- **검증**: -Suite Combat, -Suite Presentation(가상 키보드·마우스 입력), Tools > Loading > Run Scene Transition Check(로딩 중 Esc·Tab). 모달 버튼의 위치를 바꾸면 -Suite UIResolution도 돌린다. 직접 확인할 것: 빙결 중 W를 W+D로 바꾼 뒤, 풀리는 즉시 대각선으로 움직이는지.

#### A-002 · high · 확인됨(confirmed), 도달성 confirmed — 경직·빙결 중에 방향키를 바꾸면 이동 입력이 유실돼 키를 누른 채로 멈춰 선다

- **위치**: `Assets/Scripts/Player/PlayerController.Input.cs:60` (+관련: `Assets/Scripts/Entities/CharacterHealth.cs`, `Assets/Scripts/Player/PlayerController.Movement.cs`)
- **분류**: bug (출처 스윕: `sweep-stateflags:sweep,sweep-input:sweep,player-combat:runtime`)
- **문제(왜)**: W를 누른 채 맞은 직후(0.245초 경직) D를 더하면 그 performed 콜백이 moveInput=0으로 버려진다. 경직이 풀려도 키 상태가 바뀌지 않으므로 새 콜백이 오지 않는다. 결국 W+D를 누르고 있는데 캐릭터가 서 있다. 근접전에서 피격 중 방향 전환은 매우 흔해 조작감 버그로 체감된다. 빙결처럼 더 긴 CC에서는 더 자주 재현된다.
- **근거**: PlayerController.Input.cs:60 `if (!HasLivingInputTarget || IsCCed) { moveInput = Vector2.zero; return; }`. Move는 Value 액션이라 값이 바뀔 때만 performed가 온다. 입력을 다시 읽는 곳은 SetInputBlocked 해제(35 `moveInput = ReadCurrentMoveInput();`) 하나뿐이고 CC 종료 시에는 없다. 플레이어는 적에게 맞을 때마다 경직된다: CharacterHealth.cs:260-261 `if (from.HasValue && player.ReactToHit(...)) _status?.ApplyStatus(StatusType.Hitstun, .245f);`.
- **검증 메모**: Input.cs:60 `if (!HasLivingInputTarget || IsCCed) { moveInput = Vector2.zero; return; }`가 그대로 있다. PlayerInputSystem.inputactions:10-16에서 Move는 type Value다. 따라서 키 상태가 바뀔 때만 performed/canceled 콜백이 온다. 이동 입력을 다시 읽는 곳은 SetInputBlocked(false)의 ReadCurrentMoveInput(Input.cs:35)뿐이다. CC 종료 경로에는 이런 재읽기가 없다(G…
- **고치는 법**: OnMove에서 `|| IsCCed`만 지운다: `if (!HasLivingInputTarget) { moveInput = Vector2.zero; return; }`. CC 중 정지와 방향 전환 금지는 Movement.cs:26-27·163이 이미 맡고 있다.
- **효과**: 피격 경직이나 빙결 중에 키를 바꿔도 풀리는 즉시 지금 누르고 있는 방향으로 움직인다.
- **작업량**: S

#### A-012 · medium · 확인됨(confirmed) — 모달 '꾹 눌러 확정'이 왼쪽 버튼을 누른 채 창을 닫아, 닫히자마자 평타가 나가고 계속 연타됨

- **위치**: `Assets/Scripts/Player/MeleeCombatController.PlayerAttack.cs:32` (+관련: `Assets/Scripts/UI/Reward/MainMinionSelectionAction.cs`, `Assets/Scripts/UI/Reward/MainMinionSelectionUI.cs`)
- **분류**: bug (출처 스윕: `sweep-input:sweep`)
- **문제(왜)**: 소환수 교체 모달(Modal 층, BlocksGameplayInput)의 Replace·Skip은 왼쪽 버튼을 누르고 있으면 확정된다. 누르는 순간 OnAttackInput의 started가 `_isHoldingAttack=true`를 남긴다. ExecuteMeleeAttack은 CanStartGameplayAction=false로 그냥 return하고, IsCombatPointerBlocked 분기와 달리 입력을 해제하지 않는다. 확정으로 창이 닫히면 다음 프레임 Update(L32)가 아직 눌린 버튼을 보고 평타를 내고, 손을 뗄 때까지 콤보가 계속 이어진다. 보상 선택마다 원하지 않는 공격이 나가고, 공격 준비 이동 때문에 위치도 밀린다.
- **근거**: L32 `if (_isHoldingAttack) ExecuteMeleeAttack();` / L43-44 started면 `_isHoldingAttack = true;` / L69 `if (_player == null || !_player.CanStartGameplayAction || _player.IsDashing || IsAttacking) return;` (일시정지로 막혀도 Release 안 함) / MainMinionSelectionAction.cs:36-37 `ResetHold(); owner.Select(action);` (Update에서 버튼을 누르고 있는 동안 확정)
- **검증 메모**: PlayerAttack.cs:32, 35-46, 69를 확인했다. Attack 액션은 interactions가 없는 Button이다(PlayerInputSystem.inputactions:19-25). 그래서 누르는 순간 started가 와서 _isHoldingAttack=true가 된다. Modal이 열려 있으면 IsCombatPointerBlocked가 false이고 IsInputBlocked도 false다. 따라서 해제되지 않는다. ExecuteMeleeAttack은 L69의 CanStartGameplayAction에서 그냥 …
- **고치는 법**: OnAttackInput의 해제 조건(L36)에 `|| PlayerController.IsGameplayPaused`를 더해 팝업 중 started가 누름 상태를 남기지 않게 한다. 또는 L69에서 일시정지로 막힐 때 ReleaseAttackInput()을 부른다. 공유 경로 한 곳만 고치면 앞으로 생길 '누른 채 닫히는' 창도 모두 막힌다.
- **효과**: 보상·교체 창을 닫은 직후의 오발 공격이 없어진다. 모든 차단 팝업에서 '새로 눌러야 공격' 규칙이 한 곳에서 보장된다.
- **작업량**: S

#### A-048 · medium · 개연(plausible) — 플레이어 입력 차단이 bool 하나라 대화·문·씬 로더·GameManager가 서로의 차단을 덮어쓴다

- **위치**: `Assets/Scripts/Player/PlayerController.Input.cs:8` (+관련: `Assets/Scripts/UI/Dialogue/DialogueUI.cs`, `Assets/Scripts/Systems/MapGeneration/DoorController.cs`, `Assets/Scripts/UI/Menu/SceneLoader.cs`, `Assets/Scripts/Managers/GameManager.cs`, `Assets/Scripts/Systems/MapGeneration/RoomInstance.cs`)
- **분류**: coupling (출처 스윕: `ui-b:runtime`)
- **문제(왜)**: 나중에 쓴 쪽이 이긴다. 방 진입 대화(DialogueTrigger, entryDelay 0)는 문 페이드 중에 열리는데, 페이드가 끝나면 DoorController.FinishTeleport가 차단을 false로 풀어 버린다. 반대로 대화가 씬 로딩 중에 끝나면 로더의 차단이 풀린다. 지금은 System 레이어 팝업의 BlocksGameplayInput이 가려 주고 DialogueTrigger를 쓰는 프리팹·씬도 아직 없지만, GameManager:339처럼 소유자들이 서로를 의식해 땜질하는 코드가 이미 생겼다.
- **근거**: PlayerController.Input.cs:6-8 `public void SetInputBlocked(bool blocked) { _inputBlocked = blocked;`. 쓰는 곳은 DialogueUI.cs:251·617(→:631 `pc.SetInputBlocked(blocked)`), DoorController.cs:68·123, SceneLoader.cs:106·314, GameManager.cs:339 `if (!UnityNote.SceneLoader.IsLoading) playerController.SetInputBlocked(false);`·368이다. RoomInstance.cs:315 `GetComponentInChildren<DialogueTrigger>(true)?.Play();…`
- **검증 메모**: 코드는 주장과 같다. PlayerController.Input.cs:6-8에서 bool `_inputBlocked` 하나를 덮어쓰고, 호출처도 그대로 있다: DialogueUI.cs:251/617→631, DoorController.cs:68/123, SceneLoader.cs:106/314, GameManager.cs:339/368. 빠진 호출처가 하나 더 있는데 WorkshopVillageEditor.cs:57/170이다. 다만 주장의 구체 시나리오인 방 진입 대화(RoomInstance.cs:315 PlayEntryDialog…
- **고치는 법**: HitStopManager.PauseOwner처럼 소유자 플래그나 참조 카운트 API를 둔다. 예: `SetInputBlocked(InputBlockOwner owner, bool on)`, `IsInputBlocked => owners != 0`. 각 호출처는 자기 비트만 켜고 끈다.
- **효과**: 입력 차단이 순서와 무관하게 정확해진다. 진입 대화나 로딩 중 이동 같은 잠재 버그와 상호 땜질 코드가 사라진다.
- **작업량**: M
- **함께 보고됨**:
  - **A-203** · low · 개연(plausible) — 입력 차단이 소유자 없는 bool 하나라 마지막에 호출한 쪽이 이긴다. 위치 `Assets/Scripts/Player/PlayerController.Input.cs:8`. 더한 관점: 다섯 시스템이 같은 값을 덮어쓴다. 예를 들어 DialogueUI(blockPlayerInput: 1)가 입력을 막은 채 대화 중인데 문 이동의 FinishTeleport나 SceneLoader.FinishWhenReady가 SetInputBlocked(false)를 부르면, 대화창이 떠 있는 동안 이동과 공격이 풀린다. GameManager:339의 IsLoading 가드는 이 충돌을 이미 한 번 겪고 경우마다 막은 흔적이다. 반면 시간 정지는 HitStopManager.PauseOwner 비트 플래그로 소유자별로 관리되어 두 방식이 어긋나 있다.
  - **A-207** · low · 개연(plausible) — 입력 차단이 공유 bool 하나라서, 여섯 소유자 중 누가 풀어도 다른 소유자의 차단이 함께 풀림. 위치 `Assets/Scripts/Player/PlayerController.cs:65`. 더한 관점: 마지막에 쓴 쪽의 값만 남는다. 그래서 소유자마다 다른 소유자를 알아야 한다(GameManager는 SceneLoader를, 마을 편집기는 셋 모두를 확인한다). 문 텔레포트의 FinishTeleport(DoorController.cs:123)는 조건 없이 차단을 풀고, Fader가 다른 페이드에 끊길 때도 onInterrupted로 같은 해제를 부른다(DoorController.cs:88). 새 차단 소유자(컷신, 튜토리얼 연출 등)를 하나 더할 때마다 기존 소유자 전부에 가드를 더하지 않으면 '연출 중 이동' 버그가 생긴다.

#### A-053 · medium · 개연(plausible) — 플레이어 행동 상태가 10여 개 플래그에 흩어져 모든 게이트가 조합을 제각각 다시 만든다(단일 상태 기계 필요)

- **위치**: `Assets/Scripts/Player/PlayerController.cs:133` (+관련: `Assets/Scripts/Player/MeleeDodgeController.cs`, `Assets/Scripts/Player/MeleeCombatController.cs`, `Assets/Scripts/Player/PlayerController.Input.cs`, `Assets/Scripts/Player/PlayerController.Interaction.cs`)
- **분류**: structure (출처 스윕: `sweep-stateflags:sweep`)
- **문제(왜)**: 이 감사에서 나온 플레이어 버그(무적 경합, 대쉬 중 교대가 대쉬 잠금 해제, 입력 차단이 대쉬를 멈추지 못함, CC 중 입력 유실)가 모두 '누가 이 플래그를 소유하고 언제 되돌리는가'가 정해지지 않은 데서 나온다. 새 행동(가드·스킬 시전 등)을 더할 때마다 6~7곳의 게이트를 고쳐야 하고, 하나를 빠뜨리면 새 고착 버그가 생긴다.
- **근거**: PlayerController.cs:133 `public bool IsDashing => _isDashing || (_dodgeController != null && _dodgeController.IsDashing);`. 같은 개념이 다음에 흩어져 있다. PlayerController의 _isDashing(죽은 경로)·_isAttackDashing·_inputBlocked·hurtTime·canChangeState·_animStateLockTimeoutCoroutine. MeleeDodgeController의 _isDashing. MeleeCombatController.cs:124-128의 _preparingAttack·_attackAnimationPlaying·_ownsAnimationLock·_activ…
- **검증 메모**: 인용한 플래그와 게이트(PlayerController.cs:133, Input.cs:43-44, Interaction.cs:6, Movement.cs:108, PlayerAttack.cs:11)는 실제와 같고, 상태가 흩어진 것도 사실이다. 그러나 근거로 든 버그 가운데 이 검증에서 확인된 것은 [2]의 무적 경합 하나다. 입력 차단 대쉬 문제([6])는 실제로 드물고, 나머지는 이 묶음에서 확인되지 않았다. 7개 상태의 상태 기계로 전면 교체하는 것은 입력·애니메이션 이벤트 메서드명이 직렬화된 프리팹을 건드리는 큰 재작성이다. 그…
- **고치는 법**: 전면 상태 기계 대신, 확인된 경합만 소유자 단위로 고친다. [2]의 무적 잠금 카운트, 그리고 필요하면 MeleeDodgeController에 CancelDash()를 두고 SetInputBlocked(true)에서 호출한다. 새 행동을 더할 때 같은 문제가 반복되면 그때 상태 기계를 검토한다.
- **효과**: 플래그 쓰기 지점이 약 25곳에서 상태 전이 1곳으로 준다. 고착 경로를 Enter/Exit 쌍으로 검증할 수 있게 된다(SummonCombatPlaytest에 상태 불변식 assert 추가 가능).
- **작업량**: L

#### A-056 · low · 확인됨(confirmed) — 씬 로딩·층 이동 중에도 Esc가 옵션 씬을 추가 로드해 층 이동이 다른 경로로 빠지고 '타이틀로'가 무시됨

- **위치**: `Assets/Scripts/Player/PlayerController.Input.cs:116` (+관련: `Assets/Scripts/Managers/SceneOptionManager.cs`, `Assets/Scripts/UI/Menu/SceneLoader.cs`, `Assets/Scripts/Managers/OptionManager.cs`)
- **분류**: timing (출처 스윕: `sweep-sceneflow:sweep`)
- **문제(왜)**: 3초 포탈 연출이나 로딩 화면 중에 Esc를 누르면 일시정지 메뉴가 연출 위에 뜨고, 층 이동이 검증된 staged 경로 대신 Single 경로로 진행된다(미사용 에셋 해제 단계 생략). 사용자가 누른 '타이틀로'는 조용히 무시되고 옵션 씬은 Single 로드에 찢겨 사라져 UIEventBus 'Option' 닫힘이 오지 않는다.
- **근거**: PlayerController.Input.cs:116-137 OnOption은 `_inputBlocked`나 SceneLoader.IsLoading을 보지 않는다(다른 입력은 HasLivingInputTarget로 막힘). som.OpenOptionScene → SceneOptionManager.cs:19-22에서 `HitStopManager` 정지 후 `SceneManager.LoadScene("OptionScene", LoadSceneMode.Additive);`가 실행된다. 층 이동 중이면 SceneLoader.cs:214 `if (SceneManager.sceneCount == 1)`이 false가 되어 handoff 없이 Single 로드로 빠진다. 옵션의 [타이틀로](OptionManager.cs…
- **검증 메모**: PlayerController.Input.cs:116-137 OnOption에는 IsLoading이나 _inputBlocked 검사가 없다. SetInputBlocked도 PlayerInput을 끄지 않는다. SceneOptionManager.OpenOptionScene:15-25와 UIPopUpManager.OpenOption:205-210도 로딩 상태를 보지 않는다. 그래서 포탈 연출 3초 동안 Esc를 누르면 OptionScene이 additive로 로드되고, SceneLoader.cs:214의 sceneCount==1 조건이…
- **고치는 법**: 공용 진입점 SceneOptionManager.OpenOptionScene 첫 줄에 `if (UnityNote.SceneLoader.IsLoading) return;`을 둔다. 이 한 곳에서 Esc 경로와 다른 호출부를 함께 막는다.
- **효과**: 전환 중 추가 씬 로드 0건. 층 이동은 항상 staged 경로를 타고, 사용자 메뉴 입력이 무시되는 경우가 없어진다.
- **작업량**: S
- **함께 보고됨**:
  - **A-208** · low · 개연(plausible) — ESC(옵션)와 Tab(지도)이 입력 차단·로딩 중에도 동작해, 층 이동 경로를 바꾸거나 문 페이드를 끊음. 위치 `Assets/Scripts/Player/PlayerController.Input.cs:116`. 더한 관점: (1) 층 포탈 연출 중(SceneLoader가 입력을 막은 상태) ESC를 누르면 옵션 씬이 additive로 열린다. sceneCount가 2가 되어 SceneLoader.cs:214의 staged 핸드오프를 건너뛰고 Single 로드로 바뀌며, 옵션 씬도 함께 사라진다. (2) 전투가 아닌 방에서 문 페이드 중 Tab으로 지도를 열고 방을 누르면 UIBasedMiniMap이 Fader.FadeOutIn을 다시 부른다. 그러면 문 페이드가 끊기고 ReleasePlayer(arrived=false)가 입력 차단을 미리 푼다. 검수 스위트가 보는 정상 경로 밖의 상태 조합이 키 하나로 만들어진다.

#### A-073 · low · 확인됨(confirmed) — 상호작용 차단 조건에 CC가 없어, 기절·빙결 중에도 F 홀드 상호작용(포탈·분해·줍기)이 진행됨

- **위치**: `Assets/Scripts/Player/PlayerController.Interaction.cs:6` (+관련: `Assets/Scripts/Player/PlayerController.Input.cs`)
- **분류**: bug (출처 스윕: `sweep-input:sweep`)
- **문제(왜)**: 다른 모든 행동(대쉬·스킬·교대·평타)은 CanStartGameplayAction으로 CC를 막는다. 상호작용만 빠져 있어, 빙결된 채 F를 누르거나 누르고 있으면 줍기·소환수 분해 홀드·포탈 진입이 일어난다. CC가 상호작용으로 벗어나는 탈출구가 된다.
- **근거**: L6-7 `private bool InteractionBlocked => _inputBlocked || IsGameplayPaused || PouchUI.IsOpen || (SkillExplainUI.Instance != null && SkillExplainUI.Instance.IsOpen);` / 대비 Input.cs:44 `CanStartGameplayAction => HasLivingInputTarget && !IsGameplayPaused && !IsCCed;`
- **검증 메모**: Interaction.cs:6-7 InteractionBlocked에 IsCCed가 없다. PlayerController.cs:276-283 Update는 _inputBlocked만 보고 return한다. CC 중에도 CheckForInteractable과 TickInteractHold가 돈다(L279는 이동만 멈춘다). Input.cs:84 OnInteract와 Interaction.cs:74 홀드 틱도 InteractionBlocked만 본다. IsCCed는 CharacterStatus.IsActionBlocked(기절·빙결·경…
- **고치는 법**: InteractionBlocked에 `|| IsCCed`를 더한다(죽음은 GameOver의 timeScale 0이 이미 IsGameplayPaused로 막는다).
- **효과**: 상태이상 규칙이 모든 행동에 똑같이 적용된다.
- **작업량**: S

#### A-210 · low · 개연(plausible) — 소환수 연계(교대 대쉬 공격 등)의 조준을 누른 순간이 아니라 소환수가 도착한 뒤 마우스 위치로 읽음

- **위치**: `Assets/Scripts/Player/PlayerSkillController.cs:277` (+관련: `Assets/Scripts/Entities/Minion/SummonFieldAgent.cs`, `Assets/Scripts/Player/MeleeDodgeController.cs`)
- **분류**: timing (출처 스윕: `sweep-input:sweep`)
- **문제(왜)**: 연계 이동 시간(LinkMoveDuration) 동안 커서가 움직이면 입력한 방향과 다른 쪽으로 대쉬 공격이 나간다. 교대 직후 다음 표적으로 커서를 옮기는 빠른 조작에서 방향이 틀어진다. 그사이 커서가 UI나 레터박스 위로 가도 그 값이 쓰인다.
- **근거**: PlayerSkillController.cs:277 `if (agent != null) agent.PlayLink(perform);` / SummonFieldAgent.cs:590-594 `float duration = _owner.LinkMoveDuration; for (...) { ... yield return null; }` 뒤 perform 실행 / MeleeDodgeController.cs:272-273 perform 안에서 `Mouse.current ... TryPointerToWorld(mouse.position.ReadValue(), ...)`
- **검증 메모**: 경로는 확인했다. PlayerSkillController.cs:306 RunSummonLink(slot, () => dodge.CastSummonDashAttack(data))는 SummonFieldAgent.ActionRoutine 590-597에서 LinkMoveDuration만큼 이동한 뒤 perform을 부른다. MeleeDodgeController.cs:272-276이 그 시점의 Mouse.current를 읽는다. 하지만 Player Melee.prefab:1512의 linkMoveDuration은 0.08초다. 필드 개체…
- **고치는 법**: RunSummonLink를 호출하는 쪽에서 입력 시점의 조준 방향을 계산하고, perform 클로저와 CastSummonDashAttack(main, dir)에 인자로 넘긴다.
- **효과**: 최대 약 0.08초(앞선 연계 대기 포함) 동안 커서를 움직인 경우에만 연계 대쉬 공격 방향이 입력 시점과 달라진다.
- **작업량**: S

<a id="t04"></a>
### T04. 일반 적 AI 판단과 선딜 타이밍 바로잡기

- **우선순위** 4 · **최고 심각도** high · **작업량** M · **포함** 대표 4건 + 함께 보고됨 0건 = 4건 (high 1 · medium 3 · low 0 / 확인됨 4 · 개연 0)
- **무엇을 바꾸나**: 원거리 적의 '후퇴 완료' 판정을 고치고, 기본 공격 선딜 대기는 windupTime에서 계산한다. 공격 쿨타이머의 의미를 문서와 데이터에 맞춘다. 원거리 도주의 타입 검사는 패턴 칸으로 바꾼다.
- **왜(지금의 비용·위험)**: 사격 직후 남은 '추격' 경로의 remainingDistance(약 7)를 후퇴 경로로 오인한다. 그래서 Monster Doll Range 같은 원거리 적이 사격할 때마다 플레이어의 옛 위치로 걸어 들어온다. 선딜 대기는 1.0초·2.0초로 하드코딩되어 있다. 그래서 예고와 실제 피해 시각이 어긋나고, 노출된 조절값은 무시된다. AtkTimer는 공격 모션·경직 동안 멈춘다. 그래서 실제 공격 빈도가 데이터(초당 공격 횟수)의 약 절반이다. 원거리 도주는 `Brain is not ChargerAIPatternSO && ATKRANGE >= …`라는 숨은 결합이라 보스 브레인에도 엉뚱하게 걸린다.
- **어떻게**:
  1. BaseAIPatternSO.cs:77을 `withinRetreatRange && (_chasePathTarget != null || (!agent.pathPending && agent.remainingDistance < fleeArrivalDistance))`로 바꾼다. EnemyAIDecisionCheck에는 '추격 경로가 남은 채 쿨다운에 들어가는' 케이스를 더한다.
  2. 선딜 대기에서 이벤트가 없는 분기는 `windupTime`만큼 기다리고, 이벤트 대기의 타임아웃은 `windupTime + 0.5f`로 계산한다.
  3. 공격 쿨타이머는 먼저 주석과 AttackInterval 설명을 '공격 종료 후 대기'로 고친다. 의미를 바꾸면 기존 몹의 공격 빈도가 최대 2배가 된다. 그러므로 의미 변경은 ATKSPD 데이터 재조정과 같은 커밋에서만 한다.
  4. 원거리 도주를 패턴의 bool 칸(예: fleeWhileReloading)으로 바꾼다. 보스 브레인에서 쓰지 않는 상속 칸은 ProjectParameters.HiddenFor에 더한다.
- **효과**: high 1건(A-008)을 없앤다. 원거리 적이 사격 뒤 곧바로 물러난다. 예고와 피해 시각이 데이터대로 맞는다(A-022). 기획자가 보는 공격 빈도 수치가 실제 동작과 같은 뜻이 된다(A-023). 보스 브레인의 숨은 도주 결합과 제작실의 죽은 칸이 정리된다(A-027).
- **선행·주의**: 3단계의 의미 변경은 밸런스에 영향을 주므로 문서 수정과 나눠서 한다. 4단계는 제작실 몬스터 AI 탭의 표시를 바꾸므로 T21과 같은 HiddenFor 표를 쓴다.
- **검증**: -Suite Combat(EnemyAIDecisionCheck의 Follow 결정표, 본마스터 공격 규칙). 4단계는 -Suite Workshop(WorkshopMonsterCheck)과 -Suite ProjectContent로 확인한다. 직접 확인할 것: BattleScene의 Basic Enemy Cluster에서 원거리 인형이 사격 직후 거리를 벌리는지.

#### A-008 · high · 확인됨(confirmed), 도달성 confirmed — 원거리 적이 사격 직후 '후퇴 중'으로 착각해 남은 추격 경로를 따라 플레이어 쪽으로 걸어간다

- **위치**: `Assets/Scripts/SOData/Define/AIPatternSO/BaseAIPatternSO.cs:77` (+관련: `Assets/Scripts/Combat/EnemyAIDecisions.cs`)
- **분류**: bug (출처 스윕: `enemy-ai:runtime`)
- **문제(왜)**: Monster Doll Range(attackRange 8, Basic Enemy Cluster)는 7.8 거리에서 쏜다. 쏜 뒤 플레이어가 7(fleeTriggerDistance) 안이면 remainingDistance가 약 7로 0.5보다 크므로 '후퇴 경로 진행 중'으로 판정된다. 그 결과 isStopped가 풀리고 플레이어의 옛 위치까지 다가간 뒤에야 첫 후퇴 지점을 고른다. 매 사격 사이클마다 원거리 적이 근접 거리로 들어간다.
- **근거**: :77 `bool retreatPathFinished = withinRetreatRange && !agent.pathPending && agent.remainingDistance < fleeArrivalDistance;` → 액션이 ContinueRetreat이면 :86 `agent.isStopped = false;` 외에 아무것도 하지 않는다. 공격 시작 시 :111 `StopNavAgent(entity);`(AIPatternSO.cs:108-116, isStopped만 켜고 경로는 유지)이라 추격 경로(목적지는 플레이어의 옛 위치)가 남아 있다.
- **검증 메모**: BaseAIPatternSO.cs:77·86·88-106의 코드가 인용과 같다. StopNavAgent(AIPatternSO.cs:108-116)는 isStopped와 velocity만 건드리고 경로는 남긴다. 코드 전체에서 ResetPath를 부르는 곳은 EliteCharger:975뿐이다. 공격이 끝나면 BaseEntity.Update:293-297이 매 프레임 isStopped를 false로 되돌린다. StandardState는 AtkTimer가 0으로 리셋된 상태라 Follow를 반환한다. Monster Doll Range의…
- **고치는 법**: BaseAIPatternSO.OnFollow :77을 retreatPathFinished = withinRetreatRange && (_chasePathTarget != null || (!agent.pathPending && agent.remainingDistance < fleeArrivalDistance)); 로 바꾼다. _chasePathTarget은 추격 SetDestination이 성공할 때만 설정되고 BeginRetreat에서 null로 비워지므로, 남은 경로가 추격 경로인지를 정확히 구분한다. EnemyAIDecisionCheck에는 '추격 경로가 남은 채 쿨다운에 들어가면 BeginRetreat' 케이스를 더한다.
- **효과**: 원거리 적이 사격 직후 플레이어의 예전 위치로 다가가지 않는다. 후퇴 첫 프레임부터 반대 방향으로 물러난다.
- **작업량**: S

#### A-022 · medium · 확인됨(confirmed) — 기본 공격 선딜 대기가 하드코딩 1.0초/2.0초라 예고 시간과 실제 피해 시각이 어긋나고 노출된 조절값이 무시된다

- **위치**: `Assets/Scripts/SOData/Define/AIPatternSO/BaseAIPatternSO.cs:213` (+관련: `Assets/Scripts/Combat/BaseHitBox.cs`)
- **분류**: timing (출처 스윕: `enemy-ai:runtime`)
- **문제(왜)**: OnHitEvent가 없는 적은 배속이 2일 때 예고는 0.5초에 차서 피해가 나가고(DelayRoutine 자동 발동), 효과음·스쿼시·ExecuteBasicAttack은 1.0초에 나온다. 제작실에서 '공격 준비 시간 대체값'(fallbackAttackWindup)을 1.5로 올리면 1.0초에 ForceActivate되어 예고가 다 차기 전에 피해가 들어간다. 타격 프레임이 2초보다 늦은 클립은 2초에 강제 발동된다.
- **근거**: :164 `float windupTime = fallbackAttackWindup;` :187-188 `float eventTime = firstHitTime ?? fallbackAttackWindup; windupTime = eventTime / entity.Animator.speed;` → 예고 BaseHitBox startDelay로 쓰인다(:261). 실제 대기는 :202 `float timeout = 2.0f;`와 :213 `float timeout = 1.0f; // 0.6f -> 1.0f 증가` 하드코딩이다.
- **검증 메모**: BaseAIPatternSO.cs:164·187-188·202·213의 코드가 인용과 같다. 적 공격 클립 8개 중 OnHitEvent가 있는 것은 Lion·Mask 두 개뿐이고, 나머지 6개는 고정 1.0초 대기 경로를 탄다. 실제 데이터로 계산하면 차이가 이미 난다. Melee Doll은 클립 1.017초, 간격 1초라 배속 1.13이고 예고·피해는 0.885초, 효과음과 ExecuteBasicAttack은 1.0초에 나온다. LionMask는 클립 1.183초, 배속 1.31이라 0.76초와 1.0초다. ForceActivat…
- **고치는 법**: 이벤트가 없을 때의 대기는 `timeout = windupTime`, 이벤트 대기의 타임아웃은 `windupTime + 0.5f`처럼 계산값에서 파생한다. 주석 속 0.6/1.0 이력은 지운다.
- **효과**: 예고 끝·피해·효과음·공격 잠금 해제 시각을 일치시킨다. Melee Doll(0.885/1.0초)과 LionMask(0.76/1.0초)의 어긋남이 사라지고, 제작실의 fallbackAttackWindup 칸이 실제 대기 시간을 바꾸게 된다.
- **작업량**: S

#### A-023 · medium · 확인됨(confirmed) — 공격 쿨타이머가 공격 모션·경직 동안 멈춰 실제 공격 빈도가 데이터(초당 공격 횟수)의 약 절반이다

- **위치**: `Assets/Scripts/SOData/Define/AIPatternSO/AIPatternSO.cs:28` (+관련: `Assets/Scripts/Entities/BaseEntity.cs`, `Assets/Scripts/SOData/Define/AIPatternSO/BaseAIPatternSO.cs`, `Assets/Scripts/Entities/CharacterStat.cs`)
- **분류**: timing (출처 스윕: `enemy-ai:runtime`)
- **문제(왜)**: ATKSPD 1인 적은 모션을 0.9초로 압축해 재생한 뒤 다시 1초를 기다리므로 약 1.9초마다 공격한다. 밸런스 표의 공격 속도가 거의 절반으로 적용되고, 경직·기절 동안에도 쿨이 멈춘다. 주석이 실제와 반대라 잘못된 튜닝을 유도한다.
- **근거**: AIPatternSO.cs:27-28 `// 상태와 무관하게 타이머는 무조건 매 프레임 돕니다. entity.AtkTimer += Time.deltaTime;` 그러나 BaseEntity.cs:329 `if (IsAttacking) return false;`라 공격 중에는 Execute 자체가 호출되지 않는다. BaseAIPatternSO.cs:118 `entity.AtkTimer = 0f;`(공격 시작 시점), :173 `float targetDuration = entity.Stats.AttackInterval * ...ratio`는 간격 안에 모션이 들어간다고 가정한다. CharacterStat.cs:126 `AttackInterval => 1f / Mathf.Max(0.05f, ATKSPD)`(초당 공…
- **검증 메모**: AIPatternSO.cs:27-28의 주석은 '무조건 매 프레임'이라고 하지만, BaseEntity.Update는 CanExecuteAI(329 `if (IsAttacking) return false;`)가 거짓이면 Execute를 부르지 않는다. 따라서 공격 중과 경직·기절 중에는 타이머가 멈춘다. BaseAIPatternSO.cs:118에서 시작 시 0으로 리셋하고, 173에서 모션을 간격의 0.9배 안에 넣으려 하므로 '간격에 모션이 포함된다'는 가정과 모순이다. 실제 주기는 AttackInterval에 공격 모션·후딜 길이…
- **고치는 법**: ①안(타이머를 CanExecuteAI 앞에서 증가)으로 의미를 바꾸면 기존 몹의 공격 빈도가 최대 2배로 올라 밸런스가 깨진다. 그래서 먼저 주석과 AttackInterval 설명을 '공격 종료 후 대기 시간'으로 고치고, 173의 0.9배 압축 계산 근거를 정리하는 쪽이 안전하다. 의미를 바꾸려면 ATKSPD 데이터 재조정을 함께 한다.
- **효과**: 데이터의 공격 속도와 실제 공격 빈도를 일치시킨다(최대 약 2배 차이 해소).
- **작업량**: S

#### A-027 · medium · 확인됨(confirmed) — 보스 브레인이 BaseAIPatternSO를 상속해 죽은 칸이 제작실에 노출되고, 본마스터 도주가 ATKRANGE에 숨은 결합

- **위치**: `Assets/Scripts/SOData/Define/AIPatternSO/BaseAIPatternSO.cs:73` (+관련: `Assets/Scripts/SOData/Define/AIPatternSO/BossAIPatternSO.cs`, `Assets/Scripts/World/Workshop/Runtime/ProjectParameters.cs`, `Assets/SOData/Enemy/Enemy Minion Data/Boss/Bone Master Data.asset`)
- **분류**: coupling (출처 스윕: `boss-ai:design,enemy-ai:runtime`)
- **문제(왜)**: 제작실 AI 탭에 바꿔도 아무 일도 일어나지 않는 칸이 보스마다 약 10개 보인다. 반대로 본마스터는 OnFollow를 물려받았기 때문에, 몬스터 데이터의 attackRange를 3 이상으로 올리면 OnAttack이 AtkTimer=0으로 만드는 attackGap 동안 플레이어에게서 도망친다. 사거리와 무관해 보이는 값을 바꿨을 뿐인데 행동이 깨진다. `is not ChargerAIPatternSO`는 예외를 클래스 이름으로 박아 둔 것이다.
- **근거**: 73 `bool rangedCooldown = entity.Brain is not ChargerAIPatternSO && stats.ATKRANGE >= rangedFleeThreshold` / 74 `&& entity.AtkTimer < stats.AttackInterval;`. rangedFleeThreshold의 기본값은 3이다. 본마스터는 사거리로 engageRange를 쓰고, 몬스터 데이터의 attackRange는 2.5다(Bone Master Data.asset:47). 엘리트는 Execute를 통째로 오버라이드하므로 attackRangeInset·flee*·chasePathRefreshInterval·fallbackAttackWindup·attackAnimationIntervalRatio·spa…
- **검증 메모**: L73-74 인용은 정확하다. 본마스터 P1과 P2 모두 OnFollow를 오버라이드하지 않는다(P2는 UpdateStateTransitions만 오버라이드). 도주 경로는 이렇게 이어진다. CanExecuteAI가 IsAttacking 동안 Execute를 막아 AtkTimer가 멈춘다 → OnAttack(373)에서 AtkTimer=0 → ArmNextAttack가 attackGap 1초를 건다 → BoneMasterPhaseOne/Two는 recoveryLocked면 Follow → AttackInterval=1/ATKSPD(…
- **고치는 법**: 원거리 도주를 패턴 쪽 bool 칸(예: `fleeWhileReloading`)으로 바꿔 타입 검사를 없앤다. 보스 브레인에서 안 쓰는 상속 칸은 이미 있는 `ProjectParameters.HiddenFor` 표에 (타입, 필드)로 추가하고, phase2Threshold·UpdatePhase는 ArcherBossAIPatternSO로 내린다.
- **효과**: 보스 AI 탭의 무효 칸 약 10개 제거. 데이터 수정만으로 보스가 도주하는 잠재 버그 제거. 타입 하드코딩 1곳 삭제.
- **작업량**: S

<a id="t05"></a>
### T05. 에디터와 빌드의 동작 차이 제거(가짜 null·조건부 컴파일)

- **우선순위** 5 · **최고 심각도** medium · **작업량** M · **포함** 대표 4건 + 함께 보고됨 3건 = 7건 (high 0 · medium 4 · low 3 / 확인됨 4 · 개연 3)
- **무엇을 바꾸나**: `GetComponent<T>() ?? …` 체인 21곳과 UnityEngine.Object에 쓴 `?.`를 진짜 null 기준으로 바꾼다. Mono 빌드 전용인 CombatCodeWarmup은 타입 목록이 에디터에서도 컴파일되게 한다. AllyRangeDisplay의 EditorPrefs 의존은 에디터 전용 블록으로 감싸고, 제작판에서도 켤 수 있게 한다.
- **왜(지금의 비용·위험)**: 에디터의 GetComponent는 없는 컴포넌트에 '가짜 null' 객체를 돌려주므로 `??`가 다음 단계로 넘어가지 않는다. 빌드에서는 진짜 null이라 넘어간다. 그래서 피해 갈래·회피·증강, 투사체 대상 해석, BossCombat 중복 판정 키가 에디터와 배포판에서 다르게 계산될 수 있다. 결국 에디터 플레이 테스트가 배포 동작을 보장하지 못한다. CombatCodeWarmup은 `#if ENABLE_MONO && !UNITY_EDITOR` 안에만 있다. 그래서 타입 이름을 바꾸거나 지우면 배포 빌드의 컴파일만 깨진다.
- **어떻게**:
  1. `?? GetComponentInChildren/InParent` 체인을 `GetComponentInChildren<T>(true)` 또는 TryGetComponent로 바꾼다. GetComponentInChildren<T>(true)는 자기 자신부터 검사하고 진짜 null을 돌려준다. 21곳 목록은 A-018·A-206의 근거에 있다.
  2. MinionSkillCaster 등에서 UnityEngine.Object에 쓴 `?.`를 `!= null` 검사로 바꾼다.
  3. CombatCodeWarmup의 Types 배열과 클래스를 #if 밖으로 빼고, Prepare 본문만 조건부로 남긴다.
  4. AllyRangeDisplay는 상태를 정적 bool로 두고, EditorPrefs 읽기·쓰기만 `#if UNITY_EDITOR`로 감싼다. 제작판 토글은 F7 튜닝 오버레이(WorkshopTuning)에 한 줄 단다.
- **효과**: 에디터와 배포판에서 같은 피해·대상 해석 결과가 나온다(medium 4건 A-016·A-018·A-025·A-039와 low 4건). 타입을 바꾸면 에디터 컴파일에서 바로 드러나므로, 배포 빌드만 깨지는 위험이 사라진다. 제작판에서도 아군 범위 표시를 켤 수 있다.
- **선행·주의**: 선행 테마는 없다. 치환은 기계적이지만 여러 파일에 걸쳐 있다. T07·T15·T20과 같은 줄을 만지므로 이 테마를 그보다 먼저 한다.
- **검증**: 오프라인 컴파일(dotnet build Assembly-CSharp-Editor.csproj), -Suite Combat, -Suite CombatPolish. CombatCodeWarmup은 독립 Windows 플레이어를 빌드하는 -Suite RenderBudget으로 빌드 컴파일을 확인한다. AllyRangeDisplay 토글은 -Suite Workshop으로 확인한다.

#### A-016 · medium · 확인됨(confirmed) — `GetComponent<T>() ?? …` 체인이 에디터에서는 다음 단계로 넘어가지 않아 에디터와 빌드의 피해 갈래·회피·증강 결과가 달라짐

- **위치**: `Assets/Scripts/Entities/CharacterHealth.cs:107` (+관련: `Assets/Scripts/Systems/Growth/ActiveAugment.cs`, `Assets/Scripts/Combat/BaseHitBox.cs`, `Assets/Scripts/SOData/Define/Skill/SkillCombatUtil.cs`, `Assets/Scripts/Combat/Projectile.cs`, `Assets/Scripts/UI/State/HudMotionElement.cs`)
- **분류**: bug (출처 스윕: `sweep-perf:sweep,player-combat:design`)
- **문제(왜)**: Unity 에디터의 GetComponent<T>()는 컴포넌트가 없을 때 MissingComponentException용 fake-null 객체를 돌려준다. TryGetComponent 문서가 '에디터에서 할당하지 않음'을 따로 강조하는 이유다. `??`는 Unity의 == 재정의를 타지 않으므로 이 fake-null에서 체인이 멈춘다.  공격자가 적 루트이면 에디터에서는 다음이 깨진다. 1. ResolveCategoryFromAttacker(L88)가 엘리트·보스의 공격을 EnemyMinion으로 분류한다. 2. L155의 명중/회피 판정이 건너뛰어져 플레이어 회피가 동작하지 않는다. 3. ResolveAttackerStat(L348)가 적의 치명·증폭 스탯을 찾지 못한다. 4. ActiveAugment.cs:138에서 증강 페널티(적 체력/공격력 +%)가 아예 적용되지 않는다.  빌드에서는 GetComponent가 진짜 null을 돌려주므로 위 동작이 모두 정상이다. 결과적으로 플레이 모드 검증(-Suite 포함)과 배포판의 밸런스가 서로 다르다.
- **근거**: CharacterHealth: - L106-109 `attacker.GetComponent<CharacterStatus>() ?? attacker.GetComponentInParent<CharacterStatus>() ?? attacker.GetComponentInChildren<CharacterStatus>(true);` - L113-116 ResolveStat도 같은 형태다. - L101-103 주석: "적 프리팹은 스탯 3종을 루트가 아니라 자식 'CharacterStatStuff' 에 달고 있는데 공격자로 넘어오는 건 루트라서"  ActiveAugment: - ActiveAugment.cs:138 `var stat = unit.GetComponent<CharacterStat>() ?? unit.Get…`
- **검증 메모**: CharacterHealth.cs:106-109, 113-116과 ActiveAugment.cs:138의 코드는 인용과 같다. 프리팹을 파싱해 확인한 결과 Enemy.prefab(적 변형들의 바탕)과 Player Melee.prefab 모두 CharacterStatus, CharacterStat, CharacterHealth를 루트가 아니라 자식 'CharacterStatStuff'에 달고 있다. BaseEntity.StartTelegraph L514는 attacker=this.gameObject(루트)를 넘기고, category를…
- **고치는 법**: 가장 작은 수정은 GetComponent 단계를 빼는 것이다. GetComponentInChildren<T>(true)는 자기 자신부터 보고 진짜 null을 돌려준다. 예: `attacker.GetComponentInChildren<CharacterStatus>(true) ?? attacker.GetComponentInParent<CharacterStatus>()`. ActiveAugment는 `unit.GetComponentInChildren<CharacterStat>()` 하나로 충분하다. `?? AddComponent` 형태는 `TryGetComponent(out var x) ? x : AddComponent<T>()`로 바꾼다. 저장소 전체를 대상으로 `GetComponent<\w+>\(\)\s*\?\?`를 grep해 한 번에 정리한다.
- **효과**: 에디터와 빌드에서 회피, 적 치명, 증강 페널티, HUD 모션 부착이 같게 동작해, 플레이 모드 검증 결과를 배포판 동작으로 믿을 수 있게 된다.
- **작업량**: S
- **함께 보고됨**:
  - **A-018** · medium · 확인됨(confirmed) — `GetComponent<T>() ?? 폴백` 21곳은 에디터에서 폴백이 실행되지 않는다(가짜 null 때문에 에디터와 빌드 동작이 갈림). 위치 `Assets/Scripts/Combat/Projectile.cs:56`. 더한 관점: 에디터에서 GetComponent는 컴포넌트가 없으면 MissingComponentException 안내용 '가짜 null' 객체를 돌려준다(TryGetComponent 문서가 말하는 '에디터 할당'이 이것이다). C#의 `??`는 Unity의 == 오버로드를 쓰지 않으므로, 에디터에서는 오른쪽 폴백(AddComponent·GetComponentInParent)이 실행되지 않고 빌드에서만 실행된다. 이 프로젝트의 검증은 주로 에디터 플레이 모드라서, 폴백 경로는 검증되지 않은 채 빌드에서만 동작이 달라진다. 예를 들어 적 화살의 비행 그림자가 에디터에는 없고 빌드에는 생긴다. 툴팁 트리거가 없는 프리팹은 에디터에서 SetData가 MissingComponentException을 낸다. 자식 오브젝트가 공격자이면 IsEnemyAttacker가 에디터에서 레이어 판정으로 떨어진다. 프로젝트는 파괴된 객체의 가짜 null은 이미 알고 있지만(RoomWorkshopWindow.cs:362, ProjectParameters.cs:282) GetComponent 쪽은 놓쳤다.
  - **A-025** · medium · 확인됨(confirmed) — DealLaneOnce의 중복 판정 키가 ?? 가짜 null 때문에 에디터와 빌드에서 다르게 계산될 수 있음. 위치 `Assets/Scripts/Combat/Boss/BossCombat.cs:96`. 더한 관점: 에디터에서 GetComponent가 못 찾으면 C# null이 아닌 가짜 null 객체를 돌려주므로 `??`가 다음 탐색으로 넘어가지 않는다. 그 결과 L45 `entity != null`이 false가 되어 콜라이더 자신의 transform이 키가 된다. 빌드에서는 부모 엔티티가 키가 된다. 플레이어 루트가 아닌 자식 콜라이더가 둘 이상이면 에디터에서만 같은 대상이 두 번 맞는 등 에디터 검증 결과가 빌드와 달라진다.
  - **A-206** · low · 개연(plausible) — GetComponent<T>() ?? 체인이 Unity null 의미와 어긋나는 패턴(21곳), 내장 타입에서는 에디터와 빌드 결과가 다를 수 있음. 위치 `Assets/Scripts/Combat/BaseHitBox.cs:534`. 더한 관점: `??`는 Unity의 == 재정의를 우회한다. 스크립트 타입은 DoorController 경로가 에디터에서 동작하므로 실제 null이 돌아온다고 판단했다. 반면 Collider2D 같은 내장 컴포넌트는 에디터에서 MissingComponentException을 싣는 가짜 null을 돌려줄 수 있다(제작도구 이관 계획 문서 441행의 MapColliderCheck 기록). 그러면 534행의 GetComponentInParent 대체가 에디터에서는 실행되지 않는다. RepeatContactDamage(146행)처럼 receiver가 충돌체 없는 자식일 때 타격 이펙트가 콜라이더 중심이 아니라 pivot에 뜬다. 지금은 시각 차이에 그치지만, 같은 패턴으로 내장 타입을 `??` 뒤에서 바로 쓰면 에디터에서만 예외가 난다.

#### A-039 · medium · 확인됨(confirmed) — CombatCodeWarmup은 Mono 플레이어 빌드에서만 컴파일되어 타입 이름 변경·삭제가 배포 빌드만 깨뜨림

- **위치**: `Assets/Scripts/Combat/CombatCodeWarmup.cs:1` (+관련: `Assets/Scripts/Managers/GameManager.cs`)
- **분류**: build-boundary (출처 스윕: `player-combat:design`)
- **문제(왜)**: 에디터와 오프라인 검사(dotnet build Assembly-CSharp-Editor.csproj, UNITY_EDITOR 정의)는 이 파일을 아예 컴파일하지 않는다. 지금 하려는 전체 리팩토링에서 목록의 클래스 하나(예: GroundRewardLabel, PlayerFeedback)를 지우거나 이름을 바꾸면 에디터는 통과하고 Windows 빌드에서만 컴파일 에러가 난다(critical 경로).
- **근거**: 1줄 `#if ENABLE_MONO && !UNITY_EDITOR`, 11-24줄 `typeof(BaseHitBox), … typeof(RewardProcessor), typeof(GroundRewardLabel), … typeof(EquipmentInventoryManager)` 33개 하드코딩. 호출부 GameManager.cs:307-309도 같은 #if. Standalone scriptingBackend 미지정 → Mono.
- **검증 메모**: CombatCodeWarmup.cs 1줄 `#if ENABLE_MONO && !UNITY_EDITOR`, 타입 34개 하드코딩, GameManager.cs:307-309 호출부도 같은 #if임을 확인했다. ProjectSettings의 scriptingBackend에는 Android: 1만 있어 Standalone은 Mono다. Assembly-CSharp.csproj의 DefineConstants에 UNITY_EDITOR가 있어 오프라인 dotnet build에서 이 파일은 컴파일되지 않는다. 지금은 목록의 34개 타입이 모두 존…
- **고치는 법**: Types 배열과 클래스를 #if 밖으로 빼서 에디터에서도 컴파일되게 하고, Prepare 본문(JIT 강제)만 `#if ENABLE_MONO && !UNITY_EDITOR`로 감싼다. GameManager 호출은 #if 없이 둔다(에디터에선 즉시 yield break).
- **효과**: 타입 삭제·이름 변경이 에디터/오프라인 컴파일에서 즉시 잡힘(빌드 전용 컴파일 실패 경로 0)
- **작업량**: S

#### A-182 · low · 개연(plausible) — UnityEngine.Object에 `?.`를 써서 파괴되었거나 없는 컴포넌트를 통과시키는 잠재 예외 지점

- **위치**: `Assets/Scripts/Entities/Minion/MinionSkillCaster.cs:320` (+관련: `Assets/Scripts/Entities/BaseEntity.cs`, `Assets/Scripts/Entities/CharacterStatus.cs`, `Assets/Scripts/Effect/VisualSquashStretch.cs`)
- **분류**: bug (출처 스윕: `entities-minion:runtime`)
- **문제(왜)**: 에디터에서 GetComponent는 fake-null을 돌려주므로 VisualSquashStretch가 없는 새 소환수 외형이나 적 프리팹이 추가되면 `?.`가 그대로 호출되어 MissingComponentException이 난다. PlaySequenced와 PlayDashSequence가 중간에 끊기면 판정창이 열리지 않아 피해가 0이 되고 시전체는 기본 3초 동안 남는다. 지금은 외형 7종과 Enemy.prefab 모두에 컴포넌트가 있어 실제로 터지지는 않는 잠재 위험이다. 같은 이유로 :180-184 '애니메이터 없음' 분기는 SetLifetime을 다시 잡지 않아 필드 소환수가 3초 동안 숨는다.
- **근거**: :320 `vfx.GetComponent<VisualSquashStretch>()?.PlayDash();`, :168-174 `var squash = vfx.GetComponent<VisualSquashStretch>(); squash?.Play("Appear"); ... squash?.PlayAttack();`, BaseEntity.cs:39 `_visualSquash?.PlayAttack()`(GetComponent 결과를 캐시), CharacterStatus.cs:363/444/530 `debuffTerminal?.`. VisualSquashStretch.Play(:140)는 첫 줄에서 `isActiveAndEnabled`(네이티브 호출)를 읽는다.
- **검증 메모**: 320과 168-174의 `?.`는 실제로 있다. 에디터에서 GetComponent는 없는 컴포넌트에 대해 fake-null을 돌려주므로 `?.`를 통과하고, Play(140)의 isActiveAndEnabled에서 MissingComponentException이 날 수 있다. BaseEntity:39의 _visualSquash는 194에서 GetComponent로 캐시한 값이라 같은 위험이 있다. debuffTerminal(87)은 SerializeField라 비어 있으면 에디터에서 fake-null이 된다. 다만 현재 외형과 적…
- **고치는 법**: TryGetComponent 또는 `if (squash != null)`로 바꾼다. SetLifetime 누락은 [6]에서 고친다.
- **효과**: 새 외형이나 적 프리팹을 추가할 때 에디터에서만 생기는 예외와 0 피해 위험이 사라진다.
- **작업량**: S

#### A-201 · low · 개연(plausible) — AllyRangeDisplay가 EditorPrefs에만 묶여 제작판에서 아군 범위 표시를 켤 수 없음

- **위치**: `Assets/Scripts/Combat/AllyRangeDisplay.cs:29`
- **분류**: build-boundary (출처 스윕: `sweep-build:sweep`)
- **문제(왜)**: 제작용 Windows 빌드(LEVEL_WORKSHOP)에서는 항상 false라, 기획자가 소환수 공격 범위를 조절할 때 에디터에서 보던 범위 표시를 볼 수 없다.
- **근거**: AllyRangeDisplay.cs:29-33 `#if UNITY_EDITOR if (_visible == null) _visible = UnityEditor.EditorPrefs.GetBool(PrefKey, false); return _visible.Value; #else return false; #endif`
- **검증 메모**: AllyRangeDisplay.cs:29-35의 getter·setter가 #if UNITY_EDITOR 안에 있고, 토글은 Assets/Editor/Combat/AllyRangeDisplayMenu.cs에만 있다. 그래서 제작판에서는 항상 false다. 다만 버그는 아니고 제작판에 기능이 없다는 이야기다. 제작판이 이 표시를 필요로 한다는 근거는 찾지 못했다.
- **고치는 법**: 정적 bool 하나로 상태를 두고, EditorPrefs 읽기·쓰기만 #if UNITY_EDITOR로 감싼다. 제작판 토글은 F7 튜닝 오버레이에 스위치 한 줄로 단다. PlayerPrefs는 필요 없다.
- **효과**: 제작판에서도 범위 튜닝을 눈으로 확인할 수 있다.
- **작업량**: S

<a id="t06"></a>
### T06. 상태이상과 반응 규칙의 일관성

- **우선순위** 6 · **최고 심각도** medium · **작업량** M · **포함** 대표 7건 + 함께 보고됨 1건 = 8건 (high 0 · medium 2 · low 6 / 확인됨 4 · 개연 4)
- **무엇을 바꾸나**: 소환수 자동 공격에 동작 번호를 붙이고, 상태이상을 다시 걸 때는 더 긴 남은 시간을 유지한다. 진입 일격은 무적인 적을 고르지 않게 하고, 0스택 반응형은 터짐으로 치지 않는다. 터짐 처리 순서와 '나가는 대시 → 진입 일격' 순서는 코드로 보장한다. TriggersBleed는 실제 역할에 맞는 이름으로 바꾼다.
- **왜(지금의 비용·위험)**: AGENTS.md의 반응 규칙(2026-12-04)은 '동작마다 스택'이다. 그런데 소환수 자동 공격의 DamageInfo에는 statusActionId가 없다. 그래서 자동 공격에 반응형을 넣으면 틱·추가타마다 스택이 쌓인다(현재 데이터에서는 잠재). 상태이상을 다시 걸면 남은 시간이 더 짧은 값으로 덮어써진다. 0스택 인스턴스도 '터짐' 글자와 ReactionBurst를 낸다. 그래서 장비 '반응 추격'이 효과 없는 사건에도 발동한다. 진입 일격 지연(0.25초)과 연계 이동 시간은 서로 독립된 조절값이다. 한쪽만 바꾸면 마지막 장전 전에 터진다.
- **어떻게**:
  1. MeleeCombatController.cs:222 뒤에 `info.statusActionId = DamageInfo.NewStatusAction();`를 넣는다.
  2. CharacterStatus.ApplyStatus의 재적용을 `inst.EndTime = Mathf.Max(inst.EndTime, Time.time + duration)`로 바꾼다.
  3. FindEntryStrikeTarget에서 `health.IsDead || health.Invincible`인 대상을 거른다.
  4. TriggerReaction에서 0스택은 이벤트 없이 지운다. CanBurst는 `GetStacks(type) > 0`으로 판정한다.
  5. 터짐 순서(예: 취약 → 출혈)를 정하고, 진입 일격 시점의 power를 DamageInfo에 싣는다.
  6. 진입 일격 지연에 `Mathf.Max(entryStrikeDelay, linkMoveDuration + 0.05f)` 하한을 둔다.
  7. DamageRules.TriggersBleed를 BreaksFreeze로 개명하고 주석 세 곳을 고친다.
- **효과**: 반응형 규칙이 모든 깔기 경로에서 같은 '동작당 스택'으로 동작한다(A-010·A-158). 재적용·0스택·순서·무적 대상 문제 5건이 사라진다. 장비·아이템이 읽는 ReactionBurst는 실제 효과가 있을 때만 나오므로 공통 이벤트 계약이 지켜진다.
- **선행·주의**: StatusBalanceSO의 수치(상한·스택)는 바꾸지 않는다. 5단계의 순서는 기획 확인이 필요하다. T07의 빙결 파쇄 조건(A-036)과 같은 TriggersBleed를 만지므로, 같은 커밋이나 T07 바로 다음에 한다.
- **검증**: -Suite Combat(반응·교대 진입 일격), -Suite Workshop(WorkshopStatusCheck, 제작실 게임 콘텐츠 > 상태이상). 피해 숫자 문구가 바뀌면 -Suite Typography도 돌린다. 직접 확인할 것: 시험 도구막대로 출혈·취약을 0스택과 최대 스택으로 건 뒤 Space로 교대한다.

#### A-010 · medium · 확인됨(confirmed) — 소환수 자동 공격에 동작 번호(statusActionId)가 없어 반응형 상태이상을 넣으면 틱·추가타마다 스택이 쌓인다

- **위치**: `Assets/Scripts/Player/MeleeCombatController.cs:222` (+관련: `Assets/Scripts/Entities/CharacterStatus.cs`, `Assets/Scripts/World/Workshop/Window/Content/RoomWorkshopWindow.Minions.Detail.cs`, `Assets/Scripts/SOData/Define/MainMinionDataSO.cs`)
- **분류**: bug (출처 스윕: `gap1-2-reaction-crossplay:gap`)
- **문제(왜)**: 지금 에셋 7종의 finisher onHitStatus는 모두 6(없음)이라 아직은 드러나지 않는다. 설계안(A안)대로 전사 자동 공격에 출혈을 넣으면 hitCount 2와 마리오네트 추가타 때문에 한 번 휘두르기가 2~4스택을 쌓는다. 자동 공격은 2초마다 계속 나오므로 상한에 금방 닿는다. 같은 데이터를 다른 경로에 넣었을 때와 규칙이 달라져, 기획자는 원인을 찾기 어렵다.
- **근거**: MeleeCombatController.cs:222-223 `var info = new DamageInfo(..., category: DamageCategory.BasicAttack, applyStatus: fin.onHitStatus == StatusType.None ? (StatusType?)null : fin.onHitStatus); info.minionSource = caster;`에는 `info.statusActionId` 대입이 없어 0이 남는다. CharacterStatus.cs:343은 `actionId == 0`이면 호출마다 스택을 쌓는다. 같은 판정이 한 번 휘두르기 안에서 여러 번 맞는다. 239-244줄 `box.damageTickRate = window / fin.hitCount`(h…
- **검증 메모**: MeleeCombatController.cs:222-223의 인용 코드가 그대로 있고, 그 뒤 252줄 box.Init(info, ...)까지 statusActionId를 대입하는 곳이 없다. DamageInfo 생성자(DamageData.cs:153)는 statusActionId를 0으로 둔다. CharacterHealth.cs:313은 info.statusActionId를 그대로 넘긴다. CharacterStatus.cs:343은 `actionId == 0 || inst.LastActionId != actionId`일 때 스택을…
- **고치는 법**: 222줄 뒤에 `info.statusActionId = DamageInfo.NewStatusAction();`를 한 줄 넣는다. 다른 경로와 같이 휘두르기 1회 = 동작 1회다.
- **효과**: 모든 소환수 타격 경로가 같은 스택 규칙을 따른다. 데이터만 바꿔도 스택 폭주가 생기는 잠재 버그가 사라진다.
- **작업량**: S
- **함께 보고됨**:
  - **A-158** · low · 확인됨(confirmed) — 소환수 자동 공격 DamageInfo에 statusActionId가 없어 반응형 상태이상이 타격마다 쌓인다(잠재). 위치 `Assets/Scripts/Player/MeleeCombatController.cs:222`. 더한 관점: 지금은 모든 소환수 finisher.onHitStatus가 None(6)이라 드러나지 않는다. 그러나 제작실에서 Warrior/Warlord(hitCount 2)처럼 여러 번 때리는 소환수에 출혈·취약을 지정하면, 자동 공격 한 번이 타수만큼 스택을 쌓아 '동작마다 스택' 규칙(AGENTS.md 반응 규칙)과 어긋난다.

#### A-042 · medium · 개연(plausible) — 상태이상을 다시 걸면 남은 시간이 더 짧은 값으로 덮어써진다

- **위치**: `Assets/Scripts/Entities/CharacterStatus.cs:340` (+관련: `Assets/Scripts/Systems/Growth/ItemReactionDriver.cs`)
- **분류**: bug (출처 스윕: `entities-minion:runtime`)
- **문제(왜)**: '전염' 아이템이 처치 시 가까운 적에게 짧은 지속시간으로 같은 상태이상을 옮기면, 그 적이 이미 갖고 있던 긴 출혈·빙결·기절이 짧아진다(아이템을 가진 쪽이 손해). 같은 방식으로 ApplyFixedStun(1.5초 등 자초한 그로기)을 받은 적에게 짧은 기절이 들어오면 그로기가 잘린다. 틱 피해는 '큰 값 유지'인데 지속은 '마지막 값'이라 규칙이 엇갈린다.
- **근거**: :340 `inst.EndTime = Time.time + duration; // 재적중 = 지속시간만 갱신`. 바로 위 :337의 출혈 틱 피해는 `Mathf.Max(inst.TickDamage, tick)`로 '약한 출처가 덮어쓰지 않게' 한다. ItemReactionDriver.cs:116은 `StatusRules.DefaultDuration(type) * ratio`(짧은 지속)로 주변 적에 다시 건다.
- **검증 메모**: CharacterStatus.cs:340의 `inst.EndTime = Time.time + duration;`과 337의 Mathf.Max(TickDamage)를 확인했다. 코드상으로는 덮어쓰기가 맞다. 실제로 짧아지는 경로는 두 가지다. (1) ItemReactionDriver.cs:115 전염은 DefaultDuration*ratio로 건다. DATA의 '전염' 아이템(8cf060e8…)은 durationRatio 0.5지만 availableAsReward False, autoJoin false라 일반 플레이에서 얻을 수 있는…
- **고치는 법**: `inst.EndTime = Mathf.Max(inst.EndTime, Time.time + duration);`로 바꾼다. 의도적으로 줄여야 하는 호출이 생기면 별도 파라미터(`overrideDuration`)로 구분한다.
- **효과**: 재적중으로 지속시간이 줄어드는 일이 사라진다(전염 아이템, 자초 그로기 위에 걸린 짧은 기절). 한 줄 수정이다.
- **작업량**: S

#### A-054 · low · 확인됨(confirmed) — DamageRules.TriggersBleed와 관련 주석이 퇴역한 '피격당 출혈' 규칙을 가리켜 실제 역할(빙결 파쇄 관문)을 숨긴다

- **위치**: `Assets/Scripts/Combat/DamageRules.cs:22` (+관련: `Assets/Scripts/Entities/CharacterHealth.cs`, `Assets/Scripts/Entities/CharacterStatus.cs`)
- **분류**: naming-docs (출처 스윕: `gap1-2-reaction-crossplay:gap`)
- **문제(왜)**: 12-04 반응 규칙에서 '출혈'은 진입 일격으로만 터지는 반응형이 됐다. 그런데 이름이 'TriggersBleed'라서, 출혈 터짐(DamageType.Burst)을 고치는 사람이 이 판정을 반응 터짐 관문으로 오해하기 쉽다. 그러면 Burst를 이 판정에 넣어 빙결 파쇄 재귀를 다시 열거나, 반대로 진입 일격 조건을 여기에 섞을 위험이 있다.
- **근거**: DamageRules.cs:21-22 `/// <summary>출혈의 추가 피해를 트리거하는가. ...</summary> public static bool TriggersBleed(DamageInfo info) => !IgnoresDefense(info);`. 유일한 호출부 CharacterHealth.cs:272-275의 주석 '상태이상 반응: 빙결 해제(+고정 피해), 출혈 추가 피해 ... 출혈의 +2 가 스스로를 트리거하는'과 CharacterStatus.cs:469-471은 [26/11]부터 출혈이 틱형이라 피격 반응에서 빠졌다고 적고 있다. 지금 이 판정이 막는 것은 OnDirectDamageTaken의 빙결 파쇄뿐이다.
- **검증 메모**: DamageRules.cs:21-22의 주석과 코드가 인용한 그대로 있다. 호출부는 git grep으로 찾은 CharacterHealth.cs:275 한 곳뿐이다(274줄 주석도 TriggersBleed를 가리킨다). 이 판정 블록이 부르는 것은 OnDirectDamageTaken뿐이다. CharacterStatus.cs:467-473 주석은 이 함수가 빙결 해제 지점이고 [26/11]부터 출혈이 빠졌다고 직접 적는다. 그런데도 '출혈의 +2가 스스로를 트리거'라는 옛 설명이 함께 남아 있다. 동작 결함은 없고 이름과 주석만 낡았다…
- **고치는 법**: 이름을 `BreaksFreeze`(또는 `ReactsToDirectHit`)로 바꾼다. 함께 고칠 주석은 DamageRules.cs:21, CharacterHealth.cs:272-274, CharacterStatus.cs:469-472 세 곳이다. 설명은 '직접 피해만 빙결을 깬다(상태이상·터짐 피해 제외)'로 맞춘다.
- **효과**: 전투 규칙 파일에서 잘못된 판정을 고를 위험이 줄어든다. 수정은 3줄이다.
- **작업량**: S

#### A-055 · low · 확인됨(confirmed) — 진입 일격 대상 선택이 무적(숨은·페이즈 전환 중) 적을 걸러내지 않아 교대가 통째로 허공에 나간다

- **위치**: `Assets/Scripts/Player/PlayerSkillController.cs:250` (+관련: `Assets/Scripts/Entities/Enemy/BoneMasterController.cs`, `Assets/Scripts/Entities/CharacterHealth.cs`)
- **분류**: bug (출처 스윕: `gap1-2-reaction-crossplay:gap`)
- **문제(왜)**: 본마스터가 출혈·취약을 지닌 채 은신하거나 페이즈 전환 연출에 들어간 때 Space를 누르면 FindEntryStrikeTarget이 이 보스를 최우선 대상(bestBurst)으로 고른다. 들어오는 소환수는 보이지 않는 보스 옆에 나타나고(194줄 AppearAtOnNextUnbench), 0.25초 뒤 일격은 무적에 막혀 피해·터짐·부여가 모두 없다. 교대 쿨타임만 소비된다. 같은 방의 다른 적을 칠 수 있었어도 기회를 잃는다.
- **근거**: PlayerSkillController.cs:250-258은 `foreach (var enemy in CharacterStatus.ActiveEnemies) { ... if (health != null && health.IsDead) continue; ... if (d < bestBurstD && CanBurst(enemy, incoming)) { ... bestBurst = enemy; } }`로 사망만 거른다. BoneMasterController.cs:667 SetHidden은 `Health.Invincible = hidden`으로 렌더러만 끄고 오브젝트를 활성으로 두어 ActiveEnemies에 남는다. 466줄의 페이즈2 전환도 `Health.Invincible = true`다. 숨은 동안에도 상태…
- **검증 메모**: 코드는 주장대로다. PlayerSkillController.cs:250-259는 IsDead만 거른다. BoneMasterController.cs:657-667의 SetHidden은 렌더러만 끄고 Health.Invincible을 켜며, 오브젝트가 활성이라 ActiveEnemies(CharacterStatus.cs:103-114 OnEnable/OnDisable)에 남는다. 466줄 페이즈2 전환도 Invincible=true이고, CharacterHealth.cs:148이 피해·반응·부여를 모두 막는다. 하지만 영향은 과장됐다. …
- **고치는 법**: FindEntryStrikeTarget(254줄)의 필터를 `if (health != null && (health.IsDead || health.Invincible)) continue;`로 바꾼다. CollectTargets(328줄)는 우클릭 스킬 조준 후보이기도 하므로 같은 필터를 넣을지 따로 판단한다.
- **효과**: 보스가 은신하거나 페이즈를 전환하는 동안 교대해도 들어오는 소환수가 보이지 않는 보스 옆에 나타나 빈 일격을 내지 않는다. 쿨타임은 지금처럼 소비된다(교대 자체는 정상이다).
- **작업량**: S

#### A-219 · low · 개연(plausible) — 한 번의 진입 일격 결과가 처리 순서에 좌우된다: 출혈 터짐이 같은 교대의 약점 노출을 못 받고, 반응 추격 버프가 다음 대상의 터짐 공격력에 끼어든다

- **위치**: `Assets/Scripts/Entities/CharacterStatus.cs:398` (+관련: `Assets/Scripts/Core/CommandData.cs`, `Assets/Scripts/Systems/Growth/EquipmentInventoryManager.cs`, `Assets/Scripts/Entities/CharacterHealth.cs`)
- **분류**: bug (출처 스윕: `gap1-2-reaction-crossplay:gap`)
- **문제(왜)**: 상태이상이 반응형이 아닌 소환수(DashDoll=기절, IceMage=빙결)가 들어오면 출혈과 취약이 함께 터진다. 이때 출혈 터짐은 바로 다음에 생기는 약점 노출(최대 +40%)을 받지 못한다. 배열 순서가 사실상 밸런스 규칙인데 어디에도 적혀 있지 않다. 진입 일격이 반경 2.5 안 여러 적을 맞힐 때는 첫 적의 터짐이 켠 반응 추격 버프 때문에 나머지 적의 출혈 터짐 피해와 새 출혈 틱 피해가 커진다. OnTriggerStay2D 처리 순서에 따라 같은 일격의 결과가 달라진다.
- **근거**: CharacterStatus.cs:398 `foreach (var type in StatusRules.ReactiveTypes)`이고 CommandData.cs:147의 배열 순서는 `{ StatusType.Bleed, StatusType.Vulnerable }`로 고정이다. 출혈 터짐 피해(423줄)가 취약 터짐의 약점 노출 부여(427줄)보다 먼저 계산된다. 408줄 `ReactionBurst?.Invoke`는 즉시 EquipmentInventoryManager.cs:286 → FireEventBuffs로 이어져 플레이어 공격력을 +3 한다. 이 공격력은 CharacterHealth.cs:300 `reactionPower = attackStat.ATK * ...`와 310줄 출혈 틱 power로 타격마다…
- **검증 메모**: CharacterStatus.cs:398-408에서 배열 순서대로 출혈 터짐 피해(Burst→GetDamage)가 먼저 나간다. 취약의 Exposed 부여(427줄)는 그 뒤라서, 같은 일격의 출혈 터짐은 노출 보너스를 받지 못한다. 코드상 사실이다. 다만 TriggerReaction 요약에 이 순서가 '터짐 처리 순서'로 적혀 있어(CommandData.cs:146) 의도된 설계일 수도 있다. ReactionBurst → EquipmentInventoryManager.OnReactionBurst → FireEventBuffs(+3…
- **고치는 법**: (1) 터짐 순서를 의도대로 정한다. 취약을 먼저 터뜨려 노출을 적용한 뒤 출혈을 터뜨리거나, 그 반대라면 StatusBalance 안내와 제작실 상태이상 화면 미리보기에 적는다. (2) 진입 일격 시전 순간의 power를 DamageInfo에 실어(예: `info.reactionPower`) CharacterHealth가 타격 시점에 ATK를 다시 읽지 않게 한다. 또는 ReactionBurst 처리를 일격 판정이 끝난 뒤로 모아 한 번만 실행한다.
- **효과**: 같은 상황이면 같은 피해가 나오고(재현성 확보), 터짐 순서가 문서화된 밸런스 값이 된다.
- **작업량**: S

#### A-220 · low · 개연(plausible) — 스택 0인 반응형 상태이상도 '터짐'으로 처리되어 글자·연출과 장비 이벤트(ReactionBurst)가 효과 없이 발동한다

- **위치**: `Assets/Scripts/Entities/CharacterStatus.cs:401` (+관련: `Assets/Scripts/Core/CommandData.cs`, `Assets/Scripts/SOData/Define/StatusBalanceSO.cs`, `Assets/Scripts/Entities/CharacterHealth.cs`, `Assets/Scripts/Systems/Growth/EquipmentInventoryManager.cs`, `Assets/Scripts/Player/PlayerSkillController.cs`)
- **분류**: data-contract (출처 스윕: `gap1-2-reaction-crossplay:gap`)
- **문제(왜)**: 기획자가 '동작은 상태이상만 걸고 스택은 우클릭만 쌓게' 하려고 동작 1회 스택을 0으로 두는 경우다. 그러면 진입 일격 때 '출혈 터짐'·'약점 노출' 글자와 최대 스택 연출이 뜨는데 피해와 노출은 없다. 장비 '반응 추격'(EquipmentInventoryManager.cs:286)은 공격력 +3을 4초 동안 받는다. CanBurst도 HasStatus만 보므로 0스택 적을 최우선 진입 대상으로 고른다. 결과적으로 'ReactionBurst만 조건으로 읽는다'는 장비·아이템 계약이 효과 없는 사건에도 발동한다.
- **근거**: CommandData.cs:152 `REACTIVE_STACKS_PER_ACTION => Mathf.Max(0, ...)`와 StatusBalanceSO.cs:72-75 `[Min(0)] reactiveStacksPerAction`·`reactiveStacksPerSkill`은 0을 허용하고, 제작실도 [Min]을 따라 0을 받는다(ProjectParameters.cs:212). 0이면 CharacterHealth.cs:312-313이 `ApplyStatus(st, ..., 0, ...)`를 불러 인스턴스는 만들지만 Stacks는 0이다(346줄). TriggerReaction(CharacterStatus.cs:400-408)은 `!_statuses.TryGetValue(type, out var inst)`…
- **검증 메모**: TriggerReaction(CharacterStatus.cs:396-408)은 인스턴스가 있는지만 보고, 스택 0이어도 bursts++, 글자, StackMax 연출, ReactionBurst 이벤트를 모두 낸다. Burst는 0스택이면 피해·노출을 건너뛴다(422·427줄). 코드는 주장과 같다. 하지만 현재 데이터(Assets/Resources/Settings/StatusBalance.asset:38-39)는 reactiveStacksPerAction=1, reactiveStacksPerSkill=2다. 0스택 인스턴스는 기획…
- **고치는 법**: TriggerReaction에서 `int stacks = inst.Stacks; RemoveStatus(type); if (stacks <= 0) continue;`로 0스택은 조용히 지우고 이벤트를 내지 않는다. CanBurst/CanBurstFull의 HasStatus도 `GetStacks(type) > 0`으로 맞춘다.
- **효과**: 표시·연출·장비 이벤트가 실제 효과가 있을 때만 나온다. 0 설정값이 '스택 없음'이라는 하나의 의미를 갖는다.
- **작업량**: S

#### A-221 · low · 개연(plausible) — '나가는 대시가 먼저 맞고 진입 일격이 나중' 순서를 고정 지연값 하나로만 보장해서, 조절값이나 스킬 대체 경로에서 순서가 뒤집힌다

- **위치**: `Assets/Scripts/Player/PlayerSkillController.cs:209` (+관련: `Assets/Scripts/Entities/Minion/SummonFieldAgent.cs`, `Assets/Scripts/World/Workshop/Runtime/ProjectPlayerTuning.cs`)
- **분류**: timing (출처 스윕: `gap1-2-reaction-crossplay:gap`)
- **문제(왜)**: 지연을 0으로 두면 코루틴이 같은 프레임에 일격을 만들어, 0.08초 뒤에 나가는 대시보다 먼저 맞는다. 그러면 대시가 쌓은 마지막 스택은 이번 교대에서 터지지 않고 남는다. 대시 없는 소환수의 스킬 대체 경로는 판정창이 0.25초보다 늦어 기본값에서도 순서가 뒤집힌다. 지연과 연계 이동 시간이 서로 독립된 조절값이라 기획자가 한쪽만 바꿔도 규칙이 조용히 깨진다.
- **근거**: PlayerSkillController.cs:20-21 `[Min(0f), Tooltip("... 나가는 소환수의 대쉬 공격(마지막 장전)이 먼저 맞도록 둔다.")] private float entryStrikeDelay = 0.25f;`, 209줄 `if (entryStrikeDelay > 0f) yield return new WaitForSeconds(entryStrikeDelay);`. 나가는 대시는 RunSummonLink(306줄) → SummonFieldAgent.ActionRoutine에서 LinkMoveDuration(590줄)만큼 이동한 뒤 나가고, 앞선 연계가 있으면 `WaitWhile(() => _moving)`으로 더 늦어진다. 대시가 없는 소환수는 302줄 `CastActiveSkil…`
- **검증 메모**: PlayerSkillController.cs:20-21(entryStrikeDelay 0.25)과 209줄의 `if (entryStrikeDelay > 0f) yield return ...`은 인용 그대로다. 지연이 0이면 StartCoroutine 안에서 동기로 CastSummonEntryStrike가 나간다. 나가는 대시는 SummonFieldAgent.ActionRoutine(577-602)에서 linkMoveDuration(프리팹 0.08)만큼 이동한 뒤에 나가므로 순서가 뒤집힌다. 제작실 범위는 0~2다(ProjectPla…
- **고치는 법**: 가장 작은 수정은 하한을 코드에 두는 것이다: `float d = Mathf.Max(entryStrikeDelay, linkMoveDuration + 0.05f);`. 툴팁에도 하한을 적는다. 사건 기반으로 잇는 것은 스킬 대체 경로가 실제로 늦게 맞는 것이 확인될 때 한다.
- **효과**: 조절값과 소환수 구성에 상관없이 '마지막 장전 → 터짐' 순서가 보장된다.
- **작업량**: M

<a id="t07"></a>
### T07. CharacterHealth의 피해·회복·사망 처리 버그

- **우선순위** 7 · **최고 심각도** medium · **작업량** S · **포함** 대표 6건 + 함께 보고됨 1건 = 7건 (high 0 · medium 3 · low 4 / 확인됨 2 · 개연 5)
- **무엇을 바꾸나**: Heal은 실제로 회복했을 때만 글자·섬광·소리를 낸다. 이 타격으로 죽은 빙결 대상은 파쇄 자해로 처리하지 않는다. 사망 이벤트 구독자가 예외를 내도 Die가 호출되게 하고, OnBeforeDeath는 모든 구독자를 확인한다. 보호막은 방어 적용 뒤의 피해를 흡수한다. 저장 검증은 HP 0인 체크포인트를 거부한다.
- **왜(지금의 비용·위험)**: 체력이 가득해도 '+N' 회복 글자와 회복음이 나와 피드백이 거짓이 된다. 빙결된 적에게 막타를 넣으면 사망이 '빙결 파쇄 자해 피해'로 기록된다. 그러면 공격자와 방향이 사라져 처치 기반 효과가 엉뚱한 출처를 본다. OnEntityDied 구독자 하나가 예외를 내면 Die()가 호출되지 않는다. 그러면 0 HP 적이 영구히 남아 방이 클리어되지 않는다. OnBeforeDeath는 멀티캐스트 Func<bool>이라 구독자가 둘 이상이면 마지막 반환값만 쓴다. SetHP(0)으로 저장된 이어하기는 '죽었지만 게임오버가 아닌' 상태가 될 수 있다.
- **어떻게**:
  1. Heal: `restored = curHP - oldHP`가 0보다 클 때만 이벤트와 연출을 낸다. Debug.Log는 지운다.
  2. 빙결 파쇄 조건에 `curHP > 0f`를 더한다.
  3. 사망 이벤트 발행을 `try { … } finally { Die(info); }`로 감싼다.
  4. OnBeforeDeath는 GetInvocationList로 순회하고, 하나라도 true를 돌려주면 사망을 막는다.
  5. ApplyDefense를 먼저 계산한 뒤 보호막 → 체력 순서로 차감한다.
  6. SaveSystem.HasValidCheckpoint의 조건을 `data.playerHP > 0f`로 바꾼다.
- **효과**: medium 3건(A-035·A-036·A-050)과 low 4건(A-175·A-180·A-177·A-179)을 고친다. 특히 0 HP 적이 남아 방이 막히는 경로가 구조적으로 사라진다.
- **선행·주의**: T06의 7단계(TriggersBleed 개명)와 같은 줄(CharacterHealth.cs:275)을 만진다. 5단계는 보호막 수치의 체감을 바꾸므로 기획 확인이 필요하다.
- **검증**: -Suite Combat, -Suite Save(6단계: 이전 v2 저장 데이터, 백업 복구, 이어하기), -Suite CombatPolish(적 피격·사망 연출). 회복 글자는 -Suite Typography로 확인한다.

#### A-035 · medium · 확인됨(confirmed) — Heal이 실제 회복량과 무관하게 회복 글자·초록 섬광·회복음을 냄(체력이 가득일 때도 '+N')

- **위치**: `Assets/Scripts/Entities/CharacterHealth.cs:373` (+관련: `Assets/Scripts/UI/Text/FloatingTextSpawner.cs`, `Assets/Scripts/Audio/EntitySoundSet.cs`, `Assets/Scripts/UI/State/PlayerStateUI.cs`, `Assets/Scripts/World/GroundItem.cs`)
- **분류**: bug (출처 스윕: `entities-minion:design,entities-minion:runtime`)
- **문제(왜)**: 체력이 가득한 상태에서 회복(GroundItem.cs:234 소환수 재활용 회복, ItemPouch.cs:277, BossCounterGauge.cs:87)을 받아도 '+20.0' 글자, 초록 섬광, 회복음이 나와 실제 회복된 것처럼 보인다. 일부만 회복될 때도 요청량이 표시된다. 회복 이벤트가 셋(OnHeal, TakeHealEvent, OnHealthRestored)이라 둘은 이 차이를 놓친다. 매 회복마다 Debug.Log도 나간다.
- **근거**: 363-375: `float oldHP = curHP; curHP = Mathf.Min(curHP + healAmount, _stat.MAXHP); if(curHP>oldHP) { PolishFeedback.Play(...); OnHealthRestored?.Invoke(curHP-oldHP); } Debug.Log(...); TakeHealEvent?.Invoke(healAmount); OnHeal?.Invoke();` — TakeHealEvent는 FloatingTextSpawner.ShowHealText('+{amount:F1}'), OnHeal은 CharacterVisualFeedback.PlayHealFlash와 EntitySoundSet.HandleHeal이 듣는다.
- **검증 메모**: CharacterHealth.cs:354-376이 인용과 일치한다. PolishFeedback과 OnHealthRestored(PlayerStateUI)만 curHP>oldHP일 때 나간다. TakeHealEvent(FloatingTextSpawner.ShowHealText, 요청량)와 OnHeal(CharacterVisualFeedback.PlayHealFlash, EntitySoundSet.HandleHeal)은 조건 없이 나간다. GroundItem.cs:233-234(소환수 재활용 회복)는 사망 여부만 검사하므로 체력이 가득…
- **고치는 법**: 이벤트를 합칠 필요는 없다. 가장 작은 수정은 `float restored = curHP - oldHP;`를 구하고 `TakeHealEvent?.Invoke(restored); OnHeal?.Invoke();`를 기존 `if (curHP > oldHP)` 블록 안으로 옮기는 것이다. Debug.Log는 지운다. 이벤트 3개를 하나로 합치는 일은 선택 사항이다.
- **효과**: 실제로 회복된 양만 글자·섬광·소리로 표시된다. 체력이 가득할 때는 아무것도 나오지 않는다. 약 3줄을 옮기면 된다.
- **작업량**: S

#### A-036 · medium · 확인됨(confirmed) — 빙결된 적에게 막타를 넣으면 사망이 '빙결 파쇄 자해 피해'로 기록되어 공격자·방향이 사라진다

- **위치**: `Assets/Scripts/Entities/CharacterHealth.cs:275` (+관련: `Assets/Scripts/Entities/CharacterStatus.cs`, `Assets/Scripts/Effect/PolishFeedback.cs`)
- **분류**: bug (출처 스윕: `entities-minion:runtime`)
- **문제(왜)**: 막타로 curHP가 0 이하가 되어도 isDead는 아직 false라서 빙결 파쇄가 실행된다. 파쇄 자해 피해가 안쪽 ApplyDamage에서 먼저 사망을 확정하므로 TriggerEntityDied·Die에 막타의 DamageInfo가 아니라 공격자 null, hitFrom null인 빙결 정보가 넘어간다. RoomFinalBlow.Killed와 보스 사망 연출(PolishFeedback.Killed:269, CameraManager.OnDeath)의 방향은 `point - Vector2.up`, 곧 항상 위쪽이 된다. 이미 죽은 대상에 '빙결' 팝업과 섬광도 한 번 더 뜬다. 바로 아래 블록들(:298, :304, :319)은 모두 `curHP > 0f`로 막는데 이 줄만 다르다.
- **근거**: :263 `curHP -= finalDamage;` 다음 :275 `if (_status != null && !isDead && DamageRules.TriggersBleed(info)) _status.OnDirectDamageTaken();`. isDead는 :329-338의 사망 처리에서야 true가 된다. CharacterStatus.cs:484 `DealSelfDamage(StatusRules.FREEZE_BREAK_DAMAGE, DamageType.Freeze, "빙결")`의 공격자는 null이다.
- **검증 메모**: 코드를 따라가 확인했다. :263에서 curHP를 깎고, :275는 `!isDead`만 검사한다. isDead는 Die(:381)에서야 true가 된다. 그래서 빙결된 적에게 막타가 들어가면 OnDirectDamageTaken(CharacterStatus.cs:475-485)이 실행되고, 빙결을 해제한 뒤 DealSelfDamage(:201-205, attacker=null, Debuff)를 부른다. 이 안쪽 ApplyDamage가 :329-338에서 TriggerEntityDied와 Die를 빙결 DamageInfo로 먼저 처리한…
- **고치는 법**: 조건을 `curHP > 0f && DamageRules.TriggersBleed(info)`로 바꾼다. 이 타격으로 죽은 대상은 파쇄하지 않는다.
- **효과**: 막타의 공격자와 방향이 최종 일격 연출, 보스 사망 연출, 카메라에 그대로 넘어간다. 사망 뒤 중복 팝업이 사라지고, 역병 운반자가 빙결도 퍼뜨린다. 한 줄 수정이다.
- **작업량**: S

#### A-050 · medium · 개연(plausible) — OnEntityDied 구독자 하나가 예외를 던지면 Die()가 호출되지 않아 0 HP 적이 영구히 남음

- **위치**: `Assets/Scripts/Entities/CharacterHealth.cs:337` (+관련: `Assets/Scripts/Combat/DamageEventBus.cs`, `Assets/Scripts/Systems/Growth/ItemReactionDriver.cs`)
- **분류**: error-handling (출처 스윕: `sweep-null:sweep`)
- **문제(왜)**: 구독자 하나가 예외를 던지면 같은 프레임의 남은 구독자와 Die(info)가 건너뛰어진다. curHP<=0인데 isDead=false이므로 다음 타격마다 같은 분기로 들어가 같은 구독자가 다시 던지고, 적은 죽지 않는다. 그러면 웨이브와 방 클리어가 성립하지 않아 문이 열리지 않는다(soft-lock). 지금 구독자들은 null 검사가 꼼꼼해 당장 던지는 곳은 확인하지 못했다. 하지만 아이템 효과(ItemReactionDriver)처럼 제작실에서 계속 늘어나는 구독자의 버그 하나가 진행 불가로 커지는 구조다.
- **근거**: CharacterHealth.cs:337 `DamageEventBus.TriggerEntityDied(this, info);` 다음 줄 338이 `Die(info);`다. DamageEventBus.cs:68 `OnEntityDied?.Invoke(target, info);`(53행 OnDamageReceived도 같음)는 다중 구독 델리게이트를 격리 없이 호출한다. 281행 `DamageEventBus.TriggerDamageReceived(this, info);`도 상태이상 부여와 사망 판정보다 앞에 있다. 현재 구독자는 CameraManager.OnDeath, ItemReactionDriver.OnDied와 OnDamageReceived 쪽 6곳이다.
- **검증 메모**: 코드는 인용대로다. CharacterHealth.cs:337 `DamageEventBus.TriggerEntityDied(this, info);` 다음 338행이 `Die(info);`이고, DamageEventBus.cs:68 `OnEntityDied?.Invoke`(53행 OnDamageReceived도 같음)는 구독자 사이를 격리하지 않는다. isDead는 Die() 안(381행)에서만 true가 되고, TakeDamage 148행 가드는 `isDead || invincible`만 본다. 그래서 구독자 하나가 던지면 다음 타격…
- **고치는 법**: 가장 작은 근본 수정은 CharacterHealth.cs:337-338을 `try { DamageEventBus.TriggerEntityDied(this, info); } finally { Die(info); }`로 바꾸는 것이다. 사망 확정이 구독자와 무관해진다. 281행 TriggerDamageReceived는 사망 판정 앞에 있으니 같은 이유로 try/finally로 감싸 사망 분기까지 진행을 보장하거나, DamageEventBus의 Trigger*에서만 GetInvocationList 격리를 한다. 둘을 모두 할 필요는 없다.
- **효과**: 구독자 예외가 피해·사망 파이프라인을 끊지 않는다. 예외 1건은 로그 1줄로 남고 방 클리어는 정상 진행된다.
- **작업량**: S

#### A-175 · low · 개연(plausible) — SetHP(0)이 사망 처리 없이 isDead만 켜고, 저장 검증은 playerHP 0을 유효로 받아 이어하기가 '죽었지만 게임오버 아님' 상태가 될 수 있음

- **위치**: `Assets/Scripts/Entities/CharacterHealth.cs:430` (+관련: `Assets/Scripts/Managers/GameManager.RunProgress.cs`, `Assets/Scripts/Systems/SaveLoad/SaveSystem.cs`)
- **분류**: bug (출처 스윕: `entities-minion:design,sweep-stateflags:sweep`)
- **문제(왜)**: 체력 0으로 기록된 세이브(사망 프레임과 층 저장이 겹치거나 손으로 고친 세이브)를 불러오면 플레이어가 isDead=true인데 GameManager.Gameover()는 불리지 않는다. 이후 ApplyDamage는 148줄에서 바로 빠지고 Die도 다시 불리지 않아 진행할 수 없다. SetHP 의미('체력 설정')와 isDead 부작용이 섞여 있다.
- **근거**: 427-432: `curHP = Mathf.Clamp(hp, 0f, ...); isDead = curHP <= 0f; UpdateHPBar?.Invoke();` — Die/OnDeath/Gameover를 거치지 않는다. GameManager.RunProgress.cs:29 `_runPlayerHealth.SetHP(_loadedSaveData.playerHP);`, SaveSystem.cs:140 `data.currentFloor > 0 && data.playerHP >= 0f && ...`.
- **검증 메모**: SetHP(CharacterHealth.cs:427-432)는 isDead만 켜고 Die를 부르지 않는다. HasValidCheckpoint(SaveSystem.cs:139-140)는 playerHP 0을 유효로 받는다. 여기까지는 코드와 맞다. 그러나 정상 플레이에서 HP 0 세이브를 만드는 경로를 찾지 못했다. 저장은 GoToNextFloor(GameManager.cs:428)와 DungeonTeleporter에서만 일어난다. 플레이어의 OnBeforeDeath 구독자가 없어서 CurHP<=0이면 바로 Die에서 Gameover…
- **고치는 법**: SaveSystem.HasValidCheckpoint를 `data.playerHP > 0f`로 바꾸는 한 줄이면 충분하다. SetHP의 의미 변경은 필요 없다(RefreshFinalStats는 이미 CurHP>0일 때만 부른다).
- **효과**: 체력 0 세이브는 이어하기 대상이 되지 않는다. 한 줄 수정이다.
- **작업량**: S
- **함께 보고됨**:
  - **A-180** · low · 개연(plausible) — SetHP(0)이 사망 파이프라인 없이 isDead만 켜서 '죽었지만 게임오버가 안 된' 상태를 만들 수 있다. 위치 `Assets/Scripts/Entities/CharacterHealth.cs:430`. 더한 관점: 세이브의 playerHP가 0이면(손상, 이전 버전, 사망 직전 저장) 불러올 때 isDead=true가 되지만 OnDeath, Die, Gameover는 호출되지 않는다. 그 뒤 ApplyDamage와 Heal은 isDead에서 바로 반환되어 플레이어가 무적 좀비가 되고 진행이 막힌다. 반대로 SetHP(>0)은 사망 연출 색 등을 되돌리지 않은 채 isDead=false로 '부활'시킨다.

#### A-177 · low · 개연(plausible) — 보호막이 방어력 적용 전 피해를 흡수해 방어 스탯이 보호막을 보호하지 못한다

- **위치**: `Assets/Scripts/Entities/CharacterHealth.cs:244` (+관련: `Assets/Scripts/Systems/Growth/ItemPouch.cs`)
- **분류**: bug (출처 스윕: `entities-minion:runtime`)
- **문제(왜)**: 주석은 보호막을 '임시 체력'이라고 설명하지만 실제로는 방어 전 원시 피해를 받는다. DEF 50%인 플레이어는 체력 피해 50인 공격에 보호막을 100 잃는다. ItemPouch.SetShield(:292)로 받는 아이템 보호막이 방어 아이템과 함께일 때 체감보다 빨리 깨진다.
- **근거**: :242-245 `if (_status != null && _status.TotalShield > 0) { float absorbed = _status.ConsumeShield(remainingDamage); remainingDamage -= absorbed; ...}` 다음에야 :254 `DamageRules.ApplyDefense(remainingDamage, info, _stat.DEF)`가 온다.
- **검증 메모**: CharacterHealth.cs:242-249에서 보호막을 먼저 깎고 :254에서 ApplyDefense를 적용하는 순서를 확인했다. :239-241 주석은 'Fixed도 쉴드는 막는다, Fixed가 무시하는 건 방어력뿐'이라고 이 순서를 의도된 규칙으로 적고 있다. 보호막 출처는 ItemPouch.SetShield 하나뿐이다. 버그라기보다 규칙 선택의 문제이고, 어느 쪽이 의도인지는 확정할 수 없다.
- **고치는 법**: ApplyDefense를 먼저 계산한 뒤 보호막→체력 순으로 차감한다. Fixed가 방어를 무시하는 규칙은 IgnoresDefense가 이미 처리한다.
- **효과**: 방어와 보호막 아이템 조합이 설명대로 동작한다.
- **작업량**: S

#### A-179 · low · 개연(plausible) — OnBeforeDeath가 멀티캐스트 Func<bool>이라 구독자가 둘 이상이면 마지막 반환값만 사용됨

- **위치**: `Assets/Scripts/Entities/CharacterHealth.cs:331` (+관련: `Assets/Scripts/Entities/Enemy/BoneMasterController.cs`, `Assets/Scripts/SOData/AIPatterns/ArcherBossAIPatternSO.cs`)
- **분류**: bug (출처 스윕: `entities-minion:design`)
- **문제(왜)**: 멀티캐스트 델리게이트의 Invoke는 마지막 구독자의 반환값만 돌려준다. 부활 아이템처럼 두 번째 구독자가 플레이어나 보스에 붙으면 앞선 구독자의 '사망 취소'가 조용히 무시된다(또는 반대로 뒤 구독자가 false를 돌려 페이즈 전환이 사라진다). 지금은 엔티티당 구독자가 하나라 터지지 않는다.
- **근거**: 41 `public event Func<CharacterHealth, bool> OnBeforeDeath;`, 331 `if (OnBeforeDeath != null && OnBeforeDeath.Invoke(this)) return true;`. 구독: BoneMasterController.cs:316, ArcherBossAIPatternSO.cs:82-83.
- **검증 메모**: CharacterHealth.cs:41과 :331을 확인했다. 멀티캐스트 Func의 Invoke는 마지막 구독자의 반환값만 돌려준다. 하지만 BoneMasterController와 ArcherBossAIPattern은 서로 다른 엔티티를 구독하므로 지금 구독자가 둘인 경우는 없다. 아직 일어나지 않은 잠재 문제다.
- **고치는 법**: `foreach (Func<CharacterHealth,bool> h in OnBeforeDeath.GetInvocationList()) if (h(this)) return true;`로 바꾼다.
- **효과**: 향후 부활·페이즈 기믹 추가 시의 잠재 버그를 2줄로 막는다.
- **작업량**: S

<a id="t08"></a>
### T08. 히트박스 적중 콜백과 아군 히트박스 판정

- **우선순위** 8 · **최고 심각도** medium · **작업량** S · **포함** 대표 4건 + 함께 보고됨 2건 = 6건 (high 0 · medium 2 · low 4 / 확인됨 6 · 개연 0)
- **무엇을 바꾸나**: BaseHitBox는 피해가 실제로 들어갔을 때만 적중 콜백(_onHitEnemy)과 이펙트를 낸다. 소환수 대쉬 밀치기의 넉백 람다를 지워, 넉백을 CharacterHealth 경로 하나로 모은다. 평타 히트박스는 isAlly로 초기화하고, 서로 겹친 아군 범위 표시 숨김 옵션을 정리한다. OnTriggerStay2D의 반복 탐색은 이미 처리한 콜라이더 집합으로 거른다.
- **왜(지금의 비용·위험)**: 적중 콜백이 빗나감·무적에도 불린다. 그래서 대쉬 밀치기와 추가 현현 효과가 무적·사망·슈퍼아머 규칙을 우회한다. 대시 밀치기는 한 번 적중에 넉백과 경직을 두 번 건다. 평타 히트박스는 isAlly 없이 Init되어 적 색, 적 위협 예고로 취급된다. hideFinisherTelegraph는 AllyRangeDisplay에 덮여 효과가 없다. 혼전에서는 물리 틱마다 겹친 콜라이더 하나하나에 GetComponent 3단 탐색이 반복된다.
- **어떻게**:
  1. BaseHitBox 세 곳을 `bool landed = DealContactDamage(d); if (landed) { 이펙트; _onHitEnemy?.Invoke(ch); }` 형태로 바꾼다.
  2. MeleeDodgeController.cs:345-353의 onHit 넉백 람다를 지운다. 대시 방향 밀침이 꼭 필요하면 DamageInfo에 knockbackDir를 더한다.
  3. 평타 Init에 `isAlly: true`를 넘기고, hideFinisherTelegraph 필드와 그 루프를 지운다.
  4. 단발 박스에는 `HashSet<Collider2D>`를 두어 이미 처리한 콜라이더를 거른다.
- **효과**: medium 2건(A-040·A-013)과 low 2건(A-164·A-165), 함께 보고된 2건을 정리한다. 무적이거나 죽은 적에게 추가 효과가 나가지 않고, 대시 넉백은 한 번만 걸린다. 평타는 아군 색으로 그려진다. 혼전 물리 틱의 GetComponent 탐색은 콜라이더당 1회로 줄어든다.
- **선행·주의**: T02(무적 판정)를 먼저 하면 '실제로 들어갔는가' 판정이 정확해진다. 팀 색은 HitBoxColorConfigSO가 정하므로 색 자산은 바꾸지 않는다.
- **검증**: -Suite Combat, -Suite CombatPolish(밀착 공격·혼전 성능). 히트박스 색은 -Suite Workshop(WorkshopPresentationCheck, 화면·연출의 히트박스 색)이나 -Suite ArtDirection으로 확인한다.

#### A-013 · medium · 확인됨(confirmed) — 소환수 대시 밀치기가 넉백·경직을 한 적중에 두 번 건다

- **위치**: `Assets/Scripts/Player/MeleeDodgeController.cs:345` (+관련: `Assets/Scripts/Entities/CharacterHealth.cs`, `Assets/Scripts/Entities/BaseEntity.cs`, `Assets/SOData/Minion/Main/DashDoll Minion.asset`)
- **분류**: bug (출처 스윕: `sweep-dup:sweep`)
- **문제(왜)**: 인형 소환수 대시가 한 번 맞히면 다음 순서로 처리된다. (1) CharacterHealth가 공격자 기준 방사 방향으로 넉백하고 0.2초 경직을 건다(196). (2) onHit이 ApplyKnockback을 한 번 더 부른다. 이 호출은 CancelAttack, 0.25초 경직, 에이전트 끄기, 속도 초기화, 대시 방향 AddForce를 다시 실행한다. 결과적으로 밀리는 방향이 마지막 호출로 바뀌고 경직 코루틴이 두 번 돈다. 다단 판정(hitCount>1)이면 틱마다 반복된다. 넉백 규칙을 한쪽만 고치면 다른 쪽이 계속 남는다.
- **근거**: 339: `causesHitstun: true, knockbackForce: mod.pushesEnemies ? mod.pushForce : 0f,` 와 345-352: `if (mod.pushesEnemies) { onHit = (health) => { var entity = health.GetComponentInParent<BaseEntity>(); if (entity != null) entity.ApplyKnockback(dir * mod.pushForce); }; }` 가 함께 있다. CharacterHealth.cs:214 `rootEntity.ApplyKnockback(dir * force);`가 knockbackForce를 받아 이미 넉백한다. 데이터 확인: Assets/SOData/Minion…
- **검증 메모**: 코드는 주장대로 있다. MeleeDodgeController.cs:338-340에서 knockbackForce=pushForce를 넣고, 345-353에서 onHit 람다를 만든다. BaseHitBox.cs:477/496은 DealContactDamage 다음에 _onHitEnemy를 부른다. DashDoll Minion.asset:58은 pushesEnemies: 1이고 DATA에는 이 값을 덮어쓰는 항목이 없다. 그래서 적중 한 번에 CharacterHealth.cs:185-215의 CancelAttack+Hitstun 0.2와…
- **고치는 법**: onHit 람다(345-353)를 지우고 넉백은 CharacterHealth 경로 하나만 남긴다. 그래야 무적·사망·슈퍼아머 가드를 함께 탄다. 대시 방향 밀침이 꼭 필요할 때만 DamageInfo에 knockbackDir(Vector2?)를 더하고 CharacterHealth.cs:202에서 `info.knockbackDir ?? 방사`로 쓴다. 'knockbackForce를 0으로 두고 람다를 남기는' 대안은 무적 우회가 남으므로 쓰지 않는다.
- **효과**: 적중당 ApplyKnockback·CancelAttack가 한 번만 실행된다. 무적이거나 전환 중인 대상에게 들어가던 밀침·공격 취소가 사라진다. 지금 보이는 밀림 방향은 대시 방향에서 방사 방향으로 바뀐다(knockbackDir를 더하면 그대로 유지).
- **작업량**: S

#### A-040 · medium · 확인됨(confirmed) — 히트박스 적중 콜백이 빗나감·무적에도 불려 대쉬 밀치기와 추가 현현 효과가 규칙을 우회함

- **위치**: `Assets/Scripts/Combat/BaseHitBox.cs:475` (+관련: `Assets/Scripts/Player/MeleeDodgeController.cs`, `Assets/Scripts/Player/MeleeCombatController.cs`, `Assets/Scripts/Entities/CharacterHealth.cs`, `Assets/Scripts/Entities/BaseEntity.cs`)
- **분류**: bug (출처 스윕: `player-combat:design`)
- **문제(왜)**: (1) DashDoll 대쉬가 무적 대상(BoneMasterController.cs:466/667의 은신)에도 밀치기·0.25초 경직을 건다. (2) CharacterHealth.cs:172-176은 '슈퍼아머를 부순 그 타격은 아직 막는다'고 명시한다. 하지만 onHit 넉백은 데미지 처리 뒤에 불려 HasSuperArmor가 이미 false라 엘리트가 밀린다. (3) 일반 적은 ApplyKnockback이 두 번 불려 경직과 에이전트 재활성 코루틴도 두 번 돈다. (4) MeleeCombatController.cs:110-118의 2번째 이후 현현 효과는 슈퍼아머 차단(BlockedBySuperArmor)과 명중 여부 없이 걸린다. 제작실에서 효과 카드를 하나 더 추가하면 바로 드러난다.
- **근거**: BaseHitBox.cs:471 `if (DealContactDamage(damageable) && ...)` 결과와 무관하게 :475-478 `if (damageable is CharacterHealth ch) { _onHitEnemy?.Invoke(ch); }`(494, 247줄 동일). ApplyDamage는 무적/사망(148)·회피(166)에서 false. MeleeDodgeController.cs:339 `knockbackForce: mod.pushesEnemies ? mod.pushForce : 0f` + :348-352 onHit `entity.ApplyKnockback(dir * mod.pushForce)` — 넉백 이중. DashDoll Minion.asset `pushesEnemies: 1…`
- **검증 메모**: BaseHitBox.cs:245-247, 471-478, 491-497에서 DealContactDamage 결과와 무관하게 _onHitEnemy가 불리는 것을 확인했다. ApplyDamage는 무적이나 사망이면 148줄, 회피면 166줄에서 false를 낸다. DashDoll Minion.asset:58에 pushesEnemies: 1이 실제로 있다. 대쉬 적중 시 일반 적에게는 CharacterHealth.cs:214의 넉백과 MeleeDodgeController.cs:348-352 onHit의 넉백이 두 번 걸린다. Cancel…
- **고치는 법**: BaseHitBox 세 곳을 `bool landed = DealContactDamage(d); if (landed && ShowTriggerImpact(...)) SpawnHitEffect(...); if (landed && d is CharacterHealth ch) _onHitEnemy?.Invoke(ch);`로 바꾼다. 대쉬는 MeleeDodgeController의 onHit 넉백 람다를 지우고 DamageInfo.knockbackForce 하나만 남긴다. 그래야 슈퍼아머 '깎기 전' 판정을 따른다. 방향은 플레이어 위치에서 밀려나는 방사형이 된다. 대쉬 방향 밀기가 꼭 필요하면 CharacterHealth 넉백 계산이 info.hitFrom이 아니라 대쉬 방향을 쓰도록 한 줄을 고친다.
- **효과**: 대쉬 적중당 넉백·경직·CancelAttack 호출이 2회에서 1회로 줄고, 슈퍼아머를 부순 타격에 엘리트가 밀리는 문제가 사라진다. 2개 이상의 현현 효과나 무적 대상 누수는 현재 데이터에서는 잠재 문제라 미리 막는 효과만 있다.
- **작업량**: S

#### A-164 · low · 확인됨(confirmed) — 아군 범위 표시 숨김이 세 갈래로 겹쳐 hideFinisherTelegraph는 효과가 없고 평타 히트박스는 적 판정으로 초기화됨
- **처리(Phase 3 wave 1, 2026-12-07)**: 완료. `hideFinisherTelegraph` 삭제(마무리 표시는 `AllyRangeDisplay.Register`가 정한다), 평타 숨김 루프 두 벌은 `AllyRangeDisplay.Show` 하나로(X16-2d, A-161 포함).

- **위치**: `Assets/Scripts/Player/MeleeCombatController.cs:56` (+관련: `Assets/Scripts/Player/MeleeCombatController.PlayerAttack.cs`, `Assets/Scripts/Combat/BaseHitBox.cs`, `Assets/Scripts/Combat/AllyRangeDisplay.cs`)
- **분류**: structure (출처 스윕: `player-combat:design`)
- **문제(왜)**: 기획자가 마무리 범위 표시를 켜도(기본값) 빌드에서는 항상 숨는다. 툴팁이 거짓이다. 평타 텔레그래프 숨김(hideBasicAttackTelegraph)을 끄면 플레이어 자신의 공격이 적 빨간색 위협 예고로 그려진다. 숨김 루프가 MeleeCombatController.cs:194-195, PlayerAttack.cs:212-216, AllyRangeDisplay.Apply 세 벌이고, 플레이어의 숨김된 텔레그래프에도 매 프레임 SetThreatCue가 돈다.
- **근거**: `[SerializeField] private bool hideFinisherTelegraph = false;`(툴팁 '기본은 보임') → 192-196 숨김 루프. 그러나 208 `box.ApplyTeamColor(true)` → BaseHitBox.cs:349 `if (isAlly) AllyRangeDisplay.Register(this);` → AllyRangeDisplay.cs:25-35 빌드에서 `return false;` → Apply가 모든 SpriteRenderer·SpriteMask를 끈다. 한편 평타는 PlayerAttack.cs:243 `_activeHitbox.Init(damage, Layers.EnemyMask, attackHitActiveDuration, telegraphDurati…`
- **검증 메모**: MeleeCombatController.cs:56 hideFinisherTelegraph(프리팹 값 0)와 192-196 숨김 루프를 확인했다. 그런데 208줄 box.ApplyTeamColor(true)가 BaseHitBox.cs:349 AllyRangeDisplay.Register를 부른다. AllyRangeDisplay.Visible은 빌드에서 항상 false이고 에디터 기본값도 false(EditorPrefs)다. 그래서 Apply가 렌더러와 마스크를 모두 끈다. hideFinisherTelegraph=false는 빌드에서 …
- **고치는 법**: hideFinisherTelegraph 필드와 192-196 루프를 지운다(표시는 AllyRangeDisplay가 결정한다). 평타 Init에 `isAlly: true`를 넘긴다. AllyRangeDisplay에 평타별 정책을 더하는 확장은 필요할 때 한다.
- **효과**: 쓸모없는 설정 1개와 중복 숨김 루프 1개 삭제, 평타 텔레그래프의 적 팔레트·위협 예고 오적용 제거.
- **작업량**: S
- **함께 보고됨**:
  - **A-157** · low · 확인됨(confirmed) — 플레이어 평타 히트박스가 isAlly 없이 Init되어 적 색·적 위협 예고로 취급된다. 위치 `Assets/Scripts/Player/MeleeCombatController.PlayerAttack.cs:243`. 더한 관점: 평타 예고를 보이게(hideBasicAttackTelegraph=false) 바꾸는 순간, 플레이어 자신의 공격 범위가 적 팔레트(빨강)와 적 공격의 위협 진행 표시로 그려진다. 지금은 프리팹 값 `hideBasicAttackTelegraph: 1`로 가려져 있어 드러나지 않을 뿐이다.
  - **A-161** · low · 확인됨(confirmed) — 소환수 마무리 범위 표시 옵션(hideFinisherTelegraph)이 AllyRangeDisplay에 덮여 실제로는 항상 숨겨진다. 위치 `Assets/Scripts/Combat/AllyRangeDisplay.cs:48`. 더한 관점: 기획자가 hideFinisherTelegraph를 꺼서 마무리 일격 예고를 보이게 하려 해도, Register가 모든 SpriteRenderer/SpriteMask를 꺼버려 빌드에서는 절대 보이지 않는다. 설정 칸이 있는데 효과가 없어 밸런스 판단을 오도한다.

#### A-165 · low · 확인됨(confirmed) — BaseHitBox.OnTriggerStay2D가 매 물리 틱, 겹친 콜라이더마다 GetComponent 3단 탐색을 반복한다(혼전 핫패스)

- **위치**: `Assets/Scripts/Combat/BaseHitBox.cs:447`
- **분류**: performance (출처 스윕: `player-combat:runtime,sweep-perf:sweep`)
- **문제(왜)**: OnTriggerStay2D는 겹친 쌍마다 50Hz로 불린다. 이미 때린 적(단발 박스)이나 다음 틱이 아직인 적(지속 장판)에도 매번 계층 탐색 3번이 돈다. 적 30마리를 덮는 소환수 장판 하나만으로 초당 수천 번의 GetComponent가 생긴다. 이 프로젝트가 '혼전 성능'(CombatPolish 스위트)을 따로 검증할 만큼 민감한 구간이다.
- **근거**: BaseHitBox.cs:447-449 `var damageable = col.GetComponent<IDamageable>(); if (damageable == null) damageable = col.GetComponentInParent<IDamageable>(); if (damageable == null) damageable = col.GetComponentInChildren<IDamageable>();` — 이 탐색이 틱 판정(:464 `if (_elapsed >= n * damageTickRate)`)과 중복 판정(:484 `_hitTargets.Contains`)보다 먼저 실행된다. 적 프리팹의 CharacterHealth는 자식 CharacterStatStuff에 있어 루트 콜라이더 기준 Get…
- **검증 메모**: BaseHitBox.cs:446-449 OnTriggerStay2D에서 3단 탐색이 _hitTargets.Contains(486)와 틱 검사(465)보다 먼저 돈다. Player Melee.prefab을 확인해 보니 콜라이더는 루트에 있고 CharacterHealth·CharacterStat·CharacterStatus는 자식 CharacterStatStuff에 있다. 그래서 실제로 3단계를 모두 돈다. 하지만 규모를 계산하면 30마리×50Hz×3 ≈ 초당 4,500회이고, 회당 수백 ns라 프레임당 0.1ms 미만이다. '혼전 핫…
- **고치는 법**: 단발 박스는 탐색 전에 `HashSet<Collider2D> _seenColliders`로 이미 처리한 콜라이더를 거른다(Add가 false면 return). 이걸로 대부분 충분하다. 지속 장판에도 필요하면 Dictionary<Collider2D,IDamageable> 캐시를 쓴다.
- **효과**: 단발 박스의 접촉 쌍당 탐색이 매 물리 틱 3회에서 첫 접촉 1번(최대 3회)으로 준다. 프레임 시간 이득은 0.1ms 미만이다.
- **작업량**: S

<a id="t09"></a>
### T09. 회피 대쉬 수명을 한 벌로(취소 경로 추가·옛 대쉬 퇴역)

- **우선순위** 9 · **최고 심각도** medium · **작업량** M · **포함** 대표 5건 + 함께 보고됨 4건 = 9건 (high 0 · medium 1 · low 8 / 확인됨 3 · 개연 6)
- **무엇을 바꾸나**: MeleeDodgeController에 CancelDash()를 두어, 입력 차단·사망·비활성화가 진행 중인 대쉬를 끝내게 한다. 피격 밀림과 대쉬의 속도 쓰기 경합을 없애고, 대쉬 모션의 배속은 1로 되돌린다. 넉백이 없는 지금은 의미가 없는 '외부 넉백 보존' 가드를 지운다. PlayerController의 옛 대쉬 경로는 퇴역시킨다.
- **왜(지금의 비용·위험)**: 대쉬로 문에 들어가 페이드 없이 순간이동하면, 진행 중인 대쉬가 플레이어를 옛 방 좌표로 끌고 간다. 사망하거나 비활성화될 때 무적과 Player_Dash 레이어가 남을 수 있다. 두 FixedUpdate가 같은 rb 속도를 덮어쓴다. 대쉬 모션은 직전 걷기 배속(0.3~3배)으로 재생된다. 옛 대쉬 경로는 죽은 코드인데도 무적·레이어·쿨다운을 따로 쓰고 UI까지 분기한다. 대쉬 수치도 두 벌(15와 20)로 존재한다.
- **어떻게**:
  1. CancelDash()를 만든다. 하는 일은 잔상 종료, 속도 0, 무적 잠금 해제, SetDashLayer(false), CanChangeAnimState다. SetInputBlocked(true), OnDeath, OnDisable에서 부른다.
  2. TryDash가 성공하면 hurtTime을 0으로 만든다.
  3. PlayAllAnim("Dash") 앞에서 SetAttackAnimSpeed(1f)를 부른다.
  4. 외부 넉백 보존 가드와 그 상수를 지운다.
  5. 옛 대쉬의 필드, StartDash/EndDash, FixedUpdate 분기, DashCooldownUI basic 모드를 지운다. `[RequireComponent(typeof(MeleeDodgeController))]`를 달고 dashMovementCurve는 MeleeDodgeController로 옮긴다. 퇴역본은 루트 Legacy에 .txt로 보관한다.
- **효과**: 문 이동 직후 옛 방으로 끌려가는 버그(A-041과 함께 보고된 3건)와 low 4건을 없앤다. 약 80줄을 지우고, Invincible 작성자가 1곳 줄며, 인스펙터에서 혼동을 주는 칸 3개가 사라진다.
- **선행·주의**: T02(무적 잠금 API)와 T03의 5단계(입력 차단 소유자)를 먼저 한다. 옛 대쉬 경로를 지우기 전에 PlayerInput이나 애니메이션 이벤트가 직렬화된 메서드명으로 그 경로를 부르는지 확인한다. Legacy에 최상위 폴더를 새로 만들면 .claude/settings.json과 .rgignore에 거부 규칙을 함께 추가한다.
- **검증**: -Suite Combat(대쉬 조작감·공격 타이밍), -Suite Presentation(실제 플레이어 프리팹 입력), Tools > Loading > Run Scene Transition Check(문 이동). 제작실 플레이어 화면의 칸(ProjectPlayerTuning의 Knobs)이 대쉬 필드를 가리키면 -Suite Workshop도 돌린다.

#### A-041 · medium · 개연(plausible) — 입력 차단(문 이동 등)이 진행 중인 대시를 멈추지 않아, 페이드가 없을 때 순간이동 뒤에도 옛 방 좌표로 끌려간다

- **위치**: `Assets/Scripts/Player/PlayerController.Input.cs:10` (+관련: `Assets/Scripts/Player/MeleeDodgeController.cs`, `Assets/Scripts/Player/PlayerController.Movement.cs`, `Assets/Scripts/Systems/MapGeneration/DoorController.cs`, `Assets/Scripts/UI/Tool/Fader.cs`)
- **분류**: lifecycle (출처 스윕: `player-combat:runtime`)
- **문제(왜)**: 대시(0.4초 이하)로 문 트리거를 지나는데 연출 Fade가 꺼져 있거나(FeedbackCatalog 토글) 페이더가 없는 경로로 순간이동하면, 남은 대시 틱이 새 방 위치에서 옛 방 목적지까지의 Lerp 거리를 한 물리 틱 속도로 만든다. ClampBoxToWall은 벽만 막는다. 그래서 방금 들어온 문 통로 쪽(벽이 없음)으로 플레이어가 한 틱에 수 유닛 튕겨 나갈 수 있다. 또 MeleeDodgeController에는 OnDisable이 없다. 대시 중 비활성화되면 `_isDashing`, Player_Dash 레이어, 무적이 영구히 남고, PlayerController.FixedUpdate(Movement.cs:148 `if (IsDashing) return;`)가 이동을 영영 막는다.
- **근거**: PlayerController.Input.cs:10-30의 SetInputBlocked(true)는 StopAttackDash/CancelInteractHold/CancelAttackPreparation만 하고 MeleeDodgeController 대시는 건드리지 않는다. MeleeDodgeController.cs:98-104의 FixedUpdate는 `_isDashing`만 보고 계속 `_player.AdvanceDash(_dashStartPosition, _dashEndPosition, ...)`를 부른다. Movement.cs:481-484 `Vector2 next = Vector2.Lerp(start, destination, progress); ... _rb.linearVelocity = (allow…`
- **검증 메모**: 인용한 코드는 모두 맞다. Input.cs:6-30의 SetInputBlocked(true)는 대시를 건드리지 않는다. MeleeDodgeController.cs:96-105는 _isDashing만 보고 AdvanceDash를 계속 부른다. Movement.cs:481-484는 옛 start/destination으로 Lerp한다. DoorController.cs:79-84는 페이더가 없으면 바로 순간이동한다. 충돌 행렬을 풀어 보면 Player_Dash(19)가 충돌하지 않는 층은 Enemy·Army·Player·Unsteppabl…
- **고치는 법**: MeleeDodgeController에 `internal void CancelDash()`를 둔다. _isDashing일 때만 EndDash와 같은 정리를 한다(잔상 종료, 속도 0, 무적 해제, SetDashLayer(false), CanChangeAnimState). ResumeLocomotionAfterDash는 부르지 않는다. 이것을 SetInputBlocked(true)에서 `_dodgeController?.CancelDash()`로 한 번 부른다. OnDisable 처리는 끄는 호출자가 생길 때 추가한다.
- **효과**: 연출 페이드를 끄거나 페이더가 없을 때 대시로 문을 지나면, 순간이동 직후 옛 방 쪽으로 끌려가는 경로가 없어진다.
- **작업량**: S
- **함께 보고됨**:
  - **A-167** · low · 개연(plausible) — 입력 차단·사망이 진행 중 회피 대쉬를 끝내지 않아 두 FixedUpdate가 같은 속도를 덮어씀. 위치 `Assets/Scripts/Player/PlayerController.Input.cs:6`. 더한 관점: 문으로 대쉬해 들어가면(DoorController.cs:68 SetInputBlocked) 남은 대쉬 틱마다 '정지'와 '대쉬'가 스크립트 순서에 따라 이긴다. 그래서 문턱에서 멈추거나 계속 미끄러지는데, 어느 쪽인지는 빌드마다 정해진다. 연출 끄기로 페이드가 즉시 끝나면(Fader FadeTo 루프가 ExistingEnabled(Fade)=false에서 0초) 대쉬 도중 순간이동되고, AdvanceDash가 옛 방 좌표 `_dashEndPosition` 쪽으로 몸을 끌어당긴다. 사망 시에도 시체가 대쉬를 끝까지 이동한다.
  - **A-209** · low · 개연(plausible) — 입력 차단이 회피 대쉬를 끝내지 않아, 대쉬로 문에 들어가면 텔레포트 뒤 옛 방 목적지 쪽으로 끌려갈 수 있음. 위치 `Assets/Scripts/Player/MeleeDodgeController.cs:98`. 더한 관점: 문 트리거는 SetInputBlocked(true)를 걸지만 회피 대쉬는 계속된다. 페이드아웃이 대쉬 시간(≤0.2s+0.1s)보다 짧으면 DoTeleport가 위치를 옮긴 뒤에도 AdvanceDash가 옛 방의 시작·끝 좌표로 보간한다. 그러면 새 방에서 벽에 막힐 때까지 반대쪽 속도가 걸린다. 방이동 페이드 길이에 따라 재현 여부가 갈린다.
  - **A-216** · low · 개연(plausible) — 회피 대쉬에 취소 경로가 없다: 입력 차단·사망·비활성화가 대쉬를 멈추지 못하고 무적·Player_Dash 레이어가 남을 수 있다. 위치 `Assets/Scripts/Player/MeleeDodgeController.cs:96`. 더한 관점: 문(DoorController:68 SetInputBlocked(true))에 대쉬로 뛰어들면 대쉬가 계속 진행된다. 암전 중 순간이동이 대쉬 종료보다 먼저 일어나면 남은 틱 동안 '이전 방의 목적지'로 보간되어 새 방에서 순간 이동 반대 방향으로 끌린다(벽 클램프로 멈추는 지점까지). 제작실·벤치마크처럼 플레이어 컴포넌트를 끄는 경로가 대쉬 중에 오면 EndDash가 영영 불리지 않는다. 그러면 Invincible=true, 루트 레이어 Player_Dash가 고착되고, BossCombat.TryDamage(레이어 검사)와 적 히트박스 마스크(PlayerArmy)가 플레이어를 영구히 무시한다.

#### A-058 · low · 확인됨(confirmed) — PlayerController의 옛 대쉬 경로가 죽은 코드인데도 무적·레이어·쿨다운을 따로 쓰고 UI까지 분기한다

- **위치**: `Assets/Scripts/Player/PlayerController.Movement.cs:283` (+관련: `Assets/Scripts/Player/PlayerController.cs`)
- **분류**: dead-code (출처 스윕: `sweep-stateflags:sweep,sweep-dup:sweep`)
- **문제(왜)**: 대쉬 상태·무적의 작성자가 하나 더 있어 플래그 정합성 분석과 수정이 매번 두 배가 된다(IsDashing이 두 _isDashing의 OR). 인스펙터에 효과 없는 dashSpeed/dashDuration/dashCooldown이 노출돼 기획자가 잘못된 칸을 조정할 수 있다(프리팹 1294와 1474 두 곳에 dashDuration이 있다).
- **근거**: Movement.cs:275-286 TryStartDodge는 `if (_dodgeController != null) { ... return; }` 뒤에 283 `if (_isDashing || Time.time < _lastDashTime + DashCooldown) return; StartDash();`가 있다. 352-401 StartDash/EndDash는 384 `stat.Health.Invincible = true; // 대쉬 무적 시작`과 399를 쓴다. 필드는 PlayerController.cs:104-117(`dashSpeed/dashDuration/dashCooldown/_isDashing...`). PlayerController를 쓰는 프리팹은 Player Melee.prefab 하나이고…
- **검증 메모**: Movement.cs:275-286 TryStartDodge는 _dodgeController가 있으면 return하고, PlayerController.cs:158에서 GetComponent로 받는다. PlayerController(guid 5ba0abd8…)를 쓰는 곳은 Player Melee.prefab 하나이고, 같은 프리팹에 MeleeDodgeController(833c34b5…)가 있어 옛 StartDash 경로에는 도달하지 않는다. 프리팹 1293-1295에 dashSpeed/dashDuration/dashCooldown,…
- **고치는 법**: 옛 대쉬 경로(필드, StartDash/EndDash, FixedUpdate의 _isDashing 분기, DashCooldownUI basic 모드)를 지우고 `[RequireComponent(typeof(MeleeDodgeController))]`로 계약을 명시한다. 규칙에 따라 퇴역본은 Legacy에 텍스트로 보관한다. dashMovementCurve는 MeleeDodgeController로 옮긴다.
- **효과**: 약 80줄 삭제. Invincible 작성자 1곳 감소. 인스펙터 혼동 칸 3개 제거.
- **작업량**: M
- **함께 보고됨**:
  - **A-162** · low · 확인됨(confirmed) — 쓰이지 않는 옛 대시 경로가 PlayerController에 남아 대시 수치가 두 벌(15 vs 20)로 존재한다. 위치 `Assets/Scripts/Player/PlayerController.Movement.cs:352`. 더한 관점: 인스펙터의 '구르기(대쉬) 설정'이 두 컴포넌트에 있어, 기획자가 PlayerController 쪽을 고치면 아무 효과가 없다. 무적·레이어·착지 복원 로직이 두 벌이라(위 무적 버그도 양쪽에 있다) 수정할 때마다 두 곳을 맞춰야 한다. AdvanceDash도 '두 대쉬 컨트롤러 공용'이 되면서 복잡해졌다. DashCooldownUI.cs:135/191/227도 쓰이지 않는 폴백을 유지한다.

#### A-156 · low · 확인됨(confirmed) — 대시 모션이 직전 걷기 재생 배속(0.3~3배)으로 재생된다

- **위치**: `Assets/Scripts/Player/MeleeDodgeController.cs:199` (+관련: `Assets/Scripts/Player/PlayerController.cs`, `Assets/Scripts/Player/PlayerController.Movement.cs`)
- **분류**: bug (출처 스윕: `player-combat:runtime`)
- **문제(왜)**: 클리어한 방에서 질주(×1.45) 중 대시하면 대시 모션이 1.45배로, 멈추는 감속 구간에서 대시하면 0.3배로 재생된다. 그래서 길이가 고정된(약 0.2초) 대시와 모션 타이밍이 어긋난다. 이동속도 아이템이 붙을수록 차이가 커진다.
- **근거**: MeleeDodgeController.cs:197-199 `_player.LockAnimState(_dashTimeLeft + 0.1f); _player.ResetAnimStateCache(); _player.PlayAllAnim("Dash", "Idle");` — BodyAnimator.speed를 되돌리지 않는다. PlayerController.cs:332-339의 UpdateWalkAnimSpeed가 `BodyAnimator.speed = speedRatio`(clamp 0.3~3)로 남겨 두고, 대시 중에는 Movement.cs:25 `if (!canChangeState) return;` 때문에 다시 설정되지 않는다.
- **검증 메모**: MeleeDodgeController.cs:197-199는 LockAnimState→ResetAnimStateCache→PlayAllAnim("Dash")이고 BodyAnimator.speed를 건드리지 않는다. PlayerController.cs:332-339 UpdateWalkAnimSpeed(범위 프리팹 0.3~3)가 남긴 값, 또는 공격 직후라면 SetAttackAnimSpeed(ATKSPD×tempo, 0.5~3)가 남긴 값이 그대로 쓰인다. Movement.cs:25는 canChangeState=false 동안 갱신을 막…
- **고치는 법**: PlayAllAnim("Dash") 직전에 기존 `_player.SetAttackAnimSpeed(1f)`를 부른다(공격 배속 잔존까지 같이 해결).
- **효과**: 대시 모션 배속이 직전 걷기·공격 배속과 무관하게 1배가 된다.
- **작업량**: S

#### A-168 · low · 개연(plausible) — '외부 넉백 보존' 가드가 넉백 없는 지금은 고속 이동 시 조작 불능(미끄러짐)을 만듦

- **위치**: `Assets/Scripts/Player/PlayerController.Movement.cs:158` (+관련: `Assets/Scripts/Systems/Growth/ActiveAugment.cs`)
- **분류**: bug (출처 스윕: `player-combat:design,player-combat:runtime`)
- **문제(왜)**: 이동속도 버프(ActiveAugment.cs:65, EquipmentInventoryManager.cs:160, 아이템 StatType.MoveSpeed)가 쌓여 클리어 방 질주(×1.45) 속도가 14.14u/s를 넘으면 그 틱부터 FixedUpdate가 새 속도를 계산하지 않고 매번 return한다. 감쇠가 0이라 벽에 닿을 때까지 같은 방향으로 미끄러지고, 입력·경직(IsCCed 검사가 가드 뒤에 있음)·정지가 모두 무시된다. 로그라이크 스택 빌드에서 도달 가능하다.
- **근거**: `private const float KnockbackSpeedSquared = 200f;`(115) / `if (_rb == null || _rb.linearVelocity.sqrMagnitude >= KnockbackSpeedSquared) return;`(158). Player Melee.prefab `m_LinearDamping: 0`, `baseMoveSpeed: 5`. 플레이어 rb에 AddForce·속도를 쓰는 외부 코드는 Player 폴더 밖에 없다(grep 0건). 피격은 hurtTime 경로를 쓴다.
- **검증 메모**: Movement.cs:115와 :158은 맞다. 가드가 IsCCed·입력 처리보다 앞에 있다. Player Melee.prefab은 m_LinearDamping 0, baseMoveSpeed 5다. 그런데 지금 데이터로는 문턱(√200≈14.14u/s)에 닿지 않는다. 질주 배율 1.45를 넣어도 MOVESPEED가 9.75 이상, 즉 이동속도 약 +95%가 필요하다. 이동속도 원천은 LightBoots +4%(statType 12 아이템은 이것 하나), 무기 moveBuffPercent 0.03, 증강 PlayerMoveSpeed…
- **고치는 법**: 가드와 상수를 지운다. 외부 넉백이 다시 필요하면 ReactToHit처럼 `hurtTime`과 같은 명시적 상태로 처리한다.
- **효과**: 지금 데이터로는 효과가 없다. 나중에 이동속도 버프가 크게 쌓이는 빌드를 만들 때 미끄러짐을 미리 막는다.
- **작업량**: S

#### A-213 · low · 개연(plausible) — 피격 밀림과 대시가 서로 다른 컴포넌트의 FixedUpdate에서 같은 rb 속도를 덮어쓴다

- **위치**: `Assets/Scripts/Player/PlayerController.Movement.cs:135` (+관련: `Assets/Scripts/Player/MeleeDodgeController.cs`)
- **분류**: timing (출처 스윕: `sweep-physics:sweep`)
- **문제(왜)**: hurtTime이 남은 상태에서 회피 대시가 시작되면, 두 FixedUpdate 중 나중에 도는 쪽이 속도를 가진다. 실행 순서는 정의되지 않아, 빌드나 씬마다 대시가 피격 밀림에 먹히거나 밀림이 무시된다.
- **근거**: - PlayerController.Movement.cs:127-136 `if (hurtTime > 0) { ... _rb.linearVelocity = (next - _rb.position) / Time.fixedDeltaTime; return; }` - MeleeDodgeController.cs:98-103 `if (_isDashing && _rb != null) { ... bool finished = _player.AdvanceDash(...)`: AdvanceDash가 같은 `_rb.linearVelocity`를 쓴다. - 두 클래스 모두 DefaultExecutionOrder가 없다.
- **검증 메모**: PlayerController.Movement.cs:127-137의 hurt 분기와 MeleeDodgeController.cs:97-105의 FixedUpdate→AdvanceDash(:469/:484에서 _rb.linearVelocity 대입)가 같은 속도를 쓰고, 두 클래스 모두 DefaultExecutionOrder가 없다. ReactToHit(:107)은 대시 중이면 피격 밀림을 막지만, TryDash(:107)와 TryStartDodge(:275)는 hurtTime을 확인하지도 비우지도 않는다. 따라서 피격 후 0.12초(…
- **고치는 법**: MeleeDodgeController.TryDash 성공 시 hurtTime을 0으로 만드는 한 줄이 가장 작다. ReactToHit이 이미 '대시 우선' 규칙이므로 이 규칙과도 일치한다.
- **효과**: 대시와 피격 밀림의 우선순위가 결정적이 된다.
- **작업량**: S

<a id="t10"></a>
### T10. 플레이어 애니메이션 잠금과 평타 취소 정리

- **우선순위** 10 · **최고 심각도** medium · **작업량** M · **포함** 대표 7건 + 함께 보고됨 2건 = 9건 (high 0 · medium 1 · low 8 / 확인됨 7 · 개연 2)
- **무엇을 바꾸나**: CancelPlayerAttack은 실제로 휘두르는 중일 때만 애니메이션을 리셋한다. '공격 중이면 취소' 복붙 5곳은 PlayerController.InterruptAttack() 하나로 모은다. Idle/Walk 상태 패턴 3파일은 bool? 하나로, 이동 속도 보정 Dictionary는 float 하나로 줄인다. 장비 외형 동기화의 이벤트·폴링 중복과 HandPoseCatalog 캐시 예외를 고치고, 낡은 이름과 주석을 바로잡는다.
- **왜(지금의 비용·위험)**: IsAttacking에는 평타 뒤 0.3초 쿨다운도 들어 있다. 그래서 대쉬 중 우클릭이나 Space가 대쉬 애니메이션 잠금을 풀고 Idle로 덮는다(대쉬 모션이 중간에 끊겨 보임). 컴포넌트 4개가 서로를 그때그때 GetComponent로 찾고, 같은 취소 코드를 5벌 들고 있다. 상태 패턴은 문자열 두 개를 재생할 뿐인데, 직접 재생할 때마다 캐시를 손으로 무효화해야 한다. HandPoseCatalog는 Dictionary.Add 예외 하나로 반쪽 캐시가 남는다.
- **어떻게**:
  1. CancelPlayerAttack 첫머리에서 hadSwing을 계산하고, 애니메이션 리셋 4줄을 그 조건 안으로 옮긴다.
  2. InterruptAttack()을 두고 형제 컴포넌트 참조는 Awake에서 캐시한다.
  3. 상태 패턴을 `bool? _walking`으로 대체한다. CombatMovementCheck의 리플렉션 호출도 함께 고친다.
  4. `_attackWalkScale` 하나와 CurrentMoveSpeed 프로퍼티로 속도 계산을 모은다.
  5. PlayerEquipmentVisualController는 폴링 하나만 남긴다.
  6. HandPoseCatalog는 지역 사전을 다 채운 뒤 대입하고, Add 대신 인덱서를 쓴다.
  7. 주석과 이름을 바로잡는다. PlayerInput에 직렬화된 메서드명은 그대로 둔다.
- **효과**: 대쉬 애니 끊김 medium 1종(A-038·A-062)을 없앤다. 파일 3개(약 55줄)와 Dictionary/enum을 지우고, 취소 코드 5벌을 1벌로 줄인다.
- **선행·주의**: T09 뒤에 한다(대쉬 잠금 규칙이 같은 파일에 있다). CombatMovementCheck가 리플렉션으로 상태 패턴을 읽으므로 검사 코드도 같은 커밋에서 고친다.
- **검증**: -Suite Combat(CombatMovementCheck), -Suite Presentation. 손 모양은 Tools/Necromander/Test Viper Equipment Binding과 -Suite Workshop(WorkshopEquipmentCheck)으로 확인한다.

#### A-038 · medium · 확인됨(confirmed) — IsAttacking이 평타 후 0.3초 쿨다운까지 포함해, 대시 중 우클릭·Space가 대시 애니메이션 잠금을 풀고 Idle로 덮는다

- **위치**: `Assets/Scripts/Player/MeleeCombatController.PlayerAttack.cs:301` (+관련: `Assets/Scripts/Player/MeleeCombatController.cs`, `Assets/Scripts/Player/PlayerSkillController.cs`, `Assets/Scripts/Player/MeleeDodgeController.cs`)
- **분류**: bug (출처 스윕: `player-combat:runtime`)
- **문제(왜)**: 평타(t=0) 뒤 t=0.05에 대시하면 평타는 그때 이미 취소된다. 그런데 대시 중 t=0.1에 우클릭이나 Space를 누르면 쿨다운 창 때문에 IsAttacking이 true다. 그래서 CancelPlayerAttack이 CanChangeAnimState()로 대시의 LockAnimState 타임아웃을 끊고 canChangeState를 true로 만든 뒤, PlayAllAnim("Idle")로 대시 모션을 덮는다. 다음 프레임부터는 UpdateLocomotionAnimation이 대시 도중에 걷기·대기 전환과 좌우 반전을 한다. 공격→대시→스킬·교대는 핵심 콤보라 자주 재현된다.
- **근거**: MeleeCombatController.cs:134-135 `IsAttacking => _preparingAttack || _attackAnimationPlaying || _activeHitbox != null || (Time.time - _lastAttackTime) < attackCooldown;` / PlayerSkillController.cs:284 `if (melee != null && melee.IsAttacking) melee.CancelPlayerAttack();`(:182도 같다) / PlayerAttack.cs:298-303 `_player.SetAttackAnimSpeed(1f); _player.CanChangeAnimState(); _player.ResetAnimStateCache();…`
- **검증 메모**: 경로를 직접 따라가 확인했다. MeleeCombatController.cs:134-135의 IsAttacking에는 `(Time.time - _lastAttackTime) < attackCooldown`(프리팹 값 0.3)이 들어 있다. CancelPlayerAttack(PlayerAttack.cs:285-305)은 _lastAttackTime을 건드리지 않는다. 대시 중에도 OnMinionSwap·OnMinionSkill(Input.cs:69-80)은 IsDashing을 보지 않고 TrySwapSummon(:180)·CancelF…
- **고치는 법**: 가장 작은 근본 수정은 CancelPlayerAttack 첫머리에서 `bool hadSwing = _preparingAttack || _attackAnimationPlaying || _ownsAnimationLock || _activeHitbox != null;`를 잡고, 끝의 애니메이션 리셋 4줄(SetAttackAnimSpeed/CanChangeAnimState/ResetAnimStateCache/PlayAllAnim)을 `if (hadSwing)` 안에 두는 것이다. 공유 함수 한 곳만 고치면 PlayerSkillController 2곳, ReactToHit, 대시 시작 호출부가 모두 함께 고쳐진다. 쓰이지 않는 IsInAttackAction 별칭은 지운다.
- **효과**: 스킬·교대 입력에 대시 모션이 끊기는 경로가 없어지고, 대시 중 애니메이션 상태 기계 재진입이 0회가 된다.
- **작업량**: S
- **함께 보고됨**:
  - **A-062** · low · 확인됨(confirmed) — 대쉬 중 Space 교대가 허용되고, 평타 직후 0.3초 안이면 CancelPlayerAttack이 대쉬의 애니 잠금을 풀고 Idle을 재생한다. 위치 `Assets/Scripts/Player/PlayerSkillController.cs:182`. 더한 관점: 평타를 휘두르고 바로 대쉬한 뒤(StartDash가 이미 CancelPlayerAttack을 부른 상태) 대쉬 중에 Space를 누르면 쿨다운 창 때문에 IsAttacking이 true다. 그래서 CancelPlayerAttack이 다시 불리고, CanChangeAnimState가 대쉬의 잠금과 타임아웃 코루틴을 해제하며 Idle을 재생한다. 대쉬 포즈가 끊기고 다음 프레임 Update가 Walk/Idle로 바꿔, 대쉬 중인데 걷는 그림이 나온다. canChangeState를 평타·대쉬·취소·애니 이벤트가 소유자 없이 서로 풀어 주는 구조의 한 사례다.

#### A-064 · low · 확인됨(confirmed) — 플레이어 애니메이션 상태 패턴(PlayerAnimationState/IdleState/WalkState)이 문자열 두 개를 재생할 뿐임

- **위치**: `Assets/Scripts/Player/PlayerController.cs:63` (+관련: `Assets/Scripts/Player/Animation/PlayerAnimationState.cs`, `Assets/Scripts/Player/PlayerController.Movement.cs`, `Assets/Editor/Combat/CombatMovementCheck.cs`)
- **분류**: over-engineering (출처 스윕: `sweep-overeng:sweep`)
- **문제(왜)**: 추상 클래스 + 2개 서브클래스 + 생성자 주입 + 전이 메서드(355-364행)로 bool 하나 수준의 상태를 표현한다. Update()는 아무도 부르지 않는 계약이다. CombatMovementCheck가 리플렉션으로 'currentAnimState'를 읽기 때문에 필드 이름을 바꾸면 검사가 조용히 깨진다.
- **근거**: PlayerController.cs:63 `[SerializeField] PlayerAnimationState currentAnimState;`. abstract 일반 클래스라 Unity가 직렬화하지 못하므로 SerializeField는 무의미하다. IdleState.Enter는 `controller.PlayAllAnim("Idle");`, WalkState.Enter는 `controller.PlayAllAnim("Walk", "Idle");`만 하고 Update/Exit는 두 클래스 모두 빈 본문이다. 호출은 PlayerController.Movement.cs:36/43 `TransitionToState(walkState)`/`(idleState)`뿐이다.
- **검증 메모**: PlayerController.cs:63 [SerializeField] PlayerAnimationState(비직렬화 abstract 클래스), IdleState/WalkState의 Enter 한 줄과 빈 Update/Exit, 355-364행 TransitionToState를 확인했다. 호출처는 Movement.cs:36/43과 Input.cs:25-28이다. 단, 178행과 348행에서 currentAnimState=null로 리셋해 다음 전이를 강제 재생하는 의미가 있다. 제안된 bool 하나로는 이 리셋을 표현할 수 없다.
- **고치는 법**: `bool? _walking`으로 대체해 리셋 지점(178·348행)에서 null을 넣고, SetWalking에서 `_walking==w`일 때만 건너뛴다. Movement.cs:36/43, Input.cs:25-28과 CombatMovementCheck.cs:296/305/406/411/440/443의 리플렉션·직접 호출도 함께 고친다.
- **효과**: 약 60줄과 3파일을 삭제한다. 쓰이지 않는 Update 계약과 직렬화 착시가 사라진다.
- **작업량**: S
- **함께 보고됨**:
  - **A-163** · low · 확인됨(confirmed) — Idle/Walk 상태 패턴(3파일)은 과설계이고, 직접 재생할 때마다 캐시를 손으로 무효화해야 함. 위치 `Assets/Scripts/Player/PlayerController.cs:346`. 더한 관점: PlayAllAnim을 직접 부른 뒤 ResetAnimStateCache를 빼먹으면 TransitionToState(idle)가 '이미 idle'로 판단해 건너뛰고 캐릭터가 공격·대쉬 포즈로 굳는다. 새 행동(스킬 모션 등)을 추가할 때마다 이 함정을 밟는다. CombatMovementCheck가 리플렉션으로 'currentAnimState' 비공개 이름에 묶여 있어 구조 변경도 막는다.

#### A-153 · low · 확인됨(confirmed) — 플레이어 컴포넌트 4개가 서로를 그때그때 GetComponent로 찾고, '공격 중이면 취소'를 5곳에 복붙

- **위치**: `Assets/Scripts/Player/PlayerSkillController.cs:181` (+관련: `Assets/Scripts/Player/PlayerController.Movement.cs`, `Assets/Scripts/Player/MeleeDodgeController.cs`, `Assets/Scripts/Player/PlayerController.cs`)
- **분류**: duplication (출처 스윕: `player-combat:design`)
- **문제(왜)**: 취소 규칙(무엇을 끊고 무엇을 남기나)이 바뀔 때 5곳을 같이 고쳐야 하고, 실제로 잠금 해제 버그(CancelPlayerAttack 항목)가 여기서 나왔다. 컴포넌트 간 순환 의존(PlayerController↔Melee↔Dodge↔Skill)으로 하나만 떼어 시험하기 어렵다.
- **근거**: `if (melee != null && melee.IsAttacking) melee.CancelPlayerAttack();` — PlayerController.Movement.cs:109·354, PlayerSkillController.cs:182·284, MeleeDodgeController.cs:144-148. 형제 탐색: PlayerController.cs:371 `GetComponent<MeleeCombatController>()`(이미 `_melee` 캐시 있음), Input.cs:72·79, MeleeCombatController.cs:73·220, MeleeDodgeController.cs:144, PlayerSkillController.cs:68·181·192·283·297·353
- **검증 메모**: 'IsAttacking이면 CancelPlayerAttack' 패턴이 Movement.cs:109·354, PSC:182·284, MeleeDodgeController.cs:147, 이렇게 5곳에 있음을 확인했다. 형제 컴포넌트를 GetComponent로 그때그때 찾는 코드도 여러 곳에 있다. 다만 '잠금 해제 버그가 여기서 나왔다'는 주장은 확인하지 못했다. 중복 정리 수준이다.
- **고치는 법**: PlayerController에 `internal void InterruptAttack()` 하나를 두고 5곳이 그것만 부른다. 형제 참조는 각 Awake에서 한 번 캐시한다(RequireComponent로 존재 보장).
- **효과**: 중복 5곳→1곳, 입력·스킬 경로의 GetComponent 호출 약 12곳 제거
- **작업량**: S

#### A-154 · low · 확인됨(confirmed) — 이동 속도 보정 Dictionary+enum이 실제로는 한 출처(평타)만 씀

- **위치**: `Assets/Scripts/Player/PlayerController.Movement.cs:62` (+관련: `Assets/Scripts/Player/PlayerSkillController.cs`)
- **분류**: over-engineering (출처 스윕: `player-combat:design`)
- **문제(왜)**: 이동 속도 감소 경로가 두 개(스탯 슬로우 vs 컨트롤러 보정)로 보여 새 디버프를 어디에 넣을지 헷갈린다. 같은 속도 공식 `stat.MOVESPEED * SpeedMultiplier * roomWalkScale`도 37·58·162줄에 세 번 반복되고 FollowSpeed(PlayerSkillController.cs:72)는 roomWalkScale을 빠뜨린다.
- **근거**: `enum SpeedModifierSource { MeleeAttack, Skill, Debuff }`(62-67), `Dictionary<SpeedModifierSource, float> _speedModifiers`(69), Set/Remove/SpeedMultiplier(71-96). Skill·Debuff 사용처 0건, Set/Remove 외부 호출 0건(MeleeCombatController만 MeleeAttack으로 호출). 슬로우는 CharacterStatus.MoveSpeedMultiplier가 별도로 처리.
- **검증 메모**: Movement.cs:62-96의 enum·Dictionary를 확인했다. Set/Remove를 부르는 곳은 MeleeCombatController.PlayerAttack.cs(MeleeAttack)뿐이고 Skill·Debuff는 쓰이지 않는다. 속도 공식은 37·58·162줄에서 반복된다. FollowSpeed(PSC:72)에는 roomWalkScale이 빠져 있지만, 질주는 정리된 방에서만 켜지므로 소환수가 조금 처지는 정도다.
- **고치는 법**: `float _attackWalkScale = 1f;` 하나와 `SetAttackWalkScale(float)`로 바꾸고 `CurrentMoveSpeed` 프로퍼티 하나로 세 공식을 모은다. FollowSpeed는 CurrentMoveSpeed를 쓴다.
- **효과**: 약 30줄→6줄, 속도 공식 4곳→1곳
- **작업량**: S

#### A-159 · low · 확인됨(confirmed) — PlayerEquipmentVisualController가 이벤트 구독과 매 프레임 폴링을 둘 다 함

- **위치**: `Assets/Scripts/Player/Animation/PlayerEquipmentVisualController.cs:41`
- **분류**: over-engineering (출처 스윕: `player-combat:design`)
- **문제(왜)**: 폴링만으로 변경이 모두 잡히므로 이벤트 구독·해제·파괴된 인스턴스 처리(66-89줄, ReferenceEquals 정규화)는 중복 복잡도다.
- **근거**: Update(41-53): 매 프레임 `RefreshInventorySubscription()` + `if (!_hasSynchronized || equipment != _lastEquipment || animationOverride != _lastOverride) SynchronizeEquipment();` 동시에 79줄 `_inventory.OnEquipmentUpdated += _equipmentUpdated;`
- **검증 메모**: PlayerEquipmentVisualController.cs:41-53의 Update가 매 프레임 RefreshInventorySubscription과 참조 비교로 SynchronizeEquipment를 부른다. :66-89에서 OnEquipmentUpdated 구독·해제와 ReferenceEquals 정규화를 한다. 폴링만으로 변경이 다음 Update에 잡히고, 이벤트가 주는 이득은 같은 프레임 반영 정도다. 중복 복잡도는 맞지만 해롭지는 않다.
- **고치는 법**: Update 폴링(참조 비교 2개)만 남기고 구독·해제·RefreshInventorySubscription·_equipmentUpdated를 지운다(또는 반대로 이벤트만 남기고 Update를 지운다).
- **효과**: 약 30줄 삭제
- **작업량**: S

#### A-170 · low · 개연(plausible) — HandPoseCatalog.TryGet이 Dictionary.Add로 캐시를 만들어, 중복·빈 프레임 하나에 예외가 나면 반쪽 캐시가 남는다

- **위치**: `Assets/Scripts/Player/Animation/HandPoseCatalog.cs:24` (+관련: `Assets/Editor/Equipment/HandPoseImporter.cs`, `Assets/Scripts/Player/PlayerHandAimController.cs`)
- **분류**: error-handling (출처 스윕: `player-combat:runtime`)
- **문제(왜)**: .handposes 파일에 같은 aseprite 경로가 두 번 들어가면 PlayerHandAimController.LateUpdate 첫 호출에서 ArgumentException이 한 번 난다. 그 뒤 프레임은 일부 포즈만 든 사전으로 조용히 동작해, 특정 프레임에서만 주먹이 사라지거나 원본 손이 그려진다.
- **근거**: HandPoseCatalog.cs:21-25 `if (byFrame == null) { byFrame = new Dictionary<Sprite, Pose>(poses.Length); foreach (var entry in poses) byFrame.Add(entry.frame, entry); }` — byFrame을 먼저 대입한 뒤 Add가 예외를 던지면 다음 호출부터 다시 만들지 않는다. HandPoseImporter.cs:23은 입력 경로의 중복을 없애지 않는다(:13의 의존성 수집만 Distinct).
- **검증 메모**: HandPoseCatalog.cs:21-25의 byFrame 선대입 후 Add 패턴은 맞다. 예외가 나면 반쪽 사전이 남는다. 그러나 중복 경로가 들어가면 임포터의 MakePart가 같은 식별자(guid_id_L/_R)로 ctx.AddObjectToAsset을 두 번 불러 임포트 단계에서 먼저 오류가 난다. .handposes는 Assets/Resources/PlayerHandPoses.handposes 하나뿐이다. 런타임까지 조용히 가는 경로는 확인하지 못했다.
- **고치는 법**: 지역 사전을 다 채운 뒤 대입하고 `byFrame[entry.frame] = entry`(null 건너뜀)를 쓴다. 임포터 경로 열거에 .Distinct()를 추가한다.
- **효과**: 데이터 실수 한 줄로 손 렌더가 반쯤 깨지는 경로가 없어진다.
- **작업량**: S

#### A-172 · low · 개연(plausible) — 코드와 어긋나거나 오해를 부르는 이름·주석

- **위치**: `Assets/Scripts/Player/PlayerController.Input.cs:92` (+관련: `Assets/Scripts/Player/MeleeCombatController.cs`, `Assets/Scripts/Player/PlayerController.cs`, `Assets/Scripts/Player/PlayerController.Movement.cs`, `Assets/Scripts/Combat/Projectile.cs`, `Assets/Scripts/Combat/DamageEventBus.cs`, `Assets/Scripts/Entities/CharacterHealth.cs`)
- **분류**: naming-docs (출처 스윕: `player-combat:design`)
- **문제(왜)**: 같은 이름의 이벤트를 시점이 다른데 구독하면 무적·회피된 타격에 반응하는 버그가 생긴다. 조회 함수의 부작용은 계획용 호출 뒤 대쉬 착지 복원 위치를 오염시킨다.
- **근거**: Input.cs:92 `OnGemTree`는 PouchUI를 연다(보석 트리 은퇴), :99 `OnHandSlot`은 SkillExplainUI를 토글한다(액션명 HandSlot·키 C). MeleeCombatController.cs:136 `IsAimingAttack => _ownsAnimationLock`. PlayerController.cs:321-329 `SetAttackAnimSpeed`의 summary·param(currentSpeed)은 걷기 속도 설명. Movement.cs:403-409 `GetSafeDashPosition`은 조회 이름이지만 `_lastSafeDashPosition`·`_dashLandingTracked`를 바꾼다(DashWallSweep.cs:107이 계획용으로 호출). …
- **검증 메모**: 이름·주석이 어긋난다는 부분은 직접 확인했다. Input.cs:92의 OnGemTree는 PouchUI를 연다. MeleeCombatController.cs:136에는 IsAimingAttack => _ownsAnimationLock이 있다. PlayerController.cs:321-325의 summary·param(currentSpeed)은 SetAttackAnimSpeed(float speed)의 동작과 맞지 않는다. Projectile.cs:34에 GuardInfo가 있고, BodyAnimationEventRelay.cs:7…
- **고치는 법**: GetSafeDashPosition 분리는 빼라(호출자가 모두 실제 대쉬다). OnGemTree·OnHandSlot을 바꾸려면 PlayerInput 프리팹의 m_MethodName도 함께 고쳐야 하니 메서드 이름은 두고 주석만 고쳐도 충분하다. CharacterHealth.OnDamageReceived→OnDamageAttempted, SetAttackAnimSpeed의 summary·param, BodyAnimationEventRelay 주석만 바로잡아라.
- **효과**: 이름 기반 오해와 같은 이름 이벤트 혼동 제거
- **작업량**: S

<a id="t11"></a>
### T11. NavMesh 영역 마스크와 착지 판정 통일

- **우선순위** 11 · **최고 심각도** medium · **작업량** M · **포함** 대표 4건 + 함께 보고됨 1건 = 5건 (high 0 · medium 4 · low 1 / 확인됨 1 · 개연 4)
- **무엇을 바꾸나**: SamplePosition과 CalculatePath에 NavMesh.AllAreas 대신 에이전트의 areaMask(UnsteppableArea 제외)를 쓴다. 엘리트 미니 돌진 찍기는 일반 돌진처럼 에이전트를 끄고 RestoreAgentAfterDash로 복구한다. 착지점은 SkillCombatUtil.GetSafeDestination으로 구한다.
- **왜(지금의 비용·위험)**: 소환수 경로가 물(UnsteppableArea)을 관통하도록 계산되어, 물가에서 끼었다가 순간이동한다. 보스의 WarpTo·집행 등장·돌진 복귀와 일반 적의 후퇴 목적지는 AllAreas로 샘플링한다. 그래서 에이전트가 금지한 물·구덩이에 내려설 수 있다. 엘리트 미니 돌진은 에이전트를 켠 채 transform을 직접 옮기고, 착지점의 구덩이와 벽을 검사하지 않는다.
- **어떻게**:
  1. 공용 `GroundAreas = NavMesh.AllAreas & ~(1 << NavMesh.GetAreaFromName("UnsteppableArea"))`나, agent.areaMask를 쓰는 NavMeshQueryFilter를 둔다.
  2. SummonFieldAgent, BoneMasterController, BaseAIPatternSO 후퇴의 AllAreas를 교체하고, 후퇴 샘플 반경은 약 1로 줄인다.
  3. MiniChargeStabRoutine을 'agent 끄기 → GetSafeDestination → RestoreAgentAfterDash' 순서로 바꾼다.
  4. 샘플링에 실패하면 원래 좌표 대신 현재 위치를 유지한다.
- **효과**: 소환수의 물가 끼임·순간이동(A-011), 보스·엘리트의 착지 위반(A-044·A-045·A-052), 후퇴 목적지 오류(A-194)를 없앤다.
- **선행·주의**: T01과 같은 SamplePosition 규칙을 쓴다. 방 프리팹의 NavMesh 영역 설정은 바꾸지 않는다.
- **검증**: -Suite Dungeon(튜토리얼·일반 던전·엘리트 아레나·보스 층), -Suite World(프리팹 오류), -Suite Combat. 직접 확인할 것: 물이 있는 방에서 소환수 연계와 엘리트 미니 돌진.

#### A-011 · medium · 확인됨(confirmed), 도달성 confirmed — 소환수 경로가 물(UnsteppableArea)을 관통하게 계산돼 물가에서 끼었다가 순간이동한다

- **위치**: `Assets/Scripts/Entities/Minion/SummonFieldAgent.cs:450` (+관련: `Assets/Scripts/Entities/BaseEntity.cs`, `Assets/Scripts/SOData/AIPatterns/DualSplitAIPatternSO.cs`)
- **분류**: bug (출처 스윕: `sweep-physics:sweep`)
- **문제(왜)**: 1. 소환수와 목표 사이에 물이 있으면 AllAreas 경로가 물 위를 직선으로 지난다. 2. Steer는 프레임마다 물 셀 진입을 막으므로 물가에서 멈춘다. 3. 1.2초 뒤 TrackStuck이 플레이어 곁으로 리콜한다. 4. 플레이어가 보기에 소환수가 목표를 못 쫓고 물가에서 버벅이다 플레이어 옆으로 순간이동한다. 반대편 적을 영영 못 친다.  적 에이전트와 소환수가 같은 지형을 다르게 해석하는 불일치다.
- **근거**: - SummonFieldAgent.cs:448-450 `NavMesh.SamplePosition(from, out NavMeshHit start, 1.5f, NavMesh.AllAreas)` … `NavMesh.CalculatePath(start.position, end.position, NavMesh.AllAreas, _path)` - :467 `Vector2 next = SkillCombatUtil.GetSafeDestination(me, step, step.magnitude);`. GetSafeDestination(SkillCombatUtil.cs:91 주석 '목적지가 물 단독 셀이면 … 착지점을 뒤로 당긴다')은 물 셀 진입을 거부한다. - :502-508 TrackStuck: `if (_stuckT…`
- **검증 메모**: SummonFieldAgent.cs:448-450에서 SamplePosition/CalculatePath가 모두 NavMesh.AllAreas를 쓴다(SettleAt:247도 같다). NavMeshAreas.asset의 UnsteppableArea 비용은 1이라 물을 가로지르는 경로가 우선 선택된다. Room_Normal 1의 'Unsteppable' 게임오브젝트(레이어 18)에 NavMeshModifier m_Area 3이 있고, 타일 376개가 들어 있다. BattleScene의 전역 타일맵에도 m_Area 3 모디파이어가 있다…
- **고치는 법**: SummonFieldAgent에 `static int GroundAreas => NavMesh.AllAreas & ~(1 << NavMesh.GetAreaFromName("UnsteppableArea"));`(또는 Awake에서 한 번 캐시)를 두고, TryBuildPath의 SamplePosition 2곳과 CalculatePath, SettleAt의 SamplePosition에서 NavMesh.AllAreas를 이것으로 바꾼다. 공용 헬퍼로 올리는 일은 쓰는 곳이 더 생길 때 해도 된다.
- **효과**: Room_Normal 7처럼 실내 물웅덩이가 있는 방에서 소환수가 물을 돌아가는 경로를 받는다. 물가에서 1.2초 멈춘 뒤 플레이어 곁으로 순간이동하던 현상이 사라진다.
- **작업량**: S

#### A-044 · medium · 개연(plausible) — 보스가 WarpTo·집행 등장·돌진 복귀에서 NavMesh.AllAreas로 샘플링해 에이전트가 금지한 UnsteppableArea(물·구덩이)에 내려설 수 있음

- **위치**: `Assets/Scripts/Entities/Enemy/BoneMasterController.cs:731` (+관련: `Assets/Scripts/SOData/AIPatterns/BoneMasterPhase2AIPatternSO.cs`, `Assets/Scripts/SOData/AIPatterns/EliteChargerAIPatternSO.cs`, `Assets/Scripts/Entities/BaseEntity.cs`)
- **분류**: bug (출처 스윕: `boss-ai:runtime`)
- **문제(왜)**: 샘플링은 에이전트가 걸을 수 없는 영역을 유효 지점으로 돌려줄 수 있다. 집행 패턴은 플레이어 옆 0.5 반경 후보를 고르므로 물가에 선 플레이어 옆 물 위로 보스가 나타날 수 있다. 이후 agent.Warp가 실패하거나 가장 가까운 허용 폴리곤으로 튀면서 위치가 어긋난다. 실제 결과는 플레이 모드 확인이 필요하지만 마스크 불일치 자체는 확정이다.
- **근거**: L731 `if (NavMesh.SamplePosition(pos, out NavMeshHit hit, 3f, NavMesh.AllAreas))`, BoneMasterPhase2AIPatternSO.cs:797 `NavMesh.SamplePosition(cand, out var hit, 0.5f, UnityEngine.AI.NavMesh.AllAreas)`, EliteChargerAIPatternSO.cs:967 `NavMesh.SamplePosition(entity.transform.position, out NavMeshHit navHit, 2f, NavMesh.AllAreas)`. 반면 BaseEntity.cs:212-213은 "UnsteppableArea (Index 3) 배제"를 하고, Boss Bo…
- **검증 메모**: 세 곳은 모두 확인했다. BoneMasterController.cs:731, P2:797, EliteCharger:967이 NavMesh.AllAreas로 샘플링한다. BaseEntity.cs:212-218은 에이전트 areaMask에서 UnsteppableArea(3)를 뺀다. 실제 방 프리팹에도 m_Area: 3 NavMeshModifier가 있다(Room_Boss.prefab:28760, Room_Elite, Room_Normal 1~7 등). 그래서 마스크 불일치는 실재한다. 하지만 본마스터가 쓰는 보스 방에 실제로 물·구덩…
- **고치는 법**: 세 곳 모두 `agent.areaMask`(또는 공용 `entity.NavAgent.areaMask`)를 넘긴다. 실패 시 원래 좌표 대신 현재 위치를 유지한다.
- **효과**: 보스·엘리트 순간이동이 일반 이동과 같은 지형 규칙을 따라 물·구덩이 위 등장과 튐이 없어진다.
- **작업량**: S

#### A-045 · medium · 개연(plausible) — 엘리트 미니 돌진 찍기가 NavMeshAgent를 켠 채 transform.position을 직접 옮기고, 착지점은 구덩이·물·NavMesh를 검사하지 않음

- **위치**: `Assets/Scripts/SOData/AIPatterns/EliteChargerAIPatternSO.cs:732` (+관련: `Assets/Scripts/SOData/AIPatterns/BoneMasterAIPatternSO.cs`, `Assets/Scripts/SOData/Define/AIPatternSO/AIPatternSO.cs`)
- **분류**: bug (출처 스윕: `boss-ai:runtime`)
- **문제(왜)**: 엘리트의 기본 공격 3종 중 하나라 자주 나온다. 에이전트 내부 위치와 transform이 어긋나면 착지 뒤 다음 Chase(SetDestination)에서 보스가 원래 경로 쪽으로 미끄러지거나 순간 이동하듯 튄다. 예고 원은 착지 지점에 그려지지만 몸은 다른 곳에서 다시 움직인다. 착지점이 Unsteppable(물·구덩이) 위면 몸이 들어갈 수 없는 지형에 내려앉고, 에이전트(UnsteppableArea는 areaMask에서 빠짐, BaseEntity.cs:212-213)가 가장 가까운 폴리곤으로 끌어당기면서 다시 튄다. 같은 파일의 일반 돌진(L862-869에서 에이전트 끔, L963-978 RestoreAgentAfterDash)과도 규칙이 다르다.
- **근거**: L732 `entity.transform.position = Vector2.Lerp(start, land, ...)`, L742 `entity.transform.position = land;`. 이 경로가 부르는 것은 StopNavAgent(isStopped·velocity만 바꿈, AIPatternSO.cs:108-116)뿐이고 에이전트를 끄거나 Warp하지 않는다. ResolveLandingPoint(L774-793)는 `LayerMask.GetMask("Wall", "Object")` CircleCast와 방 사각형 clamp만 한다. 같은 프로젝트의 BoneMasterAIPatternSO.cs:22-23은 "NavMeshAgent가 붙어있는 상태에서 entity.transform.position을 직…
- **검증 메모**: L732/L742에서 agent를 켠 채(StopNavAgent는 isStopped·velocity만 바꾼다. AIPatternSO.cs:108-116) transform.position을 직접 대입한다. BaseEntity는 updatePosition을 끄지 않으므로(L209-210은 rotation·upAxis만 끈다) agent가 transform을 자기 위치로 다시 맞춘다. ResolveLandingPoint(L774-793)는 Wall·Object CircleCast와 방 사각형 clamp만 하고 Water·Unsteppa…
- **고치는 법**: MiniChargeStabRoutine에서 NormalCharge와 같은 규칙을 쓴다. 체공 전에 `agent.enabled=false`, 끝에서 RestoreAgentAfterDash(entity, agent, wasEnabled)를 부른다. 착지점은 ResolveLandingPoint 대신 `SkillCombatUtil.GetSafeDestination(start, dir, miniChargeDistance, miniChargeCheckRadius)`로 구한 뒤 방 clamp만 남긴다. 그러면 예고 원도 확정된 지점에 그려진다.
- **효과**: 착지 뒤 튀는 현상과 구덩이·물 착지가 사라진다. 예고 원과 실제 몸·판정 위치가 항상 일치한다. 세 돌진류가 같은 에이전트 처리 규칙을 쓰게 된다.
- **작업량**: M
- **함께 보고됨**:
  - **A-052** · medium · 개연(plausible) — 엘리트 미니 돌진·본마스터 미끄러짐이 GetSafeDestination 없이 Wall|Object만 보고 이동한다. 위치 `Assets/Scripts/SOData/AIPatterns/EliteChargerAIPatternSO.cs:776`. 더한 관점: - 착지점 계산에 Unsteppable 콜라이더와 MapGenerator 지면 타일 검사가 없어, 물이나 낭떠러지 셀이 그대로 착지점이 된다. - 착지 뒤 에이전트나 Warp(AllAreas 3f 샘플)가 다른 점으로 끌어당겨 순간적으로 튀거나, Warp가 실패하면 물 위에 남는다. - 이 프로젝트의 규칙(순간이동은 SkillCombatUtil.GetSafeDestination 사용)을 보스 이동만 따르지 않는다.

#### A-194 · low · 개연(plausible) — 후퇴 목적지 샘플링이 AllAreas·넓은 반경을 써서 벽 너머나 물 위를 고를 수 있다

- **위치**: `Assets/Scripts/SOData/Define/AIPatternSO/BaseAIPatternSO.cs:294` (+관련: `Assets/Scripts/Entities/BaseEntity.cs`)
- **분류**: bug (출처 스윕: `enemy-ai:runtime`)
- **문제(왜)**: 벽 반대편 NavMesh나 물 영역을 고르면 부분 경로가 되거나 복도를 돌아가는 긴 경로가 되어, 원거리 적이 엉뚱한 곳으로 달리거나 제자리에서 버벅인다. 플레이어보다 더 멀어지는지도 검사하지 않는다.
- **근거**: :294 `if (NavMesh.SamplePosition(fleeTarget, out NavMeshHit hit, fleeDistance, NavMesh.AllAreas))`(반경 3.5). 에이전트는 BaseEntity.cs:213-218에서 UnsteppableArea를 areaMask에서 뺀다. 샘플 실패 시 :298이 NavMesh 밖 좌표를 그대로 돌려준다.
- **검증 메모**: BaseAIPatternSO.cs:294의 SamplePosition(fleeTarget, …, fleeDistance, NavMesh.AllAreas)과 :298의 샘플 실패 시 원래 좌표 반환은 코드에 있다. 호출은 OnFollow:91 한 곳(fleeStepDistance)뿐이다. BaseEntity.cs:213-217에서 비행층이 아닌 에이전트는 UnsteppableArea를 areaMask에서 뺀다. 방 프리팹에는 area 3 지정도 있다. 다만 부분 경로가 생겨도 :77의 retreatPathFinished(remaini…
- **고치는 법**: NavMeshQueryFilter{agentTypeID=agent.agentTypeID, areaMask=agent.areaMask}로 샘플링하고 반경을 약 1로 줄인다(DualSplit과 같은 필터 방식). Raycast 재시도는 필요해질 때 더한다.
- **효과**: 후퇴 경로 이상 동작 감소
- **작업량**: S

<a id="t12"></a>
### T12. '지금 있는 방' 찾기 단일화

- **우선순위** 12 · **최고 심각도** medium · **작업량** M · **포함** 대표 4건 + 함께 보고됨 4건 = 8건 (high 0 · medium 5 · low 3 / 확인됨 4 · 개연 4)
- **무엇을 바꾸나**: 방 찾기 4벌(BossAIPatternSO.GetCurrentRoom, DualSplit, EliteCharger.GetRoomMetrics 등)을 MapGenerator.Instance.CurrentRoom 우선으로 통일한다. RoomInstance에는 월드 크기 프로퍼티 하나를 둔다. 엘리트 충격파 반경은 방 꼭짓점까지의 거리로 계산하고, 분열체 생성은 DataManager.CreateUnit을 쓴다.
- **왜(지금의 비용·위험)**: RoomInstance.roomSize는 Grid 배율 0.5 때문에 월드 크기의 2배다. GetCurrentRoom은 그 값으로 Bounds를 만들고 정렬 없이 씬을 검색해서 엉뚱한 방을 돌려준다. 그 결과 엘리트 차저의 위치 클램프와 충격파 반경이 오염된다. 사자탈 분열체는 옆 방의 전투 이벤트에 등록될 수 있다. 그러면 분열체가 살아 있는데도 원래 방이 클리어된다. 충격파의 최대 반경은 방 반폭의 1.15배라 반대편 구석이 안전지대가 된다. 공격할 때마다 FindObjectsByType이 돈다.
- **어떻게**:
  1. RoomInstance에 `WorldSize`(roomSize × 타일맵 lossyScale)를 추가한다.
  2. GetCurrentRoom과 DualSplit의 방 탐색은 MapGenerator.Instance.CurrentRoom을 먼저 쓰고, 없을 때만 기존 검색을 한다.
  3. EliteCharger.GetRoomMetrics와 GetCurrentRoom이 같은 WorldSize를 쓰게 한다.
  4. 충격파 maxRadius = 중심에서 네 꼭짓점까지의 최대 거리 + 링 두께로 계산한다.
  5. DualSplit 분열체는 MinionData가 있으면 CreateUnit으로 만든다.
- **효과**: 방 오판 계열 medium 3건(A-020·A-046·A-028)과 함께 보고된 4건을 고친다. 공격마다 돌던 씬 전체 검색이 사라지고, 분열체 스폰 파이프라인의 중복이 없어진다.
- **선행·주의**: RoomInstance의 좌표 규칙(월드 중심은 +centerOffset, roomSize는 벽 두께를 포함한 2배 값)을 확인한다. MapGenerator.CurrentRoom이 OnPlayerEnteredRoom에서 갱신되는 시점(문 페이드 중)도 확인한다.
- **검증**: -Suite Dungeon(엘리트 아레나·보스 층, 같은 시드로 두 번 로드), -Suite Combat(돌진 엘리트 특수기). 생성 시간 비교가 필요하면 -Suite Performance(시드 907)도 돌린다.

#### A-020 · medium · 확인됨(confirmed) — BossAIPatternSO.GetCurrentRoom이 2배 크기 Bounds와 정렬 없는 씬 검색으로 엉뚱한 방을 돌려준다(엘리트 차저 클램프·충격파 반경 오염)

- **위치**: `Assets/Scripts/SOData/Define/AIPatternSO/BossAIPatternSO.cs:58` (+관련: `Assets/Scripts/Systems/MapGeneration/RoomInstance.cs`, `Assets/Scripts/SOData/AIPatterns/EliteChargerAIPatternSO.cs`)
- **분류**: bug (출처 스윕: `enemy-ai:runtime`)
- **문제(왜)**: Bounds가 월드 크기의 2배라 인접 방의 Bounds가 겹친다. 정렬 없는 결과의 첫 항목을 돌려주므로 이웃 방이 선택될 수 있다. 실사용 중인 엘리트 차저(해태)에서 '방 경계 안전장치' 클램프(784-792)가 무력해지고, 바닥 충격파 최대 반경이 방의 약 2배가 되어 파동이 방 밖까지 퍼지고 패턴 시간도 길어진다. 패턴마다 씬 전체를 검색하는 비용도 든다.
- **근거**: :56 `foreach (var room in FindObjectsByType<RoomInstance>(FindObjectsSortMode.None))` :58 `new Bounds(... new Vector3(room.roomSize.x, room.roomSize.y, 100f))`. RoomInstance.cs:195-197 `ponytail: 대신 roomSize 를 월드 크기처럼 쓰는 쪽(... BossAIPatternSO 의 방 Bounds)은 지금 2배로 크다`. 사용처 EliteChargerAIPatternSO.cs:474-476 `m.halfX = room.roomSize.x / 2f; ... m.bounds = new Bounds(m.center, new Vector3(room.roomSiz…`
- **검증 메모**: 코드 위치 일치(BossAIPatternSO.cs:54-65, :56 FindObjectsByType(None), :58 roomSize 그대로 Bounds). 방 프리팹 Grid는 실제로 localScale 0.5(Room_Elite.prefab:313788, Normal/Boss/Augment 동일)이고 RoomInstance.cs:191-197이 roomSize를 타일맵 로컬(셀) 크기로 두어 월드 크기의 2배가 됨을 직접 확인. MapGenerator는 층의 모든 방을 활성 상태로 두므로(비활성화는 RetireFloorRoo…
- **고치는 법**: GetCurrentRoom은 MapGenerator.Instance.CurrentRoom을 먼저 쓰고, 없을 때만 기존 검색으로 대체한다(엘리트 전투 중에는 플레이어가 같은 방에 있다). RoomInstance에 월드 크기 프로퍼티 하나(예: roomSize에 메인 타일맵 lossyScale을 곱한 값)를 추가하고 EliteCharger.GetRoomMetrics와 GetCurrentRoom의 Bounds가 이를 쓰게 한다. 반경이 절반이 되면 링 속도도 절반이 되므로, 현재 체감을 유지하려면 ChargerElitePattern의 slamWaveExpandTime(1.8)을 약 0.9로 함께 조정한다.
- **효과**: 엘리트 차저의 방 경계 클램프가 실제 방 안에서 작동하고, 충격파 링이 벽 안에서 끝난다. 링 속도는 의도대로 다시 조정할 수 있다. 패턴당 씬 전체 검색이 사라지고 이웃 방 오선택 가능성도 없어진다. 패턴 지속 시간은 원래 고정이라 바뀌지 않는다.
- **작업량**: S
- **함께 보고됨**:
  - **A-047** · medium · 개연(plausible) — '지금 있는 방' 찾기가 4벌이고 BossAIPatternSO.GetCurrentRoom은 2배 크기 Bounds로 엉뚱한 방을 고르거나 경계 보정이 무력화된다. 위치 `Assets/Scripts/SOData/Define/AIPatternSO/BossAIPatternSO.cs:56`. 더한 관점: 2배 Bounds는 이웃 방까지 덮어 FindObjectsByType의 비결정적 순서에 따라 옆 방이 반환될 수 있고, 맞는 방이어도 EliteChargerAIPatternSO.cs:476 `m.bounds`(roomSize-0.5)가 실제 방의 2배라 돌진의 '방 경계 안전장치'(910줄대)와 도약 목표 clamp(788줄)가 사실상 작동하지 않으며, 슬램 파동 최대 반경(1335줄)도 2배가 된다. 호출마다 씬 전체 RoomInstance를 할당·스캔한다.
  - **A-120** · low · 확인됨(confirmed) — 방 찾기·방 중심·탈출 거리 계산이 보스마다 복제되고 공격마다 FindObjectsByType 실행. 위치 `Assets/Scripts/SOData/Define/AIPatternSO/BossAIPatternSO.cs:56`. 더한 관점: 특수기·돌진마다 씬 전체 RoomInstance를 스캔한다. 방 기하 규칙(centerOffset, 벽 두께 포함 roomSize)이 바뀌면 12곳을 고쳐야 하고, 보스마다 경계 여백이 달라 같은 방에서 다르게 행동한다.
  - **A-195** · low · 개연(plausible) — 방 위치로 방을 찾는 기능이 없어 소비자마다 씬 전체 탐색이나 2배 박스 판정을 새로 만든다. 위치 `Assets/Scripts/SOData/Define/AIPatternSO/BossAIPatternSO.cs:56`. 더한 관점: AI 판단(GetTacticalPosition, GetRoomMetrics)마다 씬 전체 RoomInstance를 할당하고 탐색한다. 판정 박스도 roomSize 2배라 위 단위 문제를 그대로 물려받는다. MapGenerator는 이미 격자 위치(gridPosition, gridSpacing)를 알고 있어 O(1) 조회가 가능하다.

#### A-028 · medium · 확인됨(confirmed) — 엘리트 패턴3 충격파 최대 반경이 보스 위치와 무관하게 방 반폭×1.15라 반대편 구석이 안전지대가 됨

- **위치**: `Assets/Scripts/SOData/AIPatterns/EliteChargerAIPatternSO.cs:1335` (+관련: `Assets/Scripts/Combat/Boss/BossCombat.cs`)
- **분류**: bug (출처 스윕: `boss-ai:runtime`)
- **문제(왜)**: 파동의 중심은 보스지만 반경은 방 중심 기준의 반폭이다. 예를 들어 30×20 방에서 보스가 왼쪽 벽에서 5 떨어져 있으면 maxRadius는 17.25이고 오른쪽 벽까지는 25다. 반대편 띠와 구석에서는 파동이 닿지 않는다. 기획상 '대쉬로만 회피'인 패턴이 걷기만으로 공략된다. 보스는 직전 패턴에서 벽에 박혀 있을 때가 많아 실제로 자주 발생한다.
- **근거**: L1332 `Vector2 center = entity.transform.position;`, L1335 `float maxRadius = room.found ? Mathf.Max(room.halfX, room.halfY) * 1.15f : slamWaveFallbackMaxRadius;`. 헤더 툴팁 L176은 "패턴 3 - 바닥 충격파 (파동이 방 끝까지 퍼져나갑니다...)"라고 적는다.
- **검증 메모**: L1332 center = 보스 위치, L1334-1335 maxRadius = Max(halfX, halfY)*1.15는 인용대로다. GetRoomMetrics(462-477)의 halfX/halfY는 roomSize/2이고, roomSize는 RoomInstance.cs:197에서 타일맵 localBounds로 정해진다. BossCombat.ExpandingRing(151-178)은 반경이 maxRadius까지만 커지고 cur±thickness(0.9) 밖은 맞히지 않는다. 보스가 방 중앙에 있어도 정사각 방 구석까지는 half…
- **고치는 법**: `maxRadius`를 center에서 room.bounds 네 꼭짓점까지 거리 중 최댓값(+링 두께)으로 계산한다. 방을 못 찾았을 때만 slamWaveFallbackMaxRadius를 쓴다.
- **효과**: 보스 위치와 상관없이 파동이 방 끝까지 닿아 툴팁과 기획 의도(회피 수단은 대쉬뿐)가 지켜진다.
- **작업량**: S

#### A-046 · medium · 개연(plausible) — 사자탈 분열체가 옆 방 전투 이벤트에 등록돼 원래 방이 분열체가 살아 있는 채로 클리어될 수 있다

- **위치**: `Assets/Scripts/SOData/AIPatterns/DualSplitAIPatternSO.cs:48` (+관련: `Assets/Scripts/Managers/DataManager.cs`, `Assets/Scripts/Systems/MapGeneration/NormalRoomEvent.cs`, `Assets/Scripts/Systems/MapGeneration/MapGenerator.cs`)
- **분류**: bug (출처 스윕: `enemy-ai:runtime`)
- **문제(왜)**: 큰 방의 벽 근처에서 사자탈이 죽으면 옆의 작은 방 피벗이 더 가까울 수 있다. 그러면 분열체 두 마리가 옆 방의 Normal/Elite/BossRoomEvent에 등록된다. 원래 방은 1초 뒤 시체가 파괴되면 목록이 0이 되어 다음 웨이브를 부르거나 방을 클리어(문 열림·보상)하고, 분열체는 살아서 남는다. 또 사망마다 씬 전체 FindObjectsByType가 실행된다.
- **근거**: :48 `RoomInstance room = diedEntity.GetComponentInParent<RoomInstance>();`는 항상 null이다. 적은 DataManager.cs:191 `unit.transform.SetParent(null, false);` / :202 부모 없는 Instantiate로 생성되기 때문이다. 대체 경로 :53-63 `FindObjectsByType<RoomInstance>(...)` + `Vector2.Distance(diedEntity.transform.position, r.transform.position)`는 방 피벗과의 거리만 본다(centerOffset·크기 무시). 클리어 판정은 NormalRoomEvent.cs:157-173 `_activeEnemies.…`
- **검증 메모**: DualSplitAIPatternSO.cs:48·53-63 코드가 그대로 있다. 일반 스폰은 DataManager.CreateUnit(198-209)과 TakePreparedObject(191 SetParent(null))를 거쳐 부모가 없으므로 GetComponentInParent는 null이다. 튜토리얼 배치 적만 예외다. 대체 경로는 방 피벗과의 거리만 본다. 방 프리팹의 타일맵 bounds를 보면 피벗이 중심에서 크게 벗어나 있다. 예: Room_Normal 6은 origin(-11,-32), size 62x44로 중심이 피…
- **고치는 법**: 방 탐색을 `MapGenerator.Instance != null ? MapGenerator.Instance.CurrentRoom : null`(MapGenerator.cs:294, OnPlayerEnteredRoom으로 갱신)로 바꾸고 FindObjectsByType 루프를 지운다. 거리 기반 대체 경로는 두지 않는다.
- **효과**: 분열체가 다른 방에 등록되어 원래 방이 조기 클리어되거나 웨이브를 건너뛰는 일을 없애고, 사망마다 실행되던 씬 전체 FindObjectsByType를 제거한다.
- **작업량**: S
- **함께 보고됨**:
  - **A-049** · medium · 개연(plausible) — 사자탈이 죽을 때 방을 찾지 못해 모든 방을 검색하고, 원점 거리로 방을 골라 분열체를 엉뚱한 방에 등록할 수 있음. 위치 `Assets/Scripts/SOData/AIPatterns/DualSplitAIPatternSO.cs:53`. 더한 관점: 랜덤 웨이브로 나온 적은 부모가 없으므로 GetComponentInParent가 항상 실패한다. 그래서 사자탈이 죽을 때마다 모든 방을 검색한다.  가장 가까운 방을 고를 때 방 중심(transform.position + centerOffset)이 아니라 원점과의 거리를 쓴다. 방 가장자리에서 죽으면 이웃 방이 선택될 수 있다. 그러면 분열체가 다른 방의 이벤트에 등록되어: - (a) 현재 방은 원본이 파괴되는 순간 클리어되어, 분열체가 살아 있는데 문이 열린다. - (b) 이웃 방의 적 목록에는 분열체가 남는다.

#### A-113 · low · 확인됨(confirmed) — 분열체 생성이 DataManager.CreateUnit 스폰 파이프라인을 손으로 복제하고, 분열 대상을 데이터가 아닌 프리팹으로 가리킨다

- **위치**: `Assets/Scripts/SOData/AIPatterns/DualSplitAIPatternSO.cs:82` (+관련: `Assets/Scripts/Managers/DataManager.cs`, `Assets/Scripts/Systems/Growth/ActiveAugment.cs`)
- **분류**: duplication (출처 스윕: `enemy-ai:design`)
- **문제(왜)**: 스폰 규칙(증강 페널티 순서, 도착 연출, 준비 풀)이 바뀔 때마다 두 곳을 같이 고쳐야 하고 이미 주석으로 그 결합을 경고 중이다. 분열 대상이 프리팹이라 제작실에서 소형 사자 데이터를 복제·교체해도 분열체는 프리팹에 박힌 minionData만 쓴다.
- **근거**: 82-97: `Instantiate(prefab, spawnPos, ...)` → `splitEntity.Initialize(data); splitEntity.PlayArrival(data.tier);` → `ActiveAugment.ApplyToSpawnedEnemy(obj);` — DataManager.cs:198-209 CreateUnit과 같은 3단계(준비 풀 제외). DataManager.cs:204 주석: `분열체는 이 길을 안 거쳐 DualSplitAIPatternSO 가 따로 건다.` 에셋: Monster LionMask Pattern의 splitPrefabA/B guid(94222fd…/a5a554…)가 Enemy Small Lion/Small Mask 데이터의 minionPrefab과 동일…
- **검증 메모**: DualSplitAIPatternSO.cs:82-97은 Instantiate → Initialize(data) → PlayArrival → ActiveAugment.ApplyToSpawnedEnemy 순서다. DataManager.cs:198-209 CreateUnit과 같은 단계이고, DataManager.cs:204와 ActiveAugment.cs:129 주석이 이 결합을 명시한다. Monster LionMask Pattern의 splitPrefabA/B guid(94222fd…, a5a554…)는 Enemy Small Lion…
- **고치는 법**: 에셋 마이그레이션 없이 `var data = prefab.GetComponent<BaseEntity>()?.MinionData; obj = data != null ? GameManager.Instance.dataManager.CreateUnit(data, spawnPos) : Instantiate(prefab, spawnPos, Quaternion.identity);`로 바꾸고 수동 Initialize·PlayArrival·ApplyToSpawnedEnemy 세 줄과 두 예외 주석을 지운다. splitData 필드로 바꾸는 작업은 분열 대상을 제작실에서 고를 필요가 생기면 한다.
- **효과**: 스폰 경로를 하나로 줄이고 증강 순서 결합 주석 2곳을 제거한다.
- **작업량**: S

<a id="t13"></a>
### T13. 적 레지스트리 수명과 이벤트 팬아웃

- **우선순위** 13 · **최고 심각도** medium · **작업량** S · **포함** 대표 3건 + 함께 보고됨 3건 = 6건 (high 0 · medium 1 · low 5 / 확인됨 5 · 개연 1)
- **무엇을 바꾸나**: 사망 연출 중인 적을 OnDeath 시점에 CharacterStatus.ActiveEnemies에서 뺀다. 정적 목록과 방 진입 알림은 readonly로 막는다. 적의 CharacterStat은 플레이어 인벤토리의 OnMinionUpdated를 구독하지 않게 한다.
- **왜(지금의 비용·위험)**: 사망 연출 중인 적이 ActiveEnemies에 남는다. 소비자 6곳 이상이 각자 GetComponent+IsDead로 거르거나 거르지 못해서, '전투 중' 판정과 소환수 회피가 오염된다. 목록이 public 가변 정적 필드라 어느 코드든 통째로 덮을 수 있다. Space 교대 한 번에 적 수만큼 체력바 갱신이 돈다.
- **어떻게**:
  1. CharacterStatus.Init에서 이전 구독을 먼저 빼고 `stat.Health.OnDeath += Unregister`를 건다.
  2. 정적 필드를 readonly로 바꾼다.
  3. CharacterStat의 OnEnable/OnDisable 구독을 지우고, PlayerSkillController.SyncWithInventory에서 플레이어 Stat만 갱신한다.
  4. 소비자의 IsDead 필터는 남겨도 되지만 하나씩 지운다.
- **효과**: medium 1종(A-034·A-142)을 없앤다. 교대마다 적 수에 비례하던 갱신과 레지스트리 재할당 위험이 사라진다.
- **선행·주의**: 전염(ItemReactionDriver.OnDied)이 의존하는 순서, 즉 OnEntityDied가 OnDeath보다 먼저 불리는지 확인한다. T07의 3단계(사망 보장)를 먼저 하면 Unregister도 보장된다.
- **검증**: -Suite Combat, -Suite CombatPolish(혼전 성능). 아이템 반응은 -Suite Workshop(WorkshopItemCheck)으로 확인한다.

#### A-034 · medium · 확인됨(confirmed) — CharacterStatus.ActiveEnemies에 사망 연출 중인 적이 남아 소비자 6곳 이상이 각자 GetComponent+IsDead로 거르거나 못 거름

- **위치**: `Assets/Scripts/Entities/CharacterStatus.cs:100` (+관련: `Assets/Scripts/Systems/Growth/EquipmentInventoryManager.cs`, `Assets/Scripts/UI/State/PlayerStateUI.cs`, `Assets/Scripts/Player/PlayerSkillController.cs`, `Assets/Scripts/Entities/Enemy/MonsterDeathHandler.cs`)
- **분류**: structure (출처 스윕: `entities-minion:design`)
- **문제(왜)**: 마지막 적을 죽인 뒤 사망 연출 동안 장비의 '전투 중' 판정이 참으로 남고, 출혈 스택이 가득 찬 시체 때문에 스왑 게이지가 빛나며, 소환수가 시체를 피해 다닌다. 같은 '살아 있는 적' 필터가 파일마다 복제되고, 적마다 GetComponent를 반복한다.
- **근거**: 100-114: 목록에서 빠지는 시점은 `OnDisable() => Unregister()`뿐이다. MonsterDeathHandler는 사망 시 `behavioursToDisable`(Enemy.prefab:559 = EnemyController 하나)만 끄므로 CharacterStatus는 Destroy까지 약 1초 동안 목록에 남는다. 거르지 않는 소비자: EquipmentInventoryManager.cs:267-269 `LiveEnemyExists`('살아있는 적' 주석과 달리 null만 검사), PlayerStateUI.cs:472-473 `FullBurstReady`, SummonFieldAgent.cs:478 `Separation`. 각자 거르는 소비자: SummonFieldAgent.cs:5…
- **검증 메모**: CharacterStatus.cs의 실제 줄은 90(ActiveEnemies 선언), 100-114(OnEnable/OnDisable와 Register/Unregister)이다. 사망 경로를 따라갔다. CharacterHealth.cs:337 TriggerEntityDied → 338 Die → 384 OnDeath → 402 MonsterDeathHandler.Die. MonsterDeathHandler.Die(81-120)는 collidersToDisable, behavioursToDisable(Enemy.prefab:559 =…
- **고치는 법**: CharacterStatus.Init에서 이전 _stat.Health.OnDeath 구독을 먼저 빼고 `stat.Health.OnDeath += Unregister;`를 건다(재Init 때 이중 구독 방지). 전염(ItemReactionDriver.OnDied)은 OnEntityDied가 OnDeath보다 먼저 불려 그대로 동작한다. MonsterDeathHandler.Die를 CharacterHealth 없이 직접 부르는 경로(84줄 주석)는 OnDeath가 없으므로, 확실히 하려면 MonsterDeathHandler.Die에서도 루트의 CharacterStatus를 끄거나 Unregister한다. 그 뒤 SummonFieldAgent·PlayerSkillController의 IsDead 필터를 지운다(Invincible 검사는 남긴다).
- **효과**: 사망 연출 중 오판정 버그 3건을 없애고 중복 필터 약 4곳(약 12줄)과 적당 GetComponent를 삭제한다.
- **작업량**: S
- **함께 보고됨**:
  - **A-142** · low · 확인됨(confirmed) — 사망 연출 중인 적이 CharacterStatus.ActiveEnemies에 남아 '전투 중' 판정과 소환수 회피를 오염시킨다. 위치 `Assets/Scripts/Entities/CharacterStatus.cs:101`. 더한 관점: 죽은 적은 사망 애니메이션이 끝나 Destroy될 때까지(fallbackDelay 1초 이상) 목록에 남는다. 그 사이 장비 '전투 중' 버프가 계속 켜져 있고, 소환수는 시체를 피해 돌아가며, 소비자마다 따로 IsDead 필터를 넣어야 한다(PlayerSkillController와 ItemReactionDriver는 넣었고 다른 곳은 빠졌다). 정적 목록과 ReactionBurst 정적 이벤트에는 도메인 리로드를 끈 설정용 [RuntimeInitializeOnLoadMethod] 초기화도 없다(같은 프로젝트의 DashAfterimage:46, ItemReactionDriver:22는 둔다).

#### A-098 · low · 확인됨(confirmed) — CharacterStatus.ActiveEnemies가 public 가변 정적 List이고, 아이템 반응 드라이버가 타격마다 O(n) Contains와 GetComponent를 수행한다

- **위치**: `Assets/Scripts/Entities/CharacterStatus.cs:90` (+관련: `Assets/Scripts/Systems/Growth/ItemReactionDriver.cs`)
- **분류**: performance (출처 스윕: `sweep-statics:sweep`)
- **문제(왜)**: 혼전(적 수십 마리 + 소환수 다단 히트)에서 모든 타격이 '목록 선형 탐색 + 컴포넌트 조회 2회'를 거친다. 퍼뜨리기와 전염은 적마다 GetComponent를 다시 부른다. 목록이 public 가변 필드라 누구든 재할당하거나 Clear할 수 있어 등록 불변식(OnEnable/OnDisable 대칭)이 보장되지 않는다.
- **근거**: L90 `public static List<CharacterStatus> ActiveEnemies = new List<CharacterStatus>();`(readonly 아님, 외부 22곳 참조). ItemReactionDriver.cs:51 `if (pouch == null || status == null || !CharacterStatus.ActiveEnemies.Contains(status)) return;`는 모든 OnAttackHitResolved마다 실행된다. L39 StatusOf는 GetComponent와 GetComponentInParent를 쓰고, L43 Alive는 적마다 GetComponent를 쓴다. L110 Sort 람다와 L112 `scratch.ToArray()`는 처치마다 할…
- **검증 메모**: CharacterStatus.cs:90에 readonly가 아닌 public static List가 있다. ItemReactionDriver.cs:51의 OnHit은 타격마다 Contains를 부르고, L39 StatusOf와 L43 Alive는 GetComponent 계열을 쓴다. L110 Sort 람다와 L112 ToArray도 그대로 있다. 다만 적은 수십 마리 수준이라 선형 탐색 비용은 미미하다. 성능보다는 정리할 거리에 가깝다.
- **고치는 법**: 우선 필드를 readonly로 바꾸는 것으로 충분하다(재할당 방지). Contains는 프로파일에서 실제로 보일 때만 등록 플래그로 바꾼다.
- **효과**: 타격당 O(적 수) 탐색과 컴포넌트 조회가 상수 시간으로 줄고, 전역 적 목록의 무결성이 타입으로 보장된다.
- **작업량**: S
- **함께 보고됨**:
  - **A-204** · low · 개연(plausible) — 전역 적 레지스트리와 방 진입 알림이 쓰기 가능한 public static 필드라 아무 코드나 통째로 덮어쓸 수 있다. 위치 `Assets/Scripts/Entities/CharacterStatus.cs:90`. 더한 관점: `ActiveEnemies = new ...`나 `OnPlayerEnteredRoom = handler` 한 줄이면 전역 레지스트리나 구독자 전체(MapGenerator·CameraRoomBounds·ItemPouch)가 조용히 사라지는데 컴파일러가 막지 않는다. 또 순회 중 피해 → 사망 → OnDisable → Remove가 일어나면 InvalidOperationException이 난다. 지금은 복사본을 떠야 한다는 사실을 호출자마다 기억해야 한다(PixelRenderBenchmark.cs:546 주석).

#### A-100 · low · 확인됨(confirmed) — 적을 포함한 모든 CharacterStat이 소환수 갱신 이벤트를 구독해 Space 교대 한 번에 적 수만큼 체력바 갱신이 돈다

- **위치**: `Assets/Scripts/Entities/CharacterStat.cs:211` (+관련: `Assets/Scripts/Systems/Growth/InventoryManager.cs`, `Assets/Scripts/Entities/CharacterHealth.cs`, `Assets/Scripts/Player/PlayerSkillController.cs`)
- **분류**: performance (출처 스윕: `sweep-events:sweep`)
- **문제(왜)**: 적의 최대 체력은 소환수와 상관이 없다. 그런데 교대(Space)·장착·진화·로드가 일어날 때마다 살아 있는 모든 적·NPC·소환수에서 SetHP→UpdateHPBar(WorldHPBar fillAmount, BossHPBarUI 문자열 생성, 카운터 게이지 등)가 같은 프레임에 동기로 실행된다. 수십 마리가 섞인 혼전에서는 교대하는 프레임에 비용이 몰린다. 또 구독 여부가 OnEnable 시점에 Instance가 있었는지에 달려 있다. GameManager.Awake→Initialize보다 먼저 켜진 씬 배치 액터는 영영 구독하지 않으므로, '교대 뒤 최대 체력 클램프'가 객체마다 다르게 동작한다. 지금은 해제 대상이 비대칭인 문제를 InventoryManager.OnDestroy의 `OnMinionUpdated = null`(:260)이 일괄로 덮고 있다.
- **근거**: CharacterStat.cs:211 `InventoryManager.Instance.OnMinionUpdated += RefreshFinalStats;`가 OnEnable에서 조건 없이 구독한다. 이벤트를 받으면 :234 `Health.SetHP(Health.CurHP);`를 거쳐 CharacterHealth.cs:431 `UpdateHPBar?.Invoke();`가 호출된다. 발행 경로는 InventoryManager.cs:92 `OnMinionUpdated?.Invoke();`(SetActiveSummonSlot)이고, 이것을 PlayerSkillController.cs:197(TrySwapSummon)이 부른다. 구독은 OnEnable 시점에 `if (InventoryManager.Instance !…`
- **검증 메모**: 구독은 CharacterStat.cs:207-221, 처리는 :226-236에 있고, SetHP→UpdateHPBar는 CharacterHealth.cs:427-431이다. 발행은 InventoryManager.cs:92-93 SetActiveSummonSlot이며, PlayerSkillController.cs:197(TrySwapSummon)이 이것을 부른다. 경로 자체는 맞다. 다만 비용 주장은 과장이다. 교대는 쿨다운이 있는 드문 이벤트이고 매 프레임 일어나는 핫패스가 아니다. 구독자도 가볍다. WorldHPBar fill, …
- **고치는 법**: CharacterStat의 OnEnable/OnDisable 구독을 지운다. 이미 OnMinionUpdated를 구독하는 PlayerSkillController.SyncWithInventory에서 플레이어 `Stat`의 클램프를 한 번 호출한다. 아군 소환수에도 필요하면 `!IsEnemy`일 때만 구독한다. 최대 체력이 실제로 바뀐 경우에만 SetHP한다.
- **효과**: 교대할 때 적 수만큼 실행되던 의미 없는 SetHP/UpdateHPBar 호출이 없어진다. 체감 성능의 변화는 미미하다.
- **작업량**: S
- **함께 보고됨**:
  - **A-144** · low · 확인됨(confirmed) — 모든 적의 CharacterStat이 플레이어 인벤토리 이벤트 OnMinionUpdated를 구독하지만 처리 내용은 사실상 아무것도 안 함. 위치 `Assets/Scripts/Entities/CharacterStat.cs:207`. 더한 관점: 방 안 적 수만큼 플레이어 인벤토리 이벤트에 델리게이트가 붙고, 소환수 교대나 아이템 수량 변경마다 모든 적의 HP 바가 갱신된다(SetHP → UpdateHPBar). InventoryManager가 OnEnable 뒤에 생기면 구독이 빠진다. 적은 MAXHP가 인벤토리와 무관하다.

<a id="t14"></a>
### T14. 소환수 필드 에이전트와 시전자 견고화

- **우선순위** 14 · **최고 심각도** medium · **작업량** L · **포함** 대표 8건 + 함께 보고됨 4건 = 12건 (high 0 · medium 2 · low 10 / 확인됨 8 · 개연 4)
- **무엇을 바꾸나**: SummonFieldAgent의 행동 루틴을 예외에 견디게 하고, 연계 카운터는 정리 블록에서 되돌린다. 큰 적과의 간격 보정용 반지름은 대상의 몸에서 계산한다. 애니메이터가 없는 시전자의 수명은 시전 시간에 맞춘다. MinionSkillCaster의 정리는 네 가지다. 클립·이벤트 조회는 컨트롤러 기준 정적 캐시로, 판정창 콜백 람다는 헬퍼 하나로 바꾸고, 쓰지 않는 태그 모드·페이즈 이동·AttachVisual은 퇴역시킨다. '스왑 범위 안 적' 탐색은 한 벌로 합친다. 매 프레임 GetComponent와 OverlapCircleAll 할당은 캐시와 NonAlloc으로 바꾼다.
- **왜(지금의 비용·위험)**: ActionRoutine에는 예외 보호가 없다. 행동 하나가 예외를 내면 _linkCount와 _moving이 줄지 않아, 소환수가 남은 런 내내 숨은 채 멈춘다. BodyRadius가 항상 0이라 보스 같은 큰 적과 겹친다. 애니메이터가 없는 그림은 시전체가 3초 남고, 그동안 필드 소환수가 숨는다. 자동 공격마다 시전 GameObject를 만들고 클립 배열을 반복 할당한다. 데이터 14개 중 어느 것도 쓰지 않는 모드가 약 130줄이다.
- **어떻게**:
  1. perform 호출을 try/catch로 감싸 정리 코드가 항상 돌게 한다.
  2. FindTarget에서 `_targetRadius`를 계산한다.
  3. PlaySequenced의 애니메이터 없는 분기에 `SetLifetime(castDuration + DESPAWN_TAIL)`을 넣는다.
  4. RuntimeAnimatorController를 키로 하는 정적 캐시를 둔다.
  5. 판정창 콜백은 HitBoxCallbacks 헬퍼 하나로 만든다.
  6. damageState 태그 모드, effectState, AnimPhase 이동, AttachVisual을 지운다. MinionAnimSet의 해당 필드는 Legacy에 보관한다.
  7. 적 탐색을 LiveEnemiesInRange와 CanBurst(requireFull) 하나로 합친다.
  8. _owner의 컴포넌트를 캐시하고, OverlapCircle은 NonAlloc으로 바꾼다.
- **효과**: '소환수가 영구히 숨는' 잠재 버그 2종(A-043·A-215, A-139·A-218)을 없애고, 보스전 간격 보정을 복구한다. MinionSkillCaster에서 약 130줄을 지우고, 자동 공격마다 반복되던 배열 할당을 없앤다.
- **선행·주의**: 6단계는 MinionAnimSet의 [WorkshopReadOnly] 필드를 지우므로 제작실 소환수 화면의 표시와 DATA 키를 확인한다. 풀링(A-097)은 프로파일에서 스파이크가 보일 때만 한다.
- **검증**: -Suite Combat(SummonCombatPlaytest, 가상 입력이 도착한 실행만 입력 경로 검증으로 집계), -Suite CombatPolish(펫 소환·혼전 성능), -Suite Workshop(WorkshopMinionCheck). 필드를 퇴역시키면 -Suite ProjectContent도 돌린다.

#### A-033 · medium · 확인됨(confirmed) — SummonFieldAgent.BodyRadius가 항상 0이라 큰 적(보스)과의 간격 보정이 동작하지 않는다

- **위치**: `Assets/Scripts/Entities/Minion/SummonFieldAgent.cs:386`
- **분류**: bug (출처 스윕: `entities-minion:runtime`)
- **문제(왜)**: CharacterStatStuff 아래에는 콜라이더가 없어서 BodyRadius가 언제나 0이다. :345 `gap = MinEnemyGap + BodyRadius(...)`가 덩치를 반영하지 못해 소환수가 Bone Master 같은 큰 적의 스프라이트 안으로 파고들어 때리고, 물러남(_backingOff) 판정도 작은 적 기준으로 돈다. 주석('덩치 큰 적은 콜라이더 크기만큼 더 띄운다')과 실제 동작이 다르다.
- **근거**: :541 `targetTransform = enemy.transform;`에서 enemy는 CharacterStatus이므로 자식 CharacterStatStuff다. :386 `var body = enemy.GetComponentInChildren<Collider2D>();`. Enemy.prefab에서 CircleCollider2D(:385-391)는 루트 'Enemy'(1841339908024047631)에 있고 CharacterStatStuff의 Transform은 `m_Children: []`(:1445)다.
- **검증 메모**: SummonFieldAgent.cs:541 `targetTransform = enemy.transform`(CharacterStatus), 386 `enemy.GetComponentInChildren<Collider2D>()`, 345 gap 계산을 확인했다. CharacterStatus(guid 3504e5b7…)가 붙은 프리팹은 Enemy.prefab과 Player Melee뿐이다. Enemy.prefab에서 이 컴포넌트는 CharacterStatStuff(7801305212508034253, m_Children: [], 144…
- **고치는 법**: FindTarget에서 대상을 정할 때 `var body = enemy.GetComponentInParent<BaseEntity>()?.GetComponent<Collider2D>();`로 반지름을 한 번 계산해 `_targetRadius`에 저장하고(ClearTarget에서 0으로), BodyRadius 호출을 이 필드로 바꾼다. 위치 기준(_targetTransform)은 그대로 둔다. 고친 뒤 큰 적은 gap이 커지는데, 마무리 일격 판정 위치(MeleeCombatController.cs:176 boxOffset = summonAttackDistance 기준)가 큰 적의 피격 원에 닿는지 Bone Master에서 확인한다.
- **효과**: 보스·엘리트와 겹치는 현상이 사라진다. 교전 중 매 프레임 하던 GetComponentInChildren 1회가 0회로 줄어든다.
- **작업량**: S

#### A-043 · medium · 개연(plausible) — SummonFieldAgent.ActionRoutine에 예외 보호가 없어 행동 하나가 예외를 내면 소환수가 남은 런 내내 숨은 채 멈춤

- **위치**: `Assets/Scripts/Entities/Minion/SummonFieldAgent.cs:577` (+관련: `Assets/Scripts/Player/PlayerSkillController.cs`)
- **분류**: error-handling (출처 스윕: `entities-minion:design`)
- **문제(왜)**: perform()(MeleeCombatController.CastSummonBasicAttack, MinionSkillSO.Execute, MeleeDodgeController.CastSummonDashAttack)이 예외를 던지면 코루틴이 죽어 `_linkCount`가 영원히 1 이상으로 남는다. 그러면 IsLinking이 항상 참이라 AI가 멈추고, 그림은 SetActive(false)인 채 남는다. `_moving`이 참으로 남으면 이후 모든 연계가 WaitWhile에서 영원히 기다린다. 스킬 데이터 하나의 NRE가 그 런의 소환수를 통째로 잃게 만든다.
- **근거**: 579 `_linkCount++;` → 601 `if (_visual != null) _visual.SetActive(false);` → 602 `MinionSkillCaster caster = perform != null ? perform() : null;` → ... 622 `_linkCount--;`. 588/597의 `_moving = true/false`도 같은 코루틴 안에 있다. Update 149 `if (IsLinking) return;`, 585 `if (_moving) yield return new WaitWhile(() => _moving);`.
- **검증 메모**: SummonFieldAgent.cs 577~624의 코드는 인용과 같다(579 _linkCount++, 600 _castCount++, 601 _visual.SetActive(false), 602 perform(), 611 _castCount--, 622 _linkCount--). 이 파일과 MeleeCombatController·MeleeDodgeController·MinionSkillSO·MinionSkillCaster·PlayerSkillController 어디에도 try/catch가 없다. OnDisable 같은 정리 코드도…
- **고치는 법**: 가장 작은 근본 수정은 602의 perform 호출 하나만 감싸는 것이다: `MinionSkillCaster caster = null; try { caster = perform?.Invoke(); } catch (Exception e) { Debug.LogException(e); }`. 이렇게 하면 예외가 나도 코루틴이 이어져 611·614·622의 정리가 그대로 실행된다. 외부 코드를 부르는 곳은 이 호출 하나뿐이다. 그래서 본문 전체를 try/finally로 감쌀 필요가 없고, _moving을 되돌릴 필요도 없다.
- **효과**: perform 예외 한 번이 소환수를 은신·정지 상태로 고정하는 경로를 없앤다. 예외는 로그에 남는다. 바뀌는 코드는 2줄 정도다.
- **작업량**: S
- **함께 보고됨**:
  - **A-215** · low · 개연(plausible) — 소환수 필드 에이전트의 연계 카운터(_linkCount/_castCount/_moving)가 코루틴 중단·예외 시 감소하지 않아 소환수가 영구히 숨고 멈춘다. 위치 `Assets/Scripts/Entities/Minion/SummonFieldAgent.cs:579`. 더한 관점: perform()(CastSummonBasicAttack 또는 스킬 시전)이 예외를 던지거나 이 코루틴이 StopAllCoroutines나 비활성화로 끊기면 카운터가 1에 고정된다. 그러면 소환수 그림이 꺼진 채 Update가 매 프레임 바로 return해 자동공격·추적·벤치가 모두 멈춘다. `_moving=true`가 남으면 이후 모든 연계가 `WaitWhile(() => _moving)`에서 무한 대기한다. 복구 경로는 장착 변경(SyncWithInventory가 Destroy 후 재생성)뿐이다.

#### A-060 · low · 확인됨(confirmed) — 매 프레임·매 시전 GetComponent 반복과 할당(필드 에이전트, 애니 잠금, 상호작용 탐색)

- **위치**: `Assets/Scripts/Entities/Minion/SummonFieldAgent.cs:517` (+관련: `Assets/Scripts/Player/PlayerController.cs`, `Assets/Scripts/Player/MeleeCombatController.cs`, `Assets/Scripts/Player/PlayerController.Interaction.cs`, `Assets/Scripts/Entities/Enemy/BoneMasterController.cs`)
- **분류**: performance (출처 스윕: `sweep-stateflags:sweep,sweep-perf:sweep,entities-minion:design`)
- **문제(왜)**: 개별 비용은 작지만 혼전(소환수 2, 적 다수)에서 Update마다 쌓인다. OverlapCircleAll은 매 프레임 GC 할당을 만든다. FindObjectsByType<Transform>은 씬 전체 트랜스폼을 할당·순회해 보스 패턴 취소 순간 스파이크가 생긴다. 이미 캐시된 필드가 있는데 다시 찾는 것은 일관성 문제이기도 하다.
- **근거**: SummonFieldAgent.cs:517 `var player = _owner.GetComponent<PlayerController>();`(CanFight, 에이전트마다 매 Update), 548 `var melee = _owner.GetComponent<MeleeCombatController>();`. PlayerController.cs:371 `var melee = GetComponent<MeleeCombatController>();`(이미 _melee 캐시가 있다). MeleeCombatController.cs:73/220 `_player.GetComponent<PlayerSkillController>()`. PlayerSkillController.cs:181/192에서 매 교대 GetCompone…
- **검증 메모**: 인용한 코드는 모두 있다: SummonFieldAgent.cs:517(CanFight, 392행 Update 경로), 548, PlayerController.cs:371(_melee 캐시가 있는데 GetComponent를 다시 부름), PlayerController.Interaction.cs:33(Update마다 OverlapCircleAll 할당), BoneMasterController.cs:839 FindObjectsByType<Transform> 이름 스캔. 하지만 필드 에이전트는 최대 2개라 '혼전 프레임당 GetCompon…
- **고치는 법**: _owner의 PlayerController·MeleeCombatController를 Spawn 시 캐시하고, PlayerController.CanChangeAnimState는 `_melee`를 쓴다. OverlapCircle은 ContactFilter2D와 미리 할당한 배열(NonAlloc)로 바꾼다. 텔레그래프는 생성 시 정적 HashSet에 등록하고 정리할 때 그 집합만 순회한다.
- **효과**: 매 프레임 OverlapCircleAll 배열 할당 1회와 GetComponent 몇 회가 사라지고, 보스 패턴 취소 때 씬 전체 트랜스폼 스캔이 없어진다. 측정 가능한 프레임 개선은 기대하기 어렵다.
- **작업량**: S
- **함께 보고됨**:
  - **A-155** · low · 확인됨(confirmed) — 상호작용 탐색이 매 프레임 OverlapCircleAll로 배열을 새로 할당함. 위치 `Assets/Scripts/Player/PlayerController.Interaction.cs:33`. 더한 관점: 마을·던전 내내 프레임마다 GC 할당이 생긴다(대상 수만큼 커짐). 같은 파일들에서 이미 NonAlloc 패턴(cornerHits, aimCandidates)을 쓰고 있어 일관성도 깨진다.

#### A-097 · low · 확인됨(confirmed) — 소환수 자동 공격마다 시전 GameObject와 캐릭터 그림 프리팹을 Instantiate/Destroy하고, 클립·이벤트 배열을 반복 할당함

- **위치**: `Assets/Scripts/Entities/Minion/MinionSkillCaster.cs:164` (+관련: `Assets/Scripts/Player/MeleeCombatController.cs`, `Assets/Scripts/Entities/Minion/SummonFieldAgent.cs`, `Assets/Scripts/SOData/Define/Skill/AnimPhase.cs`, `Assets/Scripts/Player/MeleeDodgeController.cs`, `Assets/Scripts/Player/PlayerSkillController.cs`)
- **분류**: performance (출처 스윕: `sweep-perf:sweep`)
- **문제(왜)**: 자동 공격은 전투 내내 주기적으로 반복되는 경로인데, 한 번 공격할 때마다 다음이 모두 일어난다. - 이름 문자열로 GameObject를 만든다. - Animator·SpriteRenderer·EntitySoundSet·VisualSquashStretch·YSortableObject가 붙은 캐릭터 프리팹을 통째로 생성해 Awake/OnEnable 비용을 치른다. - 히트박스 프리팹을 생성한다. - 클로저 2~4개와 SequenceTags 배열을 할당한다. - 이벤트 판정 함수가 각각 animationClips 배열(호출마다 새 배열), clip.events(AnimationEvent 객체 복사), clip.name(문자열)을 새로 만든다. - 그림 프리팹의 YSortableObject가 등록되고 해제되면서 WorldDepthOrder 전체 재정렬이 두 번 일어난다.
- **근거**: 생성·파괴: - L63 `var go = new GameObject($"MinionCaster_{(data != null ? data.minionName : "?")}");` - L148·L164 `Instantiate(visual, transform.position, Quaternion.identity, transform);` - L91 `Destroy(gameObject);`  클립 스캔과 할당: - L208·L211·L228·L229·L232에서 HasEvent를 반복 호출한다. - L465·L477·L496·L525·L552·L572에서 `anim.runtimeAnimatorController.animationClips`와 `c.events`를 매번 새로 읽는다. - L172·L174에서 클로저를 만…
- **검증 메모**: 인용 코드는 모두 그 자리에 있다. MinionSkillCaster.cs L63에서 new GameObject, L148·L164에서 Instantiate(visual), L91에서 Destroy를 한다. L208·L211·L228·L229·L232는 HasEvent이고 L172·L174는 클로저다. AnimPhase.cs L91 근처의 SequenceTags도 list.ToArray()로 배열을 만든다. 호출 경로도 확인했다. MeleeCombatController.cs:182 Spawn과 L191 히트박스 Instantiate는…
- **고치는 법**: 풀링은 보류한다(프로파일러에서 2초 주기 스파이크가 보일 때 추가). 가장 작은 수정은 다음과 같다. 1) HasEvent·CountEvents·FirstClipName·ClipLength·ComputeEventSpan가 매번 animationClips/events를 다시 읽지 않도록, RuntimeAnimatorController를 키로 한 정적 캐시(클립 이름→길이·이벤트 목록)를 한 번 계산해 쓴다. 2) MinionAnimSet.SequenceTags 결과를 필드에 캐시한다. 제작실에서 편집할 수 있으므로 에디터·LEVEL_WORKSHOP에서는 OnValidate나 초안 적용 시점에 캐시를 비운다.
- **효과**: 자동 공격 1회(2초 주기)마다 생기던 클립 배열·이벤트 배열·문자열 할당이 사라진다. Instantiate 2~3회와 깊이 재정렬은 그대로 남는다.
- **작업량**: M
- **함께 보고됨**:
  - **A-149** · low · 확인됨(confirmed) — 애니메이션 클립·이벤트 스캔 헬퍼가 7개 이상 중복되고, 매 호출마다 animationClips 배열을 새로 할당함. 위치 `Assets/Scripts/Entities/Minion/MinionSkillCaster.cs:462`. 더한 관점: RuntimeAnimatorController.animationClips는 호출할 때마다 새 배열을 반환한다. 소환수 자동 공격·스킬·대쉬마다 배열 10~20개가 할당되고, 이름은 선형 문자열 비교로 찾는다. 이벤트 판정 규칙(이름 Contains인지 == 인지, 시퀀스 필터를 거는지)이 사본마다 조금씩 달라(BaseEntity는 `clip.name.Contains`, MinionSkillCaster는 `==`) 같은 클립을 두 시스템이 다르게 해석할 수 있다.

#### A-139 · low · 확인됨(confirmed) — 애니메이터가 없는 그림의 PlaySequenced 경로는 수명을 다시 잡지 않아 시전체가 3초 남고, 그동안 필드 소환수가 숨음

- **위치**: `Assets/Scripts/Entities/Minion/MinionSkillCaster.cs:180` (+관련: `Assets/Scripts/Entities/Minion/SummonFieldAgent.cs`)
- **분류**: bug (출처 스윕: `entities-minion:design`)
- **문제(왜)**: 애니메이터 없는 임시 소환수 그림이 들어오면 공격마다 3초 동안 인형이 마지막 자세로 서 있고 필드 소환수는 숨은 채 AI가 멈춘다.
- **근거**: 180-184 `if (anim == null || anim.runtimeAnimatorController == null) { onHitWindow?.Invoke(hitWindow, true); return vfx; }` — 137의 visual==null 경로와 달리 `SetLifetime(castDuration + DESPAWN_TAIL)`이 없어 Spawn의 `DEFAULT_LIFETIME = 3f`가 유지된다. SummonFieldAgent.cs:606-610 `while (caster != null) { ... yield return null; }`.
- **검증 메모**: 180-184 분기는 SetLifetime 없이 return한다. 137(visual==null)과 202에는 있다. DEFAULT_LIFETIME=3f(24, 73)가 유지되고, SummonFieldAgent 601-610은 caster가 사라질 때까지 _visual을 숨긴 채 기다린다. 현재 소환수 외형에 Animator가 없는 것이 있는지는 확인하지 않았다. 새 임시 외형이 들어올 때만 생기는 엣지 케이스다.
- **고치는 법**: 그 분기에도 `SetLifetime(castDuration + DESPAWN_TAIL);`를 추가한다.
- **효과**: 1줄 추가로 엣지 케이스의 3초 정지를 없앤다.
- **작업량**: S
- **함께 보고됨**:
  - **A-218** · low · 개연(plausible) — 소환수 시전자가 애니메이터 없이 생성되면 즉시 끝나도 기본 수명 3초를 유지해, 필드 소환수가 3초간 숨은 채 연계에 묶인다. 위치 `Assets/Scripts/Entities/Minion/MinionSkillCaster.cs:182`. 더한 관점: 애니메이션이 없는 소환수 데이터(새로 만든 소환수, 그림 미연결 상태의 제작실 시험)는 판정이 즉시 끝나도 3초 동안 소환수가 사라진 채 아무 행동도 하지 않는다. 자동공격 간격보다 길면 소환수 DPS가 사실상 0이 된다.

#### A-150 · low · 확인됨(confirmed) — PlaySequenced의 콜백 계약 때문에 호출부마다 같은 '판정창 열기' 람다가 복제됨

- **위치**: `Assets/Scripts/Entities/Minion/MinionSkillCaster.cs:119` (+관련: `Assets/Scripts/Player/MeleeCombatController.cs`, `Assets/Scripts/SOData/Define/Skill/ConcreteSkills/MinionActionSkillSO.cs`)
- **분류**: duplication (출처 스윕: `entities-minion:design`)
- **문제(왜)**: '연속 틱인가 이벤트당 펄스인가'라는 판정 규약은 MinionSkillCaster가 정의하는데, 그 규약을 히트박스 설정으로 바꾸는 일은 호출부 2~3곳이 각자 다시 구현한다. 한 곳만 고치면(MinionActionSkillSO는 `Mathf.Max(0.05f, window)`로 하한을 두고 MeleeCombatController는 두지 않는다) 평타와 스킬의 다단히트가 서로 다르게 동작한다.
- **근거**: MinionSkillCaster.cs:117-120 `PlaySequenced(MinionAnimSet animSet, float castDuration, float hitWindow, int hitCount, bool faceRight, System.Action<float, bool> onHitWindow, System.Action onHitPulse = null, System.Action onAttackEnd = null)`. 같은 본문이 MeleeCombatController.cs:236-253과 MinionActionSkillSO.cs:236-255에 있다: `if (useContinuous && hitCount > 1) { box.isContinuousDamage = true; box.damageT…`
- **검증 메모**: MinionSkillCaster.cs:117-120 시그니처와 MeleeCombatController.cs:236-257, MinionActionSkillSO.cs:236-255의 거의 같은 람다를 확인했다. 하한도 실제로 다르다. MinionActionSkillSO는 `Mathf.Max(0.05f, window)`를 두고 MeleeCombatController는 두지 않는다. 하지만 window는 castDuration, 이벤트 간격, hitWindow 중 하나라 0.05초 미만이 되는 실제 데이터를 확인하지 못했다. 그래서 동작…
- **고치는 법**: MinionSkillCaster에 정적 헬퍼 `static (Action<float,bool> open, Action pulse, Action end) HitBoxCallbacks(BaseHitBox box, DamageInfo info, int hitCount, Action<CharacterHealth> onHit = null)`를 두고, 하한(Mathf.Max(0.05f, window))을 포함한 연속/펄스 설정과 콜라이더 켜기·끄기를 여기에 모은다. 두 호출부는 그 세 콜백을 PlaySequenced에 넘긴다.
- **효과**: 호출부 람다 약 40줄을 삭제하고 다단히트 규칙을 한 곳으로 모은다(창 하한 불일치 제거).
- **작업량**: S

#### A-151 · low · 확인됨(confirmed) — MinionSkillCaster.PlaySequenced의 과설계: 데이터 14개가 하나도 쓰지 않는 태그 모드·이펙트 겹침·페이즈 이동과 호출 0회인 AttachVisual

- **위치**: `Assets/Scripts/Entities/Minion/MinionSkillCaster.cs:117` (+관련: `Assets/Scripts/SOData/Define/Skill/AnimPhase.cs`, `Assets/Scripts/Player/MeleeCombatController.cs`, `Assets/Scripts/SOData/Define/Skill/ConcreteSkills/MinionActionSkillSO.cs`)
- **분류**: over-engineering (출처 스윕: `entities-minion:design`)
- **문제(왜)**: PlaySequenced 한 메서드가 약 180줄, 판정창 결정 우선순위가 4가지다. 실제 데이터 경로는 이벤트 방식 하나와 폴백 하나뿐인데 나머지 분기 때문에 '이 소환수는 왜 안 맞지?'를 추적할 때 읽어야 하는 경우의 수가 4배가 된다. MeleeCombatController.cs:184와 MinionActionSkillSO.cs:162 주석은 'DashDoll의 Skill_Attack_Effect를 effectState로 겹쳐 재생한다'고 하지만 DashDoll의 effectState도 비어 있어 주석이 거짓이다.
- **근거**: Assets/SOData/Minion/Main/*.asset 14개 애니 세트가 모두 `hitEvent: OnHitEvent`, `damageState: `(빈 값), `effectState: `(빈 값), 페이즈 `offset: {x: 0, y: 0}`, 시퀀스는 각 1개다. 그런데 141-162(effectState 오버레이, 149 `FeedbackAnchor = fx.transform;`은 165 RegisterVisual이 덮어써 죽은 대입), 204-215(이펙트 쪽 이벤트 소스 선택), 233·292(damageState 태그 모드), 418-445(페이즈 offset/snap/curve 이동, 값이 0이라 매 프레임 0→0 Lerp만 반복), 595-639 `AttachVisual`/`Play…`
- **검증 메모**: 인용한 줄을 확인했다. 141-162 effectState 오버레이, 149 FeedbackAnchor 대입(165 RegisterVisual→35가 덮어씀), 204-215 이벤트 소스 선택, 233·292 tagMode, 418-445 페이즈 이동, 595-639 AttachVisual/PlayStateFitted(외부 호출 0회, Grep으로 확인), 65-68 빈 GameObject의 SpriteRenderer 검사가 모두 있다. 데이터도 확인했다. 14개 애니 세트가 모두 hitEvent: OnHitEvent, damage…
- **고치는 법**: damageState 태그 모드, effectState 오버레이, AnimPhase offset/snap/movementCurve 이동, AttachVisual/PlayStateFitted, Spawn의 SpriteRenderer 블록을 삭제한다. MinionAnimSet의 해당 [WorkshopReadOnly] 필드도 함께 퇴역시키고 루트 Legacy에 보관한다. 필요해지면 그때 되살린다.
- **효과**: MinionSkillCaster 640줄 중 약 130줄과 MinionAnimSet 필드 3~4개를 삭제한다. PlaySequenced는 판정 모드 2개(이벤트 창, 이벤트당 펄스)와 폴백 하나로 줄어든다.
- **작업량**: M

#### A-174 · low · 개연(plausible) — '스왑 범위 안 적' 탐색·대기 소환수·터짐 판정이 3~4벌로 복제됨

- **위치**: `Assets/Scripts/Player/PlayerSkillController.cs:244` (+관련: `Assets/Scripts/Player/MeleeDodgeController.cs`, `Assets/Scripts/UI/State/PlayerStateUI.cs`)
- **분류**: duplication (출처 스윕: `player-combat:design`)
- **문제(왜)**: 범위·사망 판정 규칙을 바꾸면 UI와 실제 판정이 어긋난다. 이미 FullBurstReady만 IsDead를 보지 않아, 죽어 가는 적의 스택으로 스왑 게이지가 빛날 수 있다. CollectTargets는 우클릭마다 리스트를 2~3개 할당한다.
- **근거**: FindEntryStrikeTarget(244-261), HasEnemyInSwapRange+CollectTargets(311-332, 호출마다 new List, CastActiveSkill에서 2회 더), PlayerStateUI.cs:466-476 FullBurstReady(같은 루프, 사망 검사 없음). CanBurst(219-227)와 CanBurstFull(233-241)은 스택 조건 한 줄만 다른 복제. StandbySummon(106-115)과 MeleeDodgeController.GetPlayerDashAttackMinion 216-219는 같은 식.
- **검증 메모**: FindEntryStrikeTarget(244-261), CollectTargets(320-331), PlayerStateUI.FullBurstReady(466-476)가 같은 루프를 따로 가지고 있다. CanBurst와 CanBurstFull은 스택 조건 하나만 다른 복제다. 이 셋은 확인했다. FullBurstReady가 IsDead를 보지 않는 것도 사실이다. 그런데 ActiveEnemies에서 빠지는 시점은 OnDisable이고, 사망 시 상태이상이 지워지는지는 확인하지 못했다. 죽어 가는 적 때문에 게이지가 잘못 빛나는 일…
- **고치는 법**: `IEnumerable<CharacterStatus> LiveEnemiesInRange(Vector2 at, float r)` 하나와 `CanBurst(target, incoming, bool requireFull)`로 합친다. UI도 이를 쓴다. StandbySummon은 InventoryManager로 옮겨 두 곳이 공유한다. CollectTargets는 재사용 리스트로 바꾼다.
- **효과**: 루프 3벌→1벌, 판정 함수 2→1, 스킬당 리스트 할당 2~3개 제거
- **작업량**: S

<a id="t15"></a>
### T15. 투사체 판정

- **우선순위** 15 · **최고 심각도** medium · **작업량** M · **포함** 대표 4건 + 함께 보고됨 0건 = 4건 (high 0 · medium 1 · low 3 / 확인됨 1 · 개연 3)
- **무엇을 바꾸나**: 투사체가 움직이기 전에 CircleCast로 경로를 검사하고, 트리거에는 소모 플래그를 둔다. 적중 경로는 TryHit 하나로 합친다. AirborneShadow는 프리팹에 미리 붙이고, 배열은 정적 버퍼를 쓴다.
- **왜(지금의 비용·위험)**: 투사체가 Update의 transform.Translate로 움직인다. 그래서 프레임이 떨어지면 플레이어나 벽을 통과한다(트리거이고 Kinematic이라 연속 충돌에서 빠진다). 소모 플래그가 없어 같은 물리 스텝에 여러 대상을 맞힐 수 있다. 적중 경로가 둘이고, 생성할 때마다 배열 할당과 AddComponent를 한다.
- **어떻게**:
  1. Move에서 `Physics2D.CircleCast(pos, r, dir, speed*dt, mask)`로 경로를 먼저 검사하고, 맞은 대상을 처리한다.
  2. `_consumed` 플래그를 두고, 적중 뒤 콜라이더를 끈다.
  3. TryHit(Collider2D)를 두 경로가 공유하게 하고, GetTargetStat과 OnHitTarget은 지운다.
  4. AirborneShadow를 프리팹에 붙이고 코드에서는 TryGetComponent를 쓴다.
- **효과**: 저프레임 투과(A-051)와 다중 적중(A-212)을 없앤다. 적중 경로가 2개에서 1개로 줄고, 생성당 할당이 줄어든다.
- **선행·주의**: T05의 `??` 치환(Projectile.cs:56)과 같은 줄을 만지므로 T05 다음에 한다. A-169 후반부(CharacterHealth 진입점 정리)는 T23에서 한다.
- **검증**: -Suite Combat, -Suite CombatPolish(혼전 성능). 원거리 적과 마법사의 투사체는 프레임을 제한한 상태(예: 20fps)에서 직접 확인한다.

#### A-051 · medium · 개연(plausible) — 투사체가 Update의 transform.Translate로 움직여 프레임 저하 시 플레이어나 벽을 통과한다

- **위치**: `Assets/Scripts/Combat/Projectile.cs:143`
- **분류**: bug (출처 스윕: `sweep-physics:sweep`)
- **문제(왜)**: - transform으로 옮기면 continuous 판정이 적용되지 않는다. 콜라이더가 프레임마다 순간이동한다. - 30fps에서 한 프레임 이동량은 15×0.033≈0.5다. 세로로 날아오는 화살이 높이 0.2 판정 + 투사체 0.25 = 0.45 창을 건너뛴다. - 렉 스파이크(≥0.08s)에서는 1유닛 이상 점프해 벽 타일도 통과한다. - 저사양에서만 '맞았는데 안 맞음'과 '벽 뚫는 화살'이 재현된다.
- **근거**: - Projectile.cs:143 `transform.Translate(_direction * speed * Time.deltaTime, Space.World);` - Archer와 Summoner Boss Projectile 프리팹은 `speed: 15`, Kinematic Rigidbody2D(continuous), BoxCollider2D trigger 0.25×0.16이다. - 플레이어 피격 판정은 Player Melee의 BoxCollider2D 1×0.2 하나다. - TimeManager.asset:12 `Maximum Allowed Timestep: 0.33333334`.
- **검증 메모**: Projectile.cs:143 transform.Translate(Update)는 맞다. Archer Projectile은 speed 15, Kinematic(m_BodyType 1), Continuous, 트리거 0.25×0.16, rotateToDirection 1이다. 플레이어 피격 판정은 Player Melee.prefab:1432 BoxCollider2D 1×0.2다. 세로 사격의 겹침 창은 약 0.45, 30fps 한 프레임 이동량은 0.5라서 일부 누락이 가능하다. Time.deltaTime은 maximumDeltaT…
- **고치는 법**: 제안된 FixedUpdate rb.MovePosition은 해결이 안 된다. 투사체가 트리거(센서)인 데다 Kinematic이라 Box2D의 연속 충돌(TOI)에서 빠지기 때문이다. Move()에서 이동 전에 Physics2D.CircleCast(또는 BoxCast)를 현재 위치에서 _direction 방향으로 speed*Time.deltaTime 거리만큼 쏜다(마스크: Layers.WallMask | _targetLayer, NonAlloc). 첫 적중 콜라이더를 기존 OnTriggerEnter2D 처리(벽이면 OnHitObstacle, 대상이면 피해)로 넘긴 뒤 이동한다.
- **효과**: 프레임레이트와 무관하게 명중·벽 충돌이 결정된다.
- **작업량**: S

#### A-160 · low · 확인됨(confirmed) — 투사체가 풀링 없이 생성·파괴되며, 생성할 때마다 배열 할당과 AddComponent를 한다

- **위치**: `Assets/Scripts/Combat/Projectile.cs:101`
- **분류**: performance (출처 스윕: `player-combat:runtime`)
- **문제(왜)**: 궁수 엘리트나 보스 탄막처럼 한꺼번에 많이 쏘는 구간에서 발사마다 Instantiate, AddComponent, 배열 할당, Destroy가 반복된다. 그래서 GC와 생성 비용이 탄 수에 비례해 늘어난다.
- **근거**: Projectile.cs:101 `Collider2D[] results = new Collider2D[20];`(Init마다), :56 `flightShadow = picture.GetComponent<AirborneShadow>() ?? picture.gameObject.AddComponent<AirborneShadow>();` — Archer Projectile.prefab과 Summoner Boss Projectile.prefab 모두 AirborneShadow가 없어 발사할 때마다 AddComponent를 한다. :173/:219/:225/:234 `Destroy(gameObject)`.
- **검증 메모**: Projectile.cs:101 new Collider2D[20]와 :56 AddComponent 확인. 두 투사체 프리팹 모두 AirborneShadow guid(0176edce…)가 없고, Ranged/HomingMage 패턴이 Instantiate하며 Destroy(:173/219/225/234)로 끝난다. 덧붙여 :56의 `GetComponent<T>() ?? AddComponent`는 Unity 가짜 null을 우회한다. 에디터에서는 없는 컴포넌트의 GetComponent가 가짜 null 객체를 돌려줘 AddComponen…
- **고치는 법**: 두 프리팹에 AirborneShadow를 미리 붙이고, :56은 `if (!picture.TryGetComponent(out flightShadow)) flightShadow = picture.gameObject.AddComponent<AirborneShadow>();`로 바꾼다(에디터·빌드 차이 해소). 배열은 static 버퍼로 바꾼다. 풀링은 필요해질 때 한다.
- **효과**: 발사당 할당 2건이 없어지고, 에디터와 빌드의 그림자 동작이 같아진다.
- **작업량**: S

#### A-169 · low · 개연(plausible) — 투사체 적중 경로가 둘이고 CharacterHealth 피해 진입점이 셋(TakeDamage/GetDamage/ApplyDamage)

- **위치**: `Assets/Scripts/Combat/Projectile.cs:146` (+관련: `Assets/Scripts/Entities/CharacterHealth.cs`)
- **분류**: duplication (출처 스윕: `player-combat:design`)
- **문제(왜)**: 발사 순간 겹친 대상과 날아가 맞은 대상의 규칙이 다르다(발사 위치에 놓인 폭탄 항아리는 안 맞음). 같은 일을 하는 이름이 셋이라 피해 경로에 훅을 넣는 사람이 어디에 넣을지 헷갈린다.
- **근거**: Init 겹침 판정(96-125): 레이어 검사 → GetTargetStat → OnHitTarget → `targetStat.Health.GetDamage(info)`(217, 폭탄 항아리·IDamageable 미처리). OnTriggerEnter2D(158-183): IDamageable → `damageable.TakeDamage(info)`, 실패 시 GetTargetStat 대체. CharacterHealth.cs:69-72 `TakeDamage → GetDamage`, :137 `GetDamage => ApplyDamage`, BaseHitBox.cs:108은 ApplyDamage를 직접 호출
- **검증 메모**: 경로 중복 자체는 있다: Init 겹침(:96-125)은 GetTargetStat→OnHitTarget→GetDamage(:217)를 쓰고, OnTriggerEnter2D(:146-183)는 IDamageable→TakeDamage를 쓴다. CharacterHealth :69-72 TakeDamage→GetDamage, :137 GetDamage=>ApplyDamage도 확인했다. 그러나 '발사 위치의 폭탄 항아리는 안 맞는다'는 시나리오는 근거가 약하다. Init 겹침 루프는 대상 레이어가 아닌 항아리를 건너뛰고 끝나며, 이미 겹…
- **고치는 법**: `private bool TryHit(Collider2D c)` 하나(IDamageable 우선, 항아리 포함)를 Init 겹침과 OnTriggerEnter2D가 공유하게 하고 GetTargetStat·OnHitTarget 대체 경로를 지운다. CharacterHealth는 `TakeDamage`(IDamageable)와 `ApplyDamage`만 남기고 GetDamage 호출부를 옮긴다.
- **효과**: 투사체 판정 규칙이 한 벌로 줄어든다. 동작 차이는 거의 없다.
- **작업량**: S

#### A-212 · low · 개연(plausible) — 투사체 트리거에 소모 플래그가 없어 같은 물리 스텝에 여러 대상을 맞힐 수 있다

- **위치**: `Assets/Scripts/Combat/Projectile.cs:171`
- **분류**: bug (출처 스윕: `sweep-physics:sweep`)
- **문제(왜)**: - 한 스텝에서 화살이 플레이어와 폭탄 항아리(TrapBombBarrel.IsPot) 또는 두 대상에 동시에 겹친다. - 각 콜라이더마다 OnTriggerEnter2D가 불려 피해와 소리가 중복된다. - 그 결과 단발 투사체가 관통 다단처럼 동작한다.
- **근거**: Projectile.cs:171-174 `damageable.TakeDamage(info); PolishFeedback.PlaySound(...); Destroy(gameObject); return;` - OnTriggerEnter2D(:146) 시작부에 이미 맞았는지 확인하는 가드가 없다. - Destroy는 프레임 끝까지 지연된다.
- **검증 메모**: Projectile.cs:146 OnTriggerEnter2D 시작부에 소모 여부를 보는 가드가 없다. :171-174에서 TakeDamage→소리→Destroy→return 순서로 실행되고, Destroy는 지연되므로 같은 스텝에 겹친 다른 트리거 콜백에서도 피해가 다시 들어간다. 코드상 경로는 맞다. 그러나 화살 하나가 플레이어와 항아리(또는 두 대상)에 같은 스텝에 동시에 진입하는 상황은 드물고, 실제로 발생하는 것은 확인하지 못했다. 플레이어 콜라이더가 하나라서 같은 대상이 두 번 맞지는 않는다.
- **고치는 법**: `bool _consumed;` 필드를 두고 OnTriggerEnter2D 첫 줄을 `if (_consumed) return;`로 한다. 피해나 장애물 처리 직후 `_consumed = true; GetComponent<Collider2D>().enabled = false;`로 막는다.
- **효과**: 투사체 1발 = 피해 1회가 보장된다.
- **작업량**: S

<a id="t16"></a>
### T16. 본마스터 동작 버그와 핫패스

- **우선순위** 16 · **최고 심각도** medium · **작업량** M · **포함** 대표 8건 + 함께 보고됨 5건 = 13건 (high 0 · medium 4 · low 9 / 확인됨 7 · 개연 6)
- **무엇을 바꾸나**: CanTrackAim은 순수 판정으로 바꾸고, 조준 고정 신호는 false에서 true로 바뀔 때 한 번만 재생한다. SafeDirTo의 폴백은 바라보는 방향으로 바꾸고, 그로기 점멸은 몸 렌더러만 칠한다. 카운터 게이지는 무적·사망 상태의 피해를 무시한다. 흉갑 파괴 때 상태 문구 코루틴의 순서를 바로잡고, 카운터된 집행 일격은 정지 자세로 끝낸다. 예고 정리는 등록된 목록만 돌고, 예고 중에는 매 프레임의 Warp와 SamplePosition을 건너뛴다.
- **왜(지금의 비용·위험)**: 도약 내려찍기의 AimLock 신호가 1·2페이즈 모두 한 번도 재생되지 않는다. 조회 함수인 CanTrackAim이 연출을 재생하는 부수효과도 있다. 대상과 겹쳐 있으면 공격이 항상 오른쪽으로 나간다. 그로기 점멸이 그림자와 방향 표시까지 색칠한다. 카운터 게이지는 무적·회피한 피해에도 깎인다. CancelAttack마다 씬 전체 Transform을 스캔하면서 이름 문자열을 할당한다. WarpTo가 실패하면 매 프레임 LogWarning을 낸다.
- **어떻게**:
  1. CanTrackAim을 순수 판정으로 바꾸고, 호출부에서 locked 값이 바뀔 때 PlayAimLock(entity) 헬퍼를 부른다.
  2. SafeDirTo의 폴백에 flipX 규칙을 쓰고, 이 함수를 한 곳에 둔다.
  3. _bodyRenderers를 몸 렌더러로 한정하고, SetHidden도 같은 목록을 쓴다.
  4. HandleDamageReceived 첫 줄에서 IsDead와 Invincible을 확인한다.
  5. SetStateTextTemporary를 StopAllCoroutines 다음으로 옮긴다.
  6. Countered 분기에서 Idle을 재생한다.
  7. BoneMasterTelegraphUtil이 만든 예고는 정적 목록에 등록하고, 정리할 때 그 목록만 돈다.
  8. SlideDistance가 0이면 바로 반환하고, Warp는 위치가 바뀔 때만 부른다. 마스크는 정적 필드로 둔다.
- **효과**: medium 2종(조준 고정 A-026·A-019·A-031, 씬 스캔 A-015)과 low 버그 6건을 고친다. CancelAttack마다 하던 씬 전체 스캔과 프레임마다 찍히던 경고 로그가 사라진다.
- **선행·주의**: T22(본마스터 공통 기반)보다 먼저 해서 동작 수정과 구조 이동을 나눈다. 엘리트 차저의 CanTrackAim 호출부도 함께 확인한다.
- **검증**: -Suite Combat(BoneMasterCombatCheck, 본마스터 공격 규칙), -Suite CombatPolish. 조준 고정 신호는 제작실 화면·연출의 연출 보기에서 시험(F6)으로 확인한다.

#### A-015 · medium · 확인됨(confirmed) — 본마스터가 CancelAttack 때마다 씬 전체 Transform을 스캔하고 각 이름 문자열을 할당함

- **위치**: `Assets/Scripts/Entities/Enemy/BoneMasterController.cs:839` (+관련: `Assets/Scripts/Combat/Boss/BoneMasterTelegraphUtil.cs`, `Assets/Scripts/SOData/AIPatterns/BoneMasterAIPatternSO.cs`)
- **분류**: performance (출처 스윕: `sweep-perf:sweep,sweep-events:sweep,boss-ai:runtime`)
- **문제(왜)**: 던전 씬의 모든 Transform(방·장식·UI를 포함해 수천 개)을 배열로 받고, 각각의 name 문자열을 새로 할당한다. - CancelAttack은 경직 피격(CharacterHealth.cs:192), 넉백(BaseEntity.cs:634), 기절, 사망 때마다 불린다. - 따라서 보스의 슈퍼아머가 깨진 구간에서는 타격마다 수 ms의 스파이크가 날 수 있다.
- **근거**: - L839 `var allTransforms = FindObjectsByType<Transform>(FindObjectsSortMode.None);` - L844 `if (!t.name.StartsWith("BoneMaster_Telegraph_")) continue;` - 호출처: L223 (StopActivePattern), L252 (CancelAttack), L336, L437, BoneMasterAIPatternSO.cs:630 (OnAttackCancelled) - L832의 가드는 같은 프레임 안의 중복 호출만 막는다.
- **검증 메모**: BoneMasterController.cs:839의 FindObjectsByType<Transform>과 L844의 t.name.StartsWith(문화권 비교 + name 문자열 할당)를 확인했다. L832의 프레임 가드도 그대로다. 호출 경로도 확인했다. CharacterHealth.ApplyDamage L185-192에서 !hasSuperArmor && causesHitstun이면 rootEntity.CancelAttack()이 불리고, 이것은 BoneMaster override L243→L249 StopActivePatter…
- **고치는 법**: BoneMasterTelegraphUtil의 생성 3곳(L19·35·55)에서 만든 GameObject를 static List에 등록하고, CleanupDanglingTelegraphs는 그 목록만 순회해 Destroy한 뒤 Clear한다. 정상 종료 시 Destroy하는 경로는 null 항목을 건너뛰면 된다. 접두사로 이름을 찾는 방식은 그때 지운다.
- **효과**: 아머가 깨진 뒤 타격마다 일어나던 씬 전체 Transform 배열 할당과 name 문자열 할당이 사라지고, 비용이 활성 텔레그래프 수에 비례하게 된다.
- **작업량**: S
- **함께 보고됨**:
  - **A-205** · low · 개연(plausible) — 객체 이름 접두어 검사가 문화권 비교 StartsWith라, 씬 전체 스캔에서 불필요하게 느리고 로캘 의존이다. 위치 `Assets/Scripts/Entities/Enemy/BoneMasterController.cs:843`. 더한 관점: 인자가 하나인 string.StartsWith(string)은 CurrentCulture 비교다. 순서 비교보다 수 배 느리고, 무시 가능 문자를 처리하는 방식이 로캘마다 다르다. 본마스터 쪽은 패턴이 취소될 때마다 씬의 모든 Transform(타일·UI·파편 포함)에 대해 t.name(매번 새 문자열 할당)과 문화권 비교를 돌린다. 프레임당 1회로 막아 두었지만, 보스전 패턴 취소 순간에 스파이크가 생긴다.

#### A-026 · medium · 확인됨(confirmed) — CanTrackAim이 판정 함수 안에서 효과를 재생하고, 도약에서는 조준 고정 신호가 한 번도 나지 않음

- **위치**: `Assets/Scripts/SOData/Define/AIPatternSO/BossAIPatternSO.cs:26` (+관련: `Assets/Scripts/SOData/AIPatterns/BoneMasterAIPatternSO.cs`, `Assets/Scripts/SOData/AIPatterns/BoneMasterPhase2AIPatternSO.cs`, `Assets/Scripts/Combat/Boss/BossCounterTelegraph.cs`)
- **분류**: timing (출처 스윕: `boss-ai:design`)
- **문제(왜)**: bool 판정처럼 보이는 함수가 소리·효과를 낸다. 도약은 플레이어에게 착지점 확정을 알리는 핵심 신호인데 두 페이즈 모두에서 재생되지 않는다. 프레임 시간이 튀면 휩쓸기 등에서도 큐가 빠지거나 두 번 날 수 있다.
- **근거**: 26 `if (entity != null && elapsed >= lockAt && (elapsed == 0f || elapsed - Time.deltaTime < lockAt))` 다음 줄이 AimLock 큐를 재생한다. LeapSlam P1:577 `if (CanTrackAim(t, trackTime + lockTime + leapDuration, entity) && entity.Target != null)`는 `while (t < trackTime)` 안에 있다. 데이터는 aimLockLeadTime 0.5, lockTime+leapDuration = 0.65+0.35(P1), 0.45+0.3(P2)이라 lockAt > trackTime이므로 이 루프에서 큐 조건이 성립하지 않는다. 또 BossCoun…
- **검증 메모**: BossAIPatternSO.cs:26-28은 인용대로다. 판정 함수가 PolishFeedback AimLock을 재생한다. LeapSlam의 P1 574-582와 P2 862-870에서 duration은 trackTime+lockTime+leapDuration이다. 에셋 값은 P1 0.4+0.65+0.35=1.4(lockAt=0.9), P2 0.3+0.45+0.3=1.05(lockAt=0.55)다. while(t < trackTime) 루프에서 t는 trackTime+한 프레임 이상 커지지 않으므로 큐 조건이 성립하지 않는다. 착…
- **고치는 법**: CanTrackAim에서 재생을 빼고 순수 판정(elapsed < lockAt)만 남긴다. 호출부마다 bool locked 지역 변수를 두어 false→true로 바뀌는 순간 한 번 PolishFeedback AimLock을 재생하는 작은 헬퍼(예: BossAIPatternSO.PlayAimLock(entity))를 부른다. 도약은 P1:585와 P2의 '도약 지점 확정!' 줄에서 PlayAimLock을 직접 호출한다. BossCounterTelegraph의 Elapsed 시점은 그대로 두어도 된다(가장자리 검출을 상태 bool로 하면 deltaTime 불일치가 무해해진다).
- **효과**: 두 페이즈 도약에서 조준 고정 신호 복구. 큐 누락·중복 경로 제거. 판정 함수 부작용 0.
- **작업량**: S
- **함께 보고됨**:
  - **A-019** · medium · 확인됨(confirmed) — BossAIPatternSO.CanTrackAim은 조회 함수인데 조준 고정 연출을 재생하는 부수효과가 있다. 위치 `Assets/Scripts/SOData/Define/AIPatternSO/BossAIPatternSO.cs:26`. 더한 관점: 호출자가 elapsed를 다른 시계(예고 객체의 경과, 배속 적용)로 넘기거나 한 프레임에 두 번 부르면 AimLock 연출이 누락·중복된다. 이름만 보고 조건문에서 재사용하면 소리가 난다.
  - **A-031** · medium · 확인됨(confirmed) — 도약 내려찍기의 조준 고정(AimLock) 신호가 1·2페이즈 모두 한 번도 재생되지 않음. 위치 `Assets/Scripts/SOData/AIPatterns/BoneMasterAIPatternSO.cs:577`. 더한 관점: 주석(L549-554)에 적힌 수정 목적은 '착지점이 확정되는 순간 회피 시간을 준다'인데, 플레이어는 확정 순간을 알 수 없다. 다른 패턴(찌르기·휩쓸기)은 AimLock 큐로 고정을 알려 주므로 도약만 규칙이 다르다. CanTrackAim은 '이번 프레임 deltaTime'으로 직전 프레임 경과를 역산하는 부수효과 함수라 같은 오용이 다시 생기기 쉽다.

#### A-128 · low · 확인됨(confirmed) — 본마스터 예고 중 매 프레임 Warp·SamplePosition·CircleCast·transform.Find로 제자리 고정

- **위치**: `Assets/Scripts/SOData/AIPatterns/BoneMasterAIPatternSO.cs:438` (+관련: `Assets/Scripts/Entities/Enemy/BoneMasterController.cs`, `Assets/Scripts/Combat/Boss/BoneMasterTelegraphUtil.cs`)
- **분류**: performance (출처 스윕: `boss-ai:design`)
- **문제(왜)**: 보스가 예고하는 시간 내내 NavMesh 쿼리·물리 쿼리·문자열 마스크 조회·로그가 프레임마다 반복된다. 위치는 바뀌지 않으므로 순수한 낭비다.
- **근거**: onTick 438 `Warp(entity, origin);`, 512 `onTick: () => Warp(entity, origin));`. P2:437·490·556·762도 같다. Warp → BoneMasterController.WarpTo가 733 `NavMesh.SamplePosition(pos, out NavMeshHit hit, 3f, NavMesh.AllAreas)`와 `_navAgent.Warp`를 매 프레임 부르고, 실패하면 737 LogWarning도 매 프레임 찍는다. 휩쓸기 onTick의 SlideDistance → GetChargeDistance(765 `LayerMask.GetMask("Wall", "Object")` + CircleCast)는 sweepStepDistance=0…
- **검증 메모**: 438, 512와 P2 762의 onTick에서 Warp를 부른다. WarpTo(713-745)는 매번 TryGetArenaRect, NavMesh.SamplePosition, _navAgent.Warp를 실행한다. 두 패턴 에셋 모두 sweepStepDistance가 0인데도 SlideDistance가 매 프레임 GetChargeDistance(CircleCast와 GetMask 포함)를 부른다. UpdateCone(76-83)은 매 프레임 Find와 GetComponent를 부른다. 그러나 보스는 한 마리이고 예고 시간에만 도는…
- **고치는 법**: SlideDistance 맨 앞에 `if (wanted <= 0f) return 0f;`를 추가한다. Warp는 `(transform.position - origin).sqrMagnitude > 1e-4f`일 때만 부르게 한다. GetChargeDistance의 마스크는 정적 필드(`Layers.WallMask | Layers.ObjectMask`)로 바꾼다.
- **효과**: 보스 예고 중 프레임당 NavMesh 쿼리 1회, CircleCast 1회, Find 1회, GetMask 할당 1회 제거.
- **작업량**: S
- **함께 보고됨**:
  - **A-189** · low · 개연(plausible) — BoneMaster가 매 프레임 WarpTo를 부르며 실패 시 LogWarning을 프레임마다 출력하고, 방을 못 찾으면 매번 전수 검색함. 위치 `Assets/Scripts/Entities/Enemy/BoneMasterController.cs:737`. 더한 관점: 예고 중 제자리 고정에 비싼 경로를 매 프레임 쓴다. 보스가 방 경계 밖(제작실 시험 배치·연결 통로)에 있으면 FindObjectsByType과 문자열 포맷 경고가 매 프레임 발생해 콘솔이 넘치고 에디터 프레임이 떨어진다.

#### A-130 · low · 확인됨(confirmed) — SafeDirTo 폴백이 transform.right라 겹쳐 있거나 대상이 없으면 공격이 항상 오른쪽으로 나감

- **위치**: `Assets/Scripts/SOData/AIPatterns/BoneMasterAIPatternSO.cs:218` (+관련: `Assets/Scripts/SOData/AIPatterns/BoneMasterPhase2AIPatternSO.cs`)
- **분류**: bug (출처 스윕: `boss-ai:runtime`)
- **문제(왜)**: 플레이어가 보스와 겹친 상태에서 찌르기·휩쓸기가 보스가 보는 방향과 무관하게 오른쪽으로 나간다. 예고와 몸 방향이 어긋나 읽기 어렵다.
- **근거**: L216 `if (target == null) return (Vector2)entity.transform.right;`, L218 `if (raw.sqrMagnitude < 0.01f) return (Vector2)entity.transform.right;`(P2 L252/L254 동일). 스프라이트 좌우는 flipX로 뒤집으므로 회전이 없는 transform.right는 항상 (1,0)이다. 집행 등장 WarpBesidePlayer(P2 L803)는 후보 8개가 모두 실패하면 `_controller?.WarpTo(p)`로 플레이어 발밑에 보스를 놓아 이 폴백을 직접 유발한다.
- **검증 메모**: BoneMasterAIPatternSO.cs:216/218, P2:252/254에 transform.right 폴백이 있다. 좌우 반전은 BaseEntity.LookAtTarget(421-433)의 _sr.flipX로 하므로 transform.right는 항상 (1,0)이다. WarpBesidePlayer의 최종 폴백 `_controller?.WarpTo(p)`(P2 약 803)도 있다. 다만 후보 8개가 모두 SamplePosition(0.5)에 실패해야 이 폴백에 들어가므로 드물다.
- **고치는 법**: 폴백을 `_sr.flipX ? Vector2.right : Vector2.left`(LookAtTarget과 같은 규칙)로 바꾼다. 두 SafeDirTo가 같으므로 한 곳(BoneMasterController나 BossAIPatternSO)에 두고 함께 쓴다.
- **효과**: 겹침·대상 상실 상황에서도 공격 방향이 보스가 보는 방향과 일치한다.
- **작업량**: S

#### A-131 · low · 확인됨(confirmed) — 그로기 점멸·숨김이 그림자와 방향 표시 SpriteRenderer까지 색칠함

- **위치**: `Assets/Scripts/Entities/Enemy/BoneMasterController.cs:301`
- **분류**: bug (출처 스윕: `boss-ai:design`)
- **문제(왜)**: 그로기 점멸 때 바닥 그림자와 방향 화살표까지 깜빡이고, 복원할 때 Start 이후 바뀐 색(팀 색·연출 색)을 덮어쓴다.
- **근거**: 301 `_bodyRenderers = GetComponentsInChildren<SpriteRenderer>();`로 Start에서 색을 캐시하고, SetVisualFlash/SetHidden(676–690)이 이 배열 전체의 color를 바꿨다가 캐시 색으로 되돌린다. 적 베이스 프리팹에는 몸 외에 Shadow·DirectionIndicator SpriteRenderer가 있다.
- **검증 메모**: L301의 GetComponentsInChildren<SpriteRenderer>()에는 Enemy.prefab의 DirectionIndicator(m_Enabled 1)와 Shadow(m_Enabled 0, 스프라이트 없음)가 들어간다. GroggyFlashRoutine(L594)은 점멸이 아니라 그로기 시간 동안 단색 틴트를 건다. 그래서 방향 화살표가 groggyFlashColor(청록)로 물든다. Shadow는 꺼져 있어 보이지 않는다. EntityDirectionIndicator는 색을 쓰지 않으므로 '복원 시 덮어쓰기' …
- **고치는 법**: _bodyRenderers에 몸 렌더러만 담는다. 예: `new[]{ SpriteRenderer }`(BaseEntity의 몸)에 슈퍼아머 오버레이처럼 숨겨야 할 것만 더한다.
- **효과**: 그로기 때 방향 화살표가 물들지 않는다.
- **작업량**: S
- **함께 보고됨**:
  - **A-188** · low · 개연(plausible) — SetHidden이 Start 시점에 모은 모든 자식 SpriteRenderer를 무조건 켜고 Invincible을 무조건 덮어씀. 위치 `Assets/Scripts/Entities/Enemy/BoneMasterController.cs:665`. 더한 관점: 숨김을 풀 때 원래 꺼져 있던 렌더러까지 켜진다(지금은 빈 스프라이트라 보이지 않지만 그림자 원본 등을 붙이면 바로 드러남). 무적 플래그를 공유 상태로 덮어써서, 다른 시스템(페이즈 전환 L466, 사망 연출)이 건 무적이 SetHidden(false) 한 번에 풀릴 수 있다. Start 뒤에 생긴 자식(슈퍼아머 오버레이 등)은 숨겨지지 않는다.

#### A-185 · low · 개연(plausible) — 카운터 게이지가 무적·회피·사망 판정 전 이벤트로 깎임(회복 경로와 기준이 다름)

- **위치**: `Assets/Scripts/Combat/Boss/BossCounterGauge.cs:39` (+관련: `Assets/Scripts/Entities/CharacterHealth.cs`)
- **분류**: bug (출처 스윕: `boss-ai:runtime`)
- **문제(왜)**: 보스에 회피(MISS)나 무적 구간이 생기면 실제로 들어가지 않은 피해로도 파훼 게이지가 깎인다. 같은 클래스 안에서 노랑(파훼)은 원시 피해, 빨강(회복)은 확정 피해를 기준으로 쓰는 비대칭이 생긴다. 현재 보스는 무적 중 창을 열지 않아 잠재 상태다.
- **근거**: L39 `_health.OnDamageReceived += HandleDamageReceived;`. CharacterHealth.cs:146 `OnDamageReceived?.Invoke(info);`가 L148 `if (isDead || invincible) return false;`와 L162 회피 판정보다 먼저 실행된다. 같은 컴포넌트의 회복 경로는 L40 `DamageEventBus.OnDamageReceived += HandleConfirmedDamage;`(차감 후, 주석 L83 "MISS/무적...에는 발동하지 않는다")를 쓴다.
- **검증 메모**: BossCounterGauge.cs:39·40, CharacterHealth.ApplyDamage의 순서(Invoke 다음에 isDead/invincible 검사, 그다음 회피)는 인용과 같다. 그런데 보스가 무적이 되는 경로는 모두 창을 먼저 닫는다. 은신 SetHidden(true)는 CloseWindow를 부르고, 페이즈2 전환은 BreakNextPart에서 CloseWindow를 부르며, 사망은 CancelAttack→StopActivePattern에서 CloseWindow를 부른다. 그래서 무적·사망 중에는 IsOpen=f…
- **고치는 법**: HandleDamageReceived 첫 줄에 `if (_health.IsDead || _health.Invincible) return;` 한 줄을 넣는 것으로 충분하다. 회피까지 거르려면 확정 이벤트로 옮겨야 하는데, 그러면 원시 피해 설계가 바뀐다.
- **효과**: 카운터 판정이 실제로 맞은 타격에만 반응해 규칙이 일관된다.
- **작업량**: S

#### A-186 · low · 개연(plausible) — 흉갑 파괴 시 StopAllCoroutines가 방금 시작한 상태 문구 지우기 코루틴과 다른 코루틴까지 죽임

- **위치**: `Assets/Scripts/Entities/Enemy/BoneMasterController.cs:434`
- **분류**: lifecycle (출처 스윕: `boss-ai:runtime`)
- **문제(왜)**: showPatternText를 켜면 '흉갑 파괴!' 문구가 지워지지 않고 남는다(_stateTextClearRoutine 핸들도 죽은 코루틴을 가리킨 채 남는다). 이 MonoBehaviour(BaseEntity 포함)에서 돌던 다른 코루틴(넉백 후 에이전트 재활성화 등)도 함께 끊겨, 나중에 코루틴을 추가할 때마다 이 한 줄이 숨은 차단기가 된다. 현재 프리팹은 showPatternText 0이라 문구 증상은 잠재 상태다.
- **근거**: L425 `SetStateTextTemporary("흉갑 파괴! 페이즈 2 돌입!", Color.red, partBreakTextDuration);`(L623 `_stateTextClearRoutine = StartCoroutine(ClearStateTextAfter(duration));`) 바로 뒤 L433 `CancelAttack();`, L434 `StopAllCoroutines();`. CancelAttack→StopActivePattern(L211-231)이 이미 패턴 코루틴을 끊는다.
- **검증 메모**: L425의 SetStateTextTemporary(L623에서 StartCoroutine), L433의 CancelAttack, L434의 StopAllCoroutines 순서를 확인했다. 프리팹 showPatternText는 0(Boss Bone Master.prefab:392)이라 SetStateTextTemporary는 즉시 return하고 문구 증상도 생기지 않는다. 함께 끊기는 다른 코루틴(BaseEntity.ReenableAgentAfterKnockback L646)은 보스 슈퍼아머 때문에 사실상 시작되지 않는다. 그로기…
- **고치는 법**: 가장 작은 수정은 L425의 SetStateTextTemporary 호출을 L439의 StartCoroutine(Phase2TransitionRoutine()) 직전, 즉 StopAllCoroutines 뒤로 옮기는 것이다.
- **효과**: 페이즈 전환이 필요한 코루틴만 끊어 문구가 남거나 다른 기능이 죽는 부작용이 사라진다.
- **작업량**: S

#### A-190 · low · 개연(plausible) — 2페이즈 집행 일격이 카운터되면 공격 모션을 그대로 정속 재생해 취소된 일격의 타격 이벤트가 나갈 수 있음

- **위치**: `Assets/Scripts/SOData/AIPatterns/BoneMasterPhase2AIPatternSO.cs:772` (+관련: `Assets/Scripts/Entities/Enemy/BoneMasterController.cs`)
- **분류**: bug (출처 스윕: `boss-ai:runtime`)
- **문제(왜)**: 카운터 성공 후 클립이 warningTime부터 정속으로 흘러 hitTime을 지나므로, 클립에 OnHitEvent 애니메이션 이벤트가 있으면 공격 연출·소리가 '취소된' 일격에서 나간다. 루프는 곧바로 다음 회차 SetHidden(true)(L619)로 넘어가 보이지 않는 몸이 휘두르는 소리를 낸다. 1페이즈 카운터 경로는 ApplyGroggy가 Stun을 재생해 모션을 덮는다.
- **근거**: L770-774 `if (res.Hijacked || res.Countered) { if (entity.Animator != null) entity.Animator.speed = 1f; yield break; }`. PrepareAttack(BoneMasterController.cs:92-106)는 경고 시점에서 `Animator.speed = 0f`로 정지 샘플링하고 fireEvents는 원래 값으로 되돌린다. ReleaseAttack(L121-123)만 hitTime으로 점프 후 OnHitEvent를 한 번 직접 부른다.
- **검증 메모**: P2 770-774에서 Countered이면 Animator.speed=1로 되돌린 뒤 바로 끝낸다. 클립은 warningTime부터 정속으로 흐른다(Prod 1.175→1.325, Sweep 0.75→0.90). hitTime은 BoneMasterAnimSetup이 클립의 OnHitEvent에서 뽑은 값이라 클립에 이벤트가 있다. 다음 회차 SetHidden(true)는 렌더러만 끄므로 약 0.15초 뒤 OnHitEvent가 실행된다. 다만 이벤트를 받는 쪽(BaseEntity.OnHitEvent의 minionData.Attack…
- **고치는 법**: Countered 분기에서도 `BossAIPatternSO.PlayState(entity, "Idle")` 같은 정지 자세를 재생한 뒤 끝낸다. 마지막 회차는 ApplyGroggy의 Stun이 덮는다.
- **효과**: 카운터 성공 피드백이 깔끔해지고 유령 타격음이 사라진다.
- **작업량**: S

<a id="t17"></a>
### T17. 적 고유 효과의 데이터화(브레인 타입 검사 제거)

- **우선순위** 17 · **최고 심각도** medium · **작업량** M · **포함** 대표 1건 + 함께 보고됨 2건 = 3건 (high 0 · medium 1 · low 2 / 확인됨 3 · 개연 0)
- **무엇을 바꾸나**: CharacterHealth, BaseHitBox, 사망 처리 등에는 `is EnemyMagicianAIPatternSO`나 사자탈 분기처럼 브레인 타입을 검사해 숨겨 둔 동작이 있다. 이 동작을 데이터로 옮긴다.
- **왜(지금의 비용·위험)**: 사자탈 둔화, 마법 시전음, 분열 사망음, 후퇴 제외가 범용 피해·히트박스 경로에 박혀 있다. 그래서 같은 효과를 새 적에게 주려면 공용 코드를 고쳐야 한다. 제작실 몬스터 화면에 보이지 않는 동작이라 기획자는 알 수 없고, 피격마다 Debug.Log도 돈다.
- **어떻게**:
  1. 둔화는 EnemyMinionDataSO의 '적중 시 상태이상'(DamageInfo.applyStatus)으로 옮기고, CharacterHealth의 219-233줄을 지운다.
  2. 시전음과 사망음은 FeedbackCue 칸으로 옮긴다.
  3. 후퇴 제외는 T04의 패턴 bool 칸을 쓴다.
  4. 기존 에셋 값으로 같은 동작이 나오도록 DATA를 채운다.
- **효과**: 범용 경로에서 특정 적 분기를 3곳 이상 없앤다. 해당 효과가 제작실 몬스터 화면에 보이고, 다른 적에게도 쓸 수 있게 된다.
- **선행·주의**: T04의 4단계(도주 bool)와 T18(소리 경로)을 먼저 하면 깔끔하다. 새 칸은 ProjectParameters와 DATA에 등록한다. 굽기 대상이 늘면 ProjectDataBakeCheck에 케이스를 더한다.
- **검증**: -Suite ProjectContent(DATA 굽기), -Suite Workshop(WorkshopMonsterCheck·WorkshopSoundCheck), -Suite Combat.

#### A-024 · medium · 확인됨(confirmed) — 다른 시스템이 브레인 타입을 `is` 검사해 패턴별 동작을 숨겨 둔다(사자탈 둔화·마법 시전음·분열 사망음·후퇴 제외)

- **위치**: `Assets/Scripts/Entities/CharacterHealth.cs:228` (+관련: `Assets/Scripts/Combat/BaseHitBox.cs`, `Assets/Scripts/Effect/PolishFeedback.cs`, `Assets/Scripts/SOData/Define/AIPatternSO/BaseAIPatternSO.cs`, `Assets/SOData/Enemy/Enemy AI Patterns/Monster Small LionMask Pattern.asset`)
- **분류**: coupling (출처 스윕: `enemy-ai:design,entities-minion:runtime`)
- **문제(왜)**: 피해 파이프라인은 모든 피격(플레이어→적 포함)마다 GetComponent<BaseEntity>+GetComponentInParent 두 번을 돌려 사자탈인지 확인한다(핫패스). 둔화는 '분열 패턴' SO에 들어 있어서 소형 사자(분열 안 함)도 둔화만을 위해 DualSplitAIPatternSO를 쓴다. 제작실에서 새 적을 다른 패턴으로 만들면 시전음·사망음·둔화가 조용히 사라지고, 새 돌진형 패턴은 후퇴 제외 목록에 들지 않는다.
- **근거**: CharacterHealth.cs:222-231: `var attackerEntity = info.attacker.GetComponent<BaseEntity>(); ... if (attackerEntity != null && attackerEntity.Brain is DualSplitAIPatternSO lionMaskPattern) { _status.ApplySlow(...); Debug.Log(...); }` / BaseHitBox.cs:418 `caster.Brain is EnemyMagicianAIPatternSO` / PolishFeedback.cs:262 `entity.Brain is DualSplitAIPatternSO ? FeedbackCue.SplitDeath : ...` / BaseAIPa…
- **검증 메모**: 코드 위치 일치: CharacterHealth.cs:228(`is DualSplitAIPatternSO`, 230 ApplySlow, 231 Debug.Log), BaseHitBox.cs:419, PolishFeedback.cs:262, BaseAIPatternSO.cs:73. 'Monster Small LionMask Pattern.asset'은 DualSplit 스크립트(guid c68622cc…)이고 splitPrefabA/B가 비어 있어 둔화만을 위해 분열 패턴을 쓴다는 주장이 맞다. 조용히 사라지는 동작도 이미 실제로 있다…
- **고치는 법**: (1) 둔화는 DamageInfo.applyStatus 또는 EnemyMinionDataSO의 '적중 시 상태이상' 데이터로 옮겨 히트박스 생성 시 DamageInfo에 싣는다(CharacterHealth 219-233 삭제). (2) 시전음·사망음은 AIPatternSO/EnemyMinionDataSO의 FeedbackCue 필드로. (3) 후퇴 제외는 `protected virtual bool RetreatsDuringCooldown => true;`를 Charger가 false로 override.
- **효과**: 타입 결합 4곳 제거. 유도 마법사의 누락된 시전음은 데이터 필드로 옮기면 함께 고쳐진다. 사자탈 피격마다 배포 빌드에서도 도는 Debug.Log가 없어진다. GetComponent 비용 절감은 부수 효과로 작다.
- **작업량**: M
- **함께 보고됨**:
  - **A-089** · low · 확인됨(confirmed) — 범용 피해·히트박스 경로에 특정 적(사자탈·마법사) 분기와 피격마다 Debug.Log가 박혀 있다. 위치 `Assets/Scripts/Entities/CharacterHealth.cs:219`. 더한 관점: 모든 피해가 이 경로를 지나며 GetComponent(+부모 조회)와 타입 검사를 실행한다. 사자탈 적중마다 문자열 보간과 스택트레이스가 붙은 로그가 빌드에서도 찍힌다. 적 고유 효과를 넣을 때마다 CharacterHealth/BaseHitBox를 고쳐야 하는 구조라, 제작실에서 새 적을 복제하면(같은 브레인이라도) 동작이 코드의 타입 검사에 묶인다.
  - **A-166** · low · 확인됨(confirmed) — 공용 BaseHitBox가 특정 적 AI(EnemyMagicianAIPatternSO)를 알고 시전음을 냄. 위치 `Assets/Scripts/Combat/BaseHitBox.cs:417`. 더한 관점: 모든 히트박스 활성화(플레이어·소환수 포함)마다 TryGetComponent를 시도한다. 마법사 패턴을 복제·교체(제작실 '패턴 복제')해 다른 SO 타입이 되면 소리가 조용히 사라진다. 새 원거리 적이 시전음을 원하면 전투 핵심 클래스를 또 고쳐야 한다. 같은 방식의 '특정 AI 판별' 분기가 데미지 파이프라인에도 퍼져 있다.

<a id="t18"></a>
### T18. 소리 경로 일원화

- **우선순위** 18 · **최고 심각도** medium · **작업량** M · **포함** 대표 3건 + 함께 보고됨 0건 = 3건 (high 0 · medium 2 · low 1 / 확인됨 3 · 개연 0)
- **무엇을 바꾸나**: 원시 AudioClip으로 PlaySFX를 부르는 곳을 SoundClipGroup 경로로 옮긴다. 적 공격음은 AttackRoutine의 타격 지점에서 한 번만 낸다. 본마스터의 효과음과 카메라 충격은 상태 이름 문자열 대신 패턴이 지정한 큐로 고른다.
- **왜(지금의 비용·위험)**: 원시 AudioClip 재생은 SoundClipGroup의 간격·우선순위·가청거리를 우회하고 SoundLog에도 남지 않는다. 그래서 사운드 화면의 '왜 안 나는지' 판정이 실제와 다르다. 적 공격음은 EnemyMinionDataSO.AttackSound와 FeedbackCue.EnemyMelee 두 경로라, 둘 다 설정하면 두 번 재생된다. 애니메이션 상태 이름의 부분 문자열로 소리를 고르면 클립 이름이 바뀔 때 조용히 깨진다.
- **어떻게**:
  1. BaseEntity.OnHitEvent의 PlaySFX를 지운다. BaseAIPatternSO.AttackRoutine의 타격 지점에서 AttackSound를 우선 재생하고, 없으면 EnemyMelee를 재생한다.
  2. 함정, SkillSO, BaseEntity의 AudioClip+volume 칸을 SoundClipGroup으로 바꾼다. FormerlySerializedAs를 달고 DATA도 이관한다.
  3. PolishFeedback의 r.sound 분기는 카탈로그 굽기 이관이 끝난 뒤에만 지운다.
  4. PrepareAttack에 FeedbackCue와 충격 여부를 함께 넘긴다.
- **효과**: 이중 재생(A-021)을 없앤다. 모든 전투음이 SoundLog와 사운드 화면 판정에 잡히고, 문자열 매칭이 사라진다.
- **선행·주의**: 사운드 화면(RoomWorkshopWindow.Sound.cs)의 게임 행동 보기가 연출 카탈로그의 소리 칸을 소유하므로, 그 화면과 함께 바꾼다. 직렬화 칸의 이름을 바꿀 때는 FormerlySerializedAs가 필수다.
- **검증**: -Suite Workshop(WorkshopSoundCheck), -Suite ProjectContent, -Suite CombatPolish. 시험 중 F7 › 소리 탭에서 재생 기록을 확인한다.

#### A-014 · medium · 확인됨(confirmed) — 원시 AudioClip PlaySFX 호출이 SoundClipGroup의 간격·우선순위·가청거리·SoundLog를 우회한다

- **위치**: `Assets/Scripts/Entities/BaseEntity.cs:146` (+관련: `Assets/Scripts/SOData/Define/Skill/SkillSO.cs`, `Assets/Scripts/World/Traps/TrapArrow.cs`, `Assets/Scripts/World/Traps/TrapBombBarrel.cs`, `Assets/Scripts/World/Traps/TrapSpike.cs`, `Assets/Scripts/Effect/PolishFeedback.cs`, `Assets/Scripts/Audio/PlayerAttackSoundData.cs`, `Assets/Scripts/Audio/SoundClipGroup.cs`)
- **분류**: duplication (출처 스윕: `sweep-dup:sweep,entities-minion:design`)
- **문제(왜)**: 이 경로들은 SoundClipGroup의 minPlaybackInterval·priority·audibleRange와 제작실 SoundLog/'왜 안 나는지' 판정을 모두 건너뛴다. 함정이 여러 개 동시에 작동하면 간격 제한이 없고, 화면 밖 함정 소리도 거리 감쇠 없이 들린다. PlayerAttackSoundData는 UnityEngine.Random을 소모해, WorkshopTrial이 시드로 맞춘 전투 RNG 순서를 공격 소리가 흐트러뜨린다(SoundClipGroup은 System.Random을 쓴다).
- **근거**: BaseEntity.cs:146 `SoundManager.Instance.PlaySFX(minionData.AttackSound, attackSoundVolume);`, SkillSO.cs:32 `SoundManager.Instance.PlaySFX(skillSound, skillSoundVolume);`, TrapArrow.cs:99·196, TrapBombBarrel.cs:174, TrapSpike.cs:142·172, PolishFeedback.cs:83(카탈로그의 옛 `r.sound` 분기), PlayerCombatSoundController.cs:68·78·107. PlayerAttackSoundData.cs:45 `arr[Random.Range(0, arr.Length)]`, 62 `Random.…`
- **검증 메모**: 호출부가 인용대로 있다. BaseEntity.cs:146, SkillSO.cs:32, TrapArrow.cs:99·196, TrapBombBarrel.cs:174, TrapSpike.cs:142·172, PolishFeedback.cs:83, PlayerCombatSoundController.cs:68·78·100·107. SoundManager.PlaySFX→PlaySFXWithPitch는 우선순위 기본값 128 말고는 간격·가청거리를 보지 않고 SoundLog 이벤트도 내지 않는다. 그래서 이 소리들은 제작실 사운드 화면과 기록…
- **고치는 법**: PolishFeedback의 r.sound 분기는 카탈로그 레시피의 sound/volume/pitchVariation을 audio(SoundClipGroup)로 옮기는 굽기나 이관을 마친 뒤에만 지운다. 함정·SkillSO·BaseEntity의 AudioClip+volume 칸을 SoundClipGroup으로 바꾸는 작업은 FormerlySerializedAs와 DATA 굽기 케이스(-Suite ProjectContent)를 함께 추가해야 데이터를 잃지 않는다. RNG 관련 변경은 필요 없다.
- **효과**: 모든 오브젝트 소리가 SoundClipGroup의 간격·우선순위를 거치고 SoundLog와 제작실 사운드 화면에 보인다. RNG 재현성 개선 효과는 사실상 없다.
- **작업량**: M

#### A-021 · medium · 확인됨(confirmed) — 적 공격음이 두 경로(EnemyMinionDataSO.AttackSound와 FeedbackCue.EnemyMelee)로 나뉘어 설정 시 이중 재생된다

- **위치**: `Assets/Scripts/SOData/Define/AIPatternSO/BaseAIPatternSO.cs:272` (+관련: `Assets/Scripts/Entities/BaseEntity.cs`, `Assets/Scripts/World/Workshop/Window/Content/RoomWorkshopWindow.Monsters.cs`)
- **분류**: duplication (출처 스윕: `enemy-ai:design`)
- **문제(왜)**: 제작실 몬스터 화면에서 공격음을 지정하면 근접 적은 같은 타격 프레임에 두 소리가 겹치고, 이벤트가 없는 클립이나 돌진형·원거리 적은 지정한 소리가 안 난다. AttackSound는 위치 없는 2D 재생이라 거리감도 다르다. AGENTS는 '적 공격음은 몬스터 화면이 소유'라고 하지만 실제 근접 소리는 하드코딩 큐다.
- **근거**: BaseAIPatternSO.cs:272 `if (entity.team == Team.Enemy) PolishFeedback.PlaySound(FeedbackCue.EnemyMelee, entity.transform.position);` / BaseEntity.cs:144-146 `if (minionData != null && minionData.AttackSound != null) SoundManager.Instance.PlaySFX(minionData.AttackSound, attackSoundVolume);`(OnHitEvent에서) / 제작실 RoomWorkshopWindow.Monsters.cs:354 `FieldRow(detail,y,d,"AttackSound")`, 라벨 '공격할 때 냅니다'. …
- **검증 메모**: BaseAIPatternSO.cs:272, BaseEntity.cs:144-146, RoomWorkshopWindow.Monsters.cs:354의 코드가 인용과 같다. OnHitEvent는 클립 이벤트로만 불리며, 코드에서 직접 부르는 곳은 없다. 적 공격 클립 중 OnHitEvent가 있는 것은 Lion·Mask뿐이다. 그래서 제작실에서 AttackSound를 지정해도 나머지 6종에서는 소리가 나지 않는다. Lion·Mask에서는 EnemyMelee 큐와 겹쳐 두 번 재생된다. 다만 현재 적 데이터 14개는 모두 AttackSo…
- **고치는 법**: BaseEntity.OnHitEvent의 PlaySFX를 지운다. 대신 BaseAIPatternSO.AttackRoutine의 타격 지점(223줄 근처, 오버라이드와 무관하게 모든 파생 패턴이 지나는 곳)에서 한 번만 재생한다. minionData.AttackSound가 있으면 그것을 위치 재생하고, 없고 근접형이면 EnemyMelee를 재생한다. 272줄의 EnemyMelee 재생은 삭제한다.
- **효과**: 공격음을 정하는 곳이 한 곳으로 줄어든다. 제작실에서 지정한 공격음이 이벤트가 없는 적과 원거리 적에서도 나고, 중복 재생도 없어진다. 현재 데이터에서는 들리는 소리가 바뀌지 않는다.
- **작업량**: S

#### A-132 · low · 확인됨(confirmed) — 효과음·카메라 충격을 애니메이션 상태 이름의 부분 문자열로 고름

- **위치**: `Assets/Scripts/Entities/Enemy/BoneMasterController.cs:112` (+관련: `Assets/Scripts/World/Workshop/Runtime/ProjectParameters.cs`)
- **분류**: coupling (출처 스윕: `boss-ai:design`)
- **문제(왜)**: Unity 인스펙터에서 상태 이름을 바꾸면(제작실은 ProjectParameters.cs:40에서 animState_ 칸이 읽기 전용) 소리와 흔들림이 경고 없이 사라지거나 다른 패턴에 붙는다.
- **근거**: 112 `if (_attackMotion.state.Contains("Sweep")) PolishFeedback.PlaySound(FeedbackCue.BossSweep, transform.position);`, 113 `IndexOf("Prod", ...)`, 116 `Contains("Jump")`. 상태 이름은 브레인 SO의 animState_* 필드에서 온다.
- **검증 메모**: BoneMasterController.cs:112-116(ReleaseAttack)이 _attackMotion.state의 Contains("Sweep"), IndexOf("Prod"), Contains("Jump")로 소리와 카메라 연출을 고르는 것을 확인했다. 현재 에셋 값은 Attack_Prod·Attack_Prod_2·Attack_Sweep·Jump·Jump_Attack이라 지금은 맞게 동작한다. 이름을 바꾸면 경고 없이 연출이 빠진다.
- **고치는 법**: PrepareAttack에 FeedbackCue와 충격 여부를 함께 넘기거나 AttackMotion 구조체에 담는다. 각 패턴이 자기 큐를 직접 지정한다.
- **효과**: 매직 문자열 3개 제거, 이름 변경에 안전해진다.
- **작업량**: S

<a id="t19"></a>
### T19. 엘리트 차저 돌진 루프와 핫패스 정리

- **우선순위** 19 · **최고 심각도** medium · **작업량** M · **포함** 대표 6건 + 함께 보고됨 5건 = 11건 (high 0 · medium 1 · low 10 / 확인됨 10 · 개연 1)
- **무엇을 바꾸나**: 엘리트의 질주 루프 2벌과 일반 차저의 1벌이 공유하는 이동·정지·복구 로직을 헬퍼 하나로 합치고, ChargeStallDetector도 하나로 둔다. 도달할 수 없는 '8초 인터럽트' 분기와 죽은 대입, 낡은 툴팁을 지운다. Chase에는 경로 갱신 간격을 두고 컴포넌트와 마스크는 캐시한다. 무한 슈퍼아머는 Init에서 적용한다. 패턴 라벨 생성 코드는 EliteBossPatternLabel.Create 하나로 모은다.
- **왜(지금의 비용·위험)**: 같은 돌진 로직이 세 벌이다. 그래서 엘리트에서 고친 정리 단계(취소 복구·애니 상태·사망 검사)가 일반 차저에는 빠졌다. 이것이 T01 버그의 배경이다. 엘리트 Chase는 매 프레임 SetDestination, GetComponent, GetMask를 부른다. 슈퍼아머는 첫 Execute 전까지 적용되지 않아 등장 직후에는 넉백이 들어간다. 문서와 다르게 동작하는 코드가 리뷰를 오도한다.
- **어떻게**:
  1. ChargeStallDetector를 struct 하나로 합친다.
  2. 'agent 끄기 → 루프 → RestoreAgentAfterDash' 헬퍼를 만들고, 결과 값(WallHit/PlayerHit/Stall)으로 분기한다.
  3. 죽은 분기·대입·별칭·고아 문서를 지우고 툴팁을 바로잡는다.
  4. 경로 갱신 간격을 0.1~0.2초로 두고, Init에서 컴포넌트를 캐시하며, 마스크는 Layers 상수를 쓴다.
  5. ApplySuperArmor를 Init으로 옮긴다.
  6. EliteBossPatternLabel.Create를 만들어 두 호출부에서 쓴다.
- **효과**: 돌진 코드가 3벌에서 1벌로 줄어든다. 엘리트가 매 프레임 하던 경로 계산과 할당이 사라지고, 등장 직후의 슈퍼아머 공백이 없어진다. 죽은 코드는 약 30줄 지운다.
- **선행·주의**: T01(취소 복구)을 먼저 해서 동작을 고정한 뒤 구조를 합친다. 기존 보스 AI 개편 방향(설정 SO + 런타임 브레인 + 공용 서비스)과 맞춘다.
- **검증**: -Suite Combat(돌진 엘리트 특수기 선택, 코루틴 중단 시 전조 정리), 제작실 몬스터 화면의 엘리트 방 시험(WorkshopTrial.PlayFoe), -Suite Workshop(WorkshopMonsterCheck).

#### A-029 · medium · 확인됨(confirmed) — 엘리트 차저의 돌진 루프 2벌과 일반 차저 1벌이 같은 이동·정지·복구 로직을 복제

- **위치**: `Assets/Scripts/SOData/AIPatterns/EliteChargerAIPatternSO.cs:1083` (+관련: `Assets/Scripts/SOData/AIPatterns/ChargerAIPatternSO.cs`)
- **분류**: duplication (출처 스윕: `boss-ai:design`)
- **문제(왜)**: 주석이 보여 주듯 이미 한 사본에서 고친 agent 복구 버그가 다른 사본에 남아 있었다. 돌진 정지 판정이나 벽 감지 규칙을 바꿀 때 세 곳을 모두 맞춰야 하는 구조라 같은 회귀가 반복된다.
- **근거**: NormalChargeRoutine(800–947)과 Pattern1_AimedCharge(1030–1214)가 같은 순서로 진행한다: 창 루프(835 `LayerMask.GetMask("Wall", "Object"), out var ncBlock))` / 1083 `LayerMask.GetMask("Wall", "Object"), out var laneBlock))`) → 리드 시점 플래시 → 사망 검사 → agent 끄기(862–869/1119–1126) → rb 속도 + ChargeStallDetector → CheckChargeHit → RestoreAgentAfterDash. 958–959 주석: '같은 버그를 안고 있었을 뿐 증상이 가려져 있었다'. `private struct ChargeStal…`
- **검증 메모**: 코드는 인용대로 있다. NormalChargeRoutine(800-947)과 Pattern1_AimedCharge(1030-1210)의 창 루프(835, 1083 TryGetChargeObstacle), 사망 검사, agent 끄기(862-869, 1119-1126), rb 속도와 ChargeStallDetector, CheckChargeHit, RestoreAgentAfterDash 순서가 같다. ChargeStallDetector는 EliteCharger 220-256과 ChargerAIPatternSO 79-115에 두 벌 있…
- **고치는 법**: 먼저 ChargeStallDetector를 Combat/Boss 아래 internal struct 하나로 합친다(sqrMagnitude 판을 남긴다). 그다음 엘리트 안의 두 질주 루프만 'agent 끄기 → 루프 → RestoreAgentAfterDash' 헬퍼 하나로 합치고, 벽 반동·기절·피해 배율은 결과 값(WallHit/PlayerHit/Stalled/OutOfBounds)으로 돌려받아 호출부가 처리한다. 일반 차저는 기절·ResolveChargeStop 규칙이 달라 stall detector만 공유한다.
- **효과**: 중복 struct 1개 제거, 엘리트 돌진 루프 약 60-80줄 감소. 일반 차저를 억지로 합치지 않아 동작 회귀 위험이 없다.
- **작업량**: M
- **함께 보고됨**:
  - **A-114** · low · 확인됨(confirmed) — ChargerAIPatternSO가 공격 루틴 수명주기를 복붙해 정리 단계를 빠뜨렸고, 돌진 이동 코드가 EliteCharger와 중복된다. 위치 `Assets/Scripts/SOData/AIPatterns/ChargerAIPatternSO.cs:382`. 더한 관점: AttackRoutine을 재정의하는 패턴마다 시작·종료 단계(IsAttacking, ActiveAttackCoroutine, Animator.speed, ResetAnimationState, 에이전트 복구)를 손으로 맞춰야 한다. 그 결과 1번 발견(취소 시 에이전트 영구 꺼짐)이 생겼고, 한쪽 차저만 고치는 일이 반복된다(EliteCharger에만 RestoreAgentAfterDash가 있음).
  - **A-116** · low · 확인됨(confirmed) — 일반 돌진은 엘리트 돌진의 복사본인데 엘리트에서 고친 정리 단계(취소 복구·애니 상태·사망 검사)가 빠져 있다. 위치 `Assets/Scripts/SOData/AIPatterns/ChargerAIPatternSO.cs:79`. 더한 관점: 돌진 버그를 한쪽만 고치는 일이 이미 반복됐다(위 '취소 시 에이전트 영구 정지'는 엘리트엔 RestoreAgentAfterDash가 있지만 일반판엔 없음). 기절 시간 등 조작감 수치는 제작실에서 못 고친다.

#### A-057 · low · 확인됨(confirmed) — 엘리트 차저의 '8초 강제 인터럽트' 분기는 도달 불가능하고 클래스 문서와 실제 동작이 다르다

- **위치**: `Assets/Scripts/SOData/AIPatterns/EliteChargerAIPatternSO.cs:399` (+관련: `Assets/Scripts/Entities/BaseEntity.cs`, `Assets/Scripts/Combat/EnemyAIDecisions.cs`)
- **분류**: dead-code (출처 스윕: `sweep-stateflags:sweep,boss-ai:runtime,boss-ai:design`)
- **문제(왜)**: 읽는 사람은 기본 공격 도중에도 특수 패턴이 끊고 들어온다고 믿지만, 실제로는 기본 공격과 후딜 1초가 끝난 뒤에만 발동한다. 이 분기는 '공격 코루틴을 끊되 에이전트·Animator.speed·패턴 오브젝트를 정리'하는 복구를 흉내 내지만 검증된 적이 없는 코드라, 나중에 CanExecuteAI를 바꾸면 미완성 정리 경로가 갑자기 살아난다.
- **근거**: EliteChargerAIPatternSO.cs:399-409 `if (entity.IsAttacking) { if (_basicAttackCoroutine != null) { entity.StopCoroutine(_basicAttackCoroutine); ... } ... entity.IsAttacking = false; ClearLabel(); }`. StartSpecialAttack은 Execute에서만 불리는데, BaseEntity.cs:329 `if (IsAttacking) return false;` 때문에 Execute는 IsAttacking 중에 호출되지 않는다. 같은 이유로 369 `!entity.IsAttacking`과 EnemyAIDecisions.Elite의 attacking 인자도 항상…
- **검증 메모**: EliteChargerAIPatternSO.cs:399-409 분기, 369 !entity.IsAttacking, 375 EnemyAIDecisions.Elite(…, entity.IsAttacking, …), 클래스 문서 12행 '8초가 지나면 모든 행동을 강제로 인터럽트'가 있다. Execute는 BaseEntity.cs:306 한 곳에서만 불리고, 그 전에 CanExecuteAI(324-329)가 IsAttacking이면 false를 돌려준다. CanExecuteAI를 override하는 곳은 BoneMasterControll…
- **고치는 법**: 분기와 attacking 인자를 지우고 문서를 '기본 공격 종료 후 발동'으로 고친다. 정말 인터럽트가 필요하다면 별도 타이머 코루틴에서 위 RunAction/onCancel 구조로 끊는다.
- **효과**: 죽은 분기 약 12줄 제거. 문서와 동작 일치.
- **작업량**: S

#### A-111 · low · 확인됨(confirmed) — 패턴 라벨 생성 코드가 EliteCharger와 BoneMasterController에 똑같이 복사돼 있다

- **위치**: `Assets/Scripts/Entities/Enemy/EliteBossPatternLabel.cs:25` (+관련: `Assets/Scripts/SOData/AIPatterns/EliteChargerAIPatternSO.cs`, `Assets/Scripts/Entities/Enemy/BoneMasterController.cs`)
- **분류**: duplication (출처 스윕: `enemy-ai:design`)
- **문제(왜)**: 라벨 배치 규칙(스케일 보정·오프셋)을 바꿀 때 두 곳을 맞춰야 한다. 프리팹에 붙는 곳이 없어 컴포넌트 자체가 코드 생성 전용이다.
- **근거**: EliteChargerAIPatternSO.cs:505-517과 BoneMasterController.cs:769-781 CreatePatternLabel 본문 동일(`new GameObject("PatternLabel")`, lossyScale 역수, `AddComponent<EliteBossPatternLabel>()`). EliteBossPatternLabel.cs:25-35는 `SetText(string, Color?)`와 `SetText(string)` 두 오버로드가 거의 같은 본문.
- **검증 메모**: EliteChargerAIPatternSO.cs:505-517과 BoneMasterController.cs:769-781의 CreatePatternLabel 본문이 같다. 다른 점은 entity.transform과 transform뿐이다. EliteBossPatternLabel의 guid가 프리팹·씬 어디에도 없으므로 이 컴포넌트는 코드에서만 생성된다. SetText 오버로드 두 개(25-35)도 거의 같은 내용이다. 지금 동작에는 문제가 없고 정리 대상이다.
- **고치는 법**: `public static EliteBossPatternLabel Create(Transform parent, Vector3 offset)`를 EliteBossPatternLabel에 두고 두 호출부 교체, SetText는 `Color? color = null` 기본값 하나로.
- **효과**: 약 20줄 삭제.
- **작업량**: S
- **함께 보고됨**:
  - **A-124** · low · 확인됨(confirmed) — 패턴 라벨 생성 코드 중복과 소유 모델 2개(엘리트는 브레인, 본마스터는 컨트롤러). 위치 `Assets/Scripts/SOData/AIPatterns/EliteChargerAIPatternSO.cs:505`. 더한 관점: 같은 기능의 생성·표시·정리 규칙이 두 곳에 있다. 기본값이 달라 엘리트는 실게임에서 패턴 이름 라벨이 보이고 본마스터는 보이지 않는다. 의도인지 코드로 알 수 없고, 라벨 스타일을 바꾸면 두 곳을 고쳐야 한다.

#### A-123 · low · 확인됨(confirmed) — 엘리트 낡은 주석·죽은 분기·툴팁이 실제 동작과 다름

- **위치**: `Assets/Scripts/SOData/AIPatterns/EliteChargerAIPatternSO.cs:1071` (+관련: `Assets/Scripts/Combat/Boss/BossCombat.cs`)
- **분류**: naming-docs (출처 스윕: `boss-ai:design`)
- **문제(왜)**: 툴팁을 믿은 기획자는 예고 길이가 자동으로 맞춰진다고 생각하고 값을 조정하지 않는다. 낡은 개수와 이름은 코드 탐색을 오도한다.
- **근거**: 1070–1074 `float length = chargeTelegraphLength; if (entity.Target != null) { length = chargeTelegraphLength; }` 뒤 1080 `length = Mathf.Min(length, chargeTelegraphLength);`로 분기와 Min이 아무 일도 하지 않는다. 그런데 툴팁 164는 '평소에는 플레이어 발밑까지 이어지도록 자동 계산됩니다'라고 쓴다. 46 `// 기본 공격 4종`, 48 `"공통 설정 (4종 전체 공통 적용)"`이지만 실제 공격은 3종이다. 980–984는 삭제된 ScaleCoroutine의 고아 문서이고, 986–990 '특수 패턴 풀: 3개(0,1,2)'는 실제 2종이다. 1044 `float sca…`
- **검증 메모**: 1070-1074의 분기는 같은 값을 다시 대입하고, 1080의 Min(length, chargeTelegraphLength)는 아무 효과가 없다. 툴팁 164의 '플레이어 발밑까지 자동 계산'은 거짓이다. 실제 길이는 min(chargeTelegraphLength, 방 출구 거리, 장애물 거리)다. 46/48의 '4종', 986-990의 '3개(0,1,2)'(Init 326은 2종 풀), 980-984의 고아 문서, 1044/1308의 별칭, BossCombat 71-76의 IsTouchingThornWallSwept 언급도 모두…
- **고치는 법**: 죽은 분기, Min, 별칭, 고아 문서를 삭제한다. 툴팁은 '최대 길이. 실제 예고는 방 경계와 벽·장애물에서 끊긴다'로 고친다. 고정 길이라고 쓰면 안 된다. 헤더 '4종'은 3종으로, 풀 설명은 2종으로 고친다.
- **효과**: 약 20줄 삭제, 거짓 툴팁 1건 정정.
- **작업량**: S
- **함께 보고됨**:
  - **A-122** · low · 확인됨(confirmed) — 패턴1 벽·직격 반동 속도가 바로 덮어써지는 죽은 코드와 중복 대입. 위치 `Assets/Scripts/SOData/AIPatterns/EliteChargerAIPatternSO.cs:1181`. 더한 관점: 읽는 사람은 '반동 넉백'이 있다고 오해하고 수치를 조정하지만 아무 효과가 없다. 반동이 필요하다면 지금 빠져 있는 것이고, 필요 없다면 잡음이다.

#### A-125 · low · 확인됨(confirmed) — 엘리트 핫패스 매 프레임 낭비: SetDestination 무제한, GetComponent·LayerMask.GetMask 반복, 태그 검색

- **위치**: `Assets/Scripts/SOData/AIPatterns/EliteChargerAIPatternSO.cs:423` (+관련: `Assets/Scripts/Combat/Boss/BossTelegraph.cs`)
- **분류**: performance (출처 스윕: `boss-ai:runtime`)
- **문제(왜)**: BaseAIPatternSO는 chasePathRefreshInterval로 경로 갱신을 제한하지만 엘리트는 Execute를 오버라이드해 이 throttle을 잃었다. 매 프레임 경로 재계산은 NavMesh 경로 탐색 비용과 경로 흔들림을 만든다. 나머지는 개별 비용은 작지만 전부 캐시 한 줄로 없앨 수 있는 반복 비용이다.
- **근거**: L423 `agent.SetDestination(entity.Target.position);`(Chase, 매 Execute), L547 같은 호출(PursuitBurst 매 프레임). L834 `TryGetChargeObstacle(entity.GetComponent<Collider2D>(), dir, ncLength, ...)`, L1082 동일, L306 CheckChargeHit 매 프레임 GetComponent. L880/L1144/L1338/L1379 `LayerMask.GetMask(...)`. L342 `GameObject.FindGameObjectWithTag("Player")`(Target이 null이면 매 프레임). BossTelegraph.cs:48 `rect.transform.Find…`
- **검증 메모**: Chase(423)와 PursuitBurst(547)가 매 프레임 SetDestination을 부른다. BaseAIPatternSO에는 0.12초 갱신 간격(32/93/97)이 있지만 엘리트는 이를 거치지 않는다. 834/1082의 GetComponent<Collider2D>와 GetMask는 창 루프 안에서 매 프레임 실행되고, 1318 GetComponent와 BossTelegraph 48/58-59의 Find·GetComponent도 매 프레임 돈다. 다만 엘리트는 한 마리라 비용은 작다. 실익은 경로 흔들림 감소 정도다.
- **고치는 법**: Chase·Burst에 0.1~0.2초 경로 갱신 간격을 둔다(BaseAIPatternSO의 _nextChasePathRefresh 패턴 재사용). Init에서 Collider2D·Rigidbody2D·NavMeshAgent를 캐시하고, 레이어 마스크는 `Layers` 정적 상수(Layers.PlayerMask 등)를 쓴다. Target 탐색은 GameManager.Instance.PLAYERCONTROLLER로 바꾼다. 텔레그래프 SpriteRenderer는 생성 시 보관한다.
- **효과**: 엘리트전의 프레임당 경로 계산과 엔진 호출이 줄고 추격 경로가 덜 흔들린다.
- **작업량**: S
- **함께 보고됨**:
  - **A-183** · low · 개연(plausible) — 엘리트 Chase가 NavMesh 밖 agent에 매 프레임 SetDestination을 부를 수 있고 경로 갱신 주기도 무시. 위치 `Assets/Scripts/SOData/AIPatterns/EliteChargerAIPatternSO.cs:423`. 더한 관점: 돌진에 밀려 NavMesh에서 2유닛 넘게 벗어나면 이후 매 프레임 'SetDestination can only be called on an active agent that has been placed on a NavMesh' 오류가 찍히고 엘리트가 제자리에 멈춘다. 또 BaseAIPatternSO.OnFollow의 chasePathRefreshInterval을 쓰지 않아 매 프레임 경로를 요청한다.

#### A-126 · low · 확인됨(confirmed) — 무한 슈퍼아머를 999999 매직 값으로 두 곳에 복제, 엘리트는 첫 Execute까지 미적용

- **위치**: `Assets/Scripts/SOData/AIPatterns/EliteChargerAIPatternSO.cs:111` (+관련: `Assets/Scripts/Entities/Enemy/BoneMasterController.cs`)
- **분류**: config-infra (출처 스윕: `boss-ai:design`)
- **문제(왜)**: '무한'이라는 의미를 숫자로 흉내 내어 제작실에 편집 가능한 칸으로 노출한다. 엘리트는 Init 직후부터 첫 Execute 전까지 슈퍼아머가 없다.
- **근거**: 111 `public float superArmorGauge = 999999f;`, BoneMasterController.cs:46 `public float superArmorGauge = 999999f;`. 엘리트는 352 `if (!_superArmorApplied && entity.Stats != null && entity.Stats.Status != null)`로 첫 Execute에서야 부여하고, Execute는 CanExecuteAI가 false인 동안 불리지 않는다.
- **검증 메모**: EliteChargerAIPatternSO.cs:111과 BoneMasterController.cs:46에 999999가 있다(에셋과 프리팹 값도 999999). 슈퍼아머는 게이지 방식이고 DamageSuperArmor(CharacterStatus 43-51)로 깎이므로 큰 값은 사실상 무한이라는 뜻이다. 엘리트는 첫 Execute(352)에서 부여하는데, BaseEntity.Update가 강하 중(약 0.34초)에 return하므로 그동안 슈퍼아머가 없다.
- **고치는 법**: ApplySuperArmor를 Execute에서 Init(entity)로 옮긴다. Initialize는 InitializeStats(345, ClearStatus) 뒤에 브레인 Init(359)을 부르므로 지워지지 않는다. 그러면 _superArmorApplied도 지울 수 있다. 999999 칸은 게이지 구조상 그대로 두어도 된다.
- **효과**: 매직 값 2곳 제거, 부여 시점 확정, 제작실 무의미 칸 2개 제거.
- **작업량**: S

<a id="t20"></a>
### T20. 보스 피해 경로와 BossCombat 판정

- **우선순위** 20 · **최고 심각도** low · **작업량** M · **포함** 대표 4건 + 함께 보고됨 2건 = 6건 (high 0 · medium 0 · low 6 / 확인됨 3 · 개연 3)
- **무엇을 바꾸나**: 엘리트의 돌진·충격파(BossCombat)와 찌르기·휩쓸기(BaseHitBox)의 대상 마스크를 entity.opponentLayer로 통일하고, 두 경로의 규칙(공격자 사망, 항아리 처리)을 맞춘다. BossCombat의 Deal* 루프에는 엔티티 단위 중복 방지를 넣고 중복 판정 키를 하나로 정한다. DealLane은 DealLaneOnce를 재사용한다. 대체 히트박스에는 Collider2D를 붙인다.
- **왜(지금의 비용·위험)**: 한 보스 안에서 피해 경로 2개와 대상 마스크 정책 2개가 섞여 있다. 그래서 같은 플레이어 상태(대쉬 레이어 등)에도 패턴마다 판정이 다르다. BossCombat은 콜라이더마다 피해를 주므로, 콜라이더가 여러 개인 대상은 여러 번 맞는다. 찌르기·휩쓸기의 대체 히트박스는 Collider2D가 없어서 툴팁과 달리 피해를 주지 않는다.
- **어떻게**:
  1. 대상 마스크를 entity.opponentLayer로 통일한다.
  2. Deal* 공용 루프에 HashSet<CharacterHealth>를 두고, ExpandingRing의 키도 ResolveEntityTransform으로 맞춘다.
  3. DealLane의 본문을 DealLaneOnce 호출로 바꾼다.
  4. 대체 분기에서 CircleCollider2D(isTrigger)를 붙인다.
- **효과**: 보스 패턴 사이의 판정 불일치와 다중 콜라이더 중복 피해를 없앤다. 범위 판정 루프 4벌 중 1벌을 지우고, 대체 히트박스가 실제로 피해를 주게 된다.
- **선행·주의**: T05의 BossCombat `??` 키(A-025) 수정 다음에 한다. 규칙은 T08의 1단계(실제 적중만 콜백)와 맞춘다.
- **검증**: -Suite Combat(BoneMasterCombatCheck, 돌진 엘리트 특수기), -Suite CombatPolish.

#### A-088 · low · 확인됨(confirmed) — 방향→각도 계산 24곳과 BossCombat 범위 판정 루프 4벌

- **위치**: `Assets/Scripts/Combat/Boss/BossCombat.cs:60` (+관련: `Assets/Scripts/Combat/Projectile.cs`, `Assets/Scripts/Player/MeleeDodgeController.cs`, `Assets/Scripts/Combat/Boss/BoneMasterTelegraphUtil.cs`)
- **분류**: duplication (출처 스윕: `sweep-dup:sweep`)
- **문제(왜)**: 각도 규약(스프라이트 기준 축, 좌우 반전 보정)을 바꾸면 24곳을 찾아 고쳐야 한다. DealLane은 DealLaneOnce(already=null)로 표현할 수 있는데도 따로 존재한다.
- **근거**: `float angle = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;` 형태가 Assets/Scripts에 24곳 있다(BossCombat.cs:60·85, Projectile.cs:78, MeleeDodgeController.cs:333·385, BoneMasterTelegraphUtil.cs:91 Rotation). BossCombat.cs:57-67 DealLane과 79-105 DealLaneOnce는 중심·각도·OverlapBoxAll이 같고, 중복 제거 집합의 유무만 다르다.
- **검증 메모**: BossCombat.cs:57-67 DealLane과 79-105 DealLaneOnce는 각도·중심·OverlapBoxAll 계산이 같다. DealLaneOnce는 already==null을 이미 처리하므로 DealLane을 위임할 수 있다. 다만 DealLaneOnce에는 length<=0 조기 반환과 TryDamage 결과 집계가 더 있어 동작이 아주 조금 다르다. Assets/Scripts의 Atan2는 27곳이다. 각도 규약은 이미 Atan2와 Rad2Deg로 통일돼 있어 '규약을 바꾸면 24곳'이라는 위험은 추상적이다.
- **고치는 법**: DealLane 본문을 `DealLaneOnce(origin, dir, length, width, targetMask, info, null);`로 바꾸는 것만 한다. 각도 확장 메서드는 선택 사항이다.
- **효과**: 약 30줄 감소.
- **작업량**: S

#### A-121 · low · 확인됨(confirmed) — 엘리트 돌진·충격파와 찌르기·휩쓸기가 서로 다른 피해 경로와 대상 마스크를 씀

- **위치**: `Assets/Scripts/SOData/AIPatterns/EliteChargerAIPatternSO.cs:1379` (+관련: `Assets/Scripts/Combat/Boss/BossCombat.cs`, `Assets/Scripts/Entities/BaseEntity.cs`)
- **분류**: coupling (출처 스윕: `boss-ai:runtime`)
- **문제(왜)**: 한 보스 안에서 '누가 맞는가'(Army 포함 여부), 공격자 사망 검사(BossCombat.TryDamage L28-33에만 있음), 폭탄 항아리 처리(WithPots)가 패턴마다 다르다. 지금은 Army 레이어 충돌체 프리팹이 없어 차이가 드러나지 않지만, 소환수 충돌체를 Army로 되살리면 소환수가 일부 패턴에만 맞는다. i-frame 규칙을 바꿀 때 한쪽만 갱신될 위험이 남아 있다.
- **근거**: L1379 `LayerMask targetLayer = LayerMask.GetMask("Player", "Player_Dash");`, L1338·L880·L1144도 같다(BossCombat 경로). 찌르기는 L764 `hb.Init(info, entity.opponentLayer, ...)`(BaseHitBox 경로, opponentLayer = Layers.PlayerArmy, BaseEntity.cs:320)를 쓴다. BossCombat.cs:7-10 주석은 "단일 피해 판정 경로 ... 데미지 경로를 하나로 통일한다"고 적지만, 엘리트 찌르기·휩쓸기와 BoneMaster 예고 프리팹은 여전히 BaseHitBox다.
- **검증 메모**: L880·L1144·L1338·L1379는 `LayerMask.GetMask("Player","Player_Dash")`로 BossCombat 경로를 쓰고, L644·L764는 `hb.Init(info, entity.opponentLayer, ...)`(PlayerArmy = Army|Player, Layers.cs:40)로 BaseHitBox 경로를 쓴다. 두 경로가 갈라져 있고 BossCombat.cs:6-10 주석이 말하는 '단일 경로'와 실제 코드가 맞지 않는 것은 사실이다. 다만 Army 레이어 충돌체가 없어서 지금 게임 …
- **고치는 법**: 엘리트 패턴의 대상 마스크를 `entity.opponentLayer`(필요하면 | Layers.PlayerDashMask)로 통일한다. 찌르기·휩쓸기도 착지 순간 BossCombat.DealCircle/DealCone으로 판정하거나, 반대로 BaseHitBox에 공격자 사망·항아리 처리를 넣어 두 경로의 규칙을 맞춘다. 맞춘 뒤 BossCombat 주석을 현실에 맞게 고친다.
- **효과**: 보스 피해 규칙이 한 곳에서 정의되어 대상·회피 판정 변경이 모든 패턴에 동시에 반영된다.
- **작업량**: M
- **함께 보고됨**:
  - **A-191** · low · 개연(plausible) — 엘리트가 한 보스 안에서 피해 경로 2개와 대상 마스크 정책 2개를 섞어 씀. 위치 `Assets/Scripts/SOData/AIPatterns/EliteChargerAIPatternSO.cs:644`. 더한 관점: 같은 보스의 패턴마다 i-frame, 공격자 사망, 대상 선택 규칙이 다르다. 지금은 피해를 받는 Army 레이어 개체가 없어 드러나지 않지만, 아군 소환체가 피해 대상이 되는 순간 일부 패턴만 그것을 때린다.

#### A-134 · low · 확인됨(confirmed) — 엘리트 찌르기·휩쓸기 대체 히트박스에 Collider2D가 없어 툴팁과 달리 피해를 주지 않음

- **위치**: `Assets/Scripts/SOData/AIPatterns/EliteChargerAIPatternSO.cs:757` (+관련: `Assets/Scripts/Combat/Boss/BossTelegraph.cs`, `Assets/Scripts/Combat/BaseHitBox.cs`)
- **분류**: bug (출처 스윕: `boss-ai:runtime`)
- **문제(왜)**: 프리팹 참조가 끊기거나(에셋 이동·삭제) 새 엘리트 변형에서 칸을 비우면, 예고와 히트박스 그림은 정상으로 나오는데 피해만 조용히 0이 된다. 에러가 없어 검증에서 놓치기 쉽다.
- **근거**: L755-757 `stabHitboxPrefab != null ? ... : CreateFallbackCircle(land, 0.5f, ...)` 다음 L761 `if (hb == null) hb = hitboxObj.AddComponent<BaseHitBox>();`. CreateFallbackCircle(L1401-1402)은 BossTelegraph.SpawnCircle(BossTelegraph.cs:8-16)로 SpriteRenderer만 만든다. BaseHitBox는 OnTriggerStay2D와 `GetComponent<Collider2D>()`(BaseHitBox.cs:283, 403)로 판정한다. 툴팁 L56·L83은 "비워두면 기본 원형 히트박스로 대체됩니다"라고 적는다. 휩쓸기(L634-6…
- **검증 메모**: 코드상 결함은 맞다. CreateFallbackCircle(L1401-1402)은 BossTelegraph.SpawnCircle을 통해 SpriteRenderer 하나만 있는 오브젝트를 만들고, L761/L640에서 BaseHitBox만 붙인다. BaseHitBox는 Collider2D 트리거로 판정하고 RequireComponent도 없다. 따라서 대체 경로에서는 피해가 0이고 오류도 나지 않는다. 그러나 이 스크립트를 쓰는 유일한 에셋인 ChargerElitePattern.asset은 L34와 L68에서 두 칸 모두 유효한 프리…
- **고치는 법**: 대체 경로(hb == null 분기)에서 `var c = hitboxObj.AddComponent<CircleCollider2D>(); c.isTrigger = true;`를 추가한다. 기본 반경 0.5가 유닛 지름 스프라이트와 맞으므로 반경은 지정하지 않아도 된다. 찌르기·휩쓸기 두 곳에 같은 수정을 넣는다.
- **효과**: 프리팹 누락 시에도 판정이 살아 있거나 즉시 에러로 드러난다.
- **작업량**: S

#### A-211 · low · 개연(plausible) — BossCombat의 범위 피해가 엔티티 단위 중복 방지 없이 콜라이더마다 피해를 준다

- **위치**: `Assets/Scripts/Combat/Boss/BossCombat.cs:47`
- **분류**: bug (출처 스윕: `sweep-physics:sweep`)
- **문제(왜)**: - 지금 플레이어 프리팹은 콜라이더가 하나라 터지지 않는다. - 하지만 대상 레이어 몸에 콜라이더가 하나 더 붙는 순간(감지용 자식 콜라이더, 소환수 몸 콜라이더 등) 같은 보스 일격이 2배로 들어간다. - 같은 파일 안에서 규칙이 두 갈래인 잠복 버그다.
- **근거**: - BossCombat.cs:47-53 `Collider2D[] hits = Physics2D.OverlapCircleAll(...); foreach (var hit in hits) { ... TryDamage(hit, info); }` - DealLane(:62)·DealEllipse(:114)·DealCone(:134)도 같다. - 반면 DealLaneOnce(:94-96)는 주석 '플레이어는 본체/대쉬용 등 콜라이더가 여러 개라, 콜라이더로 기억하면 같은 대상을 두 번 때릴 수 있다'와 함께 `SkillCombatUtil.ResolveEntityTransform(hit)`로 중복을 막는다. - ExpandingRing(:169)은 `already.Contains(hit.gameObject)`로 콜라이더…
- **검증 메모**: 코드는 인용대로다. DealCircle은 BossCombat.cs:45-54, DealLane :57-67, DealEllipse :107-120, DealCone :127-140에 있고 모두 콜라이더마다 TryDamage를 호출한다. DealLaneOnce(:95-97)만 ResolveEntityTransform 기준으로 중복을 거르고, ExpandingRing(:169)은 hit.gameObject를 키로 쓴다. 다만 지금은 문제가 생기지 않는다. 호출부는 모두 entity.opponentLayer 또는 playerLayers를…
- **고치는 법**: Deal* 공용 루프에 지역 `HashSet<CharacterHealth>`(또는 정적 재사용 집합)를 두고 TryDamage 전에 health 기준으로 거른다. ExpandingRing 키도 ResolveEntityTransform으로 바꾼다.
- **효과**: 보스 범위기 피해가 대상 콜라이더 구성과 무관하게 1회로 고정된다.
- **작업량**: S
- **함께 보고됨**:
  - **A-184** · low · 개연(plausible) — BossCombat 중복 판정 키가 함수마다 다름(캐릭터 기준과 콜라이더 오브젝트 기준). 위치 `Assets/Scripts/Combat/Boss/BossCombat.cs:166`. 더한 관점: 자식 콜라이더가 여럿인 대상이 생기면 파동 한 번에 두 번 맞는다(현재 플레이어 프리팹은 콜라이더 1개라 잠재 상태). 같은 파일 안에서 규칙이 다르다.

<a id="t21"></a>
### T21. 제작실에 노출된 무효·오해 AI 칸 정리

- **우선순위** 21 · **최고 심각도** medium · **작업량** M · **포함** 대표 4건 + 함께 보고됨 2건 = 6건 (high 0 · medium 1 · low 5 / 확인됨 6 · 개연 0)
- **무엇을 바꾸나**: 효과가 없는 칸은 지우거나 HiddenFor로 숨긴다. 대상은 wallCheckRadius, phase2Threshold, minRingTelegraphLead/RingLead, 강제로 덮어써지는 spawnTelegraph, 엘리트의 상속 칸이다. '반경'이라 적혔지만 실제로는 지름인 값(explosionRadius, stabRadius, sweepRadius)은 계산이나 툴팁을 바로잡는다. Ranged.OnEnable이 원본 에셋을 직접 바꾸는 코드는 지운다.
- **왜(지금의 비용·위험)**: 제작실 몬스터 AI 탭에는 바꿔도 아무 일도 일어나지 않는 칸이 있다. '반경' 칸이 실제로는 지름이라, 기획자가 의도와 다른 크기로 판정을 만들게 된다. OnEnable의 강제 대입은 원본 에셋을 런타임에 바꾸므로 에디터의 값이 조용히 변한다.
- **어떻게**:
  1. 죽은 벽 검사, 상수, DATA 키를 지운다. phase2Threshold와 UpdatePhase는 궁수 퇴역(T28)과 함께 정리한다.
  2. spawnTelegraph를 강제로 대입하는 2줄을 지우고, HiddenFor에 (패턴 타입, "spawnTelegraph")를 더한다.
  3. explosionRadius는 계산에 ×2를 넣거나 에셋 값을 절반으로 줄인다.
  4. stabRadius와 sweepRadius의 툴팁에 '지름(월드 유닛)'이라고 적는다.
- **효과**: 제작실에 보이는 AI 칸이 모두 실제로 동작하고, 단위도 정확해진다. 코드는 약 40줄 줄어든다.
- **선행·주의**: DATA 키를 지우면 ProjectStructure와 DATA 문서도 함께 정리한다. 3단계에서 에셋 값을 바꾸면 체감 판정 크기가 유지되는지 확인한다. 궁수 관련 칸은 T28과 같은 커밋에서 정리한다.
- **검증**: -Suite Workshop(WorkshopMonsterCheck), -Suite ProjectContent(DATA 굽기), Tools > 제작실 > 자동 점검, -Suite Combat.

#### A-032 · medium · 확인됨(confirmed) — 효과 없는 DATA 칸이 제작실에 노출됨(wallCheckRadius, phase2Threshold, 엘리트의 BaseAIPatternSO 칸들)
- **처리(Phase 3 wave 1, 2026-12-07)**: 완료. 본마스터 `wallCheckRadius`·`minRingTelegraphLead`·`RingLead` 삭제, `BossAIPatternSO`의 `phase2Threshold`·`currentPhase`·`UpdatePhase`·`OnPhaseChanged` 삭제, `GetTacticalPosition`은 궁수로 이동. `ProjectParameters.HiddenFor`가 돌진·궁수 엘리트의 읽지 않는 상속 칸(`ExecuteOverrideUnread`)과 궁수의 `chasePathRefreshInterval`을 숨긴다. 정정: `phase2Threshold`는 `HiddenFor`에 들어 있던 적이 없다(정리 대상은 `wallCheckRadius` 2개와 `minRingTelegraphLead`뿐이었다).

- **위치**: `Assets/Scripts/SOData/AIPatterns/BoneMasterAIPatternSO.cs:112` (+관련: `Assets/Scripts/SOData/AIPatterns/BoneMasterPhase2AIPatternSO.cs`, `Assets/Scripts/SOData/Define/AIPatternSO/BossAIPatternSO.cs`, `Assets/Scripts/SOData/AIPatterns/ArcherBossAIPatternSO.cs`, `Assets/Scripts/SOData/AIPatterns/EliteChargerAIPatternSO.cs`)
- **분류**: dead-code (출처 스윕: `boss-ai:runtime`)
- **문제(왜)**: 제작실 몬스터 화면 AI 탭은 패턴 SO의 직렬화 칸을 전부 편집 칸으로 보여 준다(ProjectParameters). 기획자가 '페이즈2 전환 체력 비율'이나 '벽 감지 반경'을 바꿔도 아무 일도 일어나지 않는다. 본 마스터의 실제 전환은 부위 파괴(partBreakHpRatios)가 정한다. 무효 칸은 튜닝 시간을 낭비시키고 버그 제보를 만든다.
- **근거**: P1 L112 `public float wallCheckRadius = 0.85f;`는 IsTouchingWall(L666)·IsTouchingWallSwept(L677)에서만 쓰이고, 두 함수는 git grep 결과 호출자가 없다(L657 WallMask·_wallMask도 함께 죽음). P2 L61 wallCheckRadius도 미사용이고 P2 L195-197 Pattern1/2/3Label 상수도 미사용이다. BossAIPatternSO.cs:16 `public float phase2Threshold = 0.5f;`는 UpdatePhase(L37)에서만 읽히는데 UpdatePhase 호출자는 ArcherBossAIPatternSO.cs:122 하나다. 엘리트는 Execute(L338)를 통째로 오버라이…
- **검증 메모**: P1:112와 P2:61의 wallCheckRadius는 확인했다. P1 IsTouchingWall(666)과 IsTouchingWallSwept(677)는 git grep에서 호출자가 없고, P2의 wallCheckRadius는 어디서도 읽지 않는다. P2:195-197 Pattern1~3Label은 쓰이지 않는다. BossAIPatternSO.cs:16 phase2Threshold는 UpdatePhase(37)에서만 읽고, 그 호출자는 ArcherBossAIPatternSO.cs:122 하나다. 그런데 본마스터 두 에셋과 Cha…
- **고치는 법**: IsTouchingWall/IsTouchingWallSwept/WallMask/_wallMask/wallCheckRadius(P1·P2)와 미사용 상수를 삭제하고 DATA 키도 정리한다. phase2Threshold·UpdatePhase·OnPhaseChanged는 ArcherBossAIPatternSO로 내린다. 엘리트처럼 Execute를 오버라이드하는 패턴은 `ProjectParameters.HiddenFor`로 상속 칸을 숨기거나 BaseAIPatternSO 대신 AIPatternSO를 상속한다.
- **효과**: 제작실에 보이는 칸이 모두 실제로 동작하게 되고 코드 약 40줄이 줄어든다.
- **작업량**: M
- **함께 보고됨**:
  - **A-136** · low · 확인됨(confirmed) — 효과 없는 안전 칸: minRingTelegraphLead/RingLead 미호출, wallCheckRadius는 죽은 벽 검사만 사용. 위치 `Assets/Scripts/SOData/AIPatterns/BoneMasterPhase2AIPatternSO.cs:93`. 더한 관점: '반응 불가 패턴을 구조적으로 막는 하한선'이라고 설명된 칸이 실제로는 적용되지 않는다. 기획자가 링 예고를 0.5초로 줄여도 1초 하한이 지켜진다고 믿게 된다. wallCheckRadius를 바꿔도 아무것도 변하지 않는다.

#### A-103 · low · 확인됨(confirmed) — spawnTelegraph 칸이 대부분의 패턴에서 효과가 없는데 코드가 강제로 덮어쓰고 제작실에 노출된다

- **위치**: `Assets/Scripts/SOData/AIPatterns/RangedAIPatternSO.cs:40` (+관련: `Assets/Scripts/SOData/AIPatterns/HomingMageAIPatternSO.cs`, `Assets/Scripts/SOData/AIPatterns/EnemyMagicianAIPatternSO.cs`, `Assets/Scripts/SOData/Define/AIPatternSO/BaseAIPatternSO.cs`)
- **분류**: over-engineering (출처 스윕: `enemy-ai:design`)
- **문제(왜)**: 제작실 AI 탭에서 원거리·마법사·돌진형에 '장판 생성' 칸이 보이지만 바꿔도 아무 일도 안 일어난다. OnEnable에서 에셋 직렬화 필드를 바꾸는 패턴은 에디터에서 에셋을 조용히 더럽힐 수 있다.
- **근거**: RangedAIPatternSO.cs:40-44 `private void OnEnable() { spawnTelegraph = false; }`(에셋 로드 시 SO 자체를 변경), HomingMageAIPatternSO.cs:15-19 Init에서 `spawnTelegraph = false;` — 둘 다 OnWindupStart를 base 호출 없이 override(46, 62)하므로 이 칸은 읽히지 않는다. EnemyMagician 56-59도 같은 override, Charger는 AttackRoutine 전체 override. 칸 정의 BaseAIPatternSO.cs:37-39 `public bool spawnTelegraph`.
- **검증 메모**: BaseAIPatternSO.cs:39의 public bool spawnTelegraph는 OnWindupStart(:256-263)에서만 읽힌다. Ranged(:46), HomingMage(:62), EnemyMagician(:56)은 base 호출 없이 이 메서드를 override하고, Charger는 AttackRoutine 전체를 override한다. 그래서 이 네 패턴에서 칸은 효과가 없다. Ranged OnEnable(:40-44)과 HomingMage Init(:18)의 강제 대입도 확인했다. ProjectParamet…
- **고치는 법**: 강제 대입 두 줄(Ranged OnEnable, HomingMage Init)을 삭제한다. 칸이 무의미한 패턴은 ProjectParameters.HiddenFor에 (RangedAIPatternSO/HomingMageAIPatternSO/EnemyMagicianAIPatternSO/ChargerAIPatternSO, "spawnTelegraph")를 더해 제작실에서 숨긴다.
- **효과**: 효과 없는 칸이 제작실에 보이지 않고, 에셋 직렬화 필드를 강제로 바꾸는 코드가 사라진다.
- **작업량**: S
- **함께 보고됨**:
  - **A-112** · low · 확인됨(confirmed) — 상속·오버라이드로 무효가 된 조절값이 제작실에 그대로 노출되고, Ranged.OnEnable은 원본 에셋을 직접 바꾼다. 위치 `Assets/Scripts/SOData/AIPatterns/RangedAIPatternSO.cs:43`. 더한 관점: 제작실 AI 탭에서 이 칸들을 바꿔도 동작이 변하지 않아 기획 판단을 그르친다. OnEnable 대입은 원본 ScriptableObject를 메모리에서 바꾸므로, 다른 편집과 함께 저장되면 디스크 값이 조용히 바뀐다.

#### A-105 · low · 확인됨(confirmed) — 마법사 폭발 장판의 explosionRadius가 실제로는 지름으로 적용된다

- **위치**: `Assets/Scripts/SOData/AIPatterns/EnemyMagicianAIPatternSO.cs:44` (+관련: `Assets/Scripts/SOData/AIPatterns/ArcherBossAIPatternSO.cs`)
- **분류**: bug (출처 스윕: `enemy-ai:runtime`)
- **문제(왜)**: 제작실의 '폭발 반경 2'가 실제로는 반경 1이다. 기획이 판정 크기를 2배로 잘못 이해하고 튜닝하게 된다.
- **근거**: :44 `circleObj.transform.localScale = new Vector3(explosionRadius, explosionRadius, 1f);`. 프리팹 Enemy Magic Attack Effect(guid 3c6e7cb0…)의 CircleCollider2D는 scale 1에서 `m_Radius: 0.5`다. 같은 프리팹을 쓰는 아처 폭격은 ArcherBossAIPatternSO.cs:503 `bombardmentRadius * 2f`로 올바르게 환산한다.
- **검증 메모**: EnemyMagicianAIPatternSO.cs:44에서 루트 localScale을 explosionRadius로 둔다. 프리팹 Enemy Magic Attack Effect의 CircleCollider2D(:179 m_Radius 0.5)는 루트 오브젝트(fileID 4280725952711924581, scale 1)에 붙어 있다. BaseHitBox는 col.Overlap/트리거를 쓰므로 실제 반경은 2×0.5=1이다. Enemy Magician Pattern.asset:21 explosionRadius는 2다. 같은 프리팹…
- **고치는 법**: `explosionRadius * 2f`로 바꾸고, 현재 동작을 유지하려면 에셋 값을 1로 낮춘다(또는 이름을 지름으로 바꾼다).
- **효과**: 표시값과 실제 판정 반경을 일치시킨다.
- **작업량**: S

#### A-135 · low · 확인됨(confirmed) — stabRadius·sweepRadius는 실제로 지름(localScale)인데 이름과 DATA 표기는 '반경'

- **위치**: `Assets/Scripts/SOData/AIPatterns/EliteChargerAIPatternSO.cs:61`
- **분류**: data-contract (출처 스윕: `boss-ai:runtime`)
- **문제(왜)**: 제작실 몬스터 화면 AI 탭은 패턴 SO의 직렬화 칸을 그대로 DATA로 노출한다. 기획자가 '찌르기 반경 4.4'를 보고 조정하면 실제 판정 반경은 2.2라서 수치를 항상 2배로 잘못 읽는다. 같은 파일의 normalChargeHitRadius(L606 radius 분기)는 CircleCast 반경 그대로라 한 변수(radius)에 단위가 다른 값 두 종류가 섞인다.
- **근거**: L61 `public float stabRadius = 4.4f;`, L90 `public float sweepRadius = 7.2f;`. 사용처는 L758 `hitboxObj.transform.localScale = Vector3.one * radius;`과 L718 `ringMark.transform.localScale = Vector3.one * radius;`이다. 주석 L703은 "둘 다 지름 기준 유닛 스프라이트라"라고 적는다. 히트박스 프리팹(ChargerElitePattern.asset의 stabHitboxPrefab·sweepHitboxPrefab, guid b4b5441b...)의 CircleCollider2D 반경은 0.5다.
- **검증 메모**: L61 stabRadius=4.4, L90 sweepRadius=7.2를 확인했다. 두 값은 L602 radius를 거쳐 L638/L718/L758에서 `localScale = Vector3.one * radius`로 쓰인다. ChargerElitePattern.asset의 두 히트박스 프리팹(guid b4b5441b…, Center Skill Hitbox Circle Prefab)의 CircleCollider2D m_Radius는 0.5다. 따라서 실제 판정 반경은 값의 절반이다. 반면 normalChargeHitRadius는 L…
- **고치는 법**: 필드 이름 변경과 DATA 키 이관은 과하다. stabRadius·sweepRadius의 Tooltip(L60, L89)에 '지름(월드 유닛). 실제 판정 반경은 절반'이라고 적고, L602 옆에 단위가 섞인다는 주석 한 줄을 두면 충분하다.
- **효과**: 제작실과 인스펙터에서 수치를 읽을 때 단위를 오해하지 않는다. 직렬화 키와 에셋은 그대로 둔다.
- **작업량**: M

<a id="t22"></a>
### T22. 본마스터 공통 기반과 죽은 로직 정리

- **우선순위** 22 · **최고 심각도** medium · **작업량** L · **포함** 대표 8건 + 함께 보고됨 1건 = 9건 (high 0 · medium 1 · low 8 / 확인됨 8 · 개연 1)
- **무엇을 바꾸나**: 1·2페이즈 브레인이 복붙으로 공유하는 약 250줄을 BoneMasterBrainBase로 올린다. 사실상 죽은 _firstTickDone, 항상 0인 부위 파괴 보너스, 미사용 API·상수·중복 문서를 지운다. _controller의 null 처리는 Init 한 곳으로 모으고, 2페이즈 브레인 교체에는 BaseEntity.SwapBrain을 쓴다. BossCounterTelegraph.Run은 게이지를 인자로 받게 하고, finally에 관한 틀린 주석을 고친다.
- **왜(지금의 비용·위험)**: 두 브레인의 복사본이 이미 어긋나기 시작했다(조준 고정 신호 누락이 양쪽에 똑같이 있다). 항상 0인 보너스 때문에 항등 수식 12곳과 거짓 로그가 남아 있다. ?.와 != null 방어 55곳이 실제 계약(컨트롤러 필수)을 흐린다. 'finally가 구독을 푼다'는 주석은 틀렸다. Unity는 중단된 코루틴의 finally를 실행하지 않는다.
- **어떻게**:
  1. BoneMasterBrainBase : BossAIPatternSO를 만들고 공용 필드와 헬퍼를 옮긴다. 직렬화 이름은 유지하거나 FormerlySerializedAs를 단다.
  2. 죽은 필드, 수식, API를 지운다.
  3. Init에서 컨트롤러가 없으면 즉시 실패시킨다.
  4. SwapBrain을 도입한다.
  5. Run의 인자를 게이지 하나로 줄인다.
  6. 주석을 바로잡는다.
- **효과**: 약 250줄의 중복을 없애고 죽은 코드 약 100~150줄을 지운다. 페이즈 사이에 동작이 어긋나는 일이 다시 생기지 않는다.
- **선행·주의**: T16(동작 버그)을 먼저 끝낸다. 직렬화 필드를 옮길 때 에셋 값이 보존되는지(FormerlySerializedAs) 확인한다. DATA 키가 바뀌면 굽기 검사를 갱신한다.
- **검증**: -Suite Combat(BoneMasterCombatCheck), -Suite Workshop(WorkshopMonsterCheck, 보스 패턴 칸), -Suite ProjectContent, 오프라인 컴파일.

#### A-030 · medium · 확인됨(confirmed) — BoneMaster 1·2페이즈 브레인이 약 250줄을 복붙으로 공유하고 이미 일부가 어긋나기 시작함
- **처리(Phase 3 wave 2, 2026-12-07)**: 해결. `BoneMasterBrainBase`(Assets/Scripts/SOData/AIPatterns)가 1·2페이즈 공통 칸 39개와 거리별 패턴 선택·카운터 전조·도약·패턴 종료를 한 벌로 가진다(중복 약 270줄 제거). 칸 이름이 그대로라 에셋 값·DATA 키는 유지된다.

- **위치**: `Assets/Scripts/SOData/AIPatterns/BoneMasterPhase2AIPatternSO.cs:827` (+관련: `Assets/Scripts/SOData/AIPatterns/BoneMasterAIPatternSO.cs`)
- **분류**: duplication (출처 스윕: `boss-ai:runtime`)
- **문제(왜)**: 아래 LeapSlam AimLock 버그나 SafeDirTo 폴백 같은 수정을 두 파일에 똑같이 넣어야 한다. 한 쪽만 고치는 일이 반복되고, 이미 ArmNextAttack처럼 의도인지 실수인지 구분할 수 없는 차이가 생겼다. 같은 이름의 DATA 칸이 두 문서에 따로 있어 기획자도 두 곳을 맞춰야 한다.
- **근거**: P2 `BasicAttack_LeapSlam`(L827-906)과 P1(L539-618)은 diff 결과 들여쓰기 한 줄만 다르다. SafeDirTo(P1 L214-220 / P2 L250-256), UpdateTargeting(P1 L202-212 / P2 L238-248), StartPattern, CancelByCounter(두 파일 모두 L354에 같은 주석), RollTelegraph, FinishBasicAttack, EndPattern, 카운터 색·확률·도약 필드도 중복이다. ArmNextAttack은 P1(L280-286)만 `_chaseStartTime = Time.time;`을 한다.
- **검증 메모**: 직접 diff해 봤다. P1 L539-618과 P2 L827-906의 BasicAttack_LeapSlam은 첫 줄 들여쓰기만 다르다. UpdateTargeting·SafeDirTo·CancelByCounter·RollTelegraph·OnAttack·EndPattern도 주석 문구만 조금 다르고 내용은 같다. OnAttack의 '[버그 수정 — 투구 파괴 효과 미적용]'은 두 파일에 따로 들어가 있어, 같은 수정을 두 번 했다는 흔적이다. 다만 '이미 어긋나기 시작했다'는 근거는 틀렸다. P2에는 chaseTimeLimit·_ch…
- **고치는 법**: `BoneMasterBrainBase : BossAIPatternSO`를 두고 공용 필드(카운터 색·확률, 도약 수치)와 헬퍼(SafeDirTo, Warp, UpdateTargeting, LeapSlam, CancelByCounter, EndPattern)를 옮긴다. 페이즈별 차이(특수 패턴 목록, 추격 제한)만 하위 클래스에 남긴다. 직렬화 필드 이름을 유지하면 에셋·DATA 키는 그대로 산다.
- **효과**: 보스 로직이 약 250줄 줄고 버그 수정이 한 곳에서 끝난다. 페이즈 간 의도치 않은 동작 차이가 사라진다.
- **작업량**: L

#### A-077 · low · 확인됨(confirmed) — BossCounterTelegraph가 강제 중단 때도 finally로 구독이 풀린다고 적혀 있지만, Unity는 중단된 코루틴의 finally를 실행하지 않는다

- **위치**: `Assets/Scripts/Combat/Boss/BossCounterTelegraph.cs:20` (+관련: `Assets/Scripts/Entities/Enemy/BoneMasterController.cs`, `Assets/Scripts/SOData/AIPatterns/EliteChargerAIPatternSO.cs`)
- **분류**: naming-docs (출처 스윕: `sweep-timing:sweep,boss-ai:runtime`)
- **문제(왜)**: 부위 파괴(BoneMasterController.cs:434의 StopAllCoroutines)나 StopActivePattern(:216)으로 패턴이 끊기면 :114에서 붙인 클로저가 게이지 이벤트에 남는다. 지금은 클로저가 죽은 지역 변수만 바꾸고, CloseWindow와 BossAttackIndicator.Stop은 컨트롤러가 대신 해서 기능상 문제가 없다. 하지만 이 주석을 믿고 finally에 상태 복원을 더하면 강제 중단 때는 실행되지 않는다. 같은 전제가 EliteChargerAIPatternSO.RunSpecialPattern의 finally(:1010-1026, OnAttackCancelled가 보완)와 NormalRoomEvent.DelayedSpawnEnemyWithVFX의 `finally { arrivalsPending--; }`에도 있다.
- **근거**: :20 `/// 페이즈 전환, 사망). try/finally 로 구독을 반드시 푼다 — 안 풀면 핸들러가 영원히 살아남아`, :114 `gauge.OnGaugeBroken += OnBroken;`, :140 `finally`. 이 주석과 반대로 BoneMasterController.cs:226-228은 'StopCoroutine 으로 끊긴 이터레이터는 finally 를 실행하지 않으므로'라고 적고, EliteChargerAIPatternSO.cs:746도 같은 전제다.
- **검증 메모**: BossCounterTelegraph.cs:18-21 주석(인용 문구는 :20)이 'try/finally로 구독을 반드시 푼다'고 적었다. :114에서 구독하고 :140-148의 finally에서 해제·CloseWindow·Indicator.Stop을 한다. Unity의 StopCoroutine/StopAllCoroutines는 이터레이터의 Dispose를 부르지 않는다. 그래서 BoneMasterController.cs:211-228(StopActivePattern)과 :433-438(흉갑 파괴 StopAllCoroutines)의…
- **고치는 법**: 주석만 고친다: 'finally는 정상 종료와 예외에서만 실행된다. StopCoroutine/StopAllCoroutines 중단의 정리는 BoneMasterController.StopActivePattern과 흉갑 파괴 분기의 CloseWindow·CleanupDanglingTelegraphs가 맡는다.' 핸들러 누적까지 없애려면 BossCounterGauge.CloseWindow()에서 OnGaugeBroken = null로 비운다. 구독자가 이 한 곳뿐이고 텔레그래프가 구독 전에 CloseWindow를 먼저 부르므로 순서상 안전하다.
- **효과**: 코루틴 정리 계약이 코드베이스 안에서 하나로 맞춰져, finally에 의존한 정리 누락이 새로 생기지 않는다.
- **작업량**: S
- **함께 보고됨**:
  - **A-099** · low · 확인됨(confirmed) — BossCounterTelegraph의 OnGaugeBroken 구독은 패턴이 중단되면 풀리지 않는데, 문서는 finally가 보장한다고 적혀 있다. 위치 `Assets/Scripts/Combat/Boss/BossCounterTelegraph.cs:114`. 더한 관점: 진짜 파훼 창이 열린 동안 부위 파괴·페이즈 전환·패턴 중단이 오면, 죽은 코루틴의 클로저(OnBroken)가 게이지 이벤트에 남는다. 지금은 지역 bool만 바꾸므로 무해하지만, 중단될 때마다 델리게이트가 쌓인다. 더 큰 문제는 문서가 보장하지 않는 것을 보장한다고 적어 둔 점이다. 다음 사람이 finally에 중요한 정리(Result 플래그, 인디케이터 등)를 더하면 그대로 샌다.

#### A-119 · low · 확인됨(confirmed) — 미사용 API·상수·매개변수와 중복 XML 문서
- **처리(Phase 3 wave 1, 2026-12-07)**: 완료. `StateLastHitEventTime`, 2페이즈 `Pattern1~3Label`, `BossCombat.DealCircle`의 `excludeRadius`, 겹친 XML 문서 삭제.

- **위치**: `Assets/Scripts/SOData/Define/AIPatternSO/BossAIPatternSO.cs:191` (+관련: `Assets/Scripts/SOData/AIPatterns/BoneMasterPhase2AIPatternSO.cs`, `Assets/Scripts/Combat/Boss/BossCombat.cs`, `Assets/Scripts/Combat/Boss/BossActionScheduler.cs`, `Assets/Scripts/SOData/AIPatterns/EliteChargerAIPatternSO.cs`)
- **분류**: dead-code (출처 스윕: `boss-ai:design`)
- **문제(왜)**: 죽은 공개 API와 잘못 붙은 문서 때문에 '쓰이는 기능'으로 오해하고 유지보수하게 된다.
- **근거**: 191 `public static float StateLastHitEventTime(Animator anim, string stateName)`는 호출처가 0이다(git grep 결과 정의 1건). 174–190에는 StateHitEventTime 문서가 섞여 있다. P2:195–197 `private const string Pattern1Label/2/3`은 미사용이다. BossCombat.cs:45 `DealCircle(..., float excludeRadius = 0f)`의 excludeRadius를 넘기는 호출이 없다. 중복 `<summary>` 블록이 P1 318–327, P2 324–330, P1 633–639에 있다. BossActionScheduler는 유일한 사용처가 엘리트 327 `new…`
- **검증 메모**: git grep으로 확인한 결과 StateLastHitEventTime(BossAIPatternSO:191)은 정의뿐이고 L174-190에는 StateHitEventTime용 summary가 앞에 붙어 있다. Pattern1/2/3Label(P2:195-197)도 정의뿐이다. DealCircle의 excludeRadius를 넘기는 호출은 없다. 중복 summary는 P1 318-327·P1 633-639·P2 324-325에서 확인했다. 다만 BossActionScheduler(3,2)의 3·2는 기본·특수 패턴의 가짓수라서 매직 …
- **고치는 법**: StateLastHitEventTime, Pattern*Label, excludeRadius 매개변수, 중복 summary를 삭제한다. BossActionScheduler는 그대로 두고 '다른 보스도 재사용' 문구만 고친다.
- **효과**: 약 45줄 삭제.
- **작업량**: S

#### A-127 · low · 확인됨(confirmed) — 2페이즈 _firstTickDone 첫 틱 잠금은 결정 함수와 EndPattern 때문에 사실상 죽은 로직
- **처리(Phase 3 wave 1, 2026-12-07)**: 완료. 2페이즈 `_firstTickDone`(필드·Init 초기화·첫 틱 블록) 삭제.

- **위치**: `Assets/Scripts/SOData/AIPatterns/BoneMasterPhase2AIPatternSO.cs:273`
- **분류**: dead-code (출처 스윕: `boss-ai:design`)
- **문제(왜)**: 읽는 사람은 첫 특수기 지연이 있다고 생각하지만 실제 첫 행동은 집행이고, 그 뒤 잠금은 EndPattern 값이 정한다. 튜닝해도 효과가 없는 상태 코드다.
- **근거**: 273 `if (!_firstTickDone)` 아래(273–278)에서 첫 틱에 _specialLockUntil을 설정한다(210 필드, 217–222 리셋). 하지만 EnemyAIDecisions.BoneMasterPhaseTwo는 `!executionDone`이면 잠금을 보기 전에 Skill을 반환하고, 집행이 끝나면 EndPattern이 _specialLockUntil을 덮어쓴다.
- **검증 메모**: 273-278에서 첫 틱에 _specialLockUntil을 설정한다. EnemyAIDecisions.BoneMasterPhaseTwo(35-41)는 사거리 밖이면 Follow, `!executionDone`이면 잠금과 무관하게 Skill을 반환한다. ExecutionRoutine은 중단(665)과 정상 종료(675) 모두 EndPattern으로 _specialLockUntil을 덮어쓴다. 그래서 첫 틱 잠금은 어떤 결정에도 쓰이지 않는다.
- **고치는 법**: _firstTickDone 필드와 블록을 삭제한다. 첫 지연이 필요하면 EndPattern(extraLock) 한 곳에서 정한다.
- **효과**: 약 12줄 삭제.
- **작업량**: S

#### A-129 · low · 확인됨(confirmed) — _controller null 처리 불일치: ?.와 != null 검사 약 55곳과 무검사 호출이 공존
- **처리(Phase 3 wave 2, 2026-12-07)**: 해결. 기반 `Init`이 개체가 `BoneMasterController`가 아니면 `LogError` 뒤 throw하고, 그 뒤의 `_controller?.`·`!= null` 분기를 모두 지웠다. `BoneMasterCombatCheck.CheckExecution`은 실제 페이즈 전환처럼 `Init` 뒤 집행을 돌린다.

- **위치**: `Assets/Scripts/SOData/AIPatterns/BoneMasterAIPatternSO.cs:426` (+관련: `Assets/Scripts/SOData/AIPatterns/BoneMasterPhase2AIPatternSO.cs`)
- **분류**: error-handling (출처 스윕: `boss-ai:design`)
- **문제(왜)**: 컨트롤러가 없으면 어차피 첫 패턴에서 NullReferenceException이 난다. 그런데도 방어 분기(Warp else, StartPattern else, SlideDistance null 경로)가 '컨트롤러 없이도 동작한다'는 착각을 주고, 읽어야 할 분기만 늘린다.
- **근거**: 426 `_controller.PrepareAttack(animState_Sweep, tele);`, 455 `float tail = _controller.ReleaseAttack();`, 504 `_controller.PrepareAttack(animState_Thrust, tele);`는 null 검사가 없다(P1 561·612, P2 425·454·483·495·541·562·743·776·849·900도 같음). 같은 파일에는 `_controller?.` 약 34곳과 `_controller != null` 약 21곳이 있고, Init은 캐스트 실패 때 LogError만 남긴다(P1 184–187).
- **검증 메모**: 426/455/504에서 `_controller.`를 검사 없이 쓰고, 같은 파일에 `_controller?.`와 `!= null` 분기가 섞여 있다. Init(180-187)은 LogError만 남긴다. 다만 실제로 null이 되는 경로는 없다. 제작실 몬스터 화면(Monsters.cs:343-345)이 BossAIPatternSO를 같은 타입의 적에게만 고르게 하기 때문이다. 정리 수준의 문제다.
- **고치는 법**: Init에서 컨트롤러가 없으면 즉시 throw(또는 enabled=false)하고, 나머지 ?.·!= null 방어 분기를 지운다.
- **효과**: 약 40개 분기 단순화. 실패가 한 곳에서 명확하게 드러난다.
- **작업량**: S

#### A-133 · low · 확인됨(confirmed) — 공용이라던 BossCounterTelegraph.Run이 BoneMasterController에 묶여 있고 인자가 10개

- **위치**: `Assets/Scripts/Combat/Boss/BossCounterTelegraph.cs:80`
- **분류**: coupling (출처 스윕: `boss-ai:design`)
- **문제(왜)**: 다른 보스(엘리트 등)가 카운터 예고를 쓰려면 BoneMasterController가 있어야 한다. 인자가 길어 호출부마다 순서 실수 위험이 있다.
- **근거**: 80 `BoneMasterController controller,`로 받지만 실제로 쓰는 것은 105 `BossCounterGauge gauge = controller != null ? controller.CounterGauge : null;` 하나다. 시그니처는 entity·controller·duration·dir·kind·color·gaugeAmount·result·onTick·fakeHealPerHit 10개이고, P1/P2 호출부가 같은 SO 필드를 반복해 넘긴다.
- **검증 메모**: Run의 controller 매개변수(L80)는 L105의 controller.CounterGauge에만 쓰인다. 호출부는 두 BoneMaster 브레인에 있는 6곳뿐이다. 다른 보스가 아직 쓰지 않으므로 결합은 실제 비용이 아니라 정리 거리다.
- **고치는 법**: 설정 struct는 과하다. 매개변수 타입만 `BossCounterGauge gauge`로 바꾸고, 호출부 6곳에서 `_controller?.CounterGauge`를 넘기면 된다.
- **효과**: BoneMasterController 결합이 제거된다. 인자 수는 그대로다.
- **작업량**: S

#### A-138 · low · 확인됨(confirmed) — 항상 0인 부위 파괴 보너스가 약 12곳의 항등 수식과 거짓 로그를 남김
- **처리(Phase 3 wave 1, 2026-12-07)**: 완료. 부위 파괴 0 보너스 필드 3개·`AttackRangeBonus`·`PatternCastSpeedBonus`·`_baseMoveSpeedCached`와 1·2페이즈의 `rangeMul`·`csMul` 항등 수식을 지웠다. 부위 파괴 로그는 받는 피해 증가만 적는다.

- **위치**: `Assets/Scripts/Entities/Enemy/BoneMasterController.cs:39` (+관련: `Assets/Scripts/SOData/AIPatterns/BoneMasterAIPatternSO.cs`)
- **분류**: over-engineering (출처 스윕: `boss-ai:design`)
- **문제(왜)**: AttackRangeBonus·PatternCastSpeedBonus가 항상 0이라 P1/P2 약 12곳의 rangeMul/csMul 곱셈은 의미가 없는데 패턴 수치를 읽기만 어렵게 한다. 로그와 주석이 없는 효과를 주장해 디버깅을 오도한다. '집행 가속을 물릴 자리'라는 근거도 낡았다. 집행은 executionCastSpeedScale을 직접 쓴다(P2:738).
- **근거**: 39 `// 0 이면 rangeMul = csMul = 1 이라 모든 수식이 항등이 된다. 되살리지 마라.`, 40–42에서 helmet/pauldron/chest 보너스가 모두 0f(프리팹 값도 0)다. 그런데 413 `Debug.Log("... 투구 파괴! 받는피해 +15%, 공격범위 +15%")`, 418·426도 '+15% 시전속도/이동속도'를 출력한다. 423·497 `Stats.SetBaseMoveSpeed(_baseMoveSpeedCached * (1f + chestBreakMoveSpeedBonus));`, 490–497에는 이 0 배율을 위한 버그 수정 주석이 있다. P1:552 주석은 '투구를 깨면 ... 1.6 × 1.15'라고 쓴다.
- **검증 메모**: BoneMasterController.cs:40-42의 세 보너스는 0f이고, 프리팹 Boss Bone Master.prefab:357-359도 0이다. AttackRangeBonus/PatternCastSpeedBonus(157-158)를 바꾸는 곳은 411·416뿐이라 항상 0이다. 그래서 P1(379·415-416·494-495·543)과 P2(379·413-414·513-514·739·831)의 rangeMul/csMul은 항등이다. 413·418·426의 '+15%' 로그와 P1:553 주석의 '1.6 × 1.15'도 사실…
- **고치는 법**: 세 필드, AttackRangeBonus/PatternCastSpeedBonus, rangeMul/csMul 곱셈, SetBaseMoveSpeed 보정 분기와 관련 주석을 삭제한다. 로그에는 받는 피해 증가만 남긴다.
- **효과**: 약 40줄 삭제, 수식 약 12곳 단순화, 거짓 로그 3줄 정정.
- **작업량**: S

#### A-187 · low · 개연(plausible) — 2페이즈 브레인 교체가 BaseEntity.Initialize의 복제 로직을 다시 구현
- **처리(Phase 3 wave 2, 2026-12-07)**: 보류(선택 항목, 진행하지 않음).

- **위치**: `Assets/Scripts/Entities/Enemy/BoneMasterController.cs:505` (+관련: `Assets/Scripts/Entities/BaseEntity.cs`)
- **분류**: duplication (출처 스윕: `boss-ai:design`)
- **문제(왜)**: 브레인 생성 규칙(복제, Init, 이전 브레인 정리)이 바뀌면 두 곳을 고쳐야 한다. minionData가 무엇을 가리키는지(1페이즈 값인지)도 코드로 드러나지 않는다.
- **근거**: 505 `var newAi = ScriptableObject.Instantiate(phase2Data.aiPattern);`, 507 `newAi.Init(this);`, 508 `SetRuntimeBrain(newAi);`, 509 `Destroy(oldBrain)`. 556–559 `private void SetRuntimeBrain(AIPatternSO brain) { _runtimeBrain = brain; }`. 같은 일을 BaseEntity.cs:358 `_runtimeBrain = Instantiate(patternToUse);`가 한다. minionData는 1페이즈 데이터로 남는다.
- **검증 메모**: L505-509와 BaseEntity.cs:357-359가 Instantiate, Init, 이전 브레인 Destroy를 각각 따로 한다. SetRuntimeBrain(L556)은 한 줄짜리 래퍼다. 중복은 4~5줄이고 동작 차이는 없어 정리 수준이다. 페이즈 전환에서 Init이 CurrentState를 Idle로 되돌리는 순서 의존(L507 주석)이 있으므로, 공용화할 때 그 순서를 지켜야 한다.
- **고치는 법**: BaseEntity에 `protected void SwapBrain(AIPatternSO pattern)`(Instantiate, Init, 이전 브레인 Destroy)을 두고 Initialize와 페이즈 전환이 함께 쓴다. SetRuntimeBrain 래퍼는 삭제한다.
- **효과**: 약 5줄 삭제.
- **작업량**: S

<a id="t23"></a>
### T23. CharacterHealth 구조 정리

- **우선순위** 23 · **최고 심각도** medium · **작업량** L · **포함** 대표 7건 + 함께 보고됨 2건 = 9건 (high 0 · medium 1 · low 8 / 확인됨 6 · 개연 3)
- **무엇을 바꾸나**: 피해 진입점은 TakeDamage 하나만 남기고, ApplyDamage는 private로 둔다. 약 200줄인 ApplyDamage에서는 BaseEntity와 PlayerController를 Init에서 캐시하고, 특정 적 분기를 빼낸다. 두 가지 뜻으로 쓰이는 OnDamageReceived 이벤트의 이름을 구분한다. 경직 매직 넘버는 상수로, '플레이어인가' 판정은 _stat.IsPlayer로, 팝업 종류는 enum으로 바꾼다. 피격 한 번에 약 15회 하던 계층 탐색은 캐시로 줄인다.
- **왜(지금의 비용·위험)**: 진입점이 세 겹이라 어느 경로가 어떤 가드를 거치는지 추적하기 어렵다. 이것이 T07 버그들의 배경이다. 같은 이름의 이벤트가 '시도'와 '실제 피해'를 뜻해서 구독자가 잘못 고를 수 있다. 문자열 팝업 키는 오타가 나도 조용히 실패한다.
- **어떻게**:
  1. GetDamage 호출 약 15곳을 TakeDamage로 바꾸고 GetDamage를 지운다.
  2. Init에서 _entity와 _player를 캐시한다.
  3. 인스턴스 이벤트를 OnIncomingDamage로 개명한다(BossCounterGauge 한 곳).
  4. KnockbackRecover 상수를 둔다.
  5. 자기 판정 4곳을 _stat.IsPlayer로 바꾼다.
  6. DamagePopupKind enum을 만들고, popupText는 sourceName으로 바꾼다.
  7. 구독자는 target.Stat을 쓰게 한다.
- **효과**: 피해 진입점이 3개에서 1개로 줄고, 피격 한 번에 하던 계층 탐색 약 15회가 몇 회로 줄어든다. 매직 넘버와 문자열 키가 사라진다.
- **선행·주의**: T07과 T17을 먼저 해서 동작 변경과 구조 변경을 나눈다. 공개 이벤트·메서드의 이름을 바꿀 때는 Assets/Editor 검사 코드의 참조도 함께 고친다.
- **검증**: -Suite Combat, -Suite CombatPolish, -Suite Typography(피해 숫자·팝업), -Suite Save(체력 복원), 오프라인 컴파일.

#### A-037 · medium · 확인됨(confirmed) — CharacterHealth.ApplyDamage가 약 200줄 갓 메서드: 장비 발동·접촉 넉백 계산·플레이어 피격 반응·카메라 신호까지 싱글턴을 직접 참조함

- **위치**: `Assets/Scripts/Entities/CharacterHealth.cs:140` (+관련: `Assets/Scripts/Systems/Growth/EquipmentInventoryManager.cs`, `Assets/Scripts/Player/MeleeCombatController.PlayerAttack.cs`)
- **분류**: structure (출처 스윕: `entities-minion:design`)
- **문제(왜)**: 피해 파이프라인 하나가 GameManager·EquipmentInventoryManager·CameraSettingsSO 싱글턴과 MeleeCombatController·DualSplitAIPatternSO·PlayerController·MonsterDeathHandler 타입을 직접 안다. 새 효과를 넣을 때마다 '어느 줄 앞/뒤인가'가 버그가 되고(주석이 경고하는 빙결 파쇄·슈퍼아머 순서), 매 타격마다 GetComponentInParent를 최대 4번 돈다(187, 222-225, 257, 336). EquipmentInventoryManager는 이미 DamageEventBus.OnAttackHitResolved를 구독하고 있어(EquipmentInventoryManager.cs:276) 장비 발동을 여기서 직접 부를 이유가 없다.
- **근거**: 140-343 한 메서드 안에: 204-212 `if (info.playerBasicAttack != null && info.attacker.TryGetComponent<MeleeCombatController>(out var melee)) { var settings = CameraSettingsSO.Instance; ... settings.contactKnockbackBonus ...}`, 228 `attackerEntity.Brain is DualSplitAIPatternSO`, 257 `GetComponentInParent<PlayerController>() is { } player` → `player.ReactToHit(...)`, 286-289 `Signal.Fire(...)`, 319-326 `Eq…`
- **검증 메모**: ApplyDamage(140-343)가 약 200줄이고, 인용한 줄은 모두 실제 코드와 같다. 다만 비용은 과장됐다. GetComponentInParent는 매 타격 무조건 4번 돌지 않는다. 187은 경직·넉백일 때, 257은 적 등급 피해가 플레이어에게 들어갈 때, 336은 사망 때만 돈다. 매 타격 도는 것은 222-225의 공격자 GetComponent/InParent뿐이다. 그래서 핫패스 성능 문제가 아니라 유지보수 비용이므로 medium으로 낮춘다. 제안한 수정 (1)은 틀렸다. DamageEventBus.OnAttack…
- **고치는 법**: 장비 발동은 지금 자리(피해 반응 뒤)에 그대로 둔다. 작은 정리만 한다. (a) Init에서 `_entity = GetComponentInParent<BaseEntity>()`와 `_player = GetComponentInParent<PlayerController>()`를 캐시해 187·257에서 쓴다. (b) 사자탈 감속(219-233)과 접촉 넉백 보정(204-213)을 private 메서드로 빼서 순서를 호출 순서로 드러낸다. 이벤트 구독으로 옮기는 것은 빙결 파쇄 순서를 보장할 수 있을 때만 한다.
- **효과**: ApplyDamage가 짧아지고 타격당 부모 탐색 일부가 줄어든다. 빙결 자가 파쇄 순서는 그대로 지킨다.
- **작업량**: M

#### A-067 · low · 확인됨(confirmed) — CharacterHealth의 피해 진입점이 TakeDamage → GetDamage → ApplyDamage로 세 겹임

- **위치**: `Assets/Scripts/Entities/CharacterHealth.cs:69`
- **분류**: structure (출처 스윕: `sweep-overeng:sweep`)
- **문제(왜)**: 같은 동작에 공개 이름이 둘 있어 '어느 쪽이 정식 경로인가'를 매번 확인해야 한다. 나중에 한쪽에만 전처리(예: 로그, 반사)를 넣으면 이중 경로 버그가 된다.
- **근거**: CharacterHealth.cs:69-72 `public void TakeDamage(DamageInfo info) { GetDamage(info); }`, 137행 `public void GetDamage(DamageInfo info) => ApplyDamage(info);`. 외부 호출은 GetDamage와 TakeDamage가 각각 약 15곳에 섞여 있다.
- **검증 메모**: CharacterHealth.cs:69-72 TakeDamage→GetDamage와 137행 GetDamage=>ApplyDamage(140행 internal bool)를 확인했다. `.GetDamage(` 호출과 `.TakeDamage(` 호출이 각각 15건씩 섞여 있다. TakeDamage는 IDamageable 인터페이스 구현이고 TrapBombBarrel도 구현하므로, 남겨야 할 정식 진입점은 TakeDamage가 맞다.
- **고치는 법**: 공개 진입점을 TakeDamage 하나로 정하고 GetDamage 호출 약 15곳을 기계적으로 바꾼 뒤 GetDamage를 삭제한다. ApplyDamage는 private로 둔다.
- **효과**: 약 5줄을 삭제하고 공개 API 하나를 제거한다. 피해 진입점이 하나가 된다.
- **작업량**: S
- **함께 보고됨**:
  - **A-146** · low · 확인됨(confirmed) — 피해 진입점이 TakeDamage·GetDamage·ApplyDamage 셋으로 갈라져 있음. 위치 `Assets/Scripts/Entities/CharacterHealth.cs:137`. 더한 관점: 같은 동작에 이름이 셋이라 검색과 리뷰에서 피해 경로를 놓치기 쉽다.

#### A-087 · low · 확인됨(confirmed) — 같은 이름 OnDamageReceived가 인스턴스(시도)와 버스(실제 피해)에서 다른 의미로 쓰인다

- **위치**: `Assets/Scripts/Entities/CharacterHealth.cs:35` (+관련: `Assets/Scripts/Combat/DamageEventBus.cs`)
- **분류**: naming-docs (출처 스윕: `sweep-dup:sweep,entities-minion:design`)
- **문제(왜)**: 인스턴스 이벤트는 무적으로 막힌 공격에도 울리고 버스 이벤트는 실제 피해에만 울리는데 이름이 같다. 구독자가 반대쪽을 고르면 무적 중 피격음이나 반응이 나간다. CharacterHealth의 인스턴스 이벤트 9종(OnDamageTaken, TakeDamageEvent, UpdateHPBar …)도 의미가 겹친다.
- **근거**: CharacterHealth.cs:35 `public event Action<DamageInfo> OnDamageReceived;`는 146 `OnDamageReceived?.Invoke(info);`처럼 사망·무적 검사(148) 전에 발생한다. 281 `DamageEventBus.TriggerDamageReceived(this, info);`는 실제 HP 피해 뒤에만 발생한다. 실드 흡수 때는 246 `OnDamageTaken?.Invoke(0f)`.
- **검증 메모**: CharacterHealth.cs:146의 인스턴스 OnDamageReceived는 148행 isDead/invincible 검사보다 먼저 발생하고, 281의 DamageEventBus.TriggerDamageReceived는 실제 HP 피해 뒤에 발생한다. 인스턴스 이벤트의 구독자는 BossCounterGauge 하나다. 이 클래스는 문서 주석(9행)에 의도를 밝히고 두 이벤트를 모두 구독하며 구분해서 쓴다. 따라서 지금 잘못 고른 구독자는 없고 이름 혼동만 남는다. 제안한 병합은 틀렸다. TakeDamageEvent(int, t…
- **고치는 법**: 인스턴스 이벤트만 `OnIncomingDamage`로 바꾼다(BossCounterGauge 한 곳 수정). 이벤트 병합은 하지 않는다.
- **효과**: 이벤트 이름이 뜻을 드러낸다. 줄 수는 거의 줄지 않는다.
- **작업량**: S

#### A-145 · low · 확인됨(confirmed) — 경직 시간이 코드 세 곳에 서로 다른 매직 넘버(0.2/0.25/0.245)로 박혀 있음

- **위치**: `Assets/Scripts/Entities/CharacterHealth.cs:196` (+관련: `Assets/Scripts/Entities/BaseEntity.cs`, `Assets/Scripts/Core/CommandData.cs`)
- **분류**: config-infra (출처 스윕: `entities-minion:design`)
- **문제(왜)**: 주석은 '통일'이라 말하지만 값이 셋이다. 넉백이 있는 타격은 0.2초 경직 직후 0.25초로 덮이고, 에이전트 재활성 시간과 경직 시간이 따로 노는다. 상태이상 수치는 StatusBalanceSO(StatusRules)로 옮겼는데 경직만 코드에 남아 제작실에서 조절할 수 없다.
- **근거**: CharacterHealth.cs:196 `_status.ApplyStatus(StatusType.Hitstun, 0.2f); // 0.2초 경직`, 261 `_status?.ApplyStatus(StatusType.Hitstun, .245f);`, BaseEntity.cs:637 `ApplyStatus(StatusType.Hitstun, 0.25f)` 주석 '기존 평타 경직과 통일된 0.25초', 646 `ReenableAgentAfterKnockback(0.25f)`, 653 `Time.time + 0.25f`.
- **검증 메모**: CharacterHealth.cs:196의 0.2f, :261의 .245f, BaseEntity.cs:637·646·653의 0.25f를 확인했다. 다만 .245는 플레이어 피격 반응이라 적 경직과 목적이 다르다. 0.2 뒤에 0.25로 갱신되는 것도 체감 차이가 거의 없다. 이 값들을 StatusBalanceSO 세 칸으로 옮기는 것은 요청 없는 확장이다.
- **고치는 법**: BaseEntity의 0.25 세 곳만 `const float KnockbackRecover = 0.25f` 하나로 묶고, CharacterHealth:196의 경직은 같은 상수를 쓰거나 그대로 둔다. SO로 옮기는 것은 기획자가 조절을 요청할 때 한다.
- **효과**: 상수 하나로 넉백 경직과 에이전트 재활성 시간을 맞춘다.
- **작업량**: S

#### A-152 · low · 확인됨(confirmed) — '플레이어인가?' 판정이 범위 안에서만 5가지 방식으로 흩어져 있음(레이어·루트 태그·자기 태그·GetComponentInParent·캐시)

- **위치**: `Assets/Scripts/Entities/CharacterHealth.cs:394` (+관련: `Assets/Scripts/Entities/CharacterVisualFeedback.cs`, `Assets/Scripts/Entities/CharacterStat.cs`)
- **분류**: structure (출처 스윕: `entities-minion:design`)
- **문제(왜)**: 이미 `CharacterStat.IsPlayer`가 캐시돼 있는데 쓰지 않는다. 이 판정은 과거에 'stat.tag == "Player"가 늘 false' 같은 버그를 냈다. 자식 레이어가 바뀌거나(대시 레이어는 지금 루트만 바꿈) 태그 구조가 바뀌면 한 곳만 틀어진다. Die가 틀리면 플레이어가 게임오버 대신 자식 오브젝트 Destroy(406) 경로로 빠진다.
- **근거**: CharacterHealth.cs:394 `bool isPlayer = gameObject.layer == Layers.Player; // (추가) 여기 뭔가 긴데 Player 인식 못 하길래 ...`, 286 `transform.root.CompareTag("Player")`, 257 `GetComponentInParent<PlayerController>() is { } player`, 85 `attacker.layer == Layers.Player || attacker.layer == Layers.PlayerDash`; CharacterVisualFeedback.cs:455 `gameObject.CompareTag("Player") || transform.root.CompareTag("Player")`;…
- **검증 메모**: 인용한 판정은 실제로 모두 있다. CharacterHealth.cs:85, :257, :286/:288, :394, CharacterVisualFeedback.cs:455, CharacterStat.cs:257-266이다. 그러나 현재 버그는 없다. Player Melee.prefab의 CharacterStatStuff는 m_Layer: 8(Player)이라 Die의 판정(:394)이 맞게 동작한다. 대시는 루트 레이어만 바꾸므로 자식의 판정에 영향이 없다. '플레이어 사망 오분기'는 프리팹 구조가 바뀔 때만 생기는 가정이다. 판정…
- **고치는 법**: CharacterHealth 안의 자기 판정(:257, :286, :394)과 CharacterVisualFeedback:455만 `_stat.IsPlayer`로 바꾼다. 공격자 판정(:85, :288)은 PlayerDash 레이어를 처리하고 있어 그대로 둬도 된다. UpdateTeamStatus의 폴백(:264-266)은 PlayerController가 없는 Army 오브젝트용일 수 있으니, 쓰는 곳이 없는지 확인한 다음에 지운다.
- **효과**: 자기 판정 4곳이 캐시 1곳으로 줄어든다. 동작은 바뀌지 않는다.
- **작업량**: S
- **함께 보고됨**:
  - **A-202** · low · 개연(plausible) — 플레이어 판별이 태그·레이어·참조 비교 등 6가지로 흩어져 있다. 위치 `Assets/Scripts/Entities/CharacterHealth.cs:394`. 더한 관점: SetDashLayer는 루트만 Player_Dash로 바꾸고 CharacterStatStuff 자식은 레이어 8을 유지한다. 그래서 레이어 비교는 대상이 루트인지 자식인지, PlayerDash까지 보는지에 따라 대시 중 결과가 갈린다. 394의 주석은 이 불일치로 이미 한 번 인식 실패가 있었음을 보여준다. 판별 규칙을 바꿀 때(예: 소유 소환수 포함) 위치마다 다르게 남는다.

#### A-178 · low · 개연(plausible) — 피해 팝업 종류를 문자열 키("MISS"/"Shield"/"Combo"/"Normal"/한글 이름)로 주고받으며 popupText가 DPS 이름도 겸함

- **위치**: `Assets/Scripts/Entities/CharacterHealth.cs:266` (+관련: `Assets/Scripts/UI/Text/FloatingTextSpawner.cs`, `Assets/Scripts/Systems/DPSMeter.cs`)
- **분류**: data-contract (출처 스윕: `entities-minion:design,sweep-overeng:sweep`)
- **문제(왜)**: 오타 하나가 조용히 스타일을 바꾼다. popupText가 있으면 Combo가 덮여 콤보 마무리 스타일이 사라진다. 한글 이름 키는 팝업에 표시되지 않는 죽은 라벨이다. 표시 종류와 출처 이름이라는 두 의미가 한 필드에 섞여 있다.
- **근거**: 165 `TakeDamageEvent?.Invoke(0, info.type, "MISS", false);`, 248 `"Shield"`, 266-268 `string popupStr = info.feedbackComboFinish ? "Combo" : "Normal"; if (!string.IsNullOrEmpty(info.popupText)) popupStr = info.popupText;`. CharacterStatus.cs:177 `"중독"`, 186 `"출혈"`, 423 `"출혈 터짐"`, 484 `"빙결"`. 받는 쪽 FloatingTextSpawner.cs:78·87-99는 `typeStr == "MISS"`, `"Shield"`, `"Combo"`를 비교하고, DPSMeter.cs:100은 같은…
- **검증 메모**: 문자열 키 계약은 FloatingTextSpawner.cs:78-99와 DPSMeter.cs:100에서 확인했다. 다만 'popupText가 Combo를 덮는다'는 시나리오는 지금 성립하지 않는다. feedbackComboFinish를 켜는 플레이어 평타(MeleeCombatController.PlayerAttack.cs:233)는 popupText를 ""로 둔다. popupText를 가진 소환수 마무리(MeleeCombatController.cs:222)는 feedbackComboFinish를 켜지 않는다. 실제 버그가 아닌 유지…
- **고치는 법**: `enum DamagePopupKind { Hit, Combo, Miss, Shield }`를 TakeDamageEvent 인자로 넘기고, DamageInfo.popupText는 `sourceName`으로 개명해 DPS·로그 전용으로 둔다.
- **효과**: 문자열 비교를 enum으로 바꿔 오타 위험을 없앤다. 지금 보이는 동작은 바뀌지 않는다.
- **작업량**: S

#### A-199 · low · 개연(plausible) — 피격 1회마다 ApplyDamage와 피해 이벤트 구독자들이 계층 탐색을 약 15회 반복함

- **위치**: `Assets/Scripts/Entities/CharacterHealth.cs:222` (+관련: `Assets/Scripts/Managers/Camera/CameraManager.cs`, `Assets/Scripts/Effect/PolishFeedback.cs`, `Assets/Scripts/Effect/WorldSparkField.cs`, `Assets/Scripts/Audio/PlayerCombatSoundController.cs`, `Assets/Scripts/Systems/DPSMeter.cs`)
- **분류**: performance (출처 스윕: `sweep-perf:sweep`)
- **문제(왜)**: 휩쓸기 한 번에 적 20마리가 맞으면 같은 프레임에 수백 번의 계층 탐색이 몰린다. - 공격자가 플레이어나 적의 루트일 때 CharacterStat은 자식(CharacterStatStuff)에 있다. 그래서 GetComponent가 실패하고, GetComponentInParent가 씬 루트까지 올라갔다가 실패한 뒤, GetComponentInChildren으로 겨우 찾는다. 이 과정을 L155와 L348에서 두 번 한다. - 대상의 BaseEntity·PlayerController·PixelActorMotion은 바뀌지 않는 참조인데도 핸들러마다 피격마다 다시 찾는다. - 에디터에서는 실패한 GetComponent마다 fake-null 객체 할당까지 생긴다.
- **근거**: CharacterHealth 내부: - L155 `var attackerStat = ResolveStat(info.attacker);` — 3단 탐색 - L187 `var rootEntity = GetComponentInParent<BaseEntity>();` - L207 `rootEntity.GetComponent<Collider2D>()` - L222-225 `info.attacker.GetComponent<BaseEntity>(); ... info.attacker.GetComponentInParent<BaseEntity>();` — 사자탈 슬로우 여부를 확인하려고 모든 피격에서 실행 - L257 `GetComponentInParent<PlayerController>()` - L348 `attacker …`
- **검증 메모**: 인용한 줄은 대부분 실제와 같다. CharacterHealth L155, 187, 207, 222-225, 257, 348을 확인했고, 구독자 CameraManager.cs:60, PolishFeedback.cs:226, WorldSparkField.cs:167, PlayerCombatSoundController.cs:91, DPSMeter.cs:79(80이 아니라 79)도 확인했다. 하지만 상당수는 조건부다. L155는 평타·적 갈래일 때만, L187·207은 경직·넉백일 때만, L257은 적 갈래가 플레이어를 때릴 때만 실행된다…
- **고치는 법**: 구독자에서는 이미 있는 target.Stat을 쓰고(PlayerCombatSoundController:91, DPSMeter:79), CharacterHealth에서는 L187의 GetComponentInParent<BaseEntity>를 Init에서 한 번 캐시하는 정도면 충분하다. DamageInfo에 슬로우 필드를 추가하는 식의 구조 변경은 프로파일에서 문제가 확인될 때 한다.
- **효과**: 피격당 계층 탐색이 몇 회 줄지만 프레임 시간 개선은 작을 것으로 본다.
- **작업량**: M

<a id="t24"></a>
### T24. 시각 피드백의 색 경로와 빙결 VFX

- **우선순위** 24 · **최고 심각도** low · **작업량** S · **포함** 대표 3건 + 함께 보고됨 3건 = 6건 (high 0 · medium 0 · low 6 / 확인됨 5 · 개연 1)
- **무엇을 바꾸나**: 예고 점멸 코루틴은 사망·리셋·비활성화 때 멈춘다. Player Melee 프리팹의 Freezing VFX에 Effect_Freezing을 연결하고, 존재하지 않는 Resources 폴백 경로를 지운다. 호출되지 않는 보호막·CC VFX API도 지운다.
- **왜(지금의 비용·위험)**: 예고 점멸이 사망 색을 원래 색으로 덮어서, 시체가 살아 있을 때의 색으로 돌아온다. Resources.Load("Effects/Effect_Freezing") 경로가 없어서 플레이어의 빙결 표시가 항상 빠진다. SpriteRenderer.color를 4개 경로가 각자 쓴다.
- **어떻게**:
  1. PlayDeathVisual과 OnDisable에서 _telegraphCoroutine을 멈춘다.
  2. 프리팹에 VFX를 연결하고 폴백을 지운다.
  3. SetShieldVFX/SetCCVFX와 관련 분기를 지운다.
- **효과**: 시체 색이 되돌아오는 버그와 플레이어 빙결 VFX 누락을 없앤다. 죽은 API 약 20줄을 지운다.
- **선행·주의**: 선행 테마는 없다. 색 경로 일원화(MPB 이관)는 이 테마에 넣지 않는다.
- **검증**: -Suite CombatPolish(적 피격·사망 연출), -Suite ArtDirection(효과 색). 플레이어 빙결은 직접 확인한다.

#### A-078 · low · 확인됨(confirmed) — 예고 점멸 코루틴이 사망·리셋·비활성 때 멈추지 않아 사망색을 원래 색으로 덮어쓴다

- **위치**: `Assets/Scripts/Entities/CharacterVisualFeedback.cs:550` (+관련: `Assets/Scripts/SOData/AIPatterns/ChargerAIPatternSO.cs`, `Assets/Scripts/SOData/AIPatterns/EliteChargerAIPatternSO.cs`, `Assets/Scripts/Entities/Enemy/MonsterDeathHandler.cs`)
- **분류**: lifecycle (출처 스윕: `sweep-timing:sweep`)
- **문제(왜)**: 차저는 돌진 직전 PlayTelegraphFlash(1)(ChargerAIPatternSO.cs:218, 엘리트는 2펄스)로 0.09초 동안 빨갛게 점멸한다. 이 창에서 처치되면 PlayDeathVisual이 회색(0.3,0.3,0.3,0.7)을 칠한다. 그런데 MonsterDeathHandler.Die의 StopAllCoroutines(:101/:103)는 BaseEntity와 자기 자신만 멈추므로 이 컴포넌트의 코루틴은 계속 돈다. 결국 :550이 원래 색을 복원하고, UpdateBaseTint는 사망 상태면 손을 떼므로(:158) 시체가 끝까지 정상 색으로 남는다. 또 FlashRoutine 도중 비활성화되면 `_flashCoroutine` 핸들이 비워지지 않는다. 이후 SetBaseColor가 상태이상 색을 다시는 칠하지 못한다. ResetVisuals(:513-520)도 텔레그래프를 멈추지 않는다.
- **근거**: TelegraphFlashRoutine :550 `_sr.color = _originalColor;`. PlayDeathVisual :127 `if (_flashCoroutine != null) StopCoroutine(_flashCoroutine);`는 _telegraphCoroutine을 멈추지 않는다. OnDisable(:117-122)은 SetHitFlash만 되돌린다. SetBaseColor :507은 `if (_sr != null && _flashCoroutine == null)`이다.
- **검증 메모**: 인용한 코드는 그 자리에 있다. TelegraphFlashRoutine의 `_sr.color = _originalColor;`은 :550, PlayDeathVisual은 :124-130이고 _flashCoroutine만 멈춘다. OnDisable은 :116-121, SetBaseColor는 :504-511, ResetVisuals는 :513-520이다. MonsterDeathHandler.Die(:81-148)는 _baseEntity.StopAllCoroutines()와 자기 StopAllCoroutines()만 부른다. behav…
- **고치는 법**: PlayDeathVisual에서 `if (_telegraphCoroutine != null) { StopCoroutine(_telegraphCoroutine); _telegraphCoroutine = null; }` 한 줄을 추가하면 충분하다. 핸들 정리는 OnDisable에서 `_flashCoroutine = _telegraphCoroutine = null;`로 하면 된다(비활성화하면 코루틴은 이미 멈춰 있다). 루프 안의 IsDead 검사는 필요 없다.
- **효과**: 점멸 중 처치돼도 사망색이 유지되고, 비활성이나 재사용 뒤에도 상태이상 색이 정상 적용된다.
- **작업량**: S
- **함께 보고됨**:
  - **A-141** · low · 확인됨(confirmed) — SpriteRenderer.color를 4개 경로가 각자 쓰고, 예고 점멸 코루틴은 사망 때 멈추지 않아 시체 색이 원래대로 돌아옴. 위치 `Assets/Scripts/Entities/CharacterVisualFeedback.cs:124`. 더한 관점: 엘리트 차저가 점멸 예고(EliteChargerAIPatternSO.cs:843 `PlayTelegraphFlash(2)`) 중에 죽으면 0.1~0.3초 뒤 점멸 루틴이 회색 사망색을 원래 색으로 덮는다. SetBaseColor는 예고 점멸 중임을 모르고 색을 덮어 점멸을 끊는다. 색 소유자가 없어 같은 종류의 버그가 계속 나온다.

#### A-079 · low · 확인됨(confirmed) — 보호막·CC VFX 연결 API가 호출되지 않아 UpdateStatusVFX의 보호막 분기가 죽어 있다

- **위치**: `Assets/Scripts/Entities/CharacterVisualFeedback.cs:422`
- **분류**: dead-code (출처 스윕: `sweep-dead:sweep,entities-minion:runtime`)
- **문제(왜)**: 보호막 시각 효과가 있는 것처럼 보이지만 실제로는 붙지 않는다. 보호막 연출을 만들려는 사람이 이 경로를 믿고 시간을 쓴다.
- **근거**: CharacterVisualFeedback.cs:422 `public void SetShieldVFX(GameObject vfx)`, 428 `public void SetCCVFX(GameObject vfx)`: 외부 호출 0건이다. _shieldVFXInstance·_ccVFXInstance는 이 두 메서드 밖에서 대입되지 않으므로 323 `if (_status.TotalShield < 0.01f && _shieldVFXInstance != null)` 분기에 들어갈 수 없다. 72 `public Color OriginalColor => _originalColor;`도 외부 참조 0건이다.
- **검증 메모**: SetShieldVFX(422)와 SetCCVFX(428)는 외부 호출이 0건이다. _shieldVFXInstance와 _ccVFXInstance도 두 메서드 밖에서는 대입되지 않으므로 323줄 분기에 들어갈 수 없다. OriginalColor(72)도 외부 참조가 0건이다.
- **고치는 법**: 두 Set 메서드, 두 인스턴스 필드, 해당 분기, OriginalColor를 지운다. 보호막 연출이 필요하면 그때 실제 호출자와 함께 만든다.
- **효과**: 죽은 상태·분기를 정리해 피격 연출 코드가 짧아진다.
- **작업량**: S

#### A-091 · low · 확인됨(confirmed) — Resources.Load("Effects/Effect_Freezing") 경로가 존재하지 않아, 프리팹 값이 비어 있는 Player Melee는 빙결 이펙트가 나오지 않는다

- **위치**: `Assets/Scripts/Entities/CharacterVisualFeedback.cs:413` (+관련: `Assets/Prefabs/Player Melee.prefab`, `Assets/Prefabs/Effect/Status/Effect_Freezing.prefab`)
- **분류**: config-infra (출처 스윕: `sweep-save:sweep`)
- **문제(왜)**: 대체 경로가 항상 실패하므로 플레이어가 빙결되면 이펙트 없이 경고 로그만 남는다. 대체 코드는 이 실패를 가리는 죽은 코드다.
- **근거**: CharacterVisualFeedback.cs:413 `freezingVFXPrefab = Resources.Load<GameObject>("Effects/Effect_Freezing");`. 실제 파일은 Resources 밖의 Assets/Prefabs/Effect/Status/Effect_Freezing.prefab에 있다. Assets/Prefabs/Player Melee.prefab의 `freezingVFXPrefab: {fileID: 0}`. 다른 Resources.Load 경로 44개는 Assets/Resources 아래에 모두 존재한다(확인 완료).
- **검증 메모**: CharacterVisualFeedback.cs:413에 Resources.Load("Effects/Effect_Freezing")가 그대로 있다. Effect_Freezing.prefab은 Assets/Prefabs/Effect/Status/에만 있고 Resources 아래에는 없다. Player Melee.prefab:475는 freezingVFXPrefab: {fileID: 0}이다. 그래서 대체 경로는 항상 실패하고 경고만 한 번 남는다(_freezingPrefabResolved로 잠김). 플레이어가 빙결되면 이펙트가 나오지…
- **고치는 법**: Player Melee.prefab의 Freezing VFX Prefab에 Effect_Freezing을 연결하고, Resources 대체 경로를 삭제한다(또는 대체 경로를 Resources로 이동).
- **효과**: 플레이어 빙결 시각 피드백이 복구되고 죽은 대체 경로가 사라진다.
- **작업량**: S
- **함께 보고됨**:
  - **A-140** · low · 확인됨(confirmed) — CharacterVisualFeedback의 죽은 VFX 설정자와 존재하지 않는 Resources 폴백 경로. 위치 `Assets/Scripts/Entities/CharacterVisualFeedback.cs:413`. 더한 관점: 플레이어가 얼면(디버그 키나 향후 적 빙결) 폴백이 항상 실패해 경고만 남고 이펙트가 안 나온다. 툴팁은 폴백이 동작한다고 안내한다. 쓰이지 않는 VFX 설정자는 '보호막 VFX가 있다'는 착각을 만든다.
  - **A-196** · low · 개연(plausible) — 빙결 VFX의 Resources 폴백 경로가 존재하지 않아 플레이어 빙결 표시가 항상 빠짐. 위치 `Assets/Scripts/Entities/CharacterVisualFeedback.cs:413`. 더한 관점: 플레이어가 빙결되면 폴백이 항상 null을 돌려줘서 빙결 VFX 없이 경고 로그만 남는다. 경로 규약이 Resources 정리 과정에서 어긋났다.

<a id="t25"></a>
### T25. 레이어 마스크와 플레이어 조회를 상수로

- **우선순위** 25 · **최고 심각도** low · **작업량** S · **포함** 대표 2건 + 함께 보고됨 4건 = 6건 (high 0 · medium 0 · low 6 / 확인됨 6 · 개연 0)
- **무엇을 바꾸나**: GetMask("Wall","Object") 같은 문자열 마스크 13곳 이상을 Layers.WallObjectMask 같은 정적 상수로 바꾼다. 차저와 마법사 2종이 매 프레임 하던 FindWithTag("Player")는, entity.Target을 유지하고 없을 때만 GameManager 참조를 쓰도록 바꾼다.
- **왜(지금의 비용·위험)**: 레이어 이름이 바뀌면 문자열 마스크는 조용히 0이 된다. 엘리트 예고 루프는 매 프레임 GetMask를 할당한다. 적 개체마다 매 프레임 태그 검색을 하고, detectRange 데이터는 무시된다.
- **어떻게**:
  1. Layers.cs에 WallObjectMask를 추가하고 모든 호출을 치환한다(BossCombat.DashLayer는 Layers.PlayerDash로).
  2. 세 패턴의 UpdateTargeting에서 Target이 유효하면 그대로 두고, null이면 GameManager.Instance?.PLAYERCONTROLLER를 쓴다.
- **효과**: 문자열 마스크 13곳과 매 프레임 태그 검색이 사라지고, detectRange 데이터가 다시 적용된다.
- **선행·주의**: 기계적 치환이라 언제든 할 수 있다. T19·T16과 같은 줄을 만지면 그 테마 안에서 함께 한다.
- **검증**: 오프라인 컴파일, -Suite Combat, -Suite CombatPolish(혼전 성능).

#### A-072 · low · 확인됨(confirmed) — 벽 마스크 문자열 GetMask("Wall","Object")가 Layers.cs를 우회해 11곳 이상에 흩어져 있다(매 프레임 루프 포함)

- **위치**: `Assets/Scripts/SOData/AIPatterns/EliteChargerAIPatternSO.cs:835` (+관련: `Assets/Scripts/SOData/AIPatterns/ChargerAIPatternSO.cs`, `Assets/Scripts/Entities/Enemy/BoneMasterController.cs`, `Assets/Scripts/SOData/AIPatterns/BoneMasterAIPatternSO.cs`, `Assets/Scripts/Combat/Boss/BossCombat.cs`)
- **분류**: duplication (출처 스윕: `sweep-physics:sweep`)
- **문제(왜)**: - '이동체를 막는 것'의 정의(Wall/Object/Unsteppable)가 파일마다 다르다. 이 때문에 위의 보스 물 관통 같은 불일치가 생겼다. - 레이어 이름을 바꾸면 컴파일은 통과하고 마스크만 0이 돼 조용히 벽 판정이 사라진다. - 매 프레임 문자열 조회는 작은 낭비다.
- **근거**: EliteChargerAIPatternSO.cs:835 `LayerMask.GetMask("Wall", "Object"), out var ncBlock))`는 돌진 예고 루프 안에서 매 프레임 호출된다. 같은 형태가 다음 곳에도 있다. - EliteChargerAIPatternSO.cs:776, 880, 881, 1083, 1144, 1145, 1338, 1379 - ChargerAIPatternSO.cs:198, 306 - BoneMasterController.cs:765 - BoneMasterAIPatternSO.cs:657 - BossCombat.cs:14 `LayerMask.NameToLayer("Player_Dash")`(Layers.PlayerDash와 중복) - WorkshopPreview.cs…
- **검증 메모**: 실제 GetMask("Wall","Object")는 9곳이다. EliteCharger 776/835/881/1083/1145, Charger 198/306, BoneMasterController 765, BoneMasterAIPatternSO 657(이미 캐시됨)이다. 주장한 880/1144/1338/1379 줄은 해당하지 않는다. 여기에 BossCombat:14 NameToLayer("Player_Dash")와 WorkshopPreview:103 NameToLayer("MiniMap")가 더해진다. 835는 엘리트 예고 루프에서 …
- **고치는 법**: Layers.cs에 `WallObjectMask = WallMask | ObjectMask`(필요 시 `BlockerMask`에 Unsteppable 포함)를 추가해 위 호출을 모두 치환한다. BossCombat.DashLayer는 `Layers.PlayerDash`, WorkshopPreview는 `Layers.MiniMap`으로 바꾼다.
- **효과**: 레이어 정의가 1곳으로 모인다. 이름 변경과 규칙 변경이 한 줄 수정이 된다.
- **작업량**: S
- **함께 보고됨**:
  - **A-086** · low · 확인됨(confirmed) — LayerMask 문자열 인라인 13곳, 엘리트 예고 루프에서는 매 프레임 GetMask를 할당한다. 위치 `Assets/Scripts/SOData/AIPatterns/EliteChargerAIPatternSO.cs:835`. 더한 관점: GetMask(params string[])는 호출마다 배열을 할당하고 이름을 조회한다. 엘리트 돌진 예고 동안 프레임마다 GC와 GetComponent가 발생한다. 레이어 이름이 바뀌면 문자열 13곳이 조용히 빈 마스크가 되어 벽 판정이 사라진다.
  - **A-107** · low · 확인됨(confirmed) — 'Wall+Object' 마스크를 Layers 상수 대신 문자열 GetMask로 9곳에서 반복 조회한다. 위치 `Assets/Scripts/SOData/AIPatterns/ChargerAIPatternSO.cs:198`. 더한 관점: 주석과 코드가 어긋나고, 레이어 이름 오타·변경 시 Layers.cs 한 곳이 아니라 9곳을 찾아야 한다(Layers.cs 주석이 이미 조용히 죽은 레이어 사례를 기록).

#### A-075 · low · 확인됨(confirmed) — 플레이어 조회 경로가 셋으로 갈라졌고, 일부 적 AI는 매 프레임 FindWithTag("Player")를 호출

- **위치**: `Assets/Scripts/SOData/AIPatterns/ChargerAIPatternSO.cs:142` (+관련: `Assets/Scripts/SOData/AIPatterns/EnemyMagicianAIPatternSO.cs`, `Assets/Scripts/SOData/AIPatterns/HomingMageAIPatternSO.cs`, `Assets/Scripts/SOData/Define/AIPatternSO/AIPatternSO.cs`, `Assets/Scripts/Effect/PolishFeedback.cs`, `Assets/Scripts/Managers/Camera/CameraTargetController.cs`)
- **분류**: performance (출처 스윕: `sweep-arch:sweep,sweep-physics:sweep`)
- **문제(왜)**: 적 N마리가 매 프레임 태그 검색을 한다. 혼전 성능 예산에 작은 비용이 꾸준히 붙는다. 더 큰 문제는 일관성이다. 태그 검색은 'Player' 태그가 붙은 첫 오브젝트(자식 콜라이더일 수도 있다)를 돌려주므로, GameManager.PLAYERCONTROLLER와 다른 Transform을 겨눌 수 있다. 플레이어 교체·제작실 시험 같은 상황에서 세 경로의 결과가 달라질 수 있다.
- **근거**: ChargerAIPatternSO.cs:142 `GameObject player = GameObject.FindWithTag("Player");`(UpdateTargeting 안). UpdateTargeting은 AIPatternSO.cs:47 `UpdateTargeting(entity);`에서 Execute마다(매 프레임) 불린다. 같은 형태: EnemyMagicianAIPatternSO.cs:19, HomingMageAIPatternSO.cs:24(무조건), ArcherBossAIPatternSO.cs:127, EliteChargerAIPatternSO.cs:342(타깃이 null일 때), CameraTargetController.cs:36. 다른 경로로는 PolishFeedback.cs:184 `pub…`
- **검증 메모**: ChargerAIPatternSO.cs:142, EnemyMagicianAIPatternSO.cs:19, HomingMageAIPatternSO.cs:24가 UpdateTargeting 안에서 무조건 FindWithTag("Player")를 부른다. AIPatternSO.cs:46의 Execute가 매번 UpdateTargeting을 부른다. 세 패턴 모두 실제 에셋(Enemy Charger/Magician/Homing Magician Pattern.asset)이 쓴다. 다만 FindWithTag는 태그 색인 조회라 비용이 작다. …
- **고치는 법**: 세 패턴의 UpdateTargeting에서 entity.Target이 유효하면 그대로 두고, null일 때만 GameManager.Instance?.PLAYERCONTROLLER의 transform을 쓴다(없으면 base.UpdateTargeting). 새 PlayerLocator는 만들 필요가 없다.
- **효과**: 적마다 매 프레임 하던 태그 검색이 타깃을 잃었을 때만 일어난다. 줄어드는 비용 자체는 작다.
- **작업량**: S
- **함께 보고됨**:
  - **A-096** · low · 확인됨(confirmed) — 마법사·추적 마법사·돌진 적이 개체마다 매 프레임 GameObject.FindWithTag("Player")를 호출함. 위치 `Assets/Scripts/SOData/AIPatterns/EnemyMagicianAIPatternSO.cs:19`. 더한 관점: 적 개체마다 매 프레임 태그 검색(문자열 마샬링과 태그 목록 순회)을 한다. - 결과가 항상 플레이어이기 때문에, IsTargetInvalid가 타깃을 지워도 다음 줄에서 곧바로 플레이어로 되돌린다. - 그 결과 기본 타깃 규칙(소환수로 전환, 무효 대상 해제)이 이 세 패턴에서는 무력화된다.
  - **A-115** · low · 확인됨(confirmed) — 차저·마법사 2종이 매 프레임 FindWithTag로 플레이어를 찾고 detectRange 데이터를 무시하며, 같은 코드가 3벌이다. 위치 `Assets/Scripts/SOData/AIPatterns/ChargerAIPatternSO.cs:142`. 더한 관점: 적 수 × 프레임만큼 태그 검색이 실행된다. 감지 거리 데이터(BaseEntity.detectRange)가 이 세 패턴에서는 효과가 없어, 기획이 범위를 줄여도 방 전체에서 어그로가 끌린다. AIPatternSO.Execute:42-45의 '무효 타깃 해제'도 바로 다음 줄에서 다시 대입되어 의미가 없다.

<a id="t26"></a>
### T26. 전투 핫패스의 로그와 할당 줄이기

- **우선순위** 26 · **최고 심각도** low · **작업량** M · **포함** 대표 7건 + 함께 보고됨 3건 = 10건 (high 0 · medium 0 · low 10 / 확인됨 6 · 개연 4)
- **무엇을 바꾸나**: 핫패스의 Debug.Log는 [Conditional] 헬퍼로 바꾼다. RaycastAll과 OverlapCircleAll은 NonAlloc 버퍼로, 루프 안의 new WaitForSeconds는 재사용으로 바꾼다. ReadAttackClip 캐시는 배포판에서 유지되게 한다. PlayerOcclusionMist는 겹친 콜라이더만 검사한다. 풀링(A-198)은 측정한 뒤에만 한다.
- **왜(지금의 비용·위험)**: 배포 빌드에서도 피격마다 문자열 보간과 로그 쓰기가 일어난다. 원거리 적은 선딜 동안 매 프레임 배열을 할당한다. 적이 공격할 때마다 클립 배열, 이벤트, 이름을 새로 할당한다. PlayerOcclusionMist는 LateUpdate마다 모든 깊이 정렬 대상을 순회한다.
- **어떻게**:
  1. DevLog.Info에 [Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]를 단다. CharacterHealth.cs:372와 231부터 바꾼다.
  2. RaycastHit2D[8] 버퍼를 쓴다.
  3. 체력 참조를 캐시하고 ApplySlow는 for 루프로 바꾼다.
  4. WaitForSeconds를 재사용한다.
  5. override를 다시 읽는 것은 `#if UNITY_EDITOR || LEVEL_WORKSHOP` 안에서만 한다.
  6. CombatPolish로 측정한 뒤, 필요하면 평타 히트박스와 예고를 풀링한다.
  7. OverlapBox로 후보를 줄인다.
- **효과**: 피격·공격·선딜 경로의 프레임당 GC 할당과 배포판의 로그 비용을 없앤다. 현재 측정값이 없어 효과의 크기는 아직 모른다. -Suite CombatPolish의 혼전 측정으로 확인한다.
- **선행·주의**: 측정 기준선을 먼저 남긴다. 풀링은 스파이크가 확인될 때만 한다.
- **검증**: -Suite CombatPolish(혼전 성능), -Suite Performance, -Suite RenderBudget(배포판 CPU). 고치기 전과 후를 비교한다.

#### A-090 · low · 확인됨(confirmed) — 출시판에서 걸러지는 Debug.Log가 전투 핫패스에서 매번 문자열을 할당함

- **위치**: `Assets/Scripts/Entities/CharacterHealth.cs:372` (+관련: `Assets/Scripts/Systems/ReleaseLogFilter.cs`, `Assets/Scripts/Player/PlayerController.Input.cs`)
- **분류**: performance (출처 스윕: `sweep-build:sweep,entities-minion:design`)
- **문제(왜)**: filterLogType은 출력 단계만 막으므로 보간 문자열, gameObject.name(네이티브→관리 문자열 복사), boxing이 회복·피격마다 발생해 혼전에서 GC 부담이 된다.
- **근거**: CharacterHealth.cs:372 `Debug.Log($"{gameObject.name} healed for {healAmount}. HP: {oldHP} -> {curHP}");` (BossCounterGauge.cs:87이 타격마다 회복 호출). PlayerController.Input.cs:40 `Debug.Log($"<color=yellow>[Player]</color> Input Blocked: {blocked}");`. ReleaseLogFilter.cs:13은 출력만 거르고 호출 측 보간·gameObject.name 할당은 그대로 일어난다. 런타임 Debug.Log 약 120곳
- **검증 메모**: CharacterHealth.cs:372(회복 로그)와 231(LionMaskSlow 로그), PlayerController.Input.cs:40에 해당 코드가 실제로 있다. BossCounterGauge.cs:87은 타격마다 target.Heal을 부른다. ReleaseLogFilter는 logger 필터만 바꾸기 때문에 문자열 보간과 gameObject.name 할당은 그대로 일어난다. 하지만 회복 창이나 피격 이벤트 단위로 생기는 할당이라 프레임마다 쌓이는 수준은 아니어서 낮음이 맞다.
- **고치는 법**: 핫패스 로그를 `[System.Diagnostics.Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]`를 붙인 정적 헬퍼(예: DevLog.Info)로 바꿔 호출 자체를 컴파일에서 제거한다. 우선 CharacterHealth.cs:372와 231부터 바꾼다.
- **효과**: 출시판 회복·피격 경로의 프레임당 문자열 할당이 사라진다.
- **작업량**: S
- **함께 보고됨**:
  - **A-104** · low · 확인됨(confirmed) — 공격·피격 경로의 Debug.Log가 배포 빌드에서도 문자열 할당과 로그 쓰기를 일으킨다. 위치 `Assets/Scripts/SOData/AIPatterns/EnemyMagicianAIPatternSO.cs:53`. 더한 관점: Debug.Log는 릴리스 빌드에서도 실행되어 보간 문자열 할당, 스택 트레이스 수집, Player.log 쓰기가 발생한다. 혼전에서 공격·피격마다 쌓여 프레임 스파이크와 로그 비대화를 만든다.
  - **A-200** · low · 개연(plausible) — 전투 핫패스에 무조건 Debug.Log가 있어, 릴리스에서도 보간 문자열과 name이 만들어짐. 위치 `Assets/Scripts/Entities/CharacterHealth.cs:231`. 더한 관점: ReleaseLogFilter는 출력만 거른다. 보간 문자열과 `.name`(네이티브 문자열 복사)은 호출 전에 이미 만들어진다. - 에디터와 개발 빌드에서는 스크립트 스택트레이스 수집까지 더해져 호출당 수십~수백 µs가 든다. - 사자탈 무리와의 혼전에서는 피격마다, 본마스터 회복 창에서는 타격마다 로그가 찍힌다.

#### A-092 · low · 확인됨(confirmed) — 원거리 적이 선딜 동안 매 프레임 Physics2D.RaycastAll로 배열을 할당함

- **위치**: `Assets/Scripts/SOData/AIPatterns/RangedAIPatternSO.cs:108`
- **분류**: performance (출처 스윕: `sweep-perf:sweep,enemy-ai:runtime`)
- **문제(왜)**: 원거리 적마다 예고(선딜) 동안 매 프레임 결과 배열을 새로 할당한다. 실제로 필요한 것은 첫 번째 막힘 하나뿐이다.
- **근거**: L108 `foreach (var laneBlock in Physics2D.RaycastAll(spawnPos, _aimDir, laneLength, Layers.WallMask | Layers.ObjectMask))`
- **검증 메모**: RangedAIPatternSO.cs:108의 `Physics2D.RaycastAll(...)` foreach는 showShotTelegraph일 때 선딜 동안 매 프레임 실행되어 배열을 할당한다. 결과를 필터(벽이거나 살아 있는 항아리)해야 하므로 단일 Raycast로는 대체할 수 없다. 버퍼를 쓰는 비할당 오버로드가 맞는 수정이다. 패턴 SO가 여러 적에게 공유되므로 버퍼는 static으로 둬도 된다.
- **고치는 법**: 인스턴스 필드로 `RaycastHit2D[8]` 버퍼를 두고, 비할당 오버로드 `Physics2D.Raycast(origin, dir, ContactFilter2D, results, distance)`를 쓴다. 결과는 거리순이므로 조건에 맞는 첫 항목에서 중단한다.
- **효과**: 원거리 적의 예고 프레임당 할당이 0이 된다.
- **작업량**: S

#### A-093 · low · 확인됨(confirmed) — CharacterStatus의 도트·터짐 경로가 체력 컴포넌트를 매번 다시 찾고, 슬로우 적용마다 클로저를 할당함

- **위치**: `Assets/Scripts/Entities/CharacterStatus.cs:203`
- **분류**: performance (출처 스윕: `sweep-perf:sweep`)
- **문제(왜)**: 중독·출혈 틱과 출혈 터짐마다 같은 컴포넌트를 다시 찾는다. 이미 `_stat.Health`로 바로 접근할 수 있다. 사자탈에게 맞을 때마다 ApplySlow가 id를 캡처한 클로저를 할당한다.
- **근거**: - L203 `var health = GetComponent<CharacterHealth>() ?? GetComponentInChildren<CharacterHealth>();` - L421 같은 형태 - L210 `var existing = _activeSlows.Find(s => s.EffectId == id);` - L450 `foreach (var type in new List<StatusType>(_statuses.Keys)) RemoveStatus(type);`
- **검증 메모**: 인용한 코드가 실제와 같다. L203 DealSelfDamage와 L421 출혈 터짐은 `GetComponent<CharacterHealth>() ?? GetComponentInChildren`를 쓰고, L210 ApplySlow는 `_activeSlows.Find(s => s.EffectId == id)`로 클로저를 할당한다. CharacterStat이 RequireComponent로 CharacterHealth를 같은 오브젝트에 두고 Health 프로퍼티(CharacterStat.cs:50)를 노출하므로 `_stat.Health…`
- **고치는 법**: 1. DealSelfDamage와 출혈 터짐에서 `_stat != null ? _stat.Health : null`을 쓴다. 2. ApplySlow의 Find를 for 루프로 바꾼다. 3. 더 큰 비용인 CharacterHealth.cs:231의 [LionMaskSlow] Debug.Log를 지우거나 조건부 컴파일로 감싼다.
- **효과**: 틱·피격당 탐색과 할당이 사라진다.
- **작업량**: S

#### A-094 · low · 확인됨(confirmed) — 코루틴 루프 안에서 매 반복 new WaitForSeconds를 만듦

- **위치**: `Assets/Scripts/Combat/BaseHitBox.cs:142` (+관련: `Assets/Scripts/Entities/CharacterVisualFeedback.cs`, `Assets/Scripts/Entities/Minion/MinionSkillCaster.cs`, `Assets/Scripts/Entities/BaseEntity.cs`)
- **분류**: performance (출처 스윕: `sweep-perf:sweep`)
- **문제(왜)**: 다단 접촉 피해, 예고 깜빡임, 소환수 시퀀스에서 반복할 때마다 객체를 할당한다. 혼전에서는 대상 수만큼 늘어난다.
- **근거**: - BaseHitBox.cs:142 `yield return new WaitForSeconds(interval);` — RepeatContactDamage 루프 - CharacterVisualFeedback.cs:548·551 — TelegraphFlashRoutine - MinionSkillCaster.cs:380·428·448 - BaseEntity.cs:659
- **검증 메모**: BaseHitBox.cs:142 RepeatContactDamage 루프 안에 `yield return new WaitForSeconds(interval)`가 그대로 있다. CharacterVisualFeedback.cs:548·551(TelegraphFlashRoutine)과 MinionSkillCaster.cs 380·428·448 부근도 같다. BaseEntity.cs:659(ReenableAgentAfterKnockback)는 루프가 아니라 넉백 한 번에 한 번 할당된다. 실제로 할당은 일어나지만 하나에 수십 바이트 수준이고…
- **고치는 법**: interval과 onTime/offTime은 루프 안에서 바뀌지 않는다. 그러니 루프 앞에서 WaitForSeconds를 한 번 만들어 재사용하면 된다. BaseEntity.cs:659는 루프가 아니므로 제외한다.
- **효과**: 코루틴 반복마다 생기던 할당이 사라진다.
- **작업량**: S

#### A-095 · low · 확인됨(confirmed) — BaseAIPatternSO.ReadAttackClip 캐시가 override 컨트롤러에서는 항상 무효화되어, 적 공격마다 클립 배열·이벤트·이름을 새로 할당함

- **위치**: `Assets/Scripts/SOData/Define/AIPatternSO/BaseAIPatternSO.cs:132` (+관련: `Assets/Scripts/Entities/Minion/MinionSkillCaster.cs`)
- **분류**: performance (출처 스윕: `sweep-perf:sweep`)
- **문제(왜)**: 적은 AnimatorOverrideController를 쓰므로 L132의 조기 반환이 절대 걸리지 않는다. - 적 공격 1회마다 클립 배열 전체를 복사하고, 클립마다 이름 문자열을 만들고, 'Attack' 클립마다 AnimationEvent 객체 배열을 복사한다. - 적 30마리의 공격 주기만큼 GC 할당이 계속 쌓인다.
- **근거**: - L132 `if (controller == attackController && !(controller is AnimatorOverrideController)) return;` - L138 `foreach (var clip in controller.animationClips)` - L140 `string name = clip.name;` - L144 `foreach (var evt in clip.events)`
- **검증 메모**: BaseAIPatternSO.cs L132의 조기 반환 조건에 AnimatorOverrideController가 제외돼 있다. 적 애니메이터는 실제로 override 컨트롤러를 쓴다(DashDoll·LionMask·Lion·Mask·Melee_Doll·Range_Doll·Necromancer 2종 .overrideController). 그래서 AttackRoutine L169에서 공격할 때마다 animationClips·clip.name·clip.events를 새로 할당한다. 다만 BaseEntity.cs L358이 엔티티별로 브레…
- **고치는 법**: 정적 Dictionary까지는 필요 없다. 브레인이 엔티티별 클론이므로 L132의 override 예외를 배포판에서만 없애면 된다. 즉 `#if UNITY_EDITOR || LEVEL_WORKSHOP`에서만 override를 다시 읽고, 그 밖에서는 controller == attackController면 반환한다. 이렇게 하면 엔티티당 첫 공격에만 읽는다.
- **효과**: 배포판에서 적 공격마다 하던 클립·이벤트 배열 할당이 엔티티당 한 번으로 줄어든다.
- **작업량**: S
- **함께 보고됨**:
  - **A-193** · low · 개연(plausible) — 애니메이션 클립 길이·이벤트 조회가 프로젝트에 10여 벌 있고 BaseAIPatternSO는 상태 이름이 아닌 '첫 Attack 포함 클립'을 읽는다. 위치 `Assets/Scripts/SOData/Define/AIPatternSO/BaseAIPatternSO.cs:141`. 더한 관점: 184줄은 'Attack' 상태를 재생하는데 배속·선딜은 'AttackReady'·'Dash_Attack'처럼 이름에 attack이 들어간 다른 클립에서 계산될 수 있다(클립 순서는 임포트 순서). 클립 규칙(이름=상태) 변경 시 10곳을 고쳐야 하고, 이미 주석이 서로를 '같은 방식'이라 가리킨다.

#### A-173 · low · 개연(plausible) — PlayerOcclusionMist가 매 LateUpdate마다 월드의 모든 깊이 정렬 대상을 순회한다

- **위치**: `Assets/Scripts/Player/PlayerOcclusionMist.cs:64` (+관련: `Assets/Scripts/Rendering/WorldDepthOrder.cs`)
- **분류**: performance (출처 스윕: `player-combat:runtime`)
- **문제(왜)**: 플레이어 한 명이 가려졌는지 판정하려고 층 전체의 적·소품·투사체 그림자 대상까지 프레임마다 훑는다. 혼전에서 적과 파편이 늘수록 비용이 선형으로 커지는데, 실제 후보는 플레이어 몸 bounds와 겹치는 극소수다.
- **근거**: PlayerOcclusionMist.cs:64-79 `var candidates = WorldDepthOrder.Entries; for (int i = 0; i < candidates.Count; i++) { ... candidate.gameObject.layer ... scenery.bounds ... WorldDepthOrder.ReadOrder(...) ... }` — Entries는 OnEnable된 모든 YSortableObject다(WorldDepthOrder.cs:34-37, YSortableObject.cs:51).
- **검증 메모**: PlayerOcclusionMist.cs:64-79는 매 LateUpdate마다 WorldDepthOrder.Entries 전체를 순회한다. 다만 대부분의 항목은 첫 조건(OccludesPlayer 또는 레이어 마스크)에서 바로 continue된다. 혼전에서 실제로 비용이 의미 있게 커지는지는 측정되지 않았다.
- **고치는 법**: occluderLayers로 `Physics2D.OverlapBox(bounds.center, bounds.size, 0, filter, results)`를 해서 겹친 콜라이더의 YSortableObject만 검사한다. 또는 MembershipVersion이 바뀔 때만 Entries를 '가릴 수 있는 것'(OccludesPlayer 또는 occluderLayers) 목록으로 걸러 캐시한다.
- **효과**: 프레임당 비용이 O(전체 정렬 대상)에서 O(겹친 후보 수)로 준다.
- **작업량**: M

#### A-198 · low · 개연(plausible) — 적 공격 예고·플레이어 평타·투사체·비폭 판정을 매번 Instantiate/Destroy함(풀링 없음)

- **위치**: `Assets/Scripts/Entities/BaseEntity.cs:504` (+관련: `Assets/Scripts/Combat/BaseHitBox.cs`, `Assets/Scripts/Player/MeleeCombatController.PlayerAttack.cs`, `Assets/Scripts/SOData/AIPatterns/RangedAIPatternSO.cs`, `Assets/Scripts/SOData/AIPatterns/EnemyMagicianAIPatternSO.cs`, `Assets/Scripts/SOData/AIPatterns/HomingMageAIPatternSO.cs`, `Assets/Scripts/Entities/CharacterStatus.cs`)
- **분류**: performance (출처 스윕: `sweep-perf:sweep`)
- **문제(왜)**: 근접전에서 가장 자주 일어나는 '공격 1회' 단위로 프리팹 생성과 파괴가 일어난다. - 적 30마리가 2초마다 공격하면 초당 15회 이상 Instantiate+Destroy가 생긴다. - 여기에 ApplyTeamColor의 GetComponentsInChildren 배열 할당이 겹친다. - 피격 이펙트는 이미 SceneEffectPool로 풀링하고 있어, 같은 기반을 히트박스에 쓸 수 있다.
- **근거**: 생성: - BaseEntity.cs:504 `GameObject go = Instantiate(telegraphPrefab, transform.position, Quaternion.identity, transform);` - MeleeCombatController.PlayerAttack.cs:209 `var hitboxObject = Instantiate(telegraphPrefab, spawn, Quaternion.identity, transform);` - RangedAIPatternSO.cs:144, EnemyMagicianAIPatternSO.cs:37, HomingMageAIPatternSO.cs:41, CharacterStatus.cs:506도 같은 방식이다.  파괴: - BaseHitBox.cs…
- **검증 메모**: 인용 위치는 모두 실제와 같다. BaseEntity.cs:504, MeleeCombatController.PlayerAttack.cs:209, RangedAIPatternSO.cs:144, EnemyMagicianAIPatternSO.cs:37, HomingMageAIPatternSO.cs:41, CharacterStatus.cs:506, BaseHitBox.cs:307 Destroy, L335 GetComponentsInChildren, L554/566의 폴백 Instantiate를 확인했다. 그러나 공격 단위로 작은 프리팹을 I…
- **고치는 법**: 먼저 -Suite CombatPolish 혼전 측정에서 Instantiate나 GC 스파이크가 실제로 보이는지 확인한다. 보일 때만 가장 빈번한 두 경로(플레이어 평타 히트박스, BaseEntity 예고)부터 풀링한다. 위험이 없는 즉시 개선은 ApplyTeamColor의 GetComponentsInChildren 결과를 Awake에서 캐시하는 것 하나다.
- **효과**: 측정 전에는 효과를 단정할 수 없다. 렌더러 캐시는 Init마다 생기던 배열 할당 1회를 없앤다.
- **작업량**: M

<a id="t27"></a>
### T27. 전투·플레이어 죽은 코드 퇴역

- **우선순위** 27 · **최고 심각도** low · **작업량** M · **포함** 대표 7건 + 함께 보고됨 1건 = 8건 (high 0 · medium 0 · low 8 / 확인됨 8 · 개연 0)
- **무엇을 바꾸나**: 다음을 지운다: IsOutOfCombat, StatModifier, DamageEventBus의 구독자 없는 이벤트 2개, 얻을 길이 없는 보물(Treasure) 시스템, CharacterStatus의 속도 버프와 빈 보호막 폭발 훅, BaseHitBox의 우클릭 카운터·가드 잔재, ArcMovement 컴포넌트.
- **왜(지금의 비용·위험)**: 모두 호출처·구독자·데이터가 없다. 그런데도 매 프레임 Update(속도 버프 루프, ArcMovement)나 스탯 getter(보물 조회)가 돈다. 새 작업자는 살아 있는 기능으로 오해하기 쉽다.
- **어떻게**:
  1. 각 멤버를 지운다(근거는 발견별 grep 결과).
  2. ArcMovement는 Player Melee.prefab에서 컴포넌트를 떼고, 스크립트와 .meta는 루트 Legacy에 .txt로 보관한다.
  3. Treasure는 TreasureSO, GrowthItemSO, InventoryManager의 관련 API, RewardManager 분기, 에셋 1개를 지운다. 옛 세이브의 treasures 필드는 읽고 무시하도록 남긴다.
  4. DamageInfo.isRanged를 지울 때는 생성자 인자 3곳을 고친다.
- **효과**: 약 330줄과 에셋 1개를 지운다. 모든 개체가 매 프레임 돌리던 빈 루프 1개와 플레이어 프리팹의 죽은 컴포넌트 1개가 사라진다.
- **선행·주의**: Treasure를 지울 때는 GrowthRegistrySO와 세이브의 이름 해석을 확인한다(AGENTS.md: 이름을 바꾸거나 지울 때 세이브 기록 확인). 보관은 Legacy 규칙을 따른다.
- **검증**: -Suite Save(옛 세이브의 treasures 필드), -Suite Baseline -CompareTo(에셋 인벤토리 전후 비교), -Suite Combat, 오프라인 컴파일.

#### A-065 · low · 확인됨(confirmed) — PlayerController의 비전투 추적(IsOutOfCombat)은 읽는 곳이 없고, CanChangeAnimState는 캐시된 _melee를 두고 GetComponent를 다시 호출함
- **처리(Phase 3 wave 1, 2026-12-07)**: 완료. `IsOutOfCombat`·`lastCombatTime`·`RecordCombatAction` 삭제.

- **위치**: `Assets/Scripts/Player/PlayerController.cs:39`
- **분류**: dead-code (출처 스윕: `sweep-overeng:sweep,sweep-dead:sweep,player-combat:design`)
- **문제(왜)**: 죽은 상태 추적이 피격 경로에 남아 있다. 애니메이션 이벤트마다 쓸데없는 컴포넌트 조회를 한다.
- **근거**: PlayerController.cs:39 `public bool IsOutOfCombat => (Time.time - lastCombatTime) > 5.0f;`는 Assets 전체에서 읽는 곳이 0건이고, 220행 `if (damage > 0) RecordCombatAction();`만 쓴다. 371행 `var melee = GetComponent<MeleeCombatController>();`는 159행에 `_melee = GetComponent<MeleeCombatController>();`로 이미 캐시가 있는데도 다시 조회한다(애니메이션 이벤트 경로).
- **검증 메모**: PlayerController.cs:38-44 lastCombatTime·IsOutOfCombat·RecordCombatAction의 사용처는 220행 기록 하나뿐이고 읽는 곳이 없다. 371행 CanChangeAnimState는 159행에서 캐시한 _melee를 두고 GetComponent를 다시 부른다. 애니메이션 이벤트마다 한 번 호출되는 수준이라 성능 영향은 무시할 만하다.
- **고치는 법**: lastCombatTime, IsOutOfCombat, RecordCombatAction과 220행 호출을 삭제하고, 371행은 `_melee`를 쓴다.
- **효과**: 죽은 필드와 메서드 약 8줄을 지운다. GetComponent 1회 절감은 체감되는 성능 이득이 아니다.
- **작업량**: S

#### A-066 · low · 확인됨(confirmed) — StatModifier 클래스(옛 Gem 잔재)는 사용처가 없음

- **위치**: `Assets/Scripts/Entities/StatModifierRegistry.cs:42`
- **분류**: dead-code (출처 스윕: `sweep-overeng:sweep,entities-minion:design`)
- **문제(왜)**: 이름이 StatModifierRegistry와 비슷해 수정자 시스템의 일부처럼 보인다. 젬 시스템은 이미 퇴역했다.
- **근거**: StatModifierRegistry.cs:42 `public class StatModifier`(주석 '원래 GemInstance.cs 에 있었다'). Assets 전체에서 `StatModifier(` grep 결과는 47행 생성자 정의 하나뿐이다.
- **검증 메모**: StatModifierRegistry.cs:40-52의 StatModifier 클래스를 확인했다. 같은 파일 밖에서 `StatModifier` 단어를 참조하는 .cs가 0건이다. [Serializable]이지만 이 타입을 쓰는 필드가 없어 직렬화 데이터에도 영향이 없다.
- **고치는 법**: 클래스를 삭제한다.
- **효과**: 13줄을 삭제한다.
- **작업량**: S

#### A-070 · low · 확인됨(confirmed) — DamageEventBus의 OnEvasionOccurred·OnBeforeHealCalculated가 구독자 0인데 계속 발행됨

- **위치**: `Assets/Scripts/Combat/DamageEventBus.cs:31`
- **분류**: dead-code (출처 스윕: `sweep-overeng:sweep`)
- **문제(왜)**: 확장점처럼 보이지만 아무도 듣지 않는다. 회복 계산에 ref 훅이 있다는 착시를 주고, 정적 이벤트라 domain reload가 꺼진 환경에서 구독 해제 관리 대상만 늘린다.
- **근거**: DamageEventBus.cs:31 `public static event Action<CharacterHealth, CharacterStat> OnEvasionOccurred;`, 42행 `public static event HealCalculationHandler OnBeforeHealCalculated;`. Assets 전체 grep 결과 `+=` 구독은 없고 63행과 74행의 Invoke만 있다.
- **검증 메모**: DamageEventBus.cs:31·42에 이벤트가 있고, Assets 전체 grep에서 += 구독이 0건이다. 발행은 CharacterHealth.cs:162(TriggerEvasionOccurred)와 361(TriggerBeforeHealCalculated) 두 곳뿐이다. 다만 구독자가 없으므로 '도메인 리로드가 꺼져 구독 해제를 관리할 대상이 늘어난다'는 근거는 약하다. 순수 정리 항목이다.
- **고치는 법**: 두 이벤트와 Trigger 메서드, 그리고 HealCalculationHandler delegate를 삭제한다. 발행부(CharacterHealth의 회피/회복)에서도 호출을 지운다.
- **효과**: 약 15~20줄을 삭제한다.
- **작업량**: S

#### A-071 · low · 확인됨(confirmed) — 보물(Treasure) 시스템이 획득 경로 없이 남아 있고, 아군 ATK/MAXHP getter가 매번 이를 조회함
- **처리(사용자 결정 4, 2026-12-07)**: 일부. 옛 세이브 전용 스택당 +100% 공격력·최대 체력 보너스(`CharacterStat` ATK·MAXHP 항과 `GetTreasureBonus`, `InventoryManager.GetTreasureBonus`)를 퇴역했다(`Legacy/Runtime/Entities/CharacterStat.TreasureBonus.cs.txt`, `Legacy/Runtime/Systems/Growth/InventoryManager.TreasureBonus.cs.txt`). 세이브 무손실 왕복(`TreasureStacks`·`SaveData.treasures`·`ResolveSavedTreasure`·`TreasureSO`·에셋)은 남겨 위 '고치는 법'의 전체 삭제는 하지 않는다. `SaveCompatibilityCheck`가 복원·되쓰기·능력치 무영향을 본다.

- **위치**: `Assets/Scripts/Entities/CharacterStat.cs:77` (+관련: `Assets/Scripts/Systems/Growth/InventoryManager.cs`, `Assets/Scripts/Systems/Growth/RewardManager.cs`, `Assets/Scripts/UI/Menu/PortalItemStream.cs`)
- **분류**: dead-code (출처 스윕: `sweep-overeng:sweep`)
- **문제(왜)**: 보물을 얻을 길이 없는데도 저장(SaveData 보물 필드, InventoryManager.cs:486/545-552), 포탈 연출(PortalItemStream.cs:29), 제작실 변형·굽기(ProjectContentVariants.cs:172/177, ProjectDataBake.cs:170/400), 보상 분기(RewardManager.cs:179-181, 238-240)가 모두 이 개념을 함께 유지하고 있다. 아군 스탯 getter는 읽을 때마다 사전을 순회한다(지금은 비어 있어 비용은 작다).
- **근거**: CharacterStat.cs:77 `float bonus = GetTreasureBonus(TreasureEffectType.GlobalMinionStats)` (103행 MAXHP도 같음) → InventoryManager.cs:451-458 `foreach (var kvp in TreasureStacks)`. RewardCandidate를 만드는 곳(MinionSelectNPC.cs:89, EnhanceShopNPC.cs:55, VillageDebugLoadout.cs:184, RewardProcessor.cs:130/159/191/226/263)은 모두 Minion/Equipment/MinionEnhance/MinionEvolve/Item만 쓰고 RewardCategory.Treasure는 만들지 않…
- **검증 메모**: 인용한 위치가 맞다(CharacterStat.cs:77/103 → :239 GetTreasureBonus(_isAlly 가드) → InventoryManager.cs:451). RewardCandidate 생성처를 git grep으로 전부 확인했다. MinionSelectNPC:89, EnhanceShopNPC:55, VillageDebugLoadout:184, RewardProcessor:130/159/191/226/263, 제작실 Items.cs:603 모두 Treasure를 만들지 않는다. RewardCandidate는 직렬화…
- **고치는 법**: 다음을 삭제한다: TreasureSO, GrowthItemSO(abstract), TreasureEffectType, InventoryManager.AddTreasure/GetTreasureBonus/TreasureStacks, CharacterStat.GetTreasureBonus 항, RewardManager의 Treasure 분기, PortalItemStream 루프, 제작실 참조, 그리고 'Minion Stat Treasure.asset'과 그 레지스트리 항목. 옛 세이브가 깨지지 않도록 SaveData의 보물 JSON 필드는 읽고 무시하는 형태로 한 버전 동안 남긴다(-Suite Save로 확인).
- **효과**: 죽은 코드 약 100줄과 에셋 1개(Minion Stat Treasure.asset, 레지스트리 항목)가 정리된다. getter 성능 이득은 사실상 없다. 옛 세이브의 treasures 필드는 읽고 무시하도록 남겨야 -Suite Save 호환이 유지된다.
- **작업량**: M

#### A-080 · low · 확인됨(confirmed) — CharacterStatus의 속도 버프 목록은 아무도 채우지 않는데 모든 개체의 Update가 매 프레임 돈다
- **처리(Phase 3 wave 2, 2026-12-07)**: 삭제. `CharacterStatus`의 속도 버프 목록·갱신 루프·`ApplySpeedBuff`와 빈 보호막 폭발 훅(`ExplodeExpiredShield`)을 지웠다(만료·빈 보호막 제거는 그대로).

- **위치**: `Assets/Scripts/Entities/CharacterStatus.cs:215`
- **분류**: dead-code (출처 스윕: `sweep-dead:sweep`)
- **문제(왜)**: 모든 적·플레이어에 붙는 컴포넌트가 비어 있는 목록을 매 프레임 순회하고, 쓰이지 않는 버프·보호막 폭발·궁수 기믹 흔적이 상태이상 코드를 읽는 사람을 헷갈리게 한다.
- **근거**: CharacterStatus.cs:215 `public void ApplySpeedBuff(string id, float increase, float duration)`: git grep `ApplySpeedBuff` 결과는 선언뿐이다. 7 `private class SpeedBuffInstance`, 11 `_activeSpeedBuffs`, 132 `for (int i = _activeSpeedBuffs.Count - 1; i >= 0; i--)`(Update). 233 `private void ExplodeExpiredShield(float amount)`는 본문이 빈 '추후 연동' 스텁이다. 16 `public bool LastAttackMissed = false; // 궁수 발이부중 기믹용`은 외부…
- **검증 메모**: ApplySpeedBuff(215)는 선언뿐이라 _activeSpeedBuffs가 항상 비어 있다. LastAttackMissed(16)는 외부 참조가 0건이고, ExplodeExpiredShield(233)는 본문이 빈 스텁이다(147에서 호출). 다만 Update는 slow·보호막 처리 때문에 어차피 돌고, 빈 리스트 순회 비용도 0에 가깝다. 그래서 '매 프레임 비용' 부분은 과장이다.
- **고치는 법**: ApplySpeedBuff, SpeedBuffInstance, _activeSpeedBuffs와 Update 루프, ExplodeExpiredShield와 그 호출, LastAttackMissed를 지운다.
- **효과**: 상태이상 코드에서 쓰이지 않는 버프·보호막 폭발·궁수 기믹 흔적 약 30줄이 사라진다(성능 효과는 사실상 없음).
- **작업량**: S
- **함께 보고됨**:
  - **A-143** · low · 확인됨(confirmed) — CharacterStatus의 죽은 멤버: 속도 버프 시스템·빈 보호막 폭발 훅·궁수 기믹 플래그·런타임 미사용 ActiveAllies. 위치 `Assets/Scripts/Entities/CharacterStatus.cs:16`. 더한 관점: 매 프레임 도는 UpdateInstances가 빈 리스트 순회와 빈 훅 호출을 계속한다. ApplyStatus의 XML 문서가 ApplyFixedStun에 붙어 IDE 툴팁이 거짓 정보를 보인다. · **처리(Phase 3 wave 2)**: 속도 버프·빈 보호막 폭발 훅·`LastAttackMissed` 삭제.

#### A-083 · low · 확인됨(confirmed) — 우클릭 카운터·가드 잔재: BaseHitBox 공개 API, 가드 펄스, DamageInfo.isRanged
- **처리(Phase 3 wave 2, 2026-12-07)**: 수정됨. `BaseHitBox`의 다섯 멤버(`Info`·`IsLive`·`Targets`·`HasHitAnyone`·`ResetHitTargets`)·`bypassGuard |= isContinuousDamage`와 `DamageInfo.isRanged`·`isRedirected`를 지웠다(`PlayGuard`는 wave 1). A15 주석(MeleeCombatController)도 정리했다.

- **위치**: `Assets/Scripts/Combat/BaseHitBox.cs:180` (+관련: `Assets/Scripts/Effect/VisualSquashStretch.cs`, `Assets/Scripts/Core/DamageData.cs`, `Assets/Scripts/Entities/Minion/MinionSkillCaster.cs`)
- **분류**: dead-code (출처 스윕: `sweep-dead:sweep,player-combat:design`)
- **문제(왜)**: 퇴역한 우클릭 가드·카운터 API가 공용 전투 클래스에 남아 있어, 히트박스를 고칠 때 존재하지 않는 소비자와의 계약을 지켜야 하는 것처럼 보인다.
- **근거**: BaseHitBox.cs:180 `// 우클릭 카운터/가드가 쓴다: ...`, 184 `public DamageInfo Info => _damageInfo;`, 206 `public void ResetHitTargets() => _hitTargets.Clear();`. 이 구간의 IsLive(187), Targets(int)(190), HasHitAnyone(197)을 포함한 다섯 멤버는 외부 참조 0건이다. MinionSkillCaster.cs:115·508의 주석만 ResetHitTargets를 언급한다. VisualSquashStretch.cs:158 `public void PlayGuard() => Play("Guard");`와 29줄 `new Pulse("Guard", ...)`: PlayGuard…
- **검증 메모**: BaseHitBox.cs:180-206의 Info, IsLive, Targets(int), HasHitAnyone, ResetHitTargets는 외부 참조가 0건이다. ResetHitTargets는 MinionSkillCaster 115·508 주석에서만 나온다. 같은 이름의 TrapBombBarrel.IsLivePot은 다른 멤버다. PlayGuard와 Play("Guard")를 부르는 곳도 0건이다. 하나 남은 문자열 경로인 PlayerController.PlayVisualPulse도 호출이 0건이다(발견 9). isRange…
- **고치는 법**: BaseHitBox 180~206의 다섯 멤버, VisualSquashStretch.PlayGuard와 "Guard" 펄스를 지운다. DamageInfo.isRanged와 생성자 인자를 지울 때는 Projectile.cs:35, TrackingFireball.cs:18, EnemyMagicianAIPatternSO.cs:47의 `isRanged: true` 인자와 Projectile.cs:166 주석도 함께 지운다.
- **효과**: 공용 전투 API 표면이 줄고, 퇴역 시스템에 대한 오해의 소지가 사라진다.
- **작업량**: S

#### A-084 · low · 확인됨(confirmed) — ArcMovement 컴포넌트 전체가 죽은 코드인데 플레이어 프리팹에 붙어 매 프레임 Update가 돈다(차지 투척 잔재)
- **처리(Phase 3 wave 2, 2026-12-07)**: 퇴역. `ArcMovement`를 `Legacy/Runtime/Combat/ArcMovement.cs.txt`로 옮기고 `Player Melee.prefab`에서 컴포넌트를 뗐다.

- **위치**: `Assets/Scripts/Combat/ArcMovement.cs:24` (+관련: `Assets/Prefabs/Player Melee.prefab`)
- **분류**: dead-code (출처 스윕: `sweep-dead:sweep,player-combat:runtime`)
- **문제(왜)**: 퇴역한 차지 투척의 포물선 이동기가 플레이어에 남아 매 프레임 호출되고, 찾는 사람에게 '포물선 투척이 살아 있다'는 오해를 준다.
- **근거**: ArcMovement.cs:24 `private void Update()`(비행 중이 아니면 바로 return). 130 `SendMessage("OnLanded", SendMessageOptions.DontRequireReceiver);`의 수신자 `OnLanded`는 .cs 전체에서 0건이다. git grep `ArcMovement`는 자기 파일만 나온다. StartArc·StartTrackingArc·ResetDuration·StopArcWithoutLanding·StopArc·IsFlying·CurrentHeight는 외부 참조 0건이고, .anim·m_MethodName에도 없다. 부착 위치: Assets/Prefabs/Player Melee.prefab:1357 `m_Script: {fileID:…`
- **검증 메모**: ArcMovement.cs:24의 Update는 `if (!_isFlying) return;`으로 바로 끝나고, 130줄 SendMessage("OnLanded")를 받는 메서드는 없다. git grep ArcMovement를 .cs에 돌리면 자기 파일뿐이다. 스크립트 guid가 붙은 곳은 Player Melee.prefab 하나다. 매 프레임 비용은 거의 없지만 죽은 컴포넌트인 것은 맞다.
- **고치는 법**: Player Melee.prefab에서 컴포넌트를 떼고 스크립트와 .meta를 규칙대로 루트 Legacy에 .txt로 보관한다.
- **효과**: 플레이어 프리팹에서 죽은 컴포넌트 하나와 수신자 없는 SendMessage가 사라진다(Update 비용은 원래 무시할 수준).
- **작업량**: S

<a id="t28"></a>
### T28. 적 AI 죽은 코드와 궁수 엘리트 퇴역
- **처리(2026-12-07)**: 궁수 엘리트 퇴역 완료(사용자 결정 2). 스크립트·패턴·데이터 2종·프리팹·그림·ARTIST 원본을 Legacy로 옮겼다. 나머지 항목은 Phase 3 wave 1·2에서 처리했다.

- **우선순위** 28 · **최고 심각도** low · **작업량** M · **포함** 대표 11건 + 함께 보고됨 8건 = 19건 (high 0 · medium 0 · low 19 / 확인됨 18 · 개연 1)
- **무엇을 바꾸나**: 다음을 정리한다. 도달할 수 없는 궁수 엘리트(ArcherBossAIPatternSO 519줄, 에셋 3종)와 그것만 쓰는 BossAIPatternSO의 페이즈·전술 이동 헬퍼. MonsterDeathHandler의 좌표 추적 계측과 고장 난 풀링 옵션. BaseEntity·AIPatternSO의 미사용 멤버, Army testMode, Team.Ally 호위 분기. 꺼진 조준선·돌진 레인, ExecutionLane 펄스, ExecuteLegacyDamage 폴백, StationaryPatternSO의 빈 override. 낡은 주석도 고치고, 런타임 상태에 붙은 [SerializeField]를 뺀다.
- **왜(지금의 비용·위험)**: 이 코드들은 런타임에 도달하지 않는데도 리뷰와 검색 비용을 만든다. 일부는 켜면 바로 고장 난다(풀링으로 재사용한 적이 죽은 상태로 나온다). 궁수 엘리트의 자초 기절은 기절 타이머를 이중으로 계산한다. 런타임 상태를 직렬화하면 프리팹 diff에 잡음이 생긴다.
- **어떻게**:
  1. 궁수 스크립트와 에셋 3종을 Legacy에 .txt로 보관한다. DesignerInspectorLabels의 해당 항목과 BossAIPatternSO의 궁수 전용 멤버를 지운다.
  2. MonsterDeathHandler의 계측과 풀링 분기를 지운다.
  3. 미사용 멤버와 분기를 지운다. 검사 코드에 있는 대입도 함께 지운다.
  4. ExecuteLegacyDamage는 본마스터가 그 경로를 타지 않는다는 것을 BoneMasterCombatCheck로 확인한 뒤 지운다.
  5. 프리팹의 AmbientOutlinePulse와 LineRenderer 2개를 지운다.
  6. 주석 3곳을 바로잡고 [SerializeField] 4개를 뺀다.
- **효과**: 약 1,000줄(궁수 519, 계측 120, 조준선 90, 미사용 멤버·분기 약 250)과 에셋 3종을 지운다.
- **선행·주의**: 궁수 퇴역은 T21의 phase2Threshold 정리와 같은 커밋에서 한다. ExecuteLegacyDamage 삭제는 검사 결과에 달려 있다. Team 필드는 BoneMasterCombatCheck가 쓰므로 대입은 계속 허용한다. Legacy에 최상위 폴더를 새로 만들면 거부 규칙을 함께 추가한다.
- **검증**: -Suite Combat(BoneMasterCombatCheck), -Suite Baseline -CompareTo(에셋 인벤토리), -Suite Workshop(몬스터 목록·엘리트 후보), -Suite ProjectContent, 오프라인 컴파일.

#### A-063 · low · 확인됨(confirmed) — StationaryPatternSO가 이미 비어 있는 virtual 5개를 다시 빈 본문으로 override함

- **위치**: `Assets/Scripts/SOData/Define/AIPatternSO/StationaryPatternSO.cs:21` (+관련: `Assets/Scripts/SOData/Define/AIPatternSO/AIPatternSO.cs`)
- **분류**: dead-code (출처 스윕: `sweep-overeng:sweep`)
- **문제(왜)**: 의미 없는 코드가 '이 패턴은 무언가를 막고 있다'는 착시를 준다.
- **근거**: StationaryPatternSO.cs:21-25 `protected override void UpdateTargeting(BaseEntity entity) { }` 등 5줄. 기반 AIPatternSO.cs:88-92 `protected virtual void UpdateTargeting(BaseEntity entity) { }`도 이미 빈 본문이다. 게다가 16행에서 Execute를 빈 본문으로 override해 이 훅들은 호출되지도 않는다.
- **검증 메모**: StationaryPatternSO.cs:21-25에 빈 override 5개가 있다. 기반 AIPatternSO.cs:88-92도 빈 virtual이다. 16행 Execute override가 base를 부르지 않아 이 훅들은 호출되지도 않는다.
- **고치는 법**: 21-25행을 삭제한다.
- **효과**: 5줄을 삭제한다.
- **작업량**: S

#### A-068 · low · 확인됨(confirmed) — BaseEntity.ExecuteLegacyDamage(텔레그래프가 없을 때의 즉발 피해) 폴백이 사실상 보스 프리팹 1개만을 위해 남아 있음

- **위치**: `Assets/Scripts/Entities/BaseEntity.cs:548` (+관련: `Assets/Scripts/SOData/Define/AIPatternSO/AIPatternSO.cs`, `Assets/Prefabs/Enemy/Boss/Boss Bone Master.prefab`)
- **분류**: dead-code (출처 스윕: `sweep-overeng:sweep`)
- **문제(왜)**: 본마스터는 전용 컨트롤러와 브레인을 쓰므로 이 경로에 실제로 도달하는지 불분명하다. 도달한다면 텔레그래프 없이 즉시 피해를 주는 두 번째 피해 경로(GetComponentsInChildren 할당 포함)가 된다.
- **근거**: BaseEntity.cs:541-544 `else if (telegraphPrefab == null) { // 리소스가 없으면 구형 방식으로 즉발 데미지 ExecuteLegacyDamage(); }`, 548행 `public void ExecuteLegacyDamage()`, 550행 주석 '더 이상 애니메이션 이벤트로 불리지 않으므로'. Assets/Prefabs에서 `telegraphPrefab: {fileID: 0}`을 grep하면 Boss Bone Master.prefab 하나만 나온다. 진입은 BaseAIPatternSO.cs:274 → AIPatternSO.cs:105 `entity.ExecuteAttack(currentTarget)`이다.
- **검증 메모**: BaseEntity.cs:541-545의 폴백과 548행 ExecuteLegacyDamage를 확인했다. Assets 전체에서 `telegraphPrefab: {fileID: 0}`은 Boss Bone Master.prefab 하나뿐이다. 그런데 BoneMasterAIPatternSO와 Phase2는 OnAttack을 override해 자체 루틴(BasicAttack_Sweep/Thrust/LeapSlam → FinishBasicAttack)을 쓰고 base.OnAttack을 호출하지 않는다. 따라서 BaseAIPatternSO.A…
- **고치는 법**: 본마스터가 BaseAIPatternSO의 ExecuteBasicAttack 경로를 타지 않는다는 것을 -Suite Combat(BoneMasterCombatCheck)로 확인한 뒤 폴백을 삭제하고, telegraphPrefab이 null이면 LogError로 바꾼다.
- **효과**: 약 30줄을 삭제하고 텔레그래프 없는 피해 경로를 없앤다.
- **작업량**: S

#### A-081 · low · 확인됨(confirmed) — BaseEntity·AIPatternSO의 미사용 가상·추상 멤버
- **처리(Phase 3 wave 1, 2026-12-07)**: 완료. `HandleNoTarget`·`HandleAIUpdate`·`HasAnimationEvent`·`IsTargetInvalid(Transform)`·`AIPatternSO.SetState`·`StationaryPatternSO` 빈 재정의 5개 삭제, 런타임 상태의 `[SerializeField]` 제거, `SetupLayers` Ally 분기 정리(A3·A4a). 정정: `IsFacingRight`는 미사용이 아니다. `BossAIPatternSO.SafeDirTo`가 읽으므로 남긴다(`ResetAttackTimer`도 `BaseEntity`가 호출하므로 남긴다).

- **위치**: `Assets/Scripts/Entities/BaseEntity.cs:435` (+관련: `Assets/Scripts/Entities/Enemy/EnemyController.cs`, `Assets/Scripts/SOData/Define/AIPatternSO/AIPatternSO.cs`)
- **분류**: dead-code (출처 스윕: `sweep-dead:sweep`)
- **문제(왜)**: 추상 멤버 때문에 모든 하위 클래스가 의미 없는 빈 구현을 강제로 가져야 하고, 브레인 구조 이전의 훅들이 AI 확장 지점처럼 보인다.
- **근거**: BaseEntity.cs:435 `protected abstract void HandleNoTarget();`는 호출 0건이고, 구현은 EnemyController.cs:16의 빈 메서드뿐이다(주석 '브레인이 스스로 판단'). 375 `protected virtual void HandleAIUpdate() { }`는 override 0건, 호출 0건이다. 159 `public bool HasAnimationEvent(string clipName, string eventName)`와 398 `public bool IsFacingRight => (_sr != null && _sr.flipX);`는 외부 참조 0건이다. AIPatternSO.cs:68 `public void SetState(BaseEntity e…`
- **검증 메모**: HandleNoTarget(BaseEntity.cs:435)은 abstract 선언과 EnemyController.cs:16 구현만 있고 호출은 0건이다. BaseEntity의 하위 클래스는 EnemyController 하나다. HandleAIUpdate(375), HasAnimationEvent(159), IsFacingRight(398), AIPatternSO.SetState(68)도 호출이 0건이다. 덧붙여 MinionSkillCaster.cs:219와 521의 주석은 BaseAIPatternSO가 HasAnimationEve…
- **고치는 법**: 나열한 다섯 멤버를 지우고, AIPatternSO.cs:148과 MinionSkillCaster.cs:219·521에서 HasAnimationEvent를 언급하는 낡은 주석도 고친다.
- **효과**: 엔티티 기반 클래스의 가짜 확장 지점 5개가 사라진다.
- **작업량**: S
- **함께 보고됨**:
  - **A-069** · low · 확인됨(confirmed) — BaseEntity.IsTargetInvalid는 호출처가 0이고, AIPatternSO 판정과 무적 규칙이 다름. 위치 `Assets/Scripts/Entities/BaseEntity.cs:376`. 더한 관점: 같은 이름의 판정 두 개가 서로 다른 규칙을 갖고 있다. 누가 EnemyController에서 이 protected 버전을 쓰면, 고쳐 둔 '피격 무적 중 몹이 Idle로 돌아가는 문제'가 다시 생긴다.
  - **A-102** · low · 확인됨(confirmed) — 도달 불가·중복 규칙 코드(팀 Ally 분기, SetState, 미사용 헬퍼, 갈라진 IsTargetInvalid). 위치 `Assets/Scripts/SOData/Define/AIPatternSO/AIPatternSO.cs:68`. 더한 관점: 죽은 규칙(특히 무적 판정이 반대인 IsTargetInvalid)을 누군가 다시 쓰면 '무적 플레이어를 놓는' 옛 버그가 돌아온다. 낡은 주석은 잘못된 수정을 유도한다.

#### A-082 · low · 확인됨(confirmed) — Army 레이어에 오브젝트가 없어 testMode_DisableAutoBattle과 Army 마스크·판정이 아무 일도 하지 않는다

- **위치**: `Assets/Scripts/Entities/BaseEntity.cs:227` (+관련: `Assets/Scripts/Combat/Projectile.cs`, `Assets/Scripts/Managers/GameManager.cs`, `Assets/Scripts/Core/Layers.cs`, `Assets/Scripts/Entities/CharacterStat.cs`, `Assets/Scripts/UI/Text/FloatingTextSpawner.cs`, `Assets/Editor/Gameplay/SaveCompatibilityCheck.cs`, `Assets/Editor/Map/DungeonLayoutCheck.cs`)
- **분류**: dead-code (출처 스윕: `sweep-dead:sweep`)
- **문제(왜)**: 검사와 벤치마크는 '오토배틀 끄기'로 격리했다고 믿지만 실제로는 아무것도 바뀌지 않는다. CharacterStat.cs:266의 `tag == "Army"`(정의되지 않은 태그)와 FloatingTextSpawner.cs:81의 Army 색 분기(allyHitColor)도 죽은 경로라, 색 설정 칸이 효과 없이 노출된다.
- **근거**: BaseEntity.cs:227 `if (GameManager.Instance != null && GameManager.Instance.testMode_DisableAutoBattle)` → 231 `opponentLayer.value &= ~(1 << Layers.Army);`. Projectile.cs:61-65도 같다. `grep -rl "m_Layer: 7$"`(TagManager 7번 = Army)를 Assets의 .prefab/.unity에 돌리면 0건이다. `m_TagString: Army`도 0건이고 TagManager의 tags에는 `Boss`뿐이다. 런타임 `.layer =` 대입 중 Layers.Army를 쓰는 곳도 0건이다. 그런데도 검사가 이 플래그를 켠다: SaveCompatibil…
- **검증 메모**: TagManager에서 7번 레이어는 Army다. m_Layer: 7인 .prefab·.unity는 0건이고, 런타임 `.layer =` 대입 중 Army를 쓰는 곳도 없다. 대입은 전부 Wall·Player·부모 레이어 복사다. 따라서 BaseEntity.cs:227-231과 Projectile.cs:61-65의 testMode_DisableAutoBattle 분기는 아무 효과가 없다. 검사 세 곳(SaveCompatibilityCheck:473, DungeonLayoutCheck:180, PixelRenderBenchmark:2…
- **고치는 법**: `testMode_DisableAutoBattle`(GameManager.cs:131, 프리팹 키 포함)과 두 분기를 지우고, 검사 세 곳의 대입을 지운다. Layers의 미사용 마스크 5개와 CharacterStat:266·FloatingTextSpawner:81의 Army 판정을 지운다. TagManager의 Army 레이어 칸은 PlayerArmy 마스크 정리와 함께 비운다.
- **효과**: 효과 없는 테스트 플래그 1개, 죽은 분기 4곳, 미사용 정적 마스크 5개가 사라진다.
- **작업량**: S

#### A-085 · low · 확인됨(confirmed) — Team.Ally·호위(escort) 분기가 런타임에 한 번도 성립하지 않는다(옛 아군 군대 잔재)

- **위치**: `Assets/Scripts/Entities/BaseEntity.cs:312` (+관련: `Assets/Scripts/Entities/Enemy/EnemyController.cs`, `Assets/Scripts/SOData/Define/AIPatternSO/BaseAIPatternSO.cs`, `Assets/Scripts/Combat/EnemyAIDecisions.cs`, `Assets/Scripts/Entities/CharacterStat.cs`, `Assets/Scripts/SOData/AIPatterns/EliteChargerAIPatternSO.cs`, `Assets/Scripts/SOData/AIPatterns/RangedAIPatternSO.cs`)
- **분류**: dead-code (출처 스윕: `sweep-dead:sweep,entities-minion:design`)
- **문제(왜)**: AI 상태 결정과 히트박스 Init 7곳이 도달할 수 없는 아군 분기를 끌고 다닌다. AI를 고치는 사람은 호위·아군 경로까지 맞춰야 하는 것처럼 보인다. 보스 프리팹의 team=Ally 값은 인스펙터에서 잘못된 정보를 보여 준다.
- **근거**: BaseEntity.cs:312 `if (team == Team.Ally)`. EnemyController.cs:12 `team = Team.Enemy;`(Awake에서 강제)이고, BaseEntity의 하위 클래스는 EnemyController와 BoneMasterController(: EnemyController, Awake override 없음) 둘뿐이다. git grep `\.team *= `로 런타임 대입은 EnemyController.cs:12 하나만 나온다(그 밖은 Editor/Combat/BoneMasterCombatCheck.cs:31의 테스트). 같은 분기가 BaseEntity.cs:520, CharacterStat.cs:251, BaseAIPatternSO.cs:51 `bool escor…`
- **검증 메모**: 코드는 주장대로 있다. BaseEntity.cs:15는 abstract이고 .cs.meta guid(32e3c76f…)를 직접 쓰는 prefab·scene·asset은 없다. 하위 클래스는 EnemyController(:7)와 BoneMasterController(:26) 둘뿐이고, BoneMaster는 Awake를 override하지 않는다. EnemyController.Awake:12에서 base.Awake() 전에 team = Team.Enemy를 강제한다. 런타임 대입은 이 한 곳뿐이고 나머지는 Editor/Combat/Bo…
- **고치는 법**: BaseEntity.team을 [HideInInspector]로 바꾸거나 항상 Enemy를 돌려주는 속성으로 바꾼다(BoneMasterCombatCheck가 쓰므로 대입은 계속 허용한다). 히트박스 Init 네 곳(BaseEntity:520, EliteCharger:644·764, Ranged:67)의 마지막 인수는 false로 고정한다. BaseHitBox.Init의 isAlly 매개변수는 소환수 히트박스가 쓰므로 그대로 둔다. BaseAIPatternSO:51의 escorting, StandardState의 escortingPlayer·escortDistance, PlayerEscortDistance를 지우고 Editor/Combat/EnemyAIDecisionCheck.cs:16·18도 새 시그니처로 고친다. 이때 escort 케이스(:18)는 삭제한다. SetupLayers는 Enemy 분기만 남기고 CharacterStat:251은 _isAlly = false로 고정한다.
- **효과**: AI·히트박스 코드에서 죽은 분기 약 7개가 사라지고, AI 상태 결정 함수의 매개변수가 줄어든다.
- **작업량**: M

#### A-101 · low · 확인됨(confirmed) — 보스 집행 예고선의 AmbientOutlinePulse와 선 2개는 Awake에서 항상 꺼진다(카탈로그 토글도 효과 없음)

- **위치**: `Assets/Scripts/Combat/BaseHitBox.cs:80` (+관련: `Assets/Prefabs/Effect/Combat/Skills/Boss Execution Lane.prefab`, `Assets/Scripts/Effect/AmbientOutlinePulse.cs`)
- **분류**: dead-code (출처 스윕: `effect-audio:design`)
- **문제(왜)**: 프리팹에 붙은 컴포넌트, LineRenderer 2개, 카탈로그의 '보스 집행 예고선 테두리' 토글이 모두 런타임에 무력화된다. 시각 컴포넌트의 enum 값으로 히트박스가 동작을 바꾸는 숨은 결합이기도 하다.
- **근거**: BaseHitBox.cs:80-84 `if (TryGetComponent<AmbientOutlinePulse>(out var pulse) && pulse.CatalogCue == ExistingFeedbackCue.ExecutionLane) { pulse.enabled = false; foreach (var line in GetComponentsInChildren<LineRenderer>(true)) line.enabled = false; }`. Boss Execution Lane.prefab:291 `previewShape: 1`(Rectangle이라 Awake 본문 실행), :311 `catalogCue: 16`. AmbientOutlinePulse.FadeDuration(15행)은 호출부가 없다.
- **검증 메모**: BaseHitBox.cs:79-84 코드를 확인했다. Awake는 previewShape가 Sprite가 아닐 때만 진행하는데, 프리팹은 previewShape: 1, catalogCue: 16(ExecutionLane)이고 LineRenderer가 2개다. 그래서 펄스와 선이 항상 꺼지고, 카탈로그 토글(ExistingFeedbackCatalogEditor.cs:141)은 효과가 없다. 그러나 'FadeDuration 호출부 없음'은 틀렸다. FloorProceedPortal.cs:48 `Destroy(gameObject, out…`
- **고치는 법**: 프리팹에서 AmbientOutlinePulse와 LineRenderer 2개를 지우고 BaseHitBox.cs:79-84를 지운다. ExecutionLane 카탈로그 항목은 은퇴 표시한다. AmbientOutlinePulse.FadeDuration은 FloorProceedPortal이 쓰므로 남긴다.
- **효과**: 코드 약 6줄, 프리팹 컴포넌트 3개, 효과 없는 토글 1개를 지울 수 있다.
- **작업량**: S

#### A-106 · low · 확인됨(confirmed) — 코드와 어긋난 주석: 'SO 에셋을 모든 적이 공유'(DualSplit), 존재하지 않는 워리어/서머너(BossAIPatternSO)

- **위치**: `Assets/Scripts/SOData/AIPatterns/DualSplitAIPatternSO.cs:9` (+관련: `Assets/Scripts/Entities/BaseEntity.cs`, `Assets/Scripts/SOData/Define/AIPatternSO/BossAIPatternSO.cs`)
- **분류**: naming-docs (출처 스윕: `enemy-ai:design`)
- **문제(왜)**: 잘못된 전제가 클로저·필드 설계 판단을 오도하고(엔티티별 클론이면 필드 보관이 맞다), 다음 작업자가 공유 상태 버그를 찾아 헤맨다.
- **근거**: DualSplit 9-11: `주의: 이 SO 에셋은 같은 타입의 모든 적 인스턴스가 공유합니다. 그래서 ... 클로저로 바로 넘겨서` — 실제는 BaseEntity.cs:358 `_runtimeBrain = Instantiate(patternToUse); // 엔티티별 클론`. 40줄 `health.OnDeath += () => HandleDeath(entity);`는 해제되지 않는 람다. BossAIPatternSO.cs:9-11 '차저/워리어/아처/서머너가 실제로 그렇다'(워리어·서머너 보스 없음). BaseEntity.cs:75 `// 새로운 통합 AI 브레인 (공유 인스턴스)`도 반대.
- **검증 메모**: DualSplit 9-11 주석은 'SO 에셋을 모든 적이 공유'라고 하지만 BaseEntity.cs:358에서 Instantiate로 엔티티별 클론을 만든다. BaseEntity.cs:75 '공유 인스턴스' 주석도 사실과 반대다. 워리어·서머너 AIPattern 클래스는 존재하지 않는다(BossAIPatternSO 9-11). 람다 구독은 CharacterHealth와 브레인이 같은 엔티티와 함께 파괴되므로 누수가 없다. 그래서 고칠 것은 주석뿐이다.
- **고치는 법**: 주석 3곳만 정정한다. 람다는 엔티티와 수명이 같아 그대로 두어도 된다.
- **효과**: 오해를 부르는 주석 3곳 정정.
- **작업량**: S
- **함께 보고됨**:
  - **A-147** · low · 확인됨(confirmed) — 코드와 어긋난 주석·툴팁(브레인 '공유 인스턴스', 폴백 타이머 0.3/0.5초, HasAnimationEvent 사용처, '아무도 안 건드리는' 회피율). 위치 `Assets/Scripts/Entities/BaseEntity.cs:75`. 더한 관점: AGENTS 규칙상 활성 주석은 현재 코드 수정에 필요한 이유를 설명해야 하는데, 이 주석들은 사실과 반대여서 공유 상태를 의심하게 하거나 폴백 시간을 잘못 알려준다.
  - **A-197** · low · 개연(plausible) — DualSplit 패턴이 해제할 수 없는 람다로 OnDeath를 구독하고, 근거 주석('SO 공유')은 이미 사실이 아니다. 위치 `Assets/Scripts/SOData/AIPatterns/DualSplitAIPatternSO.cs:40`. 더한 관점: public `BaseEntity.Initialize`를 같은 엔티티에 다시 호출하면(:357이 대비하는 재초기화), 이전 클론은 Destroy되지만 람다는 health.OnDeath에 남는다. 그러면 사망 시 HandleDeath가 두 번 실행되어 분열체가 4마리 생기고 방 클리어 등록도 중복된다. 람다라서 나중에 해제할 수단도 없다. 지금 코드 경로(DataManager.CreateUnit→Start 건너뜀)에서는 재현되지 않지만, 재초기화 대비 코드와 서로 모순된다.

#### A-108 · low · 확인됨(confirmed) — 데이터에서 꺼져 있는 조준선(0 피해 더미 히트박스)·돌진 레인 기능이 코드 약 100줄을 차지한다
- **처리**: Phase 3 사용자 결정 1(2026-12-07) 퇴역. 차저·원거리의 조준선과 차저 돌진 레인, `BaseEntity.SetActiveHitbox`를 지웠다(`Legacy/Runtime/SOData/AIPatterns/ChargerAimLane.cs.txt`). 에셋의 aimLinePrefab 참조는 고아 키로 남았다가 다음 저장에서 빠진다(프리팹은 본마스터가 계속 쓴다).

- **위치**: `Assets/Scripts/SOData/AIPatterns/ChargerAIPatternSO.cs:170` (+관련: `Assets/Scripts/SOData/AIPatterns/RangedAIPatternSO.cs`, `Assets/SOData/Enemy/Enemy AI Patterns/Enemy Charger Pattern.asset`)
- **분류**: over-engineering (출처 스윕: `enemy-ai:design`)
- **문제(왜)**: 주석 스스로 '예고 레인/머리 위 게이지로 대체해서 기본 꺼짐'이라 밝힌 대체된 연출이다. 피해 판정 컴포넌트를 연출에 쓰는 우회가 공격 슬롯·정리 로직을 복잡하게 만든다.
- **근거**: Enemy Charger Pattern.asset: `showAimLine: 0`, `showChargeTelegraph: 0`; Ranged Pattern.asset은 showAimLine 미직렬화(기본 false), DATA 덮어쓰기 없음. Charger 12-14·19-29·36-46·166-183·233-264·270, Ranged 15-19·53-72·90-98. 조준선은 `new DamageInfo(0f, ...)`로 BaseHitBox를 시각 연출용으로 재활용하고 `entity.SetActiveHitbox(aimHitbox)`로 실제 공격 슬롯을 점유.
- **검증 메모**: Enemy Charger Pattern.asset:19·23에서 showAimLine과 showChargeTelegraph가 모두 0이고, DATA에서 덮어쓰지 않는다. Ranged는 showAimLine 기본값이 false다. 조준선이 0 피해 BaseHitBox를 Init한 뒤 SetActiveHitbox로 공격 슬롯을 차지하는 코드(Charger 171-183, Ranged 53-72)도 확인했다. 다만 '빌드 포함을 끊는다'는 효과는 근거가 약하다. aimLinePrefab(guid cab592ef…)은 Bone Master…
- **고치는 법**: 조준선(aimLinePrefab/showAimLine/launchOffset 일부) 분기 삭제, Charger의 돌진 레인은 BossAttackIndicator로 대체됐으니 삭제(필요하면 Legacy 보관). 에셋의 aimLinePrefab 참조도 비워 빌드 포함을 끊는다.
- **효과**: 꺼진 조준선·돌진 레인 분기 삭제(약 80~100줄). 프리팹은 다른 패턴도 참조하므로 빌드 크기 변화는 없다.
- **작업량**: S

#### A-117 · low · 확인됨(confirmed) — 궁수 엘리트(ArcherBossAIPatternSO 519줄)는 2026-07 등록부에서 빠진 도달 불가 콘텐츠이며 보스 기반 클래스의 페이즈·전술 이동 헬퍼도 이것만 쓴다
- **처리(2026-12-07)**: 궁수 엘리트 퇴역 완료(사용자 결정 2). 함께 보고된 A-061(자초 기절)도 코드가 사라져 해소됐다. `Archer Projectile.prefab`·연출 89는 원거리 인형·화살 함정이 써서 남겼다.

- **위치**: `Assets/Scripts/SOData/AIPatterns/ArcherBossAIPatternSO.cs:7` (+관련: `Assets/Scripts/SOData/Define/AIPatternSO/BossAIPatternSO.cs`, `Assets/SOData/Registry/Minion Registry.asset`, `Assets/Scripts/Core/DesignerInspectorLabels.cs`)
- **분류**: dead-code (출처 스윕: `enemy-ai:design`)
- **문제(왜)**: 제작실 몬스터 화면이 EnemyMinionDataSO를 모두 보여주므로 기획자가 궁수를 엘리트 후보로 되살리면 기절 2배, 이중 페이즈 시스템(UpdatePhase vs isPhase2), 매 프레임 FindObjectsByType(HandleP2Pattern2 383줄) 같은 숨은 결함이 그대로 출시된다. 유지 비용(라벨 3줄, 검사 참조)만 남는다.
- **근거**: Archer Elite Data.asset(guid 8779a9d8…)를 참조하는 에셋/씬/DATA 없음, Minion Registry.asset `eliteMinionData:`에는 차저 1개뿐(커밋 910edc3a1 'Elite 차저만 설정'). BossAIPatternSO.cs:15-17 `phase2Threshold`/`currentPhase`, 37-52 UpdatePhase, 67-101 GetTacticalPosition의 유일한 사용처가 Archer. Archer 266-295: `ApplyStatus(StatusType.Stun, stunDuration)` 후 stateTimer를 HandleStunned에서 깎는데 기절 중엔 Execute가 호출되지 않아(BaseEntity.CanExecu…
- **검증 메모**: Archer Elite Data(guid 8779a9d8…)를 참조하는 파일은 자기 .meta뿐이다(DATA 포함). Minion Registry.asset의 eliteMinionData에는 1개(6150fe33…)만 있다. ArcherBossAIPatternSO 스크립트 guid는 Archer Elite Pattern.asset만 쓰고, 그 패턴은 Archer Elite Data와 Phase 2 Data만 쓴다. 기절 2배 주장도 맞다. EnterStunned(268-282)가 Stun을 걸면 BaseEntity.CanExecut…
- **고치는 법**: Archer 스크립트와 패턴·데이터 에셋 3종을 Legacy에 .txt로 보관하고 DesignerInspectorLabels.cs:225-227을 삭제한다. BossAIPatternSO에서 phase2Threshold·currentPhase·UpdatePhase·OnPhaseChanged·GetTacticalPosition만 삭제한다(GetCurrentRoom은 EliteCharger가 쓰므로 유지). WorkshopMonsterCheck.cs:405/420의 2페이즈 검사를 Bone Master Phase 2 Data로 바꾸고 EnemyMinionDataSO.cs:55 툴팁 예시도 고친다. Archer Elite 프리팹은 아트 검사가 참조하므로 유지한다.
- **효과**: 런타임 코드 약 570줄 삭제. 되살릴 때 드러날 숨은 결함이 함께 사라진다.
- **작업량**: S
- **함께 보고됨**:
  - **A-061** · low · 확인됨(confirmed) — 궁수 엘리트의 자초 기절이 일반 ApplyStatus라 clamp·기절 내성·슈퍼아머에 씹히고, 자체 Stunned 타이머와 이중으로 계산된다. 위치 `Assets/Scripts/SOData/AIPatterns/ArcherBossAIPatternSO.cs:273`. 더한 관점: 기본 흐름에서 Stun은 2초로 잘린다. 이 동안 CanExecuteAI가 막혀 HandleStunned가 돌지 않고, 풀린 뒤에야 3초 타이머가 줄기 시작한다. 결국 Stun 모션 2초 뒤 아무 표시 없이 3초를 더 서 있다(설계 3초, 실제 5초). 플레이어가 장비 proc 등으로 패턴 직전 3초 안에 기절시켰거나 엘리트 방이 슈퍼아머를 줬다면 자초 기절이 통째로 무시된다. 그러면 '기절' 상태로 3초 동안 공격 없이 서 있으면서 기절 모션·딜 타임 연출이 없다.

#### A-118 · low · 확인됨(confirmed) — MonsterDeathHandler에 해결된 버그용 좌표 추적 계측 약 120줄과 켜면 고장나는 풀링 옵션이 남아 있다

- **위치**: `Assets/Scripts/Entities/Enemy/MonsterDeathHandler.cs:151` (+관련: `Assets/Scripts/Entities/CharacterHealth.cs`, `Assets/Scripts/SOData/AIPatterns/DualSplitAIPatternSO.cs`, `Assets/Prefabs/Enemy/Enemy.prefab`)
- **분류**: dead-code (출처 스윕: `enemy-ai:design`)
- **문제(왜)**: '분열체 첫 화면 튐' 조사용 계측이 영구 코드가 되어 사망 처리 흐름을 읽기 어렵게 하고 세 파일에 훅이 박혀 있다. useObjectPooling을 켜면 재사용된 적은 Die()가 `if (_isDead) return;`으로 막혀 죽지 않는다.
- **근거**: 36-42 `logDeathPositions`, 58-66 추적 필드, 151-163 BeginDeathPositionTrace, 187-268 Sample*/Finish*/DeathMovementState, 270-271 훅. 프리팹 전체에서 `logDeathPositions: 0`이고 오버라이드 없음(Enemy.prefab:562). 외부 훅: CharacterHealth.cs:336, DualSplitAIPatternSO.cs:83-85·125. 풀링: 30-31 `useObjectPooling = false`(오버라이드 없음), 302-312는 SetActive(false)만 하고 `_isDead`/`_hasFinished`/비활성화한 콜라이더·스크립트를 되돌리지 않는다. LateUpdate(165)…
- **검증 메모**: 코드 위치 일치(36-42, 58-66, 151-163, 187-271). 외부 훅은 CharacterHealth.cs:336과 DualSplitAIPatternSO.cs:125에 있다(82-84의 로그는 이 계측과 별개인 [DualSplit] 로그다). 프리팹 Enemy.prefab:562는 `logDeathPositions: 0`이고 `useObjectPooling: 1`이나 `logDeathPositions: 1` 오버라이드는 없다. 다만 계측은 Debug.isDebugBuild와 플래그로 막혀 있어 동작 영향이 없다. 생존 …
- **고치는 법**: 추적 계측(필드, Begin/Sample/Finish, OnDisable·OnDestroy 훅, CharacterHealth.cs:336, DualSplitAIPatternSO.cs:125)과 useObjectPooling 분기를 삭제한다. 네임스페이스 변경과 LateUpdate enabled 토글은 할 필요가 없다.
- **효과**: 약 120줄을 삭제하고 3파일의 훅을 정리한다. 성능 효과는 없다.
- **작업량**: S
- **함께 보고됨**:
  - **A-074** · low · 확인됨(confirmed) — MonsterDeathHandler의 useObjectPooling을 켜면 재사용된 적이 이미 죽은 상태로 나옴(사망 플래그 미초기화). 위치 `Assets/Scripts/Entities/Enemy/MonsterDeathHandler.cs:31`. 더한 관점: 쓰이지 않는 인스펙터 옵션이다. 누군가 풀링을 켜면 SetActive(true)로 재사용된 적은 _isDead=true라 사망 처리가 다시 일어나지 않는다. 방에서 쓰러지지 않는 적이 생긴다. 사망 위치 추적(_deathStarted 등)도 초기화되지 않는다.
  - **A-076** · low · 확인됨(confirmed) — MonsterDeathHandler의 풀링 분기가 _isDead와 _hasFinished를 되돌리지 않아, 켜면 재사용된 몹이 죽지 않는다(현재 미사용). 위치 `Assets/Scripts/Entities/Enemy/MonsterDeathHandler.cs:304`. 더한 관점: 이 분기를 켜고 풀에서 몹을 다시 쓰면 두 번째 생명에서 Die가 즉시 return한다. 사망 처리, 드랍, 방 클리어 집계가 빠지고, collidersToDisable과 behavioursToDisable도 꺼진 채 남는다. DataManager도 유닛을 풀에 돌려주지 않아 지금은 도달하지 않는 경로지만, 옵션처럼 노출돼 있어 켜는 순간 진행이 막힌다.
  - **A-109** · low · 확인됨(confirmed) — MonsterDeathHandler의 오브젝트 풀링 옵션은 재사용 시 죽은 상태를 복구하지 않는 함정이고, LateUpdate는 살아 있는 동안에도 매 프레임 돈다. 위치 `Assets/Scripts/Entities/Enemy/MonsterDeathHandler.cs:302`. 더한 관점: 누군가 풀링을 켜면 재사용된 적은 Die()가 :83에서 바로 return해 영원히 죽지 않고 콜라이더도 꺼진 채 남는다. 비활성 오브젝트는 회수되지도 않아 누수된다. 살아 있는 적 수만큼 빈 LateUpdate 호출이 매 프레임 발생한다.

#### A-148 · low · 확인됨(confirmed) — BaseEntity가 런타임 상태(_target·_targetStat·_lastState·_currentState)를 [SerializeField]로 직렬화함

- **위치**: `Assets/Scripts/Entities/BaseEntity.cs:40` (+관련: `Assets/Prefabs/Enemy/Boss/Boss Bone Master.prefab`)
- **분류**: unity-serialization (출처 스윕: `entities-minion:design`)
- **문제(왜)**: 실행 중 상태가 프리팹 YAML에 들어가 플레이 중 프리팹을 저장하거나 변형을 만들 때 의미 없는 오버라이드가 생긴다. 인스펙터에서 손으로 고칠 수 있는 칸처럼 보인다.
- **근거**: 40 `[SerializeField] protected AIState _lastState = (AIState)(-1);`, 41 `[SerializeField] protected Transform _target = null;`, 42 `[SerializeField] protected CharacterStat _targetStat = null;`, 65 `[SerializeField] protected AIState _currentState = AIState.Idle;`. Boss Bone Master.prefab:345-349에 `_lastState: -1`, `_target: {fileID: 0}` 등이 저장돼 있다.
- **검증 메모**: BaseEntity.cs:40-42·65의 [SerializeField] 네 칸이 실제로 있다. Boss Bone Master.prefab:347-350과 Enemy.prefab:341에 `_lastState: -1`, `_target: {fileID: 0}`, `_targetStat`, `_currentState: 0`이 저장돼 있다. 지금 저장된 값은 기본값뿐이라 실제 피해는 없다. 정리 수준의 문제다.
- **고치는 법**: 네 필드에서 [SerializeField]만 뺀다. 필드 초기값 `(AIState)(-1)`은 그대로 적용된다.
- **효과**: 모든 적 프리팹에서 직렬화 칸 4개가 빠지고 의미 없는 오버라이드 발생원이 사라진다.
- **작업량**: S

## 5. 삭제 후보

지워도 되는 코드다. 근거는 해당 발견의 검증 메모에 있다. 퇴역본은 AGENTS.md 규칙대로 루트 `Legacy`에 `.txt`로 보관하고 `.meta`를 함께 옮긴다. 줄 수는 추정치다.

| 무엇 | 파일 | 약 줄 수 | 근거 |
|---|---|---:|---|
| **퇴역(2026-12-07, 사용자 결정 2)** 궁수 엘리트(ArcherBossAIPatternSO)와 그것만 쓰는 BossAIPatternSO 페이즈·전술 이동 헬퍼, 패턴·데이터 에셋 3종 | Assets/Scripts/SOData/AIPatterns/ArcherBossAIPatternSO.cs; Assets/Scripts/SOData/Define/AIPatternSO/BossAIPatternSO.cs(phase2Threshold·currentPhase·UpdatePhase·OnPhaseChanged·GetTacticalPosition); Archer Elite Data/Pattern/Phase 2 에셋; DesignerInspectorLabels.cs:225-227 | 580 | A-117·A-061: Archer Elite Data(guid 8779a9d8…)를 참조하는 파일은 자기 .meta뿐이다. Minion Registry.asset의 eliteMinionData에는 차저 1개만 있다(커밋 910edc3a1). BossAIPatternSO의 해당 멤버를 쓰는 곳은 Archer뿐이다. 보관 규칙에 따라 Legacy에 .txt로 옮긴다. |
| MonsterDeathHandler의 좌표 추적 계측과 고장 난 오브젝트 풀링 분기 | Assets/Scripts/Entities/Enemy/MonsterDeathHandler.cs; CharacterHealth.cs:336; DualSplitAIPatternSO.cs:125 | 120 | A-118·A-074·A-076·A-109: 이미 해결된 버그를 추적하던 계측이다. useObjectPooling을 켜면 _isDead와 _hasFinished가 초기화되지 않아 재사용된 적이 죽은 상태로 나온다. 현재 켠 프리팹은 없다. |
| MinionSkillCaster의 미사용 모드(damageState 태그 모드, effectState 오버레이, AnimPhase 이동, AttachVisual/PlayStateFitted)와 MinionAnimSet 필드 3~4개 | Assets/Scripts/Entities/Minion/MinionSkillCaster.cs; MinionAnimSet | 130 | A-151: 소환수 데이터 14개 중 어느 것도 이 모드를 쓰지 않고, AttachVisual 호출은 0회다. 필드는 [WorkshopReadOnly]라 제작실 표시만 확인하면 된다. |
| ArcMovement 컴포넌트 전체(차지 투척 잔재) | Assets/Scripts/Combat/ArcMovement.cs; Player Melee.prefab의 컴포넌트 | 132 | A-084: 차지 투척은 은퇴한 기능이다. 그런데 플레이어 프리팹에 붙어 매 프레임 Update가 돌고, SendMessage에는 수신자가 없다. |
| 보물(Treasure) 시스템 | TreasureSO, GrowthItemSO(abstract), TreasureEffectType, InventoryManager.AddTreasure/GetTreasureBonus/TreasureStacks, CharacterStat.GetTreasureBonus 항, RewardManager의 Treasure 분기, Minion Stat Treasure.asset | 100 | A-071: 얻을 경로가 없다. 다만 아군 ATK/MAXHP getter는 매번 이를 조회한다. -Suite Save 호환을 위해 옛 세이브의 treasures 필드는 읽고 무시하도록 남긴다. |
| PlayerController의 옛 대쉬 경로(필드, StartDash/EndDash, FixedUpdate 분기, DashCooldownUI basic 모드) | Assets/Scripts/Player/PlayerController.Movement.cs(283·352·384·399 부근); DashCooldownUI | 80 | A-058·A-162: 실제 대쉬는 MeleeDodgeController가 맡는다. 옛 경로는 죽은 코드인데도 무적·레이어·쿨다운을 따로 쓰고, 대쉬 수치를 두 벌(15와 20)로 남긴다. dashMovementCurve는 옮긴 뒤에 지운다. |
| BaseEntity·AIPatternSO의 미사용 가상·추상 멤버(IsTargetInvalid, SetState, 팀 Ally 분기, 미사용 헬퍼) | Assets/Scripts/Entities/BaseEntity.cs; Assets/Scripts/SOData/Define/AIPatternSO/AIPatternSO.cs | 100 | A-081·A-069·A-102: 호출처가 0이다. IsTargetInvalid는 AIPatternSO의 판정과 무적 규칙도 다르다. |
| **퇴역(2026-12-07, 사용자 결정 1)** Charger·Ranged 패턴의 꺼진 조준선(0 피해 더미 히트박스)과 돌진 레인 | Assets/Scripts/SOData/AIPatterns/ChargerAIPatternSO.cs(170 부근) 외; 에셋의 aimLinePrefab 참조 | 90 | A-108: 데이터에서 showAimLine이 꺼져 있고, 돌진 레인은 BossAttackIndicator로 대체됐다. |
| PlayerAnimationState/IdleState/WalkState 상태 패턴 | Assets/Scripts/Player/Animation/PlayerAnimationState.cs, IdleState.cs, WalkState.cs (+PlayerController 사용부, CombatMovementCheck 리플렉션) | 56 | A-064·A-163: 세 파일은 합쳐서 56줄이고, 하는 일은 문자열 두 개를 재생하는 것뿐이다. `bool? _walking` 하나로 대체할 수 있다. |
| Team.Ally와 호위(escort) 분기 | Assets/Scripts/Entities/BaseEntity.cs:312 부근; 히트박스 Init 4곳의 isAlly 인자 | 40 | A-085: 옛 아군 군대의 잔재로, 런타임에는 한 번도 성립하지 않는다. BoneMasterCombatCheck가 team에 대입하므로 필드는 유지한다. |
| BoneMaster의 항상 0인 부위 파괴 보너스(필드 3개, AttackRangeBonus/PatternCastSpeedBonus, 항등 수식) | Assets/Scripts/Entities/Enemy/BoneMasterController.cs:39 부근; BoneMaster 브레인 | 40 | A-138: 값이 항상 0이라 약 12곳의 수식이 항등이고, 로그에는 거짓 정보가 찍힌다. |
| BoneMaster 1·2페이즈의 죽은 벽 검사와 효과 없는 칸(IsTouchingWall/Swept, WallMask, wallCheckRadius, minRingTelegraphLead/RingLead) | Assets/Scripts/SOData/AIPatterns/BoneMasterAIPatternSO.cs:112; BoneMasterPhase2AIPatternSO.cs:93; 관련 DATA 키 | 40 | A-032·A-136: 호출처가 없거나 죽은 검사만 쓴다. 제작실에 노출되어 있지만 바꿔도 효과가 없다. |
| BossAIPatternSO의 미사용 API·상수·매개변수와 중복 XML 문서 | Assets/Scripts/SOData/Define/AIPatternSO/BossAIPatternSO.cs:191 부근(StateLastHitEventTime, Pattern*Label, excludeRadius 매개변수) | 45 | A-119: 호출처가 없다. |
| CharacterStatus의 속도 버프 시스템, 빈 보호막 폭발 훅, 궁수 기믹 플래그(LastAttackMissed) | Assets/Scripts/Entities/CharacterStatus.cs:16·215 부근 | 30 | A-080·A-143: _activeSpeedBuffs를 채우는 곳이 없다. 그런데도 모든 개체의 Update가 매 프레임 루프를 돈다. |
| BaseHitBox의 우클릭 카운터·가드 잔재(공개 멤버 5개, PlayGuard와 "Guard" 펄스, DamageInfo.isRanged) | Assets/Scripts/Combat/BaseHitBox.cs:180-206; VisualSquashStretch; DamageInfo(생성자 인자 3곳) | 30 | A-083: 우클릭 패링·가드는 은퇴했다(우클릭은 이제 소환수 스킬). 읽는 곳이 없다. |
| BaseEntity.ExecuteLegacyDamage(텔레그래프가 없을 때의 즉발 피해 폴백) | Assets/Scripts/Entities/BaseEntity.cs:548 부근 | 30 | A-068: 실제로는 보스 프리팹 1개만을 위해 남아 있다. 지우기 전에 BoneMasterCombatCheck(-Suite Combat)로 본마스터가 이 경로를 타지 않는다는 것을 확인한다. |
| PlayerEquipmentVisualController의 이벤트 구독 쪽(폴링과 중복) | Assets/Scripts/Player/Animation/PlayerEquipmentVisualController.cs:41 부근 | 30 | A-159: 이벤트 구독과 매 프레임 폴링이 같은 동기화를 두 번 한다. 한쪽만 남긴다. |
| 이동 속도 보정 Dictionary+enum | Assets/Scripts/Player/PlayerController.Movement.cs:62 부근 | 25 | A-154: 실제로 쓰는 출처는 평타 하나다. float 하나로 대체한다. |
| 엘리트 차저의 죽은 분기·대입·별칭·고아 문서(8초 강제 인터럽트 포함) | Assets/Scripts/SOData/AIPatterns/EliteChargerAIPatternSO.cs:399, 1071, 1181 부근 | 32 | A-057·A-123·A-122: 인터럽트 분기에는 도달할 수 없다. 반동 속도는 바로 덮어써진다. |
| Army testMode(testMode_DisableAutoBattle)와 Army 마스크·판정 | GameManager.cs:131(프리팹 키 포함); BaseEntity.cs:227; Layers의 미사용 마스크 5개; CharacterStat:266; FloatingTextSpawner:81 | 20 | A-082: Army 레이어에는 오브젝트가 없다. 검사 세 곳의 대입도 함께 지운다. |
| CharacterVisualFeedback의 SetShieldVFX/SetCCVFX와 보호막 분기, 존재하지 않는 Resources 폴백 | Assets/Scripts/Entities/CharacterVisualFeedback.cs:413·422 부근 | 20 | A-079·A-091·A-140: 호출처가 없다. Resources/Effects/Effect_Freezing 경로도 존재하지 않는다. |
| DamageEventBus의 구독자 없는 이벤트(OnEvasionOccurred, OnBeforeHealCalculated, HealCalculationHandler) | Assets/Scripts/Combat/DamageEventBus.cs:31 부근; CharacterHealth의 발행부 | 18 | A-070: 구독자는 0인데 계속 발행된다. |
| StatModifier 클래스(옛 Gem 잔재) | Assets/Scripts/Entities/StatModifierRegistry.cs:42 부근 | 13 | A-066: 사용처가 없다. 옛 Gem 규칙 시스템은 비활성 코드다. |
| BoneMasterPhase2의 _firstTickDone 첫 틱 잠금 | Assets/Scripts/SOData/AIPatterns/BoneMasterPhase2AIPatternSO.cs:273 부근 | 12 | A-127: 결정 함수와 EndPattern 때문에 사실상 동작하지 않는다. |
| PlayerController의 IsOutOfCombat·lastCombatTime·RecordCombatAction | Assets/Scripts/Player/PlayerController.cs:39·220 부근 | 8 | A-065: 읽는 곳이 없다. |
| BaseHitBox의 ExecutionLane AmbientOutlinePulse와 선 2개 | Assets/Scripts/Combat/BaseHitBox.cs:79-84; 집행 예고선 프리팹 | 6 | A-101: Awake에서 항상 꺼지고, 카탈로그 토글도 효과가 없다. AmbientOutlinePulse.FadeDuration은 FloorProceedPortal이 쓰므로 남긴다. |
| StationaryPatternSO의 빈 override 5개 | Assets/Scripts/SOData/Define/AIPatternSO/StationaryPatternSO.cs:21-25 | 5 | A-063: 부모의 virtual 5개도 이미 본문이 비어 있다. |
| **합계** | | **약 1832** | |

## 6. 검증 스위트와 테마 대응

명령은 `pwsh -NoProfile -File Tools/Invoke-UnityVerification.ps1 -Suite <이름>`이다. 제작실 화면을 바꾸면 `-Suite Workshop`을 돌린다. 이 스위트는 DATA에 쓰므로 격리 복사본에서 배치로만 실행한다. 2026-11-27에 정한 검증 주기에 따라 단계마다 오프라인 컴파일과 빠른 스위트 하나를 돌리고, Windows 빌드가 필요한 무거운 스위트(RenderBudget 등)는 단계 묶음마다 한 번 돌린다.

| 스위트·도구 | 관련 테마 |
|---|---|
| -Suite Combat | T01, T02, T03, T04, T05, T06, T07, T08, T09, T10, T11, T12, T13, T14, T15, T16, T17, T19, T20, T21, T22, T23, T25, T27, T28 |
| -Suite CombatPolish | T01, T05, T07, T08, T13, T14, T15, T16, T18, T20, T23, T24, T25, T26 |
| -Suite Presentation | T02, T03, T09, T10 |
| -Suite UIResolution | T03 |
| Tools > Loading > Run Scene Transition Check | T03, T09 |
| -Suite Workshop | T04, T05, T06, T08, T09, T10, T13, T14, T17, T18, T19, T21, T22, T28 |
| -Suite ProjectContent | T04, T14, T17, T18, T21, T22, T28 |
| -Suite RenderBudget | T05, T26 |
| 오프라인 컴파일(dotnet build) | T05, T22, T23, T25, T27, T28 |
| -Suite Typography | T06, T07, T23 |
| -Suite Save | T07, T23, T27 |
| -Suite ArtDirection | T08, T24 |
| -Suite Dungeon | T11, T12 |
| -Suite World | T11 |
| -Suite Performance | T12, T26 |
| Tools > 제작실 > 자동 점검 | T21 |
| -Suite Baseline | T27, T28 |

## 7. 합친 항목 대응표

| 대표 | 함께 보고됨 | 테마 |
|---|---|---|
| A-001 | A-005, A-009 | T01 |
| A-003 | A-006 | T02 |
| A-004 | A-007 | T01 |
| A-010 | A-158 | T06 |
| A-015 | A-205 | T16 |
| A-016 | A-018, A-025, A-206 | T05 |
| A-017 | A-176, A-181 | T01 |
| A-020 | A-047, A-120, A-195 | T12 |
| A-024 | A-089, A-166 | T17 |
| A-026 | A-019, A-031 | T16 |
| A-029 | A-114, A-116 | T19 |
| A-032 | A-136 | T21 |
| A-034 | A-142 | T13 |
| A-038 | A-062 | T10 |
| A-041 | A-167, A-209, A-216 | T09 |
| A-043 | A-215 | T14 |
| A-045 | A-052 | T11 |
| A-046 | A-049 | T12 |
| A-048 | A-203, A-207 | T03 |
| A-056 | A-208 | T03 |
| A-058 | A-162 | T09 |
| A-060 | A-155 | T14 |
| A-064 | A-163 | T10 |
| A-067 | A-146 | T23 |
| A-072 | A-086, A-107 | T25 |
| A-075 | A-096, A-115 | T25 |
| A-077 | A-099 | T22 |
| A-078 | A-141 | T24 |
| A-080 | A-143 | T27 |
| A-081 | A-069, A-102 | T28 |
| A-090 | A-104, A-200 | T26 |
| A-091 | A-140, A-196 | T24 |
| A-095 | A-193 | T26 |
| A-097 | A-149 | T14 |
| A-098 | A-204 | T13 |
| A-100 | A-144 | T13 |
| A-103 | A-112 | T21 |
| A-106 | A-147, A-197 | T28 |
| A-110 | A-137, A-214 | T01 |
| A-111 | A-124 | T19 |
| A-117 | A-061 | T28 |
| A-118 | A-074, A-076, A-109 | T28 |
| A-121 | A-191 | T20 |
| A-123 | A-122 | T19 |
| A-125 | A-183 | T19 |
| A-128 | A-189 | T16 |
| A-131 | A-188 | T16 |
| A-139 | A-218 | T14 |
| A-152 | A-202 | T23 |
| A-164 | A-157, A-161 | T08 |
| A-175 | A-180 | T07 |
| A-192 | A-217 | T01 |
| A-211 | A-184 | T20 |

