using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

/// <summary>소환수 전투 개편 프로토타입 Play Mode 점검. 결과는 콘솔의 [SummonPlaytest] 줄에 남는다.</summary>
[InitializeOnLoad]
public static class SummonCombatPlaytest
{
    private const string Key = "SummonCombatPlaytest.Pending";
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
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
        if (EditorApplication.isPlaying) Begin();
        else EditorApplication.isPlaying = true;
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

    private static void OnLog(string message, string stack, LogType type)
    {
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
        if (_direct) { typeof(MeleeCombatController).GetMethod("ExecuteMeleeAttack", Any).Invoke(P.GetComponent<MeleeCombatController>(), null); yield return 0.1f; yield break; }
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
        ((float[])typeof(PlayerSkillController).GetField("_summonCooldownEnd", Any).GetValue(skills))[1] = 0f;
        yield return TapRight();
        yield return 0.25f;
        Check(skills.GetSummonCooldownRemaining(1) > 0f && Casters(ice.minionName) > 0, "스왑 후 우클릭 = 활성 소환수");

        // ── 스킬 중 스왑/평타 캔슬 ──
        yield return 1f;
        Check(inv.ActiveSummonSlot == 1, "(전제) 얼음 마법사 활성");
        // 쿨타임을 비워 바로 시전
        ((float[])typeof(PlayerSkillController).GetField("_summonCooldownEnd", Any).GetValue(skills))[1] = 0f;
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
        ((float[])typeof(PlayerSkillController).GetField("_summonCooldownEnd", Any).GetValue(skills))[onSlot] = Time.time + 30f;
        int c0 = a0.AutoAttackCount, c1 = a1.AutoAttackCount;
        float damageBeforeAuto = damageReceived;
        yield return 4.5f;
        Check(a0.AutoAttackCount - c0 >= 1 && a1.AutoAttackCount - c1 == 0, $"활성 소환수만 자동 공격 ({a0.AutoAttackCount - c0}, {a1.AutoAttackCount - c1}회 / 4.5초)");
        Check(a0.AutoAttackCount - c0 <= Mathf.FloorToInt(4.5f / skills.AutoAttackInterval) + 1, $"자동 공격 주기 {skills.AutoAttackInterval}초 범위");
        Check(damageReceived > damageBeforeAuto || enemyHealth.IsDead, "자동 공격 피해 적용");
        if (!enemyHealth.IsDead && !a0.IsLinking)
            Check(Vector2.Distance(a0.transform.position, enemy.transform.position) >= skills.MinEnemyGap - 0.2f, "소환수가 적과 겹치지 않음");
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
        ((float[])typeof(PlayerSkillController).GetField("_summonCooldownEnd", Any).GetValue(skills))[inv.ActiveSummonSlot] = 0f;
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
            typeof(MeleeDodgeController).GetField("_currentCharges", Any).SetValue(dodge, dodge.MaxCharges);
            yield return 0.3f;
            int castersBefore = Casters(dashMinion.minionName);
            // 앞 대쉬가 물리 틱 없이 남아 있으면 정리하고 시작한다(아래 LShift 점검과 같은 처리).
            if (dodge.IsDashing) typeof(MeleeDodgeController).GetMethod("EndDash", Any).Invoke(dodge, null);
            bool dashed = dodge.TryDash(Vector2.right, player.transform.localScale.x);
            float travel = (float)typeof(MeleeDodgeController).GetField("_dashTravelDuration", Any).GetValue(dodge);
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
            var apply = typeof(MeleeCombatController).GetMethod("ApplyStandbyInfusion", Any);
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
            var tick = typeof(SummonFieldAgent).GetMethod("Update", Any);
            tick.Invoke(outAgent, null); tick.Invoke(inAgent, null);
            yield return 0.05f;
            float gap = Vector2.Distance(inAgent.transform.position, oldPos);
            Check(swapped && inv.ActiveSummonSlot == 1 - from && Casters(outAgent.Data.minionName) == outCasters && !outAgent.IsLinking,
                "적 없음: 스왑 공격 없이 교대");
            Check(gap < 0.6f && outAgent.IsBenched && inAgent.IsVisualVisible, $"적 없음: 새 소환수가 스왑 전 소환수 자리에 나타남 (거리 {gap:F2}, 이전 {oldPos}, 새 {(Vector2)inAgent.transform.position}, 플레이어 {(Vector2)player.transform.position})");
        }

        // ── LShift 대쉬 공격 = 현현(필드에 있는) 소환수 ──
        {
            var prefabDodge = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Player Melee.prefab").GetComponent<MeleeDodgeController>();
            Check(prefabDodge != null && prefabDodge.DashAttackSource == MeleeDodgeController.PlayerDashAttackSource.ActiveSummon
                  && dodge.DashAttackSource == MeleeDodgeController.PlayerDashAttackSource.ActiveSummon,
                $"LShift 대쉬 공격 기본값 = 현현 소환수 (프리팹 {prefabDodge?.DashAttackSource}, 플레이 중 {dodge.DashAttackSource})");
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
                    $"LShift 대쉬 공격 대상 = 현현 소환수 ({fieldMinion?.minionName}, 대기 {benched?.minionName})");
                // 앞 대쉬가 물리 틱 없이 남아 있으면(일시정지 등) 정리하고 시작한다.
                if (dodge.IsDashing) typeof(MeleeDodgeController).GetMethod("EndDash", Any).Invoke(dodge, null);
                Out($"INFO timeScale={Time.timeScale} 일시정지={PlayerController.IsGameplayPaused}");
                int fieldBefore = Casters(fieldMinion.minionName), benchBefore = Casters(benched.minionName);
                typeof(MeleeDodgeController).GetField("_currentCharges", Any).SetValue(dodge, dodge.MaxCharges);
                bool dashed = dodge.TryDash(Vector2.right, player.transform.localScale.x);
                float travel = (float)typeof(MeleeDodgeController).GetField("_dashTravelDuration", Any).GetValue(dodge);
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
        typeof(MeleeDodgeController).GetField("_currentCharges", Any).SetValue(dodge, dodge.MaxCharges);
        if (_direct) { if (melee.IsAttacking) dodge.TryDash(Vector2.right, player.transform.localScale.x); }
        else Press(UnityEngine.InputSystem.Key.LeftShift);
        yield return 0.03f;
        Check(dodge.IsDashing && !melee.IsInvokingAttackLock(), "LShift 대쉬가 평타 캔슬");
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
            if (id == null) Out("UNVERIFIED 대화: 재생할 대사 ID 없음");
            else
            {
                dialogue.Play(id);
                yield return 0.5f;
                Check(dialogue.IsPlaying, $"대화 재생: {id}");
                int activeSlot = inv.ActiveSummonSlot;
                var startedIndex = typeof(DialogueUI).GetField("_index", Any).GetValue(dialogue);
                for (int i = 0; i < 80 && dialogue.IsPlaying; i++) yield return TapSpace();
                Check(!dialogue.IsPlaying, $"Space 로 대사 끝까지 넘김 (시작 인덱스 {startedIndex})");
                Check(inv.ActiveSummonSlot == activeSlot && skills.SwapCooldownRemaining <= 0f, "대화 중과 닫는 Space 에서 스왑 안 됨");
                yield return 0.3f;
                ClearSwap(skills);
                yield return TapSpace();
                Check(inv.ActiveSummonSlot != activeSlot, "대화 종료 후 Space 스왑 복귀");
            }
        }

        UnityEngine.Object.Destroy(enemy);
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

    
private static void ClearSwap(PlayerSkillController skills) =>
        typeof(PlayerSkillController).GetField("_swapReadyTime", Any).SetValue(skills, 0f);

    private static bool running0(MainMinionDataSO data) => Casters(data.minionName) > 0;

    private static bool IsInvokingAttackLock(this MeleeCombatController melee) =>
        (bool)typeof(MeleeCombatController).GetField("_attackAnimationPlaying", Any).GetValue(melee);

    private static string FirstDialogueId()
    {
        foreach (var guid in AssetDatabase.FindAssets("t:TextAsset", new[] { "Assets/Data/Dialogue" }))
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            if (!path.EndsWith(".csv")) continue;
            var lines = AssetDatabase.LoadAssetAtPath<TextAsset>(path).text.Split('\n');
            foreach (var line in lines.Skip(1))
            {
                var id = line.Split(',')[0].Trim();
                if (id.Length > 0 && id != "id" && !id.StartsWith("#") && DialogueUI.Instance != null
                    && new SerializedObject(DialogueUI.Instance).FindProperty("table").objectReferenceValue is DialogueTableSO table
                    && table.Get(id)?.Count > 0) return id;
            }
        }
        return null;
    }
}
