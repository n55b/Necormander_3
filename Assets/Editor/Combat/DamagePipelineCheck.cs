using System;
using System.Collections;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// 피해 파이프라인(CharacterHealth.ApplyDamage·BaseHitBox 콜백·Projectile·BossCombat 중복 판정)을 실제 컴포넌트로 몬다.
/// PlaytestRegressionCheck.Check()가 Play Mode에서 부른다. Die()가 Destroy를 쓰므로 에디트 모드에서는 돌릴 수 없다.
/// 고정물은 EnemyAIDecisionCheck.CheckComponentLookups와 같은 꼴(Enemy 레이어 루트 + 자식 'CharacterStatStuff'의 CharacterStat)이다.
/// 정적 DamageEventBus 구독은 모두 finally에서 푼다 — 남기면 뒤 검사의 피해 처리에 끼어든다.
/// </summary>
public static class DamagePipelineCheck
{
    private const string Tag = "[DamagePipeline] ";
    private const float Lethal = 1000f;
    private static int passed;

    public static IEnumerator Run()
    {
        passed = 0;
        var attacker = new GameObject("피해 검사 공격자"); // Default 레이어·스탯 없음: 갈래 None, 회피 판정 없음
        try
        {
            FreezeKillKeepsAttacker(attacker);
            var death = ThrowingSubscribersStillKill(attacker);
            while (death.MoveNext()) yield return death.Current;
            BeforeDeathAsksEverySubscriber(attacker);
            ShieldTakesPostDefenseDamage(attacker);
            DeadEnemyLeavesActiveList(attacker);
            HitBoxCallbackOnlyOnLandedHit(attacker);
            var shots = ProjectileSweepsAndHitsOnce(attacker);
            while (shots.MoveNext()) yield return shots.Current;
            BossAreaHitsEachBodyOnce(attacker);
        }
        finally { Object.Destroy(attacker); }
        Debug.Log($"{Tag}PASS: {passed} checks");
    }

    // ── 고정물 ─────────────────────────────────────────────────────────

    private static CharacterHealth Enemy(string name, Vector2 at, bool collider = false)
    {
        var root = new GameObject(name) { layer = Layers.Enemy };
        root.transform.position = at;
        if (collider) root.AddComponent<BoxCollider2D>().size = Vector2.one;
        var stuff = new GameObject("CharacterStatStuff");
        stuff.transform.SetParent(root.transform, false);
        stuff.AddComponent<SpriteRenderer>(); // 피격 섬광 대상(없으면 CharacterVisualFeedback 이 경고를 남긴다)
        var stat = stuff.AddComponent<CharacterStat>(); // RequireComponent로 CharacterStatus·CharacterHealth가 같이 붙는다.
        stat.Setup();
        return stat.Health;
    }

    /// <summary>Player 레이어 몸. 사망시키지 않는다(Die가 GameManager.Gameover를 부른다).</summary>
    private static CharacterHealth PlayerBody(string name, Vector2 at, Vector2 size)
    {
        var body = new GameObject(name, typeof(Rigidbody2D), typeof(BoxCollider2D), typeof(SpriteRenderer)) { layer = Layers.Player };
        body.transform.position = at;
        var rb = body.GetComponent<Rigidbody2D>();
        rb.gravityScale = 0; rb.constraints = RigidbodyConstraints2D.FreezeAll;
        body.GetComponent<BoxCollider2D>().size = size;
        var stat = body.AddComponent<CharacterStat>();
        stat.Setup();
        return stat.Health;
    }

    private static void Discard(Component c)
    {
        if (c != null) Object.Destroy(c.transform.root.gameObject);
    }

    // ── X16-1b: 막타로 죽은 빙결 대상은 파쇄 자해로 죽지 않는다 ─────────

    private static void FreezeKillKeepsAttacker(GameObject attacker)
    {
        var health = Enemy("빙결 막타 대상", new Vector2(-300, 0));
        var status = health.Stat.Status;
        status.ApplyStatus(StatusType.Freeze, 2f);
        Require(status.HasStatus(StatusType.Freeze), "빙결 고정물 준비");
        bool shattered = false; GameObject killer = null; bool died = false;
        Action<StatusVisual> popped = v => shattered |= v == StatusVisual.FreezeBreak;
        Action<CharacterHealth, DamageInfo> onDied = (target, info) => { if (target == health) { died = true; killer = info.attacker; } };
        status.OnDebuffPopped += popped;
        DamageEventBus.OnEntityDied += onDied;
        try { health.TakeDamage(new DamageInfo(Lethal, DamageType.Physical, attacker)); }
        finally { DamageEventBus.OnEntityDied -= onDied; status.OnDebuffPopped -= popped; Discard(health); }
        Require(died && killer == attacker, "빙결 대상의 막타는 공격자를 잃지 않는다");
        Require(!shattered, "막타로 죽은 빙결 대상은 파쇄 팝업을 띄우지 않는다");
    }

    // ── X16-1c: 구독자가 예외를 내도 체력 0 대상은 죽는다 ────────────────

    private static IEnumerator ThrowingSubscribersStillKill(GameObject attacker)
    {
        var health = Enemy("예외 구독 대상", new Vector2(-300, 10));
        var body = health.gameObject; // 루트에 BaseEntity가 없으면 Die는 CharacterStatStuff 자신을 지운다.
        var root = health.transform.root.gameObject;
        Action<CharacterHealth, DamageInfo> onDied = (target, _) => { if (target == health) throw new InvalidOperationException("검사용 OnEntityDied 예외"); };
        Action<float> onTaken = _ => throw new InvalidOperationException("검사용 OnDamageTaken 예외");
        DamageEventBus.OnEntityDied += onDied;
        health.OnDamageTaken += onTaken;
        bool threw = false;
        try { health.TakeDamage(new DamageInfo(Lethal, DamageType.Physical, attacker)); }
        catch (InvalidOperationException) { threw = true; }
        finally { DamageEventBus.OnEntityDied -= onDied; health.OnDamageTaken -= onTaken; }
        Require(threw, "구독자 예외는 숨기지 않고 호출자까지 올라간다");
        Require(health.IsDead, "구독자가 예외를 내도 체력 0 대상은 사망 처리된다");
        yield return null;
        Require(body == null, "구독자 예외 뒤에도 사망한 몸이 다음 프레임에 지워진다");
        Object.Destroy(root);
    }

    // ── X16-1d: OnBeforeDeath는 모든 구독자를 묻는다 ─────────────────────

    private static void BeforeDeathAsksEverySubscriber(GameObject attacker)
    {
        var health = Enemy("사망 취소 대상", new Vector2(-300, 20));
        try
        {
            health.OnBeforeDeath += _ => true;  // 페이즈 전환처럼 사망을 취소하는 구독자
            health.OnBeforeDeath += _ => false; // 관심 없는 구독자가 뒤에 붙어도
            health.TakeDamage(new DamageInfo(Lethal, DamageType.Physical, attacker));
            Require(!health.IsDead, "OnBeforeDeath 구독자 하나라도 취소하면 죽지 않는다");
        }
        finally { Discard(health); }
    }

    // ── X16-1e: 보호막은 방어 적용 뒤의 피해를 흡수한다 ──────────────────

    private static void ShieldTakesPostDefenseDamage(GameObject attacker)
    {
        var health = Enemy("보호막 대상", new Vector2(-300, 30));
        try
        {
            health.Stat.SetCurrentDef(50);
            var status = health.Stat.Status;
            status.AddShield(100, 10);
            float hp = health.CurHP;
            int shown = -1;
            Action<int, DamageType, string, bool> popup = (amount, _, kind, __) => { if (kind == "Shield") shown = amount; };
            health.TakeDamageEvent += popup;
            health.TakeDamage(new DamageInfo(50, DamageType.Physical, attacker));
            health.TakeDamageEvent -= popup;
            Require(Mathf.Approximately(status.TotalShield, 75f) && Mathf.Approximately(health.CurHP, hp),
                $"방어 50% 뒤 25만 보호막이 흡수 (보호막 {status.TotalShield}, 체력 {hp}->{health.CurHP})");
            Require(shown == 25, $"보호막 팝업은 방어 뒤 흡수량을 보인다 ({shown})");
        }
        finally { Discard(health); }
    }

    // ── X16-1g: 죽은 적은 그 순간 ActiveEnemies에서 빠진다 ────────────────

    private static void DeadEnemyLeavesActiveList(GameObject attacker)
    {
        var health = Enemy("활성 목록 대상", new Vector2(-300, 40));
        var status = health.Stat.Status;
        Require(CharacterStatus.ActiveEnemies.Contains(status), "살아 있는 적은 ActiveEnemies에 있다");
        bool registeredAtDeath = false;
        Action<CharacterHealth, DamageInfo> onDied = (target, _) => { if (target == health) registeredAtDeath = CharacterStatus.ActiveEnemies.Contains(status); };
        DamageEventBus.OnEntityDied += onDied;
        try { health.TakeDamage(new DamageInfo(Lethal, DamageType.Physical, attacker)); }
        finally { DamageEventBus.OnEntityDied -= onDied; }
        Require(registeredAtDeath, "OnEntityDied 구독자(역병 전이)는 아직 등록된 대상을 본다");
        Require(!CharacterStatus.ActiveEnemies.Contains(status), "막타 직후 ActiveEnemies에서 빠진다(Destroy를 기다리지 않음)");
        status.enabled = false; status.enabled = true; // 시체가 다시 켜져도
        Require(!CharacterStatus.ActiveEnemies.Contains(status), "죽은 대상은 다시 켜져도 등록되지 않는다");
        Discard(health);
    }

    // ── X16-2a: onHitEnemy는 실제로 맞았을 때만 ───────────────────────────

    private static void HitBoxCallbackOnlyOnLandedHit(GameObject attacker)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<BaseHitBox>("Assets/Prefabs/Effect/Combat/Skills/TelegraphHitbox Prefab.prefab");
        Require(prefab != null, "TelegraphHitbox Prefab 로드");
        var health = Enemy("히트박스 대상", new Vector2(-300, 50), collider: true);
        var box = Object.Instantiate(prefab, health.transform.root.position, Quaternion.identity);
        try
        {
            int calls = 0;
            box.Init(new DamageInfo(1, DamageType.Physical, attacker), Layers.EnemyMask, 5f, 0f, isAlly: true, onHitEnemy: _ => calls++);
            box.SetManualHitOnly(true);
            Physics2D.SyncTransforms();
            health.Invincible = true;
            box.PulseDamageOverlapping();
            Require(calls == 0, $"무적 대상에게는 onHitEnemy가 오지 않는다 ({calls})");
            health.Invincible = false;
            box.PulseDamageOverlapping();
            Require(calls == 1, $"맞은 대상에게는 onHitEnemy가 한 번 온다 ({calls})");
        }
        finally { Object.Destroy(box.gameObject); Discard(health); }
    }

    // ── X16-3a: 투사체는 빠르게 날아도 관통하지 않고, 한 번만 맞힌다 ────────

    private static IEnumerator ProjectileSweepsAndHitsOnce(GameObject attacker)
    {
        var arrowPrefab = AssetDatabase.LoadAssetAtPath<Projectile>("Assets/Prefabs/Effect/Combat/Skills/Projectiles/Archer Projectile.prefab");
        var potPrefab = AssetDatabase.LoadAssetAtPath<TrapBombBarrel>("Assets/Prefabs/Traps/TrapBombBarrel.prefab");
        Require(arrowPrefab != null && potPrefab != null, "화살·항아리 프리팹 로드");
        var shooter = new GameObject("화살 사수") { layer = Layers.Enemy };
        float previousStep = Time.captureDeltaTime;
        Time.captureDeltaTime = 1f / 30f; // 30fps: 300u/s 화살은 한 프레임에 10u를 간다(1×0.2 몸·0.2 벽보다 훨씬 길다).
        try
        {
            // (a) 얇은 몸을 향한 고속 화살
            Vector2 a = new Vector2(-400, 0);
            var body = PlayerBody("화살 표적", a + Vector2.up * 3, new Vector2(1, .2f));
            Physics2D.SyncTransforms();
            var arrow = Object.Instantiate(arrowPrefab, a, Quaternion.identity);
            arrow.Init(a + Vector2.up * 3, 5, Layers.PlayerMask, shooter, 300, 2);
            for (float end = Time.realtimeSinceStartup + 1f; arrow != null && Time.realtimeSinceStartup < end;) yield return null;
            Require(body.CurHP < body.MaxHP, $"30fps 고속 화살이 1×0.2 몸을 뚫고 지나가지 않는다 (체력 {body.CurHP})");
            if (arrow != null) Object.Destroy(arrow.gameObject);
            Discard(body);

            // (b) 얇은 벽
            Vector2 b = new Vector2(-400, 20);
            var wall = new GameObject("얇은 벽", typeof(BoxCollider2D)) { layer = Layers.Wall };
            wall.transform.position = b + Vector2.up * 3;
            wall.GetComponent<BoxCollider2D>().size = new Vector2(4, .2f);
            Physics2D.SyncTransforms();
            arrow = Object.Instantiate(arrowPrefab, b, Quaternion.identity);
            arrow.Init(b + Vector2.up * 6, 5, Layers.PlayerMask, shooter, 300, 2);
            float farthest = b.y;
            for (float end = Time.realtimeSinceStartup + .5f; arrow != null && Time.realtimeSinceStartup < end;)
            {
                farthest = Mathf.Max(farthest, arrow.transform.position.y);
                yield return null;
            }
            // 화살 충돌체는 피벗보다 0.53 뒤에 있어 벽에 닿은 순간 피벗은 벽을 0.3쯤 넘는다. 관통하면 한 프레임에 10u를 간다.
            Require(arrow == null && farthest < wall.transform.position.y + 1f, $"고속 화살은 얇은 벽에서 사라진다 (도달 y {farthest - b.y:0.00}, 벽 3)");
            if (arrow != null) Object.Destroy(arrow.gameObject);
            Object.Destroy(wall);

            // (c) 항아리와 표적에 겹쳐 생성: 둘 중 하나만 맞는다
            Vector2 c = new Vector2(-400, 40);
            var pot = Object.Instantiate(potPrefab, c, Quaternion.identity);
            var target = PlayerBody("겹친 표적", c, Vector2.one);
            Physics2D.SyncTransforms();
            arrow = Object.Instantiate(arrowPrefab, c, Quaternion.identity);
            arrow.Init(c + Vector2.right * 5, 5, Layers.PlayerMask, shooter, 10, 2);
            int struck = (pot.IsDead ? 1 : 0) + (target.CurHP < target.MaxHP ? 1 : 0);
            Require(struck == 1, $"겹쳐 생성된 화살은 항아리·표적 중 하나만 맞힌다 (항아리 {pot.IsDead}, 표적 {target.CurHP})");
            if (arrow != null) Object.Destroy(arrow.gameObject);
            Object.Destroy(pot.gameObject);
            Discard(target);
        }
        finally
        {
            Time.captureDeltaTime = previousStep;
            Object.Destroy(shooter);
        }
    }

    // ── X16-4a: 보스 범위 판정은 충돌체가 둘인 몸도 한 번만 때린다 ──────────

    private static void BossAreaHitsEachBodyOnce(GameObject attacker)
    {
        Vector2 at = new Vector2(-500, 0);
        var health = PlayerBody("충돌체 둘 표적", at, Vector2.one);
        var child = new GameObject("두 번째 충돌체", typeof(BoxCollider2D)) { layer = Layers.Player };
        child.transform.SetParent(health.transform, false);
        child.GetComponent<BoxCollider2D>().size = new Vector2(.5f, .5f);
        Physics2D.SyncTransforms();
        var info = new DamageInfo(5, DamageType.Physical, attacker);
        try
        {
            void Expect(string label, Action deal)
            {
                health.SetHP(100);
                deal();
                Require(Mathf.Approximately(health.CurHP, 95), $"{label}: 충돌체 둘인 몸도 한 번만 맞는다 (체력 {health.CurHP})");
            }
            Expect("DealCircle", () => BossCombat.DealCircle(at, 1f, Layers.PlayerMask, info));
            Expect("DealLane", () => BossCombat.DealLane(at + Vector2.left * 2, Vector2.right, 4f, 1f, Layers.PlayerMask, info));
            Expect("DealCone", () => BossCombat.DealCone(at + Vector2.left, Vector2.right, 2f, 45f, Layers.PlayerMask, info));
            Expect("DealEllipse", () => BossCombat.DealEllipse(at, 1f, 1f, Layers.PlayerMask, info));
        }
        finally { Discard(health); }
    }

    private static void Require(bool success, string message)
    {
        if (!success) throw new Exception(Tag + "FAIL: " + message);
        passed++; Debug.Log(Tag + "OK: " + message);
    }
}
