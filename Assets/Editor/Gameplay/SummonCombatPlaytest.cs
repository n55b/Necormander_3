using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

/// <summary>소환수 전투 개편 프로토타입 Play Mode 점검. 결과는 콘솔의 [SummonPlaytest] 줄에 남는다.</summary>
[InitializeOnLoad]
public static class SummonCombatPlaytest
{
    private const string Key = "SummonCombatPlaytest.Pending";
    private const string ResultPath = "Logs/SummonPlaytest.txt";
    private static readonly Stack<IEnumerator> routines = new();
    private static double _waitUntil;
    private static int _pass, _fail;
    private static InputSettings previousInput, testInput;
    private static Keyboard testKeyboard;
    private static Mouse testMouse;
    private static readonly List<string> _errors = new List<string>();

    static SummonCombatPlaytest()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Key, false)) Begin();
        };
    }

    [MenuItem("Tools/Necromander/Run Summon Combat Playtest")]
    public static void Run()
    {
        SessionState.SetBool(Key, true);
        if (EditorApplication.isPlaying) { Begin(); return; }
        EditorApplication.isPlaying = true;
        // 컴파일 오류로 진입이 거절되면 대기 표시가 남아 다음 평범한 Play에서 시험이 시작된다(D2-073).
        WorkshopBuild.ForgetIfPlayRefused(() => SessionState.EraseBool(Key));
    }

    public static void RunIsolated()
    {
        if (!Application.isBatchMode || PlayerSettings.companyName != "NecromanderVerification")
            throw new InvalidOperationException("Use an isolated verification project.");
        UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Scenes/VillageScene.unity");
        Run();
    }

    private static void Begin()
    {
        SessionState.EraseBool(Key);
        _pass = _fail = 0;
        System.IO.File.WriteAllText(ResultPath, "");
        _errors.Clear();
        Application.logMessageReceived += OnLog;
        routines.Clear();
        routines.Push(Script());
        _direct = false;
        _waitUntil = 0;
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
    }

    // 검사가 일부러 던진 예외의 문구. 이 문구가 든 오류 줄은 콘솔오류로 세지 않는다.
    private static string _expectLog;

    private static void OnLog(string message, string stack, LogType type)
    {
        if (_expectLog != null && message.Contains(_expectLog)) return;
        if (type == LogType.Error || type == LogType.Exception) _errors.Add(message);
    }

    private static void Tick()
    {
        if (!EditorApplication.isPlaying) { Finish("플레이 모드가 중간에 끝남"); return; }
        if (EditorApplication.timeSinceStartup < _waitUntil) return;
        try
        {
            while (routines.Count > 0)
            {
                var routine = routines.Peek();
                if (!routine.MoveNext())
                {
                    (routines.Pop() as IDisposable)?.Dispose();
                    continue;
                }
                if (routine.Current is IEnumerator nested)
                {
                    routines.Push(nested);
                    continue;
                }
                _waitUntil = EditorApplication.timeSinceStartup + (routine.Current is float seconds ? seconds : 0);
                return;
            }
            Finish(null);
        }
        catch (Exception e) { Out($"중단: {e}"); Finish("예외로 중단"); }
    }

    private static void Finish(string reason)
    {
        EditorApplication.update -= Tick;
        Application.logMessageReceived -= OnLog;
        foreach (var enemy in suspendedEnemies) if (enemy != null) enemy.SetActive(true);
        suspendedEnemies.Clear();
        if (testKeyboard != null) InputSystem.RemoveDevice(testKeyboard);
        if (testMouse != null) InputSystem.RemoveDevice(testMouse);
        if (previousInput != null) InputSystem.settings = previousInput;
        if (testInput != null) UnityEngine.Object.Destroy(testInput);
        testKeyboard = null; testMouse = null; previousInput = testInput = null;
        Out($"종료 PASS={_pass} FAIL={_fail} 콘솔오류={_errors.Count} {reason}\n" + string.Join("\n", _errors.Distinct().Take(12)));
        if (Application.isBatchMode) EditorApplication.Exit(reason == null && !_direct && _fail == 0 && _errors.Count == 0 ? 0 : 1);
    }

    private static void Check(bool ok, string label)
    {
        if (ok) _pass++; else _fail++;
        Out($"{(ok ? "PASS" : "FAIL")} {label}");
    }

    private static void Out(string line)
    {
        Debug.Log("[SummonPlaytest] " + line);
        System.IO.File.AppendAllText(ResultPath, line + "\n");
    }

    private static MainMinionDataSO Form(string name) =>
        AssetDatabase.LoadAssetAtPath<MainMinionDataSO>($"Assets/SOData/Minion/Main/{name} Minion.asset");

    private static void Press(Key key)
    {
        InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(key));
        InputSystem.Update();
    }
    private static void ReleaseKeys()
    {
        InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState());
        InputSystem.Update();
    }
    private static void Mouse_(int button) // 0=없음 1=좌 2=우
    {
        var state = new MouseState { position = Mouse.current.position.ReadValue() };
        if (button == 1) state = state.WithButton(MouseButton.Left);
        if (button == 2) state = state.WithButton(MouseButton.Right);
        InputSystem.QueueStateEvent(Mouse.current, state);
        InputSystem.Update();
    }

    // 에디터가 포커스를 잃으면 가상 입력이 PlayerInput 에 닿지 않는다. 그때는 입력 처리 함수를 직접 부른다(입력 경로는 미확인으로 남는다).
    private static readonly List<GameObject> suspendedEnemies = new();
    private static bool _direct;
    private static PlayerController P => GameManager.Instance.PLAYERCONTROLLER;
    private static IEnumerator TapSpace()
    {
        if (_direct) { if (!PlayerController.IsGameplayPaused) P.GetComponent<PlayerSkillController>().TrySwapSummon(); yield return 0.1f; yield break; }
        Press(UnityEngine.InputSystem.Key.Space); yield return 0.05f; ReleaseKeys(); yield return 0.05f;
    }
    private static IEnumerator TapRight()
    {
        if (_direct) { P.GetComponent<PlayerSkillController>().ExecuteMinionSkill(P.transform); yield return 0.1f; yield break; }
        Mouse_(2); yield return 0.05f; Mouse_(0); yield return 0.05f;
    }
    private static IEnumerator TapLeft()
    {
        if (_direct) { P.GetComponent<MeleeCombatController>().ExecuteMeleeAttack(); yield return 0.1f; yield break; }
        Mouse_(1); yield return 0.05f; Mouse_(0); yield return 0.05f;
    }

    private static int Casters(string summonName = null) => UnityEngine.Object.FindObjectsByType<MinionSkillCaster>(FindObjectsSortMode.None)
        .Count(c => summonName == null || (c.Data != null && c.Data.minionName == summonName));

    private static void ClearSlots(InventoryManager inv)
    {
        inv.EquipMinion(0, null); inv.EquipMinion(1, null);
    }

    private static IEnumerator Script()
    {
        double deadline = EditorApplication.timeSinceStartup + 90;
        while (GameManager.Instance == null || GameManager.Instance.PLAYERCONTROLLER == null || InventoryManager.Instance == null)
        {
            if (EditorApplication.timeSinceStartup > deadline) { Check(false, "플레이어 생성 대기 시간 초과"); yield break; }
            yield return 0.2f;
        }
        yield return 1f;
        var player = GameManager.Instance.PLAYERCONTROLLER;
        var inv = InventoryManager.Instance;
        var skills = player.GetComponent<PlayerSkillController>();
        var melee = player.GetComponent<MeleeCombatController>();
        var dodge = player.GetComponent<MeleeDodgeController>();
        var input = player.GetComponent<PlayerInput>();
        if (Application.isBatchMode)
        {
            previousInput = InputSystem.settings;
            testInput = UnityEngine.Object.Instantiate(previousInput);
            testInput.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            testInput.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            testInput.updateMode = InputSettings.UpdateMode.ProcessEventsManually;
            InputSystem.settings = testInput;
            testKeyboard = InputSystem.AddDevice<Keyboard>(); testMouse = InputSystem.AddDevice<Mouse>();
            if (input.user.valid)
            {
                UnityEngine.InputSystem.Users.InputUser.PerformPairingWithDevice(testKeyboard,input.user);
                UnityEngine.InputSystem.Users.InputUser.PerformPairingWithDevice(testMouse,input.user);
            }
        }
        player.SetInputBlocked(false);
        HitStopManager.ResetForScene();
        ClearSlots(inv);

        // ── 정적 구성 ──
        var swapAction = input.actions.FindAction("Player/MinionSwap");
        var skillAction = input.actions.FindAction("Player/MinionSkill");
        Check(swapAction != null && swapAction.bindings.Any(b => b.path == "<Keyboard>/space"), "입력: Space=MinionSwap");
        Check(skillAction != null && skillAction.bindings.Any(b => b.path == "<Mouse>/rightButton"), "입력: 우클릭=MinionSkill");
        Check(input.actions.FindAction("Player/Parry") == null, "입력: Parry 액션 제거");
        Check(typeof(PlayerController).Assembly.GetType("PlayerParryController") == null, "가드 컨트롤러 클래스 제거");
        Check(player.GetComponents<MonoBehaviour>().All(m => m != null), "플레이어에 누락 스크립트 없음");
        var hud = UnityEngine.Object.FindAnyObjectByType<PlayerStateUI>();
        Check(hud != null && hud.GetComponentsInChildren<Transform>(true).All(t => !t.name.Contains("Guard")), "HUD 가드 오브젝트 없음");

        // 실제 입력이 PlayerInput 까지 오는지 먼저 본다. 안 오면 입력 경로 항목은 미확인이다.
        bool inputArrived = false;
        Action<InputAction.CallbackContext> probe = _ => inputArrived = true;
        swapAction.performed += probe;
        yield return TapSpace();
        swapAction.performed -= probe;
        Out($"INFO 가상 키보드 입력 도달={inputArrived}");
        _direct = !inputArrived;
        if (_direct) Out("UNVERIFIED 실제 키 입력 경로: 가상 입력 미도달 → 처리 함수를 직접 호출해 진행");

        // 적 준비
        foreach (var existing in CharacterStatus.ActiveEnemies.ToArray())
        {
            var entity = existing.GetComponentInParent<BaseEntity>();
            if (entity == null) continue;
            suspendedEnemies.Add(entity.gameObject);
            entity.gameObject.SetActive(false);
        }
        var scarecrowPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Enemy/Enemy Scarecrow.prefab");
        var enemy = UnityEngine.Object.Instantiate(scarecrowPrefab, player.transform.position + Vector3.right * 2.5f, Quaternion.identity);
        yield return 1f;
        var enemyHealth = enemy.GetComponentInChildren<CharacterHealth>();
        float damageReceived = 0;
        enemyHealth.OnDamageTaken += value => damageReceived += value;
        var aim = PixelViewport.WorldCamera.WorldToScreenPoint(enemy.transform.position);
        var viewport = PixelViewport.CalculateDisplayRect(Screen.width, Screen.height);
        InputSystem.QueueStateEvent(Mouse.current, new MouseState { position = PixelViewport.GameToScreenPoint(aim, viewport) });
        InputSystem.Update();
        Check(CharacterStatus.ActiveEnemies.Count > 0 && enemyHealth != null, $"허수아비 적 준비 (적 {CharacterStatus.ActiveEnemies.Count})");

        // ── 장착 0개 ──
        int casters = Casters();
        yield return TapSpace();
        yield return TapRight();
        yield return 0.2f;
        Check(inv.EquippedSummonCount == 0 && Casters() == casters, "0개: 우클릭·Space 무동작");

        // ── 장착 1개 ──
        var fighter = Form("Fighter"); var ice = Form("IceMage"); var doll = Form("DashDoll");
        Check(inv.EquipMinion(fighter), "빈 칸 장착");
        yield return 0.2f;
        int activeBefore = inv.ActiveSummonSlot;
        yield return TapSpace();
        Check(inv.ActiveSummonSlot == activeBefore && skills.SwapCooldownRemaining <= 0f, "1개: Space 무동작");
        yield return TapRight();
        yield return 0.2f;
        Check(skills.GetSummonCooldownRemaining(0) > 0f && Casters(fighter.minionName) > 0, "1개: 우클릭 스킬 발동");

        enemy.SetActive(false);
        yield return 2f;
        // ── 장착 2개, 중복 차단 ──
        foreach (string f in new[] { "Fighter", "Knight", "Champion", "Warrior", "Warlord" })
        {
            Check(!inv.EquipMinion(Form(f)), $"중복 차단(빈 칸): {f}");
            Check(!inv.EquipMinion(1, Form(f)), $"중복 차단(슬롯 지정): {f}");
        }
        Check(inv.EquipMinion(ice), "다른 소환수 2번째 칸 장착");
        Check(!inv.EquipMinion(doll), "칸이 차면 자동 장착 안 함");
        yield return 0.2f;
        Check(skills.GetFieldAgent(0) != null && skills.GetFieldAgent(1) != null, "슬롯별 필드 개체 생성");
        {
            var on = skills.GetFieldAgent(inv.ActiveSummonSlot); var off = skills.GetFieldAgent(1 - inv.ActiveSummonSlot);
            Check(on.IsVisualVisible && !on.IsBenched && off.IsBenched && !off.IsVisualVisible, "필드에는 장착(활성) 소환수만 표시");
        }
        foreach (var agent in new[] { skills.GetFieldAgent(0), skills.GetFieldAgent(1) })
            Check(agent.GetComponentsInChildren<Collider2D>(true).Length == 0 && agent.GetComponentInChildren<CharacterHealth>(true) == null
                  && agent.GetComponentInChildren<CharacterStatus>(true) == null && agent.gameObject.layer == Layers.Default,
                  $"피격 판정·타겟 대상 없음: {agent.Data.minionName}");
        Check(CharacterStatus.ActiveEnemies.All(e => e.GetComponentInParent<SummonFieldAgent>() == null), "소환수가 전투 대상 목록에 없음");

        enemy.SetActive(true);
        yield return null;
        // ── 스왑과 쿨타임 ──
        ClearSwap(skills);
        int prev = inv.ActiveSummonSlot;
        float cdBeforeSwap = skills.GetSummonCooldownRemaining(prev);
        var beforeSwap = UnityEngine.Object.FindObjectsByType<MinionSkillCaster>(FindObjectsSortMode.None);
        yield return TapSpace();
        Check(inv.ActiveSummonSlot == 1 - prev && inv.MainSummon == ice && skills.MainSummon == ice, "2개: Space 스왑 → 활성 변경");
        bool sawSwapCaster = false;
        float swapDeadline = Time.realtimeSinceStartup + 1f;
        while (!sawSwapCaster && Time.realtimeSinceStartup < swapDeadline)
        {
            sawSwapCaster = UnityEngine.Object.FindObjectsByType<MinionSkillCaster>(FindObjectsSortMode.None)
                .Any(c => c.Data == fighter && !beforeSwap.Contains(c));
            yield return null;
        }
        Check(sawSwapCaster && skills.GetSummonCooldownRemaining(prev) <= cdBeforeSwap, "스왑 시 스왑 전 소환수 대쉬 공격 발동, 쿨타임은 늘지 않음");
        Check(skills.GetSummonCooldownRemaining(1) <= 0f && Mathf.Approximately(skills.SwapCooldownDuration, PrefabSwapCooldown()) && skills.SwapCooldownRemaining > 0f, "새 소환수 쿨타임 유지, 스왑 쿨타임 = 플레이어 프리팹 값");
        int after = inv.ActiveSummonSlot;
        yield return TapSpace();
        Check(inv.ActiveSummonSlot == after, "스왑 쿨타임 중 재스왑 차단");
        yield return 1.1f;
        Check(skills.GetFieldAgent(prev).IsBenched && !skills.GetFieldAgent(prev).IsVisualVisible
              && skills.GetFieldAgent(after).IsVisualVisible, "스왑 전 소환수는 액팅 후 사라지고, 새 소환수만 필드에 표시");
        float fighterCd = skills.GetSummonCooldownRemaining(0);
        Check(fighterCd > 0f, $"슬롯별 쿨타임 유지 (전사 남은 {fighterCd:F1}s)");
        yield return 1f;
        Check(skills.GetSummonCooldownRemaining(0) < fighterCd - 0.5f, "비활성 슬롯 쿨타임 회복");

        // 플레이어 평타에는 소환수 공격이 섞이지 않는다.
        yield return 2f;
        enemy.SetActive(false);
        yield return 1.5f;
        int castersBeforeSwing = Casters();
        yield return TapLeft();
        yield return 0.25f;
        Check(Casters() == castersBeforeSwing, "플레이어 평타에 소환수 공격이 섞이지 않음");
        enemy.SetActive(true);
        yield return 2.5f;
        enemyHealth.Heal(enemyHealth.MaxHP);
        ((float[])VerifyKit.Field(typeof(PlayerSkillController), "_summonCooldownEnd").GetValue(skills))[1] = 0f;
        yield return TapRight();
        yield return 0.25f;
        Check(skills.GetSummonCooldownRemaining(1) > 0f && Casters(ice.minionName) > 0, "스왑 후 우클릭 = 활성 소환수");

        // ── 스킬 중 스왑/평타 캔슬 ──
        yield return 1f;
        Check(inv.ActiveSummonSlot == 1, "(전제) 얼음 마법사 활성");
        // 쿨타임을 비워 바로 시전
        ((float[])VerifyKit.Field(typeof(PlayerSkillController), "_summonCooldownEnd").GetValue(skills))[1] = 0f;
        enemyHealth.Heal(enemyHealth.MaxHP);
        float damageBefore = damageReceived;
        yield return TapRight();
        yield return 0.15f;
        Check(running0(ice), "스킬 시전 시작");
        ClearSwap(skills);
        var running = UnityEngine.Object.FindObjectsByType<MinionSkillCaster>(FindObjectsSortMode.None).FirstOrDefault(c => c.Data == ice);
        yield return TapSpace();
        Check(inv.MainSummon == fighter && running != null, "스킬 중 스왑 가능, 시전 유지");
        yield return TapLeft();
        yield return 0.1f;
        Check(melee.IsAttacking && running != null, "스킬 중 평타 입력 가능, 시전 유지");
        yield return 1.1f;
        yield return TapLeft();
        yield return 0.05f;
        bool attacking = melee.IsAttacking;
        ClearSwap(skills);
        yield return TapSpace();
        yield return 0.02f;
        Check(attacking && !player.GetComponentInChildren<BaseHitBox>(), "스왑이 플레이어 평타 판정을 캔슬");
        yield return 2f;
        Check(damageReceived > damageBefore, "시전한 스킬이 스왑 후에도 피해를 줌(자동 공격 포함 값)");

        // ── 자동 공격 ──
        int onSlot = inv.ActiveSummonSlot;
        var a0 = skills.GetFieldAgent(onSlot); var a1 = skills.GetFieldAgent(1 - onSlot); // a0 = 활성, a1 = 비활성
        ((float[])VerifyKit.Field(typeof(PlayerSkillController), "_summonCooldownEnd").GetValue(skills))[onSlot] = Time.time + 30f;
        int c0 = a0.AutoAttackCount, c1 = a1.AutoAttackCount;
        float damageBeforeAuto = damageReceived;
        yield return 4.5f;
        Check(a0.AutoAttackCount - c0 >= 1 && a1.AutoAttackCount - c1 == 0, $"활성 소환수만 자동 공격 ({a0.AutoAttackCount - c0}, {a1.AutoAttackCount - c1}회 / 4.5초)");
        Check(a0.AutoAttackCount - c0 <= Mathf.FloorToInt(4.5f / skills.AutoAttackInterval) + 1, $"자동 공격 주기 {skills.AutoAttackInterval}초 범위");
        Check(damageReceived > damageBeforeAuto || enemyHealth.IsDead, "자동 공격 피해 적용");
        if (!enemyHealth.IsDead && !a0.IsLinking)
        {
            // 덩치 큰 적은 몸 콜라이더 반지름만큼 더 띄운다(A-033). 허수아비 루트 콜라이더 반지름 1.
            float bodyRadius = enemy.GetComponent<Collider2D>().bounds.extents.x;
            var radiusField = typeof(SummonFieldAgent).GetField("_targetRadius", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            float cached = radiusField != null ? (float)radiusField.GetValue(a0) : -1f;
            float standOff = Vector2.Distance(a0.transform.position, enemy.transform.position);
            Check(a0.IsEngaged && Mathf.Abs(cached - bodyRadius) < 0.05f, $"교전 대상 몸 반지름 캐시 ({cached:F2} / 기대 {bodyRadius:F2})");
            Check(standOff >= skills.MinEnemyGap + bodyRadius - 0.2f, $"소환수가 적 몸과 겹치지 않음 (거리 {standOff:F2} / 최소 {skills.MinEnemyGap + bodyRadius - 0.2f:F2})");
        }
        // 자동 공격 1회의 모든 타격은 동작 번호 하나를 나눈다 → 반응형 상태이상은 휘두름당 REACTIVE_STACKS_PER_ACTION 만 쌓인다(X17-1).
        // 데이터의 자동 공격에는 지금 상태이상이 없어 에셋 값을 잠시 출혈·2타로 바꾸고 finally 에서 되돌린다.
        {
            var autoData = a0.Data;
            var savedStatus = autoData.finisher.onHitStatus; int savedHits = autoData.finisher.hitCount;
            var enemyStatus = enemy.GetComponentInChildren<CharacterStatus>();
            var ids = new List<long>();
            int startCount = a0.AutoAttackCount;
            // 바꾸기 전에 시전한 휘두름(상태이상 없음)은 세지 않는다: 카운터는 시전 직전에 오른다.
            Action<CharacterHealth, CharacterStat, DamageInfo, bool> onHit = (target, attackerStat, info, crit) =>
            {
                if (target == enemyHealth && info.category == DamageCategory.BasicAttack && info.minionSource != null && a0.AutoAttackCount > startCount)
                    ids.Add(info.statusActionId);
            };
            DamageEventBus.OnAttackHitResolved += onHit;
            try
            {
                autoData.finisher.onHitStatus = StatusType.Bleed; autoData.finisher.hitCount = 2;
                enemyHealth.Heal(enemyHealth.MaxHP);
                enemyStatus.ClearStatusEffects();
                float hitDeadline = Time.realtimeSinceStartup + 5f;
                while (ids.Count == 0 && Time.realtimeSinceStartup < hitDeadline) yield return null;
                yield return 0.6f; // 같은 휘두름의 나머지 타격(다음 휘두름은 주기 2초 뒤)
                DamageEventBus.OnAttackHitResolved -= onHit;
                int stacks = enemyStatus.GetStacks(StatusType.Bleed);
                Check(ids.Count > 0 && ids.All(id => id != 0 && id == ids[0]) && stacks == StatusRules.REACTIVE_STACKS_PER_ACTION,
                    $"자동 공격 1회 = 반응형 동작 1회 (타격 {ids.Count}, 동작 번호 {string.Join(",", ids.Distinct())}, 출혈 {stacks}스택 / 기대 {StatusRules.REACTIVE_STACKS_PER_ACTION})");
            }
            finally
            {
                DamageEventBus.OnAttackHitResolved -= onHit;
                autoData.finisher.onHitStatus = savedStatus; autoData.finisher.hitCount = savedHits;
                if (enemyStatus != null) enemyStatus.ClearStatusEffects();
            }
        }
        // 전투가 아니면 플레이어 곁으로 따라온다.
        enemy.SetActive(false);
        yield return 0.5f;
        Check(!a0.IsEngaged, "적이 없으면 교전 해제");
        float idleDeadline = Time.realtimeSinceStartup + 4f;
        while (a0.IsLinking && Time.realtimeSinceStartup < idleDeadline) yield return null;
        var followOrigin = player.transform.position;
        float offset = skills.CatchUpDistance + 1.5f;
        Vector3 away = player.transform.position.x >= a0.transform.position.x ? Vector3.right : Vector3.left;
        player.transform.position += away * offset;
        float sprintDeadline = Time.realtimeSinceStartup + .5f;
        while (!a0.IsCatchingUp && Time.realtimeSinceStartup < sprintDeadline) yield return null;
        Check(a0.IsCatchingUp, "거리가 벌어지면 활성 소환수가 질주");
        yield return 2.4f;
        Check(!a0.IsCatchingUp, "플레이어 근처에서 질주 해제");
        float followGap = Vector2.Distance(a0.transform.position, player.transform.position);
        Check(followGap <= skills.FollowDistance + 1f, $"전투가 아니면 플레이어를 따라옴 (거리 {followGap:F2})");
        Vector2 restPos = a0.transform.position;
        yield return 1.5f;
        Check(Vector2.Distance(restPos, a0.transform.position) < 0.05f, "플레이어가 멈추면 소환수도 멈춤");
        // A room-length owner warp relocates AI immediately. Only the fading departure stays behind.
        var oldPetPosition = a0.transform.position;
        player.transform.position += Vector3.right * (skills.FollowTeleportDistance + 4f);
        yield return null;
        yield return null;
        var ghost = UnityEngine.Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None)
            .FirstOrDefault(r => r.name == "Summon departure" && r.enabled &&
                Vector2.Distance(oldPetPosition, r.transform.position) < 1.5f);
        Check(ghost != null && Vector2.Distance(a0.transform.position, player.transform.position) < 2f,
            "방 거리 순간이동 시 본체는 도착하고 이전 자리에는 잔상만 남음");
        yield return .25f;
        Check(ghost != null && !ghost.enabled, "소환수 귀환 잔상 자동 정리");
        player.transform.position = followOrigin;
        enemy.SetActive(true);
        yield return 0.3f;

        // ── 연계 ──
        yield return 2f;
        var active = skills.GetFieldAgent(inv.ActiveSummonSlot);
        a0.transform.position = player.transform.position + Vector3.up * 1.9f; a1.transform.position = player.transform.position + Vector3.down * 1.9f;
        ((float[])VerifyKit.Field(typeof(PlayerSkillController), "_summonCooldownEnd").GetValue(skills))[inv.ActiveSummonSlot] = 0f;
        yield return TapRight();
        Check(active.IsLinking, "우클릭 시 활성 소환수 연계 시작");
        enemy.SetActive(false);
        float returnDeadline = Time.realtimeSinceStartup + 6f;
        while (active.IsLinking && Time.realtimeSinceStartup < returnDeadline) yield return null;
        Check(!active.IsLinking && active.IsVisualVisible, "연계 종료 후 일반 AI 복귀");

        // ── 대쉬 동일 ──
        enemy.SetActive(false);
        yield return 2f;
        var durations = new List<string>();
        foreach (string name in new[] { "Fighter", "Knight", "Champion", "Warrior", "Warlord", "DashDoll", "IceMage" })
        {
            ClearSlots(inv);
            inv.EquipMinion(0, Form(name));
            yield return 0.3f;
            var dashAgent = skills.GetFieldAgent(0);
            var dashMinion = Form(name);
            // 1마리만 장착해도 필드에 현현한 소환수의 대쉬 공격(판정 또는 연출)이 LShift 대쉬에 붙는다.
            bool expectDashAttack = dashMinion.dashModifier != null
                && (dodge.CanDealPlayerDashAttack(dashMinion) || (dashMinion.dashAnim != null && dashMinion.dashAnim.HasVisual));
            dodge.RefillCharges();
            yield return 0.3f;
            int castersBefore = Casters(dashMinion.minionName);
            // 앞 대쉬가 물리 틱 없이 남아 있으면 정리하고 시작한다(아래 LShift 점검과 같은 처리).
            if (dodge.IsDashing) VerifyKit.Method(typeof(MeleeDodgeController), "EndDash").Invoke(dodge, null);
            bool dashed = dodge.TryDash(Vector2.right, player.transform.localScale.x);
            float travel = (float)VerifyKit.Field(typeof(MeleeDodgeController), "_dashTravelDuration").GetValue(dodge);
            bool invincible = player.Stat.Health.Invincible;
            yield return 0.02f;
            int castersAfter = Casters(dashMinion.minionName);
            Check(dashed && invincible && !dashAgent.IsLinking && dodge.GetPlayerDashAttackMinion() == dashMinion
                  && castersAfter == castersBefore + (expectDashAttack ? 1 : 0)
                  && (!expectDashAttack || dodge.LastDashAttackMinion == dashMinion),
                $"대쉬(1마리): {name} 무적 유지, 현현 소환수 대쉬 공격 {(expectDashAttack ? "발동" : "없음(설정 없음)")}, 연계 없음 (dashed={dashed}, 무적={invincible}, 시전자 {castersBefore}->{castersAfter}, last={dodge.LastDashAttackMinion?.minionName}, 연계={dashAgent.IsLinking})");
            durations.Add(travel.ToString("F4"));
            yield return 0.5f;
            player.transform.position += Vector3.left * (travel * 15f);
            yield return 0.1f;
        }
        Check(durations.Distinct().Count() == 1, $"모든 소환수 대쉬 이동 시간 동일 ({string.Join(",", durations)})");

        // ── 현현(필드에 나온) 소환수 효과 → 플레이어 평타 ──
        {
            ClearSlots(inv);
            inv.EquipMinion(0, fighter); inv.EquipMinion(1, ice);
            yield return 0.3f;
            var onField = inv.MainSummon; var benched = skills.StandbySummon;
            var fSaved = onField.standbyInfusions; var bSaved = benched.standbyInfusions;
            var apply = VerifyKit.Method(typeof(MeleeCombatController), "ApplyStandbyInfusion");
            List<StatusType> Roll(int swing)
            {
                object[] a = { new DamageInfo(10f), swing };
                apply.Invoke(melee, a);
                return new List<StatusType>(melee.LastInfusionStatuses);
            }
            MinionStandbyInfusion E(StatusType s, float c, bool finalOnly = false) => new MinionStandbyInfusion
                { status = s, chance = c, swings = finalOnly ? MinionStandbyInfusion.SwingFilter.FinalSwingOnly : MinionStandbyInfusion.SwingFilter.AllSwings };
            try
            {
                onField.standbyInfusions = new() { E(StatusType.Freeze, 1f) };
                benched.standbyInfusions = new() { E(StatusType.Bleed, 1f) };
                var hit = Roll(0);
                Check(hit.Count == 1 && hit[0] == StatusType.Freeze && melee.LastInfusionMinion == onField,
                    $"현현 효과: 대기 소환수가 아닌 현현 소환수({onField.minionName}) 효과가 평타에 묻음 ({string.Join(",", hit)})");
                onField.standbyInfusions = new() { E(StatusType.Freeze, 1f, finalOnly: true) };
                Check(Roll(0).Count == 0 && Roll(2).Contains(StatusType.Freeze), "현현 효과: '3타만' 설정이 1타에는 안 붙고 3타에 붙음");
                // 효과마다 다른 확률: 100% 와 0% 를 같이 둔다 → 100% 효과만 붙는다.
                onField.standbyInfusions = new() { E(StatusType.Freeze, 0f), E(StatusType.Vulnerable, 1f) };
                var mixed = Roll(0);
                Check(mixed.Count == 1 && mixed[0] == StatusType.Vulnerable, $"현현 효과: 효과마다 확률을 따로 추첨 (0% 빙결·100% 취약 → {string.Join(",", mixed)})");
                onField.standbyInfusions = new() { E(StatusType.Freeze, 1f), E(StatusType.Vulnerable, 1f) };
                var both = Roll(0);
                Check(both.Count == 2 && both.Contains(StatusType.Freeze) && both.Contains(StatusType.Vulnerable), "현현 효과: 여러 효과가 동시에 붙을 수 있음");
                // 50% 는 대략 절반만 붙는다(400회 추첨).
                onField.standbyInfusions = new() { E(StatusType.Freeze, 0.5f) };
                int procs = 0;
                for (int i = 0; i < 400; i++) if (Roll(0).Count > 0) procs++;
                Check(procs > 140 && procs < 260, $"현현 효과: 50% 확률 (400회 중 {procs}회)");
                onField.standbyInfusions = new() { E(StatusType.Freeze, 1f) };
                melee.StandbyInfusionEnabled = false;
                Check(Roll(2).Count == 0, "현현 효과: 꺼짐 설정이면 안 붙음");
                melee.StandbyInfusionEnabled = true;
                inv.SetActiveSummonSlot(1 - inv.ActiveSummonSlot);
                var swappedHit = Roll(0);
                Check(swappedHit.Count == 1 && swappedHit[0] == StatusType.Bleed && melee.LastInfusionMinion == benched,
                    $"현현 효과: 스왑하면 새로 현현한 소환수({benched.minionName}) 효과로 바뀜 ({string.Join(",", swappedHit)})");
                inv.EquipMinion(0, null); inv.EquipMinion(1, null); inv.EquipMinion(0, fighter);
                fighter.standbyInfusions = new() { E(StatusType.Vulnerable, 1f) };
                var single = Roll(0);
                Check(inv.EquippedSummonCount == 1 && single.Count == 1 && single[0] == StatusType.Vulnerable && melee.LastInfusionMinion == fighter,
                    $"현현 효과: 소환수 1마리만 장착해도 현현 소환수 효과가 붙음 ({string.Join(",", single)})");
            }
            finally
            {
                onField.standbyInfusions = fSaved; benched.standbyInfusions = bSaved;
                melee.StandbyInfusionEnabled = true;
            }
            yield return 0.2f;
        }

        // ── 범위 안에 적이 없으면 공격 없이 제자리 교대 ──
        {
            ClearSlots(inv);
            inv.EquipMinion(0, fighter); inv.EquipMinion(1, ice);
            yield return 0.4f;
            int from = inv.ActiveSummonSlot;
            var outAgent = skills.GetFieldAgent(from); var inAgent = skills.GetFieldAgent(1 - from);
            outAgent.transform.position = player.transform.position + Vector3.up * 1.2f + Vector3.right * 1.2f; // 동행 거리 안이라 나타난 뒤 바로 따라가지 않는다
            // 실제 소환수는 NavMesh 위에만 있다. 테스트 자리도 NavMesh 위로 맞춘다.
            if (UnityEngine.AI.NavMesh.SamplePosition(outAgent.transform.position, out var navHit, 2f, UnityEngine.AI.NavMesh.AllAreas))
                outAgent.transform.position = navHit.position;
            Vector2 oldPos = outAgent.transform.position;
            int outCasters = Casters(outAgent.Data.minionName);
            ClearSwap(skills);
            Check(!skills.HasEnemyInSwapRange(), "(전제) 스왑 범위 안에 적 없음");
            bool swapped = skills.TrySwapSummon();
            // 에디터가 포커스를 잃으면 게임 프레임이 거의 안 돈다. 두 소환수의 한 프레임을 직접 돌려 교대 결과만 확인한다.
            var tick = VerifyKit.Method(typeof(SummonFieldAgent), "Update");
            tick.Invoke(outAgent, null); tick.Invoke(inAgent, null);
            yield return 0.05f;
            float gap = Vector2.Distance(inAgent.transform.position, oldPos);
            Check(swapped && inv.ActiveSummonSlot == 1 - from && Casters(outAgent.Data.minionName) == outCasters && !outAgent.IsLinking,
                "적 없음: 스왑 공격 없이 교대");
            Check(gap < 0.6f && outAgent.IsBenched && inAgent.IsVisualVisible, $"적 없음: 새 소환수가 스왑 전 소환수 자리에 나타남 (거리 {gap:F2}, 이전 {oldPos}, 새 {(Vector2)inAgent.transform.position}, 플레이어 {(Vector2)player.transform.position})");
        }

        // ── 대쉬 공격 = 현현(필드에 있는) 소환수. TryDash를 직접 불러 소환수 선택만 본다(LShift 입력 경로는 아래 평타 캔슬이 본다) ──
        {
            var prefabDodge = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Player Melee.prefab").GetComponent<MeleeDodgeController>();
            Check(prefabDodge != null && prefabDodge.DashAttackSource == MeleeDodgeController.PlayerDashAttackSource.ActiveSummon
                  && dodge.DashAttackSource == MeleeDodgeController.PlayerDashAttackSource.ActiveSummon,
                $"대쉬 공격 기본값 = 현현 소환수 (프리팹 {prefabDodge?.DashAttackSource}, 플레이 중 {dodge.DashAttackSource})");
            var prevSource = dodge.DashAttackSource;
            dodge.DashAttackSource = MeleeDodgeController.PlayerDashAttackSource.ActiveSummon;
            ClearSlots(inv);
            inv.EquipMinion(0, fighter); inv.EquipMinion(1, ice);
            yield return 0.3f;
            for (int round = 0; round < 2; round++)
            {
                var fieldMinion = inv.MainSummon;
                var benched = inv.GetSummonAt(1 - inv.ActiveSummonSlot) as MainMinionDataSO;
                Check(fieldMinion != null && benched != null && benched != fieldMinion && dodge.GetPlayerDashAttackMinion() == fieldMinion,
                    $"대쉬(직접 호출) 공격 대상 = 현현 소환수 ({fieldMinion?.minionName}, 대기 {benched?.minionName})");
                // 앞 대쉬가 물리 틱 없이 남아 있으면(일시정지 등) 정리하고 시작한다.
                if (dodge.IsDashing) VerifyKit.Method(typeof(MeleeDodgeController), "EndDash").Invoke(dodge, null);
                Out($"INFO timeScale={Time.timeScale} 일시정지={PlayerController.IsGameplayPaused}");
                int fieldBefore = Casters(fieldMinion.minionName), benchBefore = Casters(benched.minionName);
                dodge.RefillCharges();
                bool dashed = dodge.TryDash(Vector2.right, player.transform.localScale.x);
                float travel = (float)VerifyKit.Field(typeof(MeleeDodgeController), "_dashTravelDuration").GetValue(dodge);
                yield return 0.02f;
                Check(dashed && Casters(fieldMinion.minionName) > fieldBefore && Casters(benched.minionName) == benchBefore
                      && dodge.LastDashAttackMinion == fieldMinion, $"대쉬: 현현 소환수({fieldMinion.minionName}) 대쉬 공격만 발동 (dashed={dashed}, 현현 {fieldBefore}->{Casters(fieldMinion.minionName)}, 대기 {benchBefore}->{Casters(benched.minionName)}, last={dodge.LastDashAttackMinion?.minionName})");
                Check(durations.Count > 0 && travel.ToString("F4") == durations[0], $"대쉬 공격이 붙어도 대쉬 거리 동일 ({travel:F4})");
                yield return 0.6f;
                player.transform.position += Vector3.left * (travel * 15f);
                inv.SetActiveSummonSlot(1 - inv.ActiveSummonSlot); // 스왑하면 대쉬 공격 소환수도 바뀐다
                yield return 0.3f;
            }
            dodge.DashAttackSource = prevSource;
        }

        enemy.SetActive(true);
        // ── 평타 중 대쉬 캔슬 ──
        yield return TapLeft();
        dodge.RefillCharges();
        if (_direct) { if (melee.IsAttacking) dodge.TryDash(Vector2.right, player.transform.localScale.x); }
        else Press(UnityEngine.InputSystem.Key.LeftShift);
        yield return 0.03f;
        Check(dodge.IsDashing && !melee.IsInvokingAttackLock(), _direct ? "대쉬(직접 호출)가 평타 캔슬" : "LShift 대쉬가 평타 캔슬");
        ReleaseKeys();
        yield return 0.5f;

        // ── 교체 UI 슬롯 선택 ──
        ClearSlots(inv);
        inv.EquipMinion(0, fighter); inv.EquipMinion(1, ice);
        var picker = MainMinionSelectionUI.Instance;
        if (picker == null) Check(false, "교체 UI 인스턴스 없음 — 미확인");
        else
        {
            Check(picker.ShowPending(doll), "교체 UI 열림");
            yield return 0.1f;
            int target = picker.TargetSlot;
            picker.ToggleTargetSlot();
            Check(picker.TargetSlot == 1 - target, "교체 슬롯 변경");
            int replaced = picker.TargetSlot;
            var keep = inv.GetSummonAt(1 - replaced);
            picker.Select(MainMinionSelectionAction.ActionKind.Replace);
            Check(inv.GetSummonAt(replaced) == doll && inv.GetSummonAt(1 - replaced) == keep, "고른 슬롯만 교체");
            yield return 0.1f;
            Check(picker.ShowPending(Form("Knight")), "같은 계열 후보 UI");
            bool hasFighter = inv.HasSameFamilyEquipped(fighter);
            if (hasFighter)
            {
                var before = inv.GetSummonAt(picker.TargetSlot);
                picker.Select(MainMinionSelectionAction.ActionKind.Replace);
                Check(inv.GetSummonAt(picker.TargetSlot) == before, "같은 계열은 교체 UI 로도 차단");
            }
            picker.Hide();
        }

        // 정보창(C)이 열린 채 교대하면 제목 칸과 대기 칸이 바로 새 활성·대기 소환수로 바뀐다(X17-10).
        {
            ClearSlots(inv);
            inv.EquipMinion(0, fighter); inv.EquipMinion(1, ice);
            yield return 0.1f;
            var explain = SkillExplainUI.Instance;
            if (explain == null) Check(false, "정보창 인스턴스 없음 — 미확인");
            else
            {
                var titleField = VerifyKit.Field(typeof(SkillExplainSlotUI), "titleText");
                var header = (SkillExplainSlotUI)VerifyKit.Field(typeof(SkillExplainUI), "minionHeader").GetValue(explain);
                var standbySlot = (SkillExplainSlotUI)VerifyKit.Field(typeof(SkillExplainUI), "standbySummonSlot").GetValue(explain);
                string TitleOf(SkillExplainSlotUI slot)
                {
                    if (slot == null) return null;
                    var text = titleField.GetValue(slot) as TMPro.TMP_Text;
                    return text != null ? text.text : null;
                }
                try
                {
                    explain.SetOpen(true);
                    var oldMain = inv.MainSummon;
                    inv.SetActiveSummonSlot(1 - inv.ActiveSummonSlot);
                    yield return null;
                    var newMain = inv.MainSummon;
                    Check(explain.IsOpen && newMain != oldMain && TitleOf(header) == newMain.minionName && TitleOf(standbySlot) == oldMain.minionName,
                        $"정보창: 열린 채 교대하면 바로 갱신 (제목 {TitleOf(header)} / 기대 {newMain.minionName}, 대기 {TitleOf(standbySlot)} / 기대 {oldMain.minionName})");
                }
                finally { explain.SetOpen(false); }
            }
        }

        // ── 반응 규칙(X17): 진입 일격 대상·HUD 예고·0스택·재적중 지속·진입 지연 ──
        {
            ClearSlots(inv);
            inv.EquipMinion(0, fighter); inv.EquipMinion(1, ice);
            inv.SetActiveSummonSlot(0); // 전사 활성 → 들어올 소환수 = 얼음 마법사(반응 상태이상 빙결)
            enemy.SetActive(true);
            yield return 0.4f;
            // A = 가까운 허수아비(2유닛), B = 먼 허수아비(5유닛, 스왑 탐지 범위 6 안).
            enemy.transform.position = player.transform.position + Vector3.right * 2f;
            var other = UnityEngine.Object.Instantiate(scarecrowPrefab, player.transform.position + Vector3.left * 5f, Quaternion.identity);
            yield return 0.5f;
            var sA = enemy.GetComponentInChildren<CharacterStatus>();
            var sB = other.GetComponentInChildren<CharacterStatus>();
            var delayField = VerifyKit.Field(typeof(PlayerSkillController), "entryStrikeDelay");
            float savedDelay = (float)delayField.GetValue(skills);
            float savedMult = ice.entryStrike.damageMultiplier;
            var bursts = new List<(CharacterStatus target, StatusType type)>();
            Action<CharacterStatus, StatusType, int> onBurst = (s, t, n) => bursts.Add((s, t));
            CharacterStatus.ReactionBurst += onBurst;
            object owner = new object();
            try
            {
                Check(skills.StandbySummon == ice && ice.ReactionStatus == StatusType.Freeze, "(전제) 들어올 소환수 = 얼음 마법사(빙결)");
                enemyHealth.Heal(enemyHealth.MaxHP);

                // 재적중은 더 긴 남은 지속을 줄이지 않는다(X17-2).
                sA.ClearStatusEffects();
                sA.ApplyStatus(StatusType.Bleed, 10f); sA.ApplyStatus(StatusType.Bleed, 1f);
                sA.ApplyFixedStun(2f); sA.ApplyStatus(StatusType.Stun, 0.5f);
                yield return 1.3f;
                Check(sA.HasStatus(StatusType.Bleed) && sA.HasStatus(StatusType.Stun),
                    $"상태이상: 짧은 재적중이 긴 지속을 자르지 않음 (출혈 {sA.HasStatus(StatusType.Bleed)}, 기절 {sA.HasStatus(StatusType.Stun)})");

                // 0스택 반응형은 터지지 않고 조용히 지워진다(X17-4).
                sA.ClearStatusEffects();
                sA.ApplyStatus(StatusType.Vulnerable, 5f, stacks: 0);
                bool couldBurst = PlayerSkillController.CanBurst(sA, ice);
                bursts.Clear();
                int burst = sA.TriggerReaction(StatusType.Freeze, 10f);
                Check(!couldBurst && burst == 0 && bursts.Count == 0 && !sA.HasStatus(StatusType.Vulnerable),
                    $"반응: 0스택 취약은 터지지 않고 지워짐 (판정 {couldBurst}, 터짐 {burst}, 이벤트 {bursts.Count})");

                // 진입 일격 대상은 무적인 적을 건너뛰고, 일격이 없는 소환수면 대상이 없다(X17-3).
                sA.ClearStatusEffects(); sB.ClearStatusEffects();
                sA.ApplyStatus(StatusType.Bleed, 10f, StatusRules.REACTIVE_STACK_CAP);
                enemyHealth.AddInvulnerable(owner);
                var skipInvincible = skills.FindEntryStrikeTarget(ice);
                enemyHealth.RemoveInvulnerable(owner);
                Check(skipInvincible == sB, $"진입 일격: 무적인 적은 고르지 않음 (대상 {(skipInvincible != null ? skipInvincible.transform.root.name : "없음")})");
                ice.entryStrike.damageMultiplier = 0f;
                Check(skills.FindEntryStrikeTarget(ice) == null, "진입 일격: 일격이 없는 소환수면 대상 없음(교대·HUD 공통 판정)");
                ice.entryStrike.damageMultiplier = savedMult;

                // 대상 우선순위 = 가득 찬 적 > 터뜨릴 적 > 가까운 적. HUD 예고와 실제 교대가 같은 대상을 본다(X17-5).
                var fullReady = VerifyKit.Method(typeof(PlayerStateUI), "FullBurstReady");
                sA.ClearStatusEffects(); sB.ClearStatusEffects();
                sA.ApplyStatus(StatusType.Vulnerable, 5f, 1);
                sB.ApplyStatus(StatusType.Bleed, 10f, StatusRules.REACTIVE_STACK_CAP);
                var otherAt = other.transform.position;
                other.transform.position = player.transform.position + Vector3.left * 20f;
                bool hudOnlyA = (bool)fullReady.Invoke(hud, new object[] { true });
                Check(!hudOnlyA && skills.FindEntryStrikeTarget(ice) == sA, "HUD: 가득 찬 적이 범위 밖이면 '터뜨리기' 예고 없음");
                other.transform.position = otherAt;
                var target = skills.FindEntryStrikeTarget(ice);
                bool hudSays = (bool)fullReady.Invoke(hud, new object[] { true });
                bool swapSays = PlayerSkillController.CanBurstFull(target, ice);
                Check(target == sB && hudSays && swapSays,
                    $"진입 일격: 가득 찬 적 우선, HUD 예고 = 교대 판정 (대상 {(target == sB ? "B" : target == sA ? "A" : "없음")}, HUD {hudSays}, 교대 {swapSays})");
                ClearSwap(skills);
                bursts.Clear();
                bool swapped = skills.TrySwapSummon();
                float burstDeadline = Time.realtimeSinceStartup + 1.5f;
                while (!bursts.Contains((sB, StatusType.Bleed)) && Time.realtimeSinceStartup < burstDeadline) yield return null;
                Check(swapped && bursts.Contains((sB, StatusType.Bleed)), "교대: 예고한 적(가득 찬 출혈)을 진입 일격이 터뜨림");

                // 진입 일격은 들어오는 소환수가 도착(linkMoveDuration)한 뒤에 나간다: 지연 0 이어도 같은 프레임에 치지 않는다(X17-6).
                inv.SetActiveSummonSlot(0);
                yield return 0.3f;
                delayField.SetValue(skills, 0f);
                typeof(MeleeDodgeController).GetProperty(nameof(MeleeDodgeController.LastEntryStrikeMinion)).SetValue(dodge, null);
                ClearSwap(skills);
                bool swappedAgain = skills.TrySwapSummon();
                bool notYet = dodge.LastEntryStrikeMinion == null;
                yield return skills.LinkMoveDuration + 0.25f;
                Check(swappedAgain && notYet && dodge.LastEntryStrikeMinion == ice,
                    $"진입 일격: 지연 0 이어도 도착 뒤에 침 (같은 프레임 미발동 {notYet}, 이후 {(dodge.LastEntryStrikeMinion != null ? dodge.LastEntryStrikeMinion.minionName : "없음")})");
            }
            finally
            {
                CharacterStatus.ReactionBurst -= onBurst;
                ice.entryStrike.damageMultiplier = savedMult;
                delayField.SetValue(skills, savedDelay);
                enemyHealth.RemoveInvulnerable(owner);
                if (sA != null) sA.ClearStatusEffects();
                if (other != null) UnityEngine.Object.Destroy(other);
            }
        }

        yield return Upkeep(player, skills, melee, inv, enemy, enemyHealth, fighter, ice);

        // ── 대화 중 Space ──
        ClearSlots(inv);
        inv.EquipMinion(0, fighter); inv.EquipMinion(1, ice);
        yield return 1.2f;
        ClearSwap(skills);
        var dialogue = DialogueUI.Instance;
        if (_direct) Out("UNVERIFIED 대화 중 Space: 실제 입력 필요");
        else if (dialogue == null) Out("UNVERIFIED 대화: 이 씬에 DialogueUI 없음");
        else
        {
            string id = FirstDialogueId();
            if (id == null) Check(false, "대화: DialogueUI 표에 재생할 대사 ID 없음");
            else
            {
                dialogue.Play(id);
                yield return 0.5f;
                Check(dialogue.IsPlaying, $"대화 재생: {id}");
                int activeSlot = inv.ActiveSummonSlot;
                int startedIndex = dialogue.Index;
                for (int i = 0; i < 80 && dialogue.IsPlaying; i++) yield return TapSpace();
                Check(!dialogue.IsPlaying, $"Space 로 대사 끝까지 넘김 (시작 인덱스 {startedIndex})");
                Check(inv.ActiveSummonSlot == activeSlot && skills.SwapCooldownRemaining <= 0f, "대화 중과 닫는 Space 에서 스왑 안 됨");
                yield return 0.3f;
                ClearSwap(skills);
                yield return TapSpace();
                Check(inv.ActiveSummonSlot != activeSlot, "대화 종료 후 Space 스왑 복귀");
            }
        }

        yield return CastAllocProbe(player, skills, enemy, ice);
        UnityEngine.Object.Destroy(enemy);
    }

    /// <summary>
    /// X27A-8 측정(기록만, 단언 없음): 소환수 시전 한 번(CastMinionSkill)과 그 안의 클립 읽기(animationClips·events)의 GC 할당.
    /// allocs는 GC.Alloc 샘플 수(PlaytestRegressionCheck.GcAllocs), bytes는 Mono 사용 힙 증가량이라 근사다.
    /// 4 KiB 확인 할당을 못 세면 bytes=unverified로 남긴다. 첫 시전의 JIT·캐시 할당은 빼고 두 번째를 센다.
    /// </summary>
    private static IEnumerator CastAllocProbe(PlayerController player, PlayerSkillController skills, GameObject enemy, MainMinionDataSO ice)
    {
        if (!PlaytestRegressionCheck.GcAllocsAvailable("summon cast")) yield break;
        enemy.SetActive(true);
        yield return 0.3f;
        var cast = (Func<MainMinionDataSO, Transform, List<Transform>, MinionSkillCaster>)Delegate.CreateDelegate(
            typeof(Func<MainMinionDataSO, Transform, List<Transform>, MinionSkillCaster>), skills,
            VerifyKit.Method(typeof(PlayerSkillController), "CastMinionSkill"));
        var collect = VerifyKit.Method(typeof(PlayerSkillController), "CollectTargets");
        long Used() => UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
        long probeStart = Used(); GC.KeepAlive(new byte[4096]);
        bool bytesOk = Used() - probeStart >= 4096;

        MinionSkillCaster caster = null;
        long bytes = 0;
        var targets = (List<Transform>)collect.Invoke(null, null);
        cast(ice, player.transform, targets); // 예열
        yield return 1.5f;
        targets = (List<Transform>)collect.Invoke(null, null);
        int allocs = PlaytestRegressionCheck.GcAllocs(() =>
        {
            long before = Used();
            caster = cast(ice, player.transform, targets);
            bytes = Used() - before;
        });
        Out($"[gc-alloc] summon cast bytes={(bytesOk ? bytes.ToString() : "unverified")} allocs={allocs} cast={(caster != null ? "ok" : "failed")}");

        var anim = caster != null ? caster.GetComponentInChildren<Animator>() : null;
        if (anim != null && anim.runtimeAnimatorController != null)
        {
            var first = (Func<Animator, string, string>)Delegate.CreateDelegate(typeof(Func<Animator, string, string>),
                VerifyKit.Method(typeof(MinionSkillCaster), "FirstClipName"));
            var hasEvent = (Func<Animator, string[], string, bool>)Delegate.CreateDelegate(typeof(Func<Animator, string[], string, bool>),
                VerifyKit.Method(typeof(MinionSkillCaster), "HasEvent"));
            var clipLength = (Func<Animator, string, float>)Delegate.CreateDelegate(typeof(Func<Animator, string, float>),
                VerifyKit.Method(typeof(MinionSkillCaster), "ClipLength"));
            string clip = first(anim, "OnHitEvent");
            var sequence = new[] { clip };
            Action reads = () => { first(anim, "OnHitEvent"); hasEvent(anim, sequence, "OnHitEvent"); hasEvent(anim, sequence, "OnAttackEndEvent"); clipLength(anim, clip); };
            reads();
            long readBytes = 0;
            int readAllocs = PlaytestRegressionCheck.GcAllocs(() => { long before = Used(); reads(); readBytes = Used() - before; });
            Out($"[gc-alloc] summon clip reads bytes={(bytesOk ? readBytes.ToString() : "unverified")} allocs={readAllocs}");
        }
        else Out("[gc-alloc] summon clip reads skipped: 시전체에 애니메이터 없음");
        yield return 1.5f;
    }

    /// <summary>
    /// 소환수 정비 회귀(T14·X19-7): 행동 예외 뒤 AI 복귀, 애니메이터 없는 시전체 수명, 판정창 여는 규칙 하나, 밀기의 실행 주체와 벽 정지.
    /// 고치기 전 코드에서도 컴파일되도록 새 멤버는 리플렉션으로 찾는다(없으면 FAIL).
    /// </summary>
    private static IEnumerator Upkeep(PlayerController player, PlayerSkillController skills, MeleeCombatController melee,
        InventoryManager inv, GameObject enemy, CharacterHealth enemyHealth, MainMinionDataSO fighter, MainMinionDataSO ice)
    {
        const System.Reflection.BindingFlags Hidden = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;

        // 행동(perform)이 던져도 연계 카운터가 풀려 일반 AI 로 돌아온다(A-043·A-215).
        // 적을 치워 자동 공격 연계가 끼어들지 않게 한다(자동 공격도 IsLinking 을 올린다).
        enemy.SetActive(false);
        ClearSlots(inv);
        inv.EquipMinion(0, fighter); inv.EquipMinion(1, ice);
        yield return 0.4f;
        {
            var agent = skills.GetFieldAgent(inv.ActiveSummonSlot);
            float idleDeadline = Time.realtimeSinceStartup + 4f;
            while (agent.IsLinking && Time.realtimeSinceStartup < idleDeadline) yield return null;
            const string thrown = "SummonPlaytest 의도한 행동 예외";
            Func<MinionSkillCaster> fail = () => throw new InvalidOperationException(thrown);
            var routine = (IEnumerator)VerifyKit.Method(typeof(SummonFieldAgent), "ActionRoutine").Invoke(agent, new object[] { fail, false });
            _expectLog = thrown;
            try { agent.StartCoroutine(routine); }
            catch (InvalidOperationException) { } // 첫 구간 예외가 호출자에게 올라와도 아래 상태로 판정한다
            yield return null;
            yield return null;
            _expectLog = null;
            Check(!agent.IsLinking && agent.IsVisualVisible, $"행동 예외 뒤에도 연계가 풀리고 외형이 돌아옴 (연계 {agent.IsLinking}, 외형 {agent.IsVisualVisible})");
        }
        ClearSlots(inv);
        yield return 0.3f;

        Vector3 far = player.transform.position + Vector3.up * 40f;

        // 애니메이터 없는 외형의 시전체도 시전 시간 + 꼬리 뒤에 사라진다(A-139). 기본 수명(3초)까지 남으면 FAIL.
        {
            var template = new GameObject("SummonPlaytest no-animator visual");
            var caster = MinionSkillCaster.Spawn(null, far, quiet: true);
            bool opened = false;
            caster.PlaySequenced(new MinionAnimSet { visual = template }, 0.1f, 0.05f, 1, true, (w, c) => opened = true);
            float t0 = Time.time;
            float realDeadline = Time.realtimeSinceStartup + 3f;
            while (Time.time < t0 + 0.6f && Time.realtimeSinceStartup < realDeadline) yield return null;
            Check(opened && caster == null, $"애니메이터 없는 시전체: 판정창 열림 {opened}, 시전 시간 뒤 사라짐 {caster == null}");
            UnityEngine.Object.Destroy(template);
        }

        // 판정창 여는 규칙 하나(A-150): 짧은 창은 0.05초로 올리고, 지속 다단은 그 창에 타수를 고르게 나눈다.
        {
            var opener = typeof(MinionSkillCaster).GetMethod("HitWindowOpener", Hidden);
            var go = UnityEngine.Object.Instantiate(melee.TelegraphPrefab, far, Quaternion.identity);
            var box = go.GetComponent<BaseHitBox>();
            var col = go.GetComponent<Collider2D>();
            if (col != null) col.enabled = false;
            bool ok = false;
            string got = "HitWindowOpener 없음";
            if (opener != null && box != null)
            {
                var open = (Action<float, bool>)opener.Invoke(null, new object[] { box, col, new DamageInfo(1f), 3, null });
                open(0.02f, true);
                ok = box.isContinuousDamage && Mathf.Abs(box.damageTickRate - 0.05f / 3f) < 1e-5f && (col == null || col.enabled);
                got = $"지속 {box.isContinuousDamage}, 틱 {box.damageTickRate:F4}, 콜라이더 {(col != null ? col.enabled.ToString() : "없음")}";
            }
            Check(ok, $"판정창 열기: 0.02초 창 → 0.05초, 3타 틱 {0.05f / 3f:F4} ({got})");
            UnityEngine.Object.Destroy(go);
        }

        // 밀기(X19-7). 허수아비를 쓰고, 막힘 없는 방향을 고른다. 시전체가 1프레임 뒤 사라져도 밀기는 끝까지 간다.
        enemy.SetActive(true);
        enemyHealth.Heal(enemyHealth.MaxHP);
        yield return 0.5f;
        var push = ScriptableObject.CreateInstance<MinionActionSkillSO>();
        var apply = VerifyKit.Method(typeof(MinionActionSkillSO), "ApplyActionEffect");
        GameObject wall = null;
        try
        {
            push.actionType = MinionActionType.DamageAndPush;
            push.forceAmount = 1.5f;
            push.forceDuration = 0.15f; // 넉백 경직(0.25초) 안에서 끝나 에이전트 복구가 위치를 건드리기 전에 잰다
            var body = enemy.GetComponent<Collider2D>();
            float radius = body != null ? body.bounds.extents.x : 0.3f;
            Vector2 start = enemy.transform.position;
            Vector2 dir = Vector2.zero;
            foreach (var d in new[] { Vector2.right, Vector2.left, Vector2.up, Vector2.down })
                if (Vector2.Distance(start, SkillCombatUtil.GetSafeDestination(start, d, push.forceAmount + 0.5f, radius)) >= push.forceAmount + 0.49f) { dir = d; break; }
            Check(dir != Vector2.zero, $"(전제) 밀기 시험에 막힘 없는 방향 ({dir})");

            IEnumerator Push(Vector2 pushDir)
            {
                MinionSkillCaster throwaway = null;
                object[] args = apply.GetParameters().Select(p =>
                    p.ParameterType == typeof(Transform) ? enemy.transform
                    : p.ParameterType == typeof(CharacterHealth) ? enemyHealth
                    : p.ParameterType == typeof(MinionSkillCaster) ? (throwaway = MinionSkillCaster.Spawn(null, far, quiet: true))
                    : (object)pushDir).ToArray();
                float t0 = Time.time;
                apply.Invoke(push, args);
                yield return null;
                if (throwaway != null) UnityEngine.Object.Destroy(throwaway.gameObject);
                float realDeadline = Time.realtimeSinceStartup + 3f;
                while (Time.time < t0 + push.forceDuration + 0.03f && Time.realtimeSinceStartup < realDeadline) yield return null;
            }

            yield return Push(dir);
            float travel = Vector2.Distance(start, enemy.transform.position);
            Check(travel >= push.forceAmount * 0.95f, $"밀기: 시전체가 먼저 사라져도 끝까지 밀림 ({travel:F2} / {push.forceAmount})");

            enemy.transform.position = start;
            yield return 0.5f;
            // 벽 면을 적 몸 가장자리에서 0.8 앞에 둔다. 밀기는 벽 앞에서 멈추고 몸이 벽과 겹치지 않는다.
            const float gapToWall = 0.8f;
            wall = new GameObject("SummonPlaytest push wall") { layer = Layers.Wall };
            wall.transform.position = start + dir * (radius + gapToWall + 0.25f);
            var wallBox = wall.AddComponent<BoxCollider2D>();
            wallBox.size = dir.x != 0f ? new Vector2(0.5f, 4f) : new Vector2(4f, 0.5f);
            Physics2D.SyncTransforms();
            push.forceAmount = 2f;
            yield return Push(dir);
            float stopped = Vector2.Distance(start, enemy.transform.position);
            Check(stopped > 0.3f && stopped <= gapToWall + 0.02f, $"밀기: 벽 앞에서 멈추고 겹치지 않음 (이동 {stopped:F2} / 벽까지 {gapToWall})");
            enemy.transform.position = start;
        }
        finally
        {
            _expectLog = null;
            if (wall != null) UnityEngine.Object.Destroy(wall);
            UnityEngine.Object.Destroy(push);
        }
        yield return 0.3f;
    }

    // 스왑 쿨타임 기준값은 Player Melee 프리팹의 PlayerSkillController 값이고, 제작실 DATA(BALANCE/PLAYER/summons.json)가 있으면 그 값이 덮어쓴다.
    // 여기에 숫자를 따로 적지 않는다. 실제 쿨 = max(하한, 기본값) — PlayerSkillController.SwapCooldownDuration과 같은 식.
    private static float PrefabSwapCooldown()
    {
        var skills = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Player Melee.prefab").GetComponent<PlayerSkillController>();
        var so = new SerializedObject(skills);
        float cd = so.FindProperty("swapCooldown").floatValue, floor = so.FindProperty("swapCooldownMin").floatValue;
        string file = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Application.dataPath), "DATA", "BALANCE", "PLAYER", "summons.json");
        if (System.IO.File.Exists(file))
        {
            var data = Newtonsoft.Json.Linq.JObject.Parse(System.IO.File.ReadAllText(file));
            if (data["swapCooldown"] != null) cd = (float)data["swapCooldown"];
            if (data["swapCooldownMin"] != null) floor = (float)data["swapCooldownMin"];
        }
        return Mathf.Max(floor, cd);
    }

        private static void ClearSwap(PlayerSkillController skills) => skills.SwapReadyTime = 0f;

    private static bool running0(MainMinionDataSO data) => Casters(data.minionName) > 0;

    private static bool IsInvokingAttackLock(this MeleeCombatController melee) => melee.AttackAnimationPlaying;

    // 대사는 CSV(Assets/Data/Dialogue)에서 DialogueTableSO로 옮겨졌다. 이 씬의 DialogueUI가 실제로 읽는 표에서 첫 대사를 고른다.
    private static string FirstDialogueId()
    {
        if (DialogueUI.Instance == null) return null;
        var table = new SerializedObject(DialogueUI.Instance).FindProperty("table").objectReferenceValue as DialogueTableSO;
        return table == null ? null : table.AllIds.FirstOrDefault(id => table.Get(id)?.Count > 0);
    }
}
