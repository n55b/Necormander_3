using System;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

public static class EnemyAIDecisionCheck
{
    private const BindingFlags InstanceField = BindingFlags.Instance | BindingFlags.NonPublic;
    private const string PatternPath = "Assets/SOData/Enemy/Enemy AI Patterns/";

    [MenuItem("Tools/Combat/Verify Enemy AI Decisions")]
    public static void Run()
    {
        Check(EnemyAIDecisions.StandardState(AIState.Follow, false, true, false, 2f, 2f, 2f, true)
            == AIState.Attack, "normal attack includes the range boundary");
        Check(EnemyAIDecisions.StandardState(AIState.Follow, false, true, true, 2f, 2f, 3f, true)
            == AIState.Idle, "escort keeps distance even with attack ready");
        Check(EnemyAIDecisions.Follow(true, false, false) == EnemyFollowAction.Wait, "ranged cooldown waits outside retreat range");
        Check(EnemyAIDecisions.Follow(true, true, false) == EnemyFollowAction.ContinueRetreat, "an active retreat path is preserved");
        Check(EnemyAIDecisions.Follow(true, true, true) == EnemyFollowAction.BeginRetreat, "an arrived retreat can request a new path");
        Check(EnemyAIDecisions.Follow(false, true, true) == EnemyFollowAction.Chase, "ready ranged and melee enemies chase");
        Check(EnemyAIDecisions.Elite(false, true, true) == EliteAction.None, "elite does not restart an active basic attack");
        Check(EnemyAIDecisions.Elite(true, false, true) == EliteAction.Special, "elite special wins when both attacks are ready");
        Check(EnemyAIDecisions.Elite(false, false, true) == EliteAction.BasicAttack, "elite basic attack is used before the special is due");
        Check(EnemyAIDecisions.Elite(false, false, false) == EliteAction.Chase, "elite chases while neither attack is due");
        Check(EnemyAIDecisions.BoneMasterPhaseTwo(false, false, true) == AIState.Skill, "phase two opens with execution inside range during recovery");
        CheckComponentLookups();
        CheckLayerMasks();
        CheckSlamReach();

        var scene = EditorSceneManager.NewPreviewScene();
        var standard = LoadPattern<ChargerAIPatternSO>("Enemy Charger Pattern.asset");
        var phaseOne = LoadPattern<BoneMasterAIPatternSO>("Boss/Bone Master AI Pattern.asset");
        var phaseTwo = LoadPattern<BoneMasterPhase2AIPatternSO>("Boss/Bone Master Phase 2 AI Pattern.asset");
        try
        {
            var go = new GameObject("AI decision fixture");
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, scene);
            go.AddComponent<SpriteRenderer>();
            var entity = go.AddComponent<BoneMasterController>();
            var stats = go.AddComponent<CharacterStat>();
            typeof(BaseEntity).GetField("_stats", InstanceField).SetValue(entity, stats);
            var target = new GameObject("Target");
            target.transform.SetParent(go.transform);

            standard.Init(entity);
            CheckTransition(standard, entity, AIState.Idle, "normal enemy without a target");
            entity.Target = target.transform;
            target.transform.position = Vector3.right * (stats.ATKRANGE + 1f);
            CheckTransition(standard, entity, AIState.Follow, "normal enemy pursues outside attack range");
            target.transform.position = Vector3.right * .5f;
            entity.AtkTimer = 0f;
            CheckTransition(standard, entity, AIState.Follow, "normal enemy pursues during cooldown");
            entity.AtkTimer = stats.AttackInterval;
            CheckTransition(standard, entity, AIState.Attack, "normal enemy attacks when its cooldown ends");
            entity.IsAttacking = true;
            entity.Target = null;
            CheckTransition(standard, entity, AIState.Attack, "normal attack retains the state until completion");
            entity.IsAttacking = false;

            phaseOne.Init(entity);
            entity.Target = target.transform;
            SetField(phaseOne, "_activationTime", Time.time + 1f);
            CheckTransition(phaseOne, entity, AIState.Idle, "phase one honors its spawn delay");
            SetField(phaseOne, "_activationTime", Time.time - 1f);
            SetField(phaseOne, "_specialLockUntil", Time.time + 1f);
            CheckTransition(phaseOne, entity, AIState.Follow, "phase one chases during recovery even in range");
            SetField(phaseOne, "_specialLockUntil", Time.time - 1f);
            target.transform.position = Vector3.right * (phaseOne.engageRange + 1f);
            CheckTransition(phaseOne, entity, AIState.Follow, "phase one chases outside its engage radius before timeout");
            SetField(phaseOne, "_chaseStartTime", Time.time - phaseOne.chaseTimeLimit - 1f);
            CheckTransition(phaseOne, entity, AIState.Attack, "phase one can attack outside range after the chase timeout");

            phaseTwo.Init(entity);
            entity.Target = target.transform;
            target.transform.position = Vector3.right * (phaseTwo.engageRange + 1f);
            CheckTransition(phaseTwo, entity, AIState.Follow, "phase two never opens execution outside range");
            SetField(phaseTwo, "_executionDone", true);
            SetField(phaseTwo, "_specialLockUntil", Time.time - 1f);
            CheckTransition(phaseTwo, entity, AIState.Follow, "phase two continues chasing outside range after recovery");
            target.transform.position = Vector3.right * phaseTwo.engageRange;
            SetField(phaseTwo, "_specialLockUntil", Time.time + 1f);
            CheckTransition(phaseTwo, entity, AIState.Follow, "phase two honors recovery after execution");
            SetField(phaseTwo, "_specialLockUntil", Time.time - 1f);
            CheckTransition(phaseTwo, entity, AIState.Attack, "phase two resumes attacks at the engage boundary");
        }
        finally
        {
            Object.DestroyImmediate(standard);
            Object.DestroyImmediate(phaseOne);
            Object.DestroyImmediate(phaseTwo);
            EditorSceneManager.ClosePreviewScene(scene);
        }

        Debug.Log("[EnemyAIDecisionCheck] ALL CHECKS PASSED");
    }

    // X10-0b: 에디터의 GetComponent<T>()는 없는 컴포넌트에 '가짜 null'(살아 있는 C# 객체)을 돌려줘서
    // GetComponent 뒤에 붙인 `??`가 부모·자식 탐색으로 넘어가지 않았다. 그러면 에디터만
    // 빌드와 다른 갈래를 탄다(적 등급·회피·공격 스탯·BossCombat 키·HUD 모션). 적 프리팹처럼 스탯을
    // 자식 'CharacterStatStuff'에 단 구조로 빌드와 같은 결과가 나오는지 본다.
    // AddComponent는 편집 모드라 Awake·OnEnable이 돌지 않는다. 실패해도 씬에 남지 않게 숨김 객체로 만든다.
    private static void CheckComponentLookups()
    {
        var root = new GameObject("Lookup fixture") { hideFlags = HideFlags.HideAndDontSave, layer = Layers.Enemy };
        var hud = new GameObject("Lookup HUD", typeof(RectTransform)) { hideFlags = HideFlags.HideAndDontSave };
        try
        {
            root.AddComponent<SpriteRenderer>();
            root.AddComponent<EnemyController>();
            var stuff = new GameObject("CharacterStatStuff") { hideFlags = HideFlags.HideAndDontSave };
            stuff.transform.SetParent(root.transform);
            stuff.AddComponent<CharacterStat>(); // RequireComponent로 CharacterStatus·CharacterHealth가 같이 붙는다.
            stuff.GetComponent<CharacterStatus>().Tier = EnemyTier.Elite;
            // 스탯 없는 판정 오브젝트(자식 콜라이더): 조회는 부모 쪽 BaseEntity 루트로 올라가야 한다.
            var hit = new GameObject("Hit") { hideFlags = HideFlags.HideAndDontSave, layer = Layers.Default };
            hit.transform.SetParent(stuff.transform);
            var hitCollider = hit.AddComponent<BoxCollider2D>();

            Check(CharacterHealth.ResolveCategoryFromAttacker(root) == DamageCategory.EnemyElite,
                "an enemy root resolves the elite tier from its stat child");
            Check(SkillCombatUtil.ResolveEntityTransform(hitCollider) == root.transform,
                "a child collider resolves the BaseEntity root (BossCombat lane key)");

            HudMotionElement.Attach((RectTransform)hud.transform, 0f);
            Check(hud.TryGetComponent<HudMotionElement>(out _), "HudMotionElement.Attach adds the component");
        }
        finally
        {
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(hud);
        }
    }

    // T25: 적 패턴이 문자열 GetMask 대신 쓰는 Layers 상수. 레이어 이름이 바뀌면 GetMask 는 그 이름을 조용히 빼므로 0이 아닌지도 본다.
    private static void CheckLayerMasks()
    {
        Check(Layers.WallObjectMask == LayerMask.GetMask("Wall", "Object") && Layers.WallObjectMask != 0,
            "Layers.WallObjectMask equals GetMask(Wall, Object)");
        Check(Layers.PlayerAndDashMask == LayerMask.GetMask("Player", "Player_Dash") && Layers.PlayerAndDashMask != 0,
            "Layers.PlayerAndDashMask equals GetMask(Player, Player_Dash)");
    }

    // X19-5: 엘리트 바닥 충격파는 보스 위치에서 방의 가장 먼 모서리까지 닿아야 한다.
    // 옛 식(방 중심 기준 max(halfX, halfY) × 1.15)은 보스가 한쪽 벽에 붙으면 반대편 모서리가 안전지대였다.
    private static void CheckSlamReach()
    {
        var room = new Bounds(Vector3.zero, new Vector3(30f, 20f, 0f));
        var nearWall = new Vector2(room.min.x + 5f, 0f);
        float farCorner = Vector2.Distance(nearWall, new Vector2(room.max.x, room.max.y));
        Check(EliteChargerAIPatternSO.SlamReach(room, nearWall, .9f) >= farCorner,
            $"slam reaches the far corner from beside a wall (need {farCorner:0.0})");
        float halfDiagonal = ((Vector2)room.extents).magnitude;
        Check(EliteChargerAIPatternSO.SlamReach(room, room.center, .9f) >= halfDiagonal,
            $"slam from the room center reaches every corner (need {halfDiagonal:0.0})");
    }

    private static T LoadPattern<T>(string path) where T : AIPatternSO
    {
        var asset = AssetDatabase.LoadAssetAtPath<T>(PatternPath + path);
        Check(asset != null, $"load {path}");
        return Object.Instantiate(asset);
    }

    private static void SetField(object target, string name, object value)
        => target.GetType().GetField(name, InstanceField).SetValue(target, value);

    private static void CheckTransition(AIPatternSO pattern, BaseEntity entity, AIState expected, string label)
    {
        pattern.GetType().GetMethod("UpdateStateTransitions", InstanceField).Invoke(pattern, new object[] { entity });
        Check(entity.CurrentState == expected, $"{label} (expected {expected}, got {entity.CurrentState})");
    }

    private static void Check(bool condition, string label)
    {
        if (!condition) throw new InvalidOperationException("[EnemyAIDecisionCheck] FAIL: " + label);
        Debug.Log("[EnemyAIDecisionCheck] PASS: " + label);
    }
}
