using System;
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>씬/프리팹을 저장하지 않는 보스 전투 회귀 검사. 플레이를 끈 상태에서 메뉴로 실행한다.</summary>
public static class BoneMasterCombatCheck
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private const string DataPath = "Assets/SOData/Enemy/Enemy AI Patterns/Boss/";

    [MenuItem("Tools/BoneMaster/Verify Minion Target Registration")]
    public static void VerifyMinionTargetRegistration()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("플레이를 끈 뒤 실행하세요.");

        var scene = EditorSceneManager.NewPreviewScene();
        BoneMasterController boss = null;
        CharacterStatus status = null;
        try
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Enemy/Boss/Boss Bone Master.prefab");
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            boss = go.GetComponent<BoneMasterController>();
            status = go.GetComponentInChildren<CharacterStatus>();
            // 프리뷰에서는 자동 Awake가 없으므로 실제 공용 초기화 경로를 직접 호출한다.
            boss.team = Team.Ally; // 기존 보스 프리팹처럼 잘못 저장되어 있어도 적으로 등록되어야 한다.
            Call(boss, "Awake");
            var stat = boss.Stats;
            Check(boss.team == Team.Enemy && stat.IsEnemy, "스탯 초기화 전에 적 팀 확정");
            Check(CharacterStatus.ActiveEnemies.Contains(status) && !CharacterStatus.ActiveAllies.Contains(status),
                "보스가 미니언 스킬의 적 후보 목록에만 등록됨");
            Check(boss.myTeamLayer.value == Layers.EnemyMask && boss.opponentLayer.value == Layers.PlayerArmy,
                "팀 레이어/상대 레이어 유지");

            foreach (string dataName in new[] { "Bone Master Data", "Bone Master Phase 2 Data" })
            {
                stat.InitializeStats(AssetDatabase.LoadAssetAtPath<EnemyMinionDataSO>(
                    "Assets/SOData/Enemy/Enemy Minion Data/Boss/" + dataName + ".asset"));
                Check(!stat.Health.IsDead && stat.IsEnemy && CharacterStatus.ActiveEnemies.FindAll(s => s == status).Count == 1,
                    dataName + " 적용 후에도 살아있는 적 후보로 한 번만 등록");
            }
            Debug.Log("[BoneMasterTargetCheck] PASS — 초기 팀 보정, 적/아군 목록, 레이어, 1·2페이즈 대상 등록");
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(scene);
            // 프리뷰는 런타임처럼 OnDestroy 호출을 보장하지 않는다. 검사 개체만 정리한다.
            if (!ReferenceEquals(status, null))
            {
                CharacterStatus.ActiveEnemies.Remove(status);
                CharacterStatus.ActiveAllies.Remove(status);
            }
        }
    }

    [MenuItem("Tools/BoneMaster/Verify Motion Timing")]
    public static void VerifyMotionTiming()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("플레이를 끈 뒤 실행하세요.");
        var scene = EditorSceneManager.NewPreviewScene();
        BoneMasterController boss = null;
        try
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Enemy/Boss/Boss Bone Master.prefab");
            var source = prefab.GetComponent<BoneMasterController>();
            var bodyRenderer = prefab.GetComponent<SpriteRenderer>();
            Check(bodyRenderer.color == Color.white, "보스 본체 원색 유지 (외곽선으로 본체 틴트를 덮지 않음)");
            var bodySprite = bodyRenderer.sprite;
            Check(Mathf.Abs(bodySprite.bounds.min.y) <= 1f / 32f,
                $"Idle 발이 원점 위로 떠 있지 않음 (현재 Y={bodySprite.bounds.min.y:0.###})");
            var shadow = prefab.transform.Find("Shadow").GetComponent<SpriteRenderer>();
            // 2026-11-25부터 바닥 그림자는 GroundShadowField가 그리고 Enemy.prefab의 Shadow 렌더러는 꺼져 있다. 켜진 옛 그림자만 발 기준점과 맞춘다.
            Check(!shadow.enabled || Mathf.Abs(shadow.bounds.center.y - prefab.transform.position.y) <= 1f / 32f, "그림자 중심과 발 기준점 일치(켜진 Shadow 렌더러만)");
            var motions = (BoneMasterController.AttackMotion[])typeof(BoneMasterController)
                .GetField("attackMotions", Private).GetValue(source);
            Check(motions != null && motions.Length == 5, "공격 클립 5종 경고/타격 배선");
            var go = new GameObject("MotionTimingCheck");
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, scene);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.color = bodyRenderer.color;
            var anim = go.AddComponent<Animator>();
            anim.runtimeAnimatorController = prefab.GetComponentInChildren<Animator>().runtimeAnimatorController;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            boss = go.AddComponent<BoneMasterController>();
            boss.enabled = false;
            typeof(BaseEntity).GetField("_animator", Private).SetValue(boss, anim);
            typeof(BoneMasterController).GetField("attackMotions", Private).SetValue(boss, motions);
            var status = go.AddComponent<CharacterStatus>();
            status.ApplySuperArmor(source.superArmorGauge);
            var visual = go.AddComponent<CharacterVisualFeedback>();
            var visualType = typeof(CharacterVisualFeedback);
            visualType.GetField("_sr", Private).SetValue(visual, sr);
            visualType.GetField("_status", Private).SetValue(visual, status);
            var outlineSetting = visualType.GetField("showSuperArmorOutline", Private);
            bool bossOutline = (bool)outlineSetting.GetValue(prefab.GetComponentInChildren<CharacterVisualFeedback>(true));
            Check(!bossOutline, "본 마스터 프리팹 상시 외곽선 비활성");
            outlineSetting.SetValue(visual, bossOutline);
            Call(visual, "UpdateSuperArmorOverlay");
            Check(status.HasSuperArmor && go.transform.Find("SuperArmorOverlay") == null, "슈퍼아머 유지 / 외곽선 미생성");
            var commonPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Enemy/Enemy.prefab");
            bool commonOutline = (bool)outlineSetting.GetValue(commonPrefab.GetComponentInChildren<CharacterVisualFeedback>(true));
            Check(commonOutline, "공용 적 프리팹 외곽선 설정 유지");
            outlineSetting.SetValue(visual, commonOutline);
            Call(visual, "UpdateSuperArmorOverlay");
            Check(go.transform.Find("SuperArmorOverlay") != null, "다른 유닛의 슈퍼아머 외곽선 생성 유지");
            anim.Rebind();
            foreach (var motion in motions)
            {
                Check(motion.warningTime < motion.hitTime && motion.hitTime < motion.clip.length, motion.state + " 시간 순서");
                Check(Mathf.Approximately(motion.warningTime, BoneMasterAnimSetup.WarningTime(motion.clip, motion.hitTime)),
                    motion.state + " 가변 길이 경고 프레임");
                var immediate = new BossCounterTelegraph.Result();
                boss.PrepareAttack(motion.state, immediate);
                Check(!immediate.Hijacked && anim.speed == 0f, motion.state + " 대기 없이 즉시 경고 자세");
                var warning = sr.sprite;
                Check(warning != null && warning.pixelsPerUnit == 32f, motion.state + " 32 PPU");
                anim.Update(.8f);
                Check(sr.sprite == warning && anim.speed == 0f, motion.state + " 경고 자세 유지");
                boss.ReleaseAttack();
                Check(sr.sprite != warning && anim.speed == 1f && boss.HasFiredHitEvent, motion.state + " 타격 프레임 해제");
                boss.HasFiredHitEvent = false;
                anim.Update(.001f);
                Check(!boss.HasFiredHitEvent, motion.state + " OnHitEvent 이중 발사 방지");
                anim.speed = 0f;
                boss.StopActivePattern();
                Check(anim.speed == 1f, motion.state + " 취소 시 정지 복원");
            }
            var result = new BossCounterTelegraph.Result();
            boss.PrepareAttack("Jump_Attack", result, landing: true);
            Check(!result.Hijacked && anim.speed == 0f, "내려찍기 즉시 경고 홀드");
            boss.ReleaseAttack();
            CheckReleaseCues(boss, motions);
            var p2 = AssetDatabase.LoadAssetAtPath<BoneMasterPhase2AIPatternSO>(DataPath + "Bone Master Phase 2 AI Pattern.asset");
            // 스테이트 이름은 기획자 값이다 — 특정 이름이 아니라 컨트롤러에 실제로 있는지만 본다(비면 공용 Attack 폴백).
            foreach (var state in new[] { p2.animState_ThrustFollowup, p2.animState_Slam })
                Check(anim.HasState(0, Animator.StringToHash(string.IsNullOrWhiteSpace(state) ? "Attack" : state)),
                    $"2타/내려찍기 스테이트 '{state}' 컨트롤러에 있음");
            Debug.Log("[BoneMasterMotionCheck] PASS — 보스 본체 원색/상시 외곽선 OFF/슈퍼아머 유지/공용 외곽선 유지, 발/그림자 접지, 5종 즉시 경고/타격 해제/이벤트 단발/취소 복원/PPU/후속 연결");
        }
        finally
        {
            if (boss != null)
            {
                boss.Animator.runtimeAnimatorController = null;
                Object.DestroyImmediate(boss.gameObject);
            }
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    [MenuItem("Tools/BoneMaster/Verify Combat Rules")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("플레이를 끈 뒤 실행하세요.");

        VerifyPlayerTargetWithoutGameManager();
        VerifyCounterGaugeBar();

        var scene = EditorSceneManager.NewPreviewScene();
        var randomState = UnityEngine.Random.state;
        BoneMasterController boss = null;
        BossCounterGauge gauge = null;
        BoneMasterPhase2AIPatternSO phase2 = null;
        IEnumerator telegraph = null;
        try
        {
            var p1 = AssetDatabase.LoadAssetAtPath<BoneMasterAIPatternSO>(DataPath + "Bone Master AI Pattern.asset");
            var p2 = AssetDatabase.LoadAssetAtPath<BoneMasterPhase2AIPatternSO>(DataPath + "Bone Master Phase 2 AI Pattern.asset");
            Check(p1 != null && p2 != null, "패턴 SO 연결");
            // 확률/회복량/횟수는 기획자가 조정하는 밸런스 값이다 — 숫자 자체가 아니라 유효 범위만 본다.
            foreach (var (label, real, fake, heal) in new[]
                     {
                         ("1페이즈", p1.realCounterChance, p1.fakeCounterChance, p1.fakeCounterHealPerHit),
                         ("2페이즈", p2.realCounterChance, p2.fakeCounterChance, p2.fakeCounterHealPerHit),
                     })
            {
                Check(real >= 0f && fake >= 0f && real + fake <= 1.0001f, label + " 진짜/페이크 확률 0~1, 합 1 이하");
                Check(heal >= 0f, label + " 페이크 회복량 0 이상");
            }
            Check(p2.executionCounterAttempts > 0 && p2.executionLinesPerCycle > 0 && p2.executionLinesPerVolley > 0, "집행 기회/선 횟수/동시 줄 1 이상");

            UnityEngine.Random.InitState(907);
            int[] counts = new int[3];
            for (int i = 0; i < 10000; i++)
                counts[(int)BossCounterTelegraph.Roll(true, p1.realCounterChance, p1.fakeCounterChance)]++;
            // 기대 분포도 SO 값에서 계산한다(Roll 과 같은 클램프).
            float realP = Mathf.Clamp01(p1.realCounterChance);
            float fakeP = Mathf.Clamp(p1.fakeCounterChance, 0f, 1f - realP);
            Check(Mathf.Abs(counts[0] - 10000f * (1f - realP - fakeP)) < 250 && Mathf.Abs(counts[1] - 10000f * realP) < 250
                && Mathf.Abs(counts[2] - 10000f * fakeP) < 250, "독립 추첨 분포");
            Check(BossCounterTelegraph.Roll(false, 1f, 1f) == BossCounterTelegraph.Kind.None, "카운터 없는 후속타");

            var go = new GameObject("BoneMasterCombatCheck");
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, scene);
            var body = go.AddComponent<SpriteRenderer>();
            boss = go.AddComponent<BoneMasterController>();
            boss.team = Team.Enemy;
            var stat = go.AddComponent<CharacterStat>();
            var health = go.GetComponent<CharacterHealth>();
            health.Init(stat, null);
            typeof(CharacterStat).GetField("<Health>k__BackingField", Private).SetValue(stat, health);
            typeof(BaseEntity).GetField("_stats", Private).SetValue(boss, stat);
            typeof(BaseEntity).GetField("_sr", Private).SetValue(boss, body);
            // 로케이터·그림자 대역 같은 자식 렌더러. 번쩍임은 본체(_sr)만 물들이고, 은신 해제는 원래 켜져 있던 것만 되켠다.
            var child = new GameObject("ChildRenderer").AddComponent<SpriteRenderer>();
            child.transform.SetParent(go.transform, false);
            var off = new GameObject("DisabledChild").AddComponent<SpriteRenderer>();
            off.transform.SetParent(go.transform, false);
            off.enabled = false;
            typeof(BoneMasterController).GetField("_bodyRenderers", Private).SetValue(boss, new[] { body, child, off });
            gauge = go.AddComponent<BossCounterGauge>();
            Call(gauge, "Awake");
            Call(gauge, "OnDisable");
            Call(gauge, "OnEnable");
            typeof(BoneMasterController).GetField("<CounterGauge>k__BackingField", Private).SetValue(boss, gauge);

            var hit = new DamageInfo(10f, DamageType.Physical, null, category: DamageCategory.Skill);
            boss.CurrentState = AIState.Attack;
            var result = new BossCounterTelegraph.Result();
            telegraph = BossCounterTelegraph.Run(boss, gauge, 60f, Vector2.right,
                BossCounterTelegraph.Kind.Fake, Color.red, 1f, result);
            Check(telegraph.MoveNext(), "빨강 예고 시작");
            health.TakeDamage(hit);
            Check(Mathf.Approximately(health.CurHP, health.MaxHP - 5f), "만피에서도 피격 후 5 회복");
            health.TakeDamage(hit);
            Check(Mathf.Approximately(health.CurHP, health.MaxHP - 10f), "두 번째 타격도 5 회복");
            Check(telegraph.MoveNext() && !result.Countered, "빨강 피격으로 예고를 단축하지 않음");
            ((IDisposable)telegraph).Dispose();
            telegraph = null;
            float hp = health.CurHP;
            health.TakeDamage(hit);
            Check(Mathf.Approximately(health.CurHP, hp - 10f), "창 종료 후 회복 이월 없음");

            gauge.OpenHealingWindow(5f);
            var dot = new DamageInfo(1f, DamageType.Poison, null, category: DamageCategory.Debuff);
            hp = health.CurHP;
            health.TakeDamage(dot);
            Check(Mathf.Approximately(health.CurHP, hp - 1f), "도트로는 회복하지 않음");
            health.Invincible = true;
            health.TakeDamage(hit);
            Check(Mathf.Approximately(health.CurHP, hp - 1f), "무적 피격은 회복하지 않음");
            health.Invincible = false;

            result = new BossCounterTelegraph.Result();
            telegraph = BossCounterTelegraph.Run(boss, gauge, 60f, Vector2.right,
                BossCounterTelegraph.Kind.None, Color.gray, 1f, result);
            Check(telegraph.MoveNext(), "회색 예고 시작");
            hp = health.CurHP;
            health.TakeDamage(hit);
            Check(telegraph.MoveNext() && Mathf.Approximately(health.CurHP, hp - 10f), "회색은 피해만 받음");
            ((IDisposable)telegraph).Dispose();
            telegraph = null;

            result = new BossCounterTelegraph.Result();
            telegraph = BossCounterTelegraph.Run(boss, gauge, 60f, Vector2.right,
                BossCounterTelegraph.Kind.Real, Color.yellow, 1f, result);
            Check(telegraph.MoveNext(), "노랑 예고 시작");
            health.TakeDamage(hit);
            Check(!telegraph.MoveNext() && result.Countered, "노랑 한 타격 파훼 유지");
            telegraph = null;

            // 무적(은신·페이즈 전환)이나 사망 중의 타격은 노랑 창을 깎지 않는다. CharacterHealth.OnIncomingDamage 는 무적 판정보다 먼저 울린다.
            bool broke = false;
            void OnBroke() => broke = true;
            gauge.OnGaugeBroken += OnBroke;
            var lockOwner = new object();
            try
            {
                gauge.OpenWindow(1f);
                health.AddInvulnerable(lockOwner);
                health.TakeDamage(hit);
                Check(gauge.IsOpen && Mathf.Approximately(gauge.CurrentGauge, gauge.MaxGauge) && !broke, "무적 중 타격은 카운터 게이지를 깎지 않음");
            }
            finally
            {
                health.RemoveInvulnerable(lockOwner);
                gauge.OnGaugeBroken -= OnBroke;
                gauge.CloseWindow();
            }

            // 번쩍임: 본체만 물들이고 시작 전 색으로 되돌린다(자식 로케이터·그림자를 흰색으로 덮지 않음).
            var bodyColor = new Color(.9f, .8f, .7f, 1f);
            var childColor = new Color(.2f, .4f, .6f, .5f);
            body.color = bodyColor;
            child.color = childColor;
            boss.SetVisualFlash(Color.cyan);
            Check(body.color == Color.cyan && child.color == childColor, "번쩍임은 본체 렌더러만");
            boss.ClearVisualFlash();
            Check(body.color == bodyColor && child.color == childColor, "번쩍임 해제는 시작 전 색으로");

            VerifyFacingAndWarp(boss, body);
            VerifySlideDistance(p1, boss);
            VerifySlideDistance(p2, boss);
            VerifyAimLockEdge(p1, p2);
            VerifyTelegraphCleanup(scene);

            var arrow = new GameObject("DirectionIndicator");
            arrow.transform.SetParent(go.transform, false);
            var indicator = arrow.AddComponent<EntityDirectionIndicator>();
            Call(indicator, "Awake");
            Check(indicator.IsActive, "등장 시 로케이터 활성");
            boss.SetHidden(true);
            Check(!indicator.IsActive, "은신 시 하단/화면 밖 로케이터 숨김");
            boss.SetHidden(false);
            Check(indicator.IsActive, "등장 시 로케이터 복구");
            Check(child.enabled && !off.enabled, "은신 해제는 원래 켜져 있던 렌더러만 되켠다");

            // 페이즈 전환 무적과 은신 무적은 소유자가 달라 서로 풀지 않는다. 실제 전환 루틴의 첫 구간(무적 걸기)까지만 돈다.
            var transition = (IEnumerator)typeof(BoneMasterController).GetMethod("Phase2TransitionRoutine", Private).Invoke(boss, null);
            try
            {
                transition.MoveNext();
                Check(health.Invincible, "페이즈 전환 무적");
                boss.SetHidden(true);
                boss.SetHidden(false);
                Check(health.Invincible, "은신 해제가 페이즈 전환 무적을 풀지 않음");
            }
            finally
            {
                (transition as IDisposable)?.Dispose();
                health.RemoveInvulnerable(typeof(BoneMasterController).GetField("_phase2Invulnerable", Private).GetValue(boss));
            }
            Check(!health.Invincible, "전환 소유자를 풀면 무적 해제");

            phase2 = Object.Instantiate(p2);
            // 실제 전환(BoneMasterController.Phase2TransitionRoutine)처럼 Init 으로 컨트롤러를 잡는다. 브레인은 컨트롤러가 없으면 Init 에서 멈추고
            // 그 뒤로는 null 검사 없이 _controller 를 부르므로(A-129), Init 없이 ExecutionRoutine 을 돌리면 NRE 다.
            phase2.Init(boss);
            // 연출/피해 자식 루틴은 여기서는 실행하지 않고 카운터 결과만 주입한다.
            // 실제 ExecutionRoutine의 종료 조건을 검사하므로 성공 수 while로 되돌리면 실패한다.
            CheckExecution(phase2, boss, false);
            CheckExecution(phase2, boss, true);
            Debug.Log($"[BoneMasterCombatCheck] PASS — 집행 횟수대로 종료(전부 실패/성공), 빨강 다단회복/타이밍/종료, 회색, 노랑, 무적 중 게이지 유지, 본체만 번쩍임, 은신(렌더러·무적 소유자), 보이는 방향 폴백, 제자리 Warp 생략, 미끄럼 0/음수, 조준 고정 경계, 전조 일괄 정리. 추첨 회색/노랑/빨강={counts[0]}/{counts[1]}/{counts[2]}");
        }
        finally
        {
            (telegraph as IDisposable)?.Dispose();
            if (gauge != null) Call(gauge, "OnDisable");
            if (boss != null) boss.SetHidden(false);
            if (phase2 != null) Object.DestroyImmediate(phase2);
            EditorSceneManager.ClosePreviewScene(scene);
            UnityEngine.Random.state = randomState;
        }
    }

    // 타격 소리·착지 흔들림은 패턴이 PrepareAttack 에 넘긴 값만 따른다(X22-7). 예전엔 ReleaseAttack 이
    // 스테이트 이름의 "Sweep"/"Prod"/"Jump" 부분 문자열로 골라, Unity 에서 스테이트 이름을 바꾸면 소리가 조용히 빠지거나 바뀌었다.
    // 편집 모드에서는 SoundManager 가 없어 PolishFeedback.SoundPlayed 를 셀 수 없으므로, ReleaseAttack 이 읽는 예약 값을 본다.
    private static void CheckReleaseCues(BoneMasterController boss, BoneMasterController.AttackMotion[] motions)
    {
        var sound = typeof(BoneMasterController).GetField("_releaseSound", Private);
        var landing = typeof(BoneMasterController).GetField("_releaseLanding", Private);
        Check(sound != null && landing != null, "타격 소리·착지 예약 칸(_releaseSound/_releaseLanding)");
        string prod = Array.Find(motions, m => m.state.Contains("Prod")).state;
        foreach (var (state, cue, land, label) in new[]
                 {
                     ("Attack_Sweep", FeedbackCue.BossSweep, false, "휩쓸기 → BossSweep"),
                     (prod, FeedbackCue.BossThrust, false, "찌르기 → BossThrust"),
                     ("Jump_Attack", default(FeedbackCue), true, "내려찍기 → 착지 연출"),
                     // 이름과 소리가 엇갈려도 패턴이 고른 값이 이긴다 = 이름에 기대지 않는다.
                     (prod, FeedbackCue.BossSweep, false, "찌르기 모션에 휩쓸기 소리를 고르면 그 소리"),
                     ("Jump_Attack", default(FeedbackCue), false, "Jump 이름이어도 landing 을 안 주면 착지 연출 없음"),
                 })
        {
            var r = new BossCounterTelegraph.Result();
            boss.PrepareAttack(state, r, cue, land);
            Check(!r.Hijacked && (FeedbackCue)sound.GetValue(boss) == cue && (bool)landing.GetValue(boss) == land, label);
            boss.ReleaseAttack();
        }
    }

    // 조준 고정: CanTrackAim 은 순수 질의이고, 신호(AimLock)는 호출측이 true→false 경계에서 PlayAimLock 으로 한 번 낸다.
    // 0.02초 간격으로 훑어 경계가 정확히 한 번, lockAt(= 예고 - aimLockLeadTime) 바로 그 칸에 있는지 본다.
    // (예전 CombatMovementCheck.CheckAim 의 기본값·경계·프레임률 검사를 Combat 스위트로 옮겼다.)
    private static void VerifyAimLockEdge(BoneMasterAIPatternSO p1, BoneMasterPhase2AIPatternSO p2)
    {
        var track = typeof(BossAIPatternSO).GetMethod("CanTrackAim");
        Check(track != null && track.GetParameters().Length == 2, "CanTrackAim(elapsed, duration) 은 부수효과 없는 순수 질의");
        Check(typeof(BossAIPatternSO).GetMethod("PlayAimLock", BindingFlags.Static | BindingFlags.NonPublic) != null,
            "조준 확정 신호는 PlayAimLock 하나가 낸다");

        foreach (var type in new[] { typeof(BoneMasterAIPatternSO), typeof(BoneMasterPhase2AIPatternSO), typeof(EliteChargerAIPatternSO) })
        {
            var fresh = (BossAIPatternSO)ScriptableObject.CreateInstance(type);
            try
            {
                Check(fresh.aimLockLeadTime == .5f, type.Name + " 기본 조준 고정 0.5초");
                Check(fresh.CanTrackAim(.49f, 1f) && !fresh.CanTrackAim(.5f, 1f), type.Name + " 잠금 경계");
                Check(!fresh.CanTrackAim(0f, .3f) && !fresh.CanTrackAim(0f, .5f), type.Name + " 짧은 예고 처음부터 고정");
                for (int fps = 30; fps <= 120; fps *= 2)
                for (int i = 0; i <= fps; i++)
                    if (i / (float)fps >= .5f) Check(!fresh.CanTrackAim(i / (float)fps, 1f), type.Name + " 프레임률과 무관한 잠금");
            }
            finally { Object.DestroyImmediate(fresh); }
        }

        var elite = ScriptableObject.CreateInstance<EliteChargerAIPatternSO>();
        try
        {
            foreach (var (label, pattern, duration) in new (string, BossAIPatternSO, float)[]
                     {
                         ("1페이즈 휩쓸기", p1, p1.basicAttackWindup),
                         ("2페이즈 휩쓸기", p2, p2.basicAttackWindup),
                         ("엘리트 돌진", elite, elite.normalChargeWindup),
                         ("엘리트 조준 돌진", elite, elite.chargeWindup),
                     })
            {
                const float Step = .02f;
                float lockAt = Mathf.Max(0f, duration - Mathf.Max(0f, pattern.aimLockLeadTime));
                int edges = 0;
                float edgeAt = -1f;
                bool previous = true; // 예고 시작 전에는 '따라감' — 처음부터 고정인 짧은 예고도 첫 칸에서 한 번 잠긴다.
                for (int i = 0; i * Step <= duration + 1e-4f; i++)
                {
                    bool now = pattern.CanTrackAim(i * Step, duration);
                    if (previous && !now) { edges++; edgeAt = i * Step; }
                    previous = now;
                }
                Check(edges == 1 && edgeAt >= lockAt - 1e-4f && edgeAt < lockAt + Step + 1e-4f,
                    $"{label}: 조준 고정 경계 1회 (lockAt {lockAt:0.###}, 실제 {edgeAt:0.###}, {edges}회)");
            }
        }
        finally { Object.DestroyImmediate(elite); }
    }

    // 대상이 없거나 겹치면 보이는 방향(flipX)으로 친다. transform.right 는 늘 +x 라 왼쪽을 보는 보스가 오른쪽을 때렸다.
    // Warp 는 이미 그 자리면 건너뛴다(예고 중 매 프레임 NavMesh 보정·Warp 를 돌리지 않음).
    private static void VerifyFacingAndWarp(BoneMasterController boss, SpriteRenderer body)
    {
        var safeDir = typeof(BossAIPatternSO).GetMethod("SafeDirTo", BindingFlags.Static | BindingFlags.NonPublic);
        Check(safeDir != null, "SafeDirTo 는 BossAIPatternSO 한 벌");
        bool flip = body.flipX;
        try
        {
            body.flipX = false;
            Check((Vector2)safeDir.Invoke(null, new object[] { boss, Vector2.zero, null }) == Vector2.left, "왼쪽을 보면 대상 없음 → 왼쪽");
            body.flipX = true;
            Check((Vector2)safeDir.Invoke(null, new object[] { boss, Vector2.zero, null }) == Vector2.right, "오른쪽을 보면 대상 없음 → 오른쪽");
        }
        finally { body.flipX = flip; }

        var warp = typeof(BossAIPatternSO).GetMethod("Warp", BindingFlags.Static | BindingFlags.NonPublic);
        Check(warp != null, "Warp 는 BossAIPatternSO 한 벌");
        Vector3 start = boss.transform.position;
        try
        {
            warp.Invoke(null, new object[] { boss, start + new Vector3(.001f, 0f, 0f) });
            Check(boss.transform.position == start, "제자리 고정은 이미 그 자리면 Warp 생략");
            warp.Invoke(null, new object[] { boss, start + Vector3.right });
            Check(boss.transform.position == start + Vector3.right, "실제로 밀렸으면 되돌림");
        }
        finally { boss.transform.position = start; }
    }

    // 미끄러질 거리가 0 이하면 벽 캐스트 없이 0. 예전엔 Clamp(벽까지, 0, 음수)가 음수를 돌려줘 뒤로 미끄러졌다.
    // _controller·SlideDistance 는 두 페이즈가 공유하는 BoneMasterBrainBase 한 벌이다(T22). 기반에서 찾아야 접근 수준과 무관하게 잡힌다.
    private static void VerifySlideDistance(BoneMasterBrainBase pattern, BoneMasterController boss)
    {
        var field = typeof(BoneMasterBrainBase).GetField("_controller", Private);
        var slide = typeof(BoneMasterBrainBase).GetMethod("SlideDistance", Private);
        Check(field != null && slide != null, "BoneMasterBrainBase._controller·SlideDistance 존재");
        var saved = field.GetValue(pattern);
        try
        {
            field.SetValue(pattern, boss);
            Check((float)slide.Invoke(pattern, new object[] { Vector2.zero, Vector2.right, 0f }) == 0f, pattern.GetType().Name + " 미끄럼 0 → 0");
            Check((float)slide.Invoke(pattern, new object[] { Vector2.zero, Vector2.right, -1f }) == 0f, pattern.GetType().Name + " 미끄럼 음수 → 0 (뒤로 가지 않음)");
        }
        finally { field.SetValue(pattern, saved); }
    }

    // 텔레그래프 셋을 만들고 CleanupAll 한 번으로 모두 지워지는지 본다(예전 씬 전체 Transform 이름 스캔 대체).
    // 편집 모드라 실제 전조 프리팹(Destroy 예약·코루틴)은 쓰지 않고 시각 전용 빈 BaseHitBox 를 본으로 쓴다.
    private static void VerifyTelegraphCleanup(UnityEngine.SceneManagement.Scene scene)
    {
        var live = (System.Collections.Generic.HashSet<GameObject>)typeof(BoneMasterTelegraphUtil)
            .GetField("Live", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
        var template = new GameObject("TelegraphTemplate").AddComponent<BaseHitBox>();
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(template.gameObject, scene);
        template.destroyOnFinish = false;
        var spawned = new[]
        {
            BoneMasterTelegraphUtil.SpawnLane(null, Vector2.zero, Vector2.right, 3f, 1f, Color.red, template, 0f),
            BoneMasterTelegraphUtil.SpawnEllipse(null, Vector2.zero, 1f, 1f, Color.red, template, 0f),
            BoneMasterTelegraphUtil.SpawnCone(null, Vector2.zero, Vector2.right, 2f, 45f, Color.red),
        };
        foreach (var go in spawned)
        {
            Check(go != null && live.Contains(go), "전조 생성 시 정리 목록 등록: " + (go != null ? go.name : "null"));
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, scene);
        }
        BoneMasterTelegraphUtil.CleanupAll();
        Check(Array.TrueForAll(spawned, go => go == null) && live.Count == 0, "CleanupAll: 레인·타원·부채꼴 모두 제거, 목록 비움");
    }

    private static void CheckExecution(BoneMasterPhase2AIPatternSO phase2, BaseEntity boss, bool success)
    {
        boss.CurrentState = AIState.Skill;
        var routine = (IEnumerator)typeof(BoneMasterPhase2AIPatternSO).GetMethod("ExecutionRoutine", Private)
            .Invoke(phase2, new object[] { boss });
        int attempts = 0, volleys = 0;
        bool ended = false;
        try
        {
            for (int budget = 0; budget < 1000; budget++) // 기회/줄 수를 늘려도 끝까지 돌 만큼. 끝나면 바로 빠진다.
            {
                if (!routine.MoveNext()) { ended = true; break; }
                if (!(routine.Current is IEnumerator nested)) continue;
                if (nested.GetType().Name.Contains("ExecutionLine")) volleys++;
                if (!nested.GetType().Name.Contains("ExecutionStrike")) continue;
                attempts++;
                var result = (BossCounterTelegraph.Result)nested.GetType().GetField("res", Private | BindingFlags.Public).GetValue(nested);
                result.Countered = success;
            }
            int expected = Mathf.Max(1, phase2.executionCounterAttempts);
            Check(ended && attempts == expected && volleys == expected * Mathf.Max(1, phase2.executionLinesPerCycle),
                $"집행 {(success ? "전부 성공" : "전부 실패")}해도 정확히 {expected}회 종료");
        }
        finally { (routine as IDisposable)?.Dispose(); }
    }

    // AIPatternSO.PlayerTarget 은 GameManager 가 없는 씬(편집 모드 검사·미리보기 씬)에서도 불린다.
    // 그때 예외 없이 null 을 돌려줘야 브레인이 Target 없이 대기로 남는다. Instance 를 잠시 비워 그 상황을 만든다.
    private static void VerifyPlayerTargetWithoutGameManager()
    {
        var helper = typeof(AIPatternSO).GetMethod("PlayerTarget", BindingFlags.Static | BindingFlags.NonPublic);
        Check(helper != null && helper.ReturnType == typeof(Transform), "AIPatternSO.PlayerTarget() 공용 타깃 도우미 존재");
        var saved = GameManager.Instance;
        try
        {
            GameManager.Instance = null;
            Check(helper.Invoke(null, null) == null, "GameManager 없음 → PlayerTarget() 은 예외 없이 null");
        }
        finally { GameManager.Instance = saved; }
    }

    // 카운터 게이지 바는 프리팹에서 직접 연결한다(자동 탐색·Resources 스프라이트 폴백 없음).
    private static void VerifyCounterGaugeBar()
    {
        var scene = EditorSceneManager.NewPreviewScene();
        try
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Enemy/Boss/Boss Bone Master.prefab");
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            var bar = go.GetComponentInChildren<CounterGaugeBarUI>(true);
            Check(bar != null, "본마스터 프리팹에 CounterGaugeBarUI 존재");
            var fill = (UnityEngine.UI.Image)typeof(CounterGaugeBarUI).GetField("fillImage", Private).GetValue(bar);
            var gauge = (BossCounterGauge)typeof(CounterGaugeBarUI).GetField("gauge", Private).GetValue(bar);
            Check(fill != null && gauge != null && fill.sprite != null, "카운터 게이지 바의 fillImage·gauge·스프라이트가 프리팹에 연결됨");
            // 프리뷰에서는 자동 OnEnable 이 없으므로 구독을 직접 연다.
            Call(bar, "OnEnable");
            fill.fillAmount = 0f;
            gauge.OpenWindow(10f);
            Check(fill.enabled && Mathf.Approximately(fill.fillAmount, gauge.Ratio), "게이지가 열리면 바가 켜지고 fillAmount = Ratio");
            Call(bar, "OnDisable");
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }

    private static void Call(object target, string method) => target.GetType().GetMethod(method, Private).Invoke(target, null);
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("[BoneMasterCombatCheck] FAIL — " + message);
    }
}
