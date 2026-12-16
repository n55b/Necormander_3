using System;
using System.Collections;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// 피해 파이프라인(CharacterHealth.TakeDamage·BaseHitBox 콜백·Projectile·BossCombat 중복 판정·넉백 방향·적중 감속)을 실제 컴포넌트로 몬다.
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
            TakeDamageReportsLandingAndPopupKind(attacker);
            LookupsResolveTheSameBody();
            DeadEnemyLeavesActiveList(attacker);
            HitBoxCallbackOnlyOnLandedHit(attacker);
            var shots = ProjectileSweepsAndHitsOnce(attacker);
            while (shots.MoveNext()) yield return shots.Current;
            BossAreaHitsEachBodyOnce(attacker);
            var push = DashKnockbackFollowsDashDirection(attacker);
            while (push.MoveNext()) yield return push.Current;
            var slow = EnemyHitSlowComesFromData();
            while (slow.MoveNext()) yield return slow.Current;
            DeathSoundComesFromData();
            HitBoxActivateCuePlaysOnce();
            var reuse = ReusedHitBoxHitsAgain(attacker);
            while (reuse.MoveNext()) yield return reuse.Current;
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

    /// <summary>EnemyController 몸(Rigidbody2D + 자식 'CharacterStatStuff' 스탯). AI 는 끈다 — 검사가 직접 때린다.
    /// data 를 주면 스폰처럼 Initialize 해서 스탯·브레인 클론을 만든다.</summary>
    private static EnemyController Entity(string name, Vector2 at, EnemyMinionDataSO data = null)
    {
        var root = new GameObject(name);
        root.transform.position = at;
        root.AddComponent<Rigidbody2D>().gravityScale = 0f;
        var stuff = new GameObject("CharacterStatStuff");
        stuff.transform.SetParent(root.transform, false);
        stuff.AddComponent<SpriteRenderer>();
        stuff.AddComponent<CharacterStat>(); // EnemyController.Awake 가 자식 스탯을 찾아 Setup 하므로 먼저 붙인다
        var entity = root.AddComponent<EnemyController>();
        entity.enabled = false;
        if (data != null) entity.Initialize(data);
        return entity;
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
            Action<int, DamageType, DamagePopupKind, bool> popup = (amount, _, kind, __) => { if (kind == DamagePopupKind.Shield) shown = amount; };
            health.TakeDamageEvent += popup;
            health.TakeDamage(new DamageInfo(50, DamageType.Physical, attacker));
            health.TakeDamageEvent -= popup;
            Require(Mathf.Approximately(status.TotalShield, 75f) && Mathf.Approximately(health.CurHP, hp),
                $"방어 50% 뒤 25만 보호막이 흡수 (보호막 {status.TotalShield}, 체력 {hp}->{health.CurHP})");
            Require(shown == 25, $"보호막 팝업은 방어 뒤 흡수량을 보인다 ({shown})");
        }
        finally { Discard(health); }
    }

    // ── X16-7a·X26-3: 피해 입구는 TakeDamage 하나, 맞았는지를 돌려준다. 팝업 종류는 popupText 가 아니라 판정이 정한다 ──
    // 옛 FloatingTextSpawner 는 popupText 문자열로 스타일을 골라, 출처 이름이 'Shield'·'MISS' 인 피해가 보호막·회피 색으로 그려졌다.

    private static void TakeDamageReportsLandingAndPopupKind(GameObject attacker)
    {
        var health = Enemy("입구 대상", new Vector2(-300, 60));
        var striker = Enemy("회피 검사 공격자", new Vector2(-300, 62)); // 루트에 넘기면 자식 스탯을 찾아 명중 판정을 한다
        object evade = new object();
        var kinds = new System.Collections.Generic.List<DamagePopupKind>();
        Action<int, DamageType, DamagePopupKind, bool> popup = (_, __, kind, ___) => kinds.Add(kind);
        health.TakeDamageEvent += popup;
        try
        {
            health.Invincible = true;
            Require(!health.TakeDamage(new DamageInfo(1, DamageType.Physical, attacker)), "무적 대상의 TakeDamage 는 false");
            health.Invincible = false;
            Require(health.TakeDamage(new DamageInfo(1, DamageType.Physical, attacker, 1f, "Shield")) && kinds.Count == 1 && kinds[0] == DamagePopupKind.Hit,
                $"출처 이름이 'Shield' 여도 보호막 없는 명중은 Hit 팝업 ({string.Join(",", kinds)})");
            kinds.Clear();
            health.Stat.Mods.AddFlat(evade, StatType.Evasion, 1f);
            var basic = new DamageInfo(1, DamageType.Physical, striker.transform.root.gameObject, category: DamageCategory.BasicAttack);
            Require(!health.TakeDamage(basic) && kinds.Count == 1 && kinds[0] == DamagePopupKind.Miss,
                $"회피한 평타는 false + Miss 팝업 ({string.Join(",", kinds)})");
            health.Stat.Mods.RemoveSource(evade);
            kinds.Clear();
            // 아이템 피격 무효: 1회를 쓰고 false, 숫자 0 대신 Block('막음') 팝업(F1, 2026-12-09).
            float hp = health.CurHP;
            health.SetHitBlocks(1);
            Require(!health.TakeDamage(new DamageInfo(5, DamageType.Physical, attacker)) && kinds.Count == 1 && kinds[0] == DamagePopupKind.Block
                    && health.HitBlocks == 0 && Mathf.Approximately(health.CurHP, hp),
                $"피격 무효는 false + Block 팝업, 1회 소모, 체력 그대로 ({string.Join(",", kinds)}, 남은 {health.HitBlocks}, 체력 {hp}->{health.CurHP})");
        }
        finally { health.TakeDamageEvent -= popup; Discard(health); Discard(striker); }
    }

    // ── X19-10: 충돌체·공격자에서 체력·스탯·상태를 찾는 규칙은 SkillCombatUtil.Find 하나다 ──
    // 예전엔 같은 조회가 세 가지 순서로 스무 곳에 있었다(2026-11-17 CharacterStat 루트 조회 버그가 그중 하나).
    // 적 프리팹은 충돌체·BaseEntity 를 루트에, 스탯 3종을 자식 CharacterStatStuff 에 둔다. 플레이어 고정물은 한 오브젝트에 다 있다.

    private static void LookupsResolveTheSameBody()
    {
        var rooted = Enemy("루트 충돌체 대상", new Vector2(-300, 70), collider: true);
        var entity = Entity("자식 충돌체 대상", new Vector2(-300, 80));
        var player = PlayerBody("플레이어 몸 대상", new Vector2(-300, 90), Vector2.one);
        try
        {
            var childCollider = entity.Stats.gameObject.AddComponent<BoxCollider2D>();
            var rootCollider = rooted.transform.root.GetComponent<Collider2D>();
            Require(rootCollider != null && SkillCombatUtil.Find<CharacterHealth>(rootCollider) == rooted
                && SkillCombatUtil.Find<CharacterStatus>(rootCollider, true) == rooted.Stat.Status,
                "루트 충돌체에서 자식 CharacterStatStuff 의 체력·상태를 찾는다");
            Require(SkillCombatUtil.Find<CharacterHealth>(childCollider) == entity.Stats.Health
                && SkillCombatUtil.Find<BaseEntity>(childCollider) == entity,
                "자식 충돌체에서 자기 체력과 루트 BaseEntity 를 찾는다");
            Require(SkillCombatUtil.Find<CharacterHealth>(player.GetComponent<Collider2D>()) == player, "플레이어 몸 충돌체에서 자기 체력을 찾는다");
            foreach (var health in new[] { rooted, entity.Stats.Health, player })
                Require(health.Stat.Status.Health == health, $"{health.transform.root.name}: CharacterStatus.Health 는 같은 체력이다");
        }
        finally { Discard(rooted); Discard(entity); Discard(player); }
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

    // ── X16-2b: 대시 넉백은 대시 방향으로 민다 ────────────────────────────────
    // 예전엔 대시 히트박스의 onHit 람다가 CharacterHealth 넉백 뒤에 ApplyKnockback 을 한 번 더 불렀다(공격 취소·경직 두 번).
    // 이제 방향은 DamageInfo.knockbackDir 로 실어 CharacterHealth 한 곳에서 민다. 공격자가 위에 있으니 방사형이면 아래로 밀린다.
    // 속도 크기로는 '한 번'을 잴 수 없다: ApplyKnockback 이 충격 전에 속도를 0으로 지우므로 두 번 밀어도 마지막 한 번만 남는다.
    // ponytail: '한 번만 민다'는 자동 검사가 없다 — 실제 경로(MeleeDodgeController.SpawnSummonDashHitBox 의 onHit = null)는
    // 플레이어·소환수가 있어야 몰 수 있다. 람다를 되살리면 이 검사는 초록으로 남으니, 대시 히트박스에 onHit 을 붙일 때 함께 본다.

    private static IEnumerator DashKnockbackFollowsDashDirection(GameObject attacker)
    {
        var entity = Entity("대시 넉백 대상", new Vector2(-600, 0));
        var rb = entity.GetComponent<Rigidbody2D>();
        attacker.transform.position = new Vector2(-600, 3);
        try
        {
            var info = new DamageInfo(1, DamageType.Physical, attacker, causesHitstun: true, knockbackForce: 5f, category: DamageCategory.DashAttack);
            info.knockbackDir = Vector2.right;
            entity.Stats.Health.TakeDamage(info);
            yield return new WaitForFixedUpdate(); // 충격량은 다음 물리 단계에서 속도가 된다
            Vector2 v = rb.linearVelocity;
            Require(v.x > 0f && Mathf.Abs(v.y) < .1f, $"대시 넉백은 공격자 반대쪽이 아니라 대시 방향으로 민다 (속도 {v})");
        }
        finally { attacker.transform.position = Vector3.zero; Discard(entity); }
    }

    // ── X16-5a: 적중 감속은 적 데이터에서 온다(공격자 패턴 종류를 보지 않는다) ─────
    // 옛 CharacterHealth 는 공격자 브레인이 DualSplitAIPatternSO 면 그 패턴의 감속을 걸었다. 그래서 (c)가 예전엔 실패한다.

    private static readonly (string asset, float slow, float seconds)[] SlowData =
    {
        ("Monster LionMask", .5f, 3f), ("Enemy Small Lion", .3f, 2f), ("Enemy Small Mask", .3f, 2f),
    };

    private static IEnumerator EnemyHitSlowComesFromData()
    {
        // (a) 사자탈 패턴(큰 0.5/3, 작은 0.3/2)에서 옮긴 값이 그대로다.
        foreach (var (asset, slow, seconds) in SlowData)
        {
            var data = AssetDatabase.LoadAssetAtPath<EnemyMinionDataSO>($"Assets/SOData/Enemy/Enemy Minion Data/{asset}.asset");
            Require(data != null && Mathf.Approximately(data.onHitSlow, slow) && Mathf.Approximately(data.onHitSlowSeconds, seconds),
                $"{asset} 적중 감속 {slow}/{seconds}초 ({(data != null ? data.onHitSlow + "/" + data.onHitSlowSeconds : "에셋 없음")})");
        }
        // (b) 감속 0.5/3 인 적의 평타는 맞은 대상에 감속 하나를 걸고 이동 배율을 0.5로 만든다.
        // (c) 분열(사자탈) 패턴이어도 데이터 감속이 0이면 아무것도 걸지 않는다.
        var slows = VerifyKit.Field(typeof(CharacterStatus), "_activeSlows");
        foreach (var (slow, seconds, label) in new[] { (.5f, 3f, "감속 0.5/3초 적"), (0f, 0f, "감속 0 분열 패턴 적") })
        {
            var pattern = ScriptableObject.CreateInstance<DualSplitAIPatternSO>();
            var data = ScriptableObject.CreateInstance<EnemyMinionDataSO>();
            data.attack = 1; data.aiPattern = pattern; data.onHitSlow = slow; data.onHitSlowSeconds = seconds;
            var foe = Entity(label, new Vector2(-600, 20), data);
            var target = Enemy(label + " 표적", new Vector2(-600, 22));
            try
            {
                target.TakeDamage(foe.BasicAttackInfo());
                yield return null; // CharacterStatus.Update 가 이동 배율을 다시 계산한다
                int count = ((IList)slows.GetValue(target.Stat.Status)).Count;
                float speed = target.Stat.Status.MoveSpeedMultiplier;
                Require(slow > 0f ? count == 1 && Mathf.Approximately(speed, .5f) : count == 0 && Mathf.Approximately(speed, 1f),
                    $"{label}: 감속 {count}개, 이동 배율 {speed}");
            }
            finally { Discard(foe); Discard(target); Object.Destroy(data); Object.Destroy(pattern); }
        }
    }

    // ── X16-6a: 처치음은 적 데이터에서 온다(브레인 종류를 보지 않는다) ─────────────
    // 옛 PolishFeedback.Killed 는 브레인이 DualSplitAIPatternSO 면 분열음(93)을 냈다. 그 패턴을 쓰는 적(오늘은 사자탈 셋)만
    // 분열음, 나머지는 기본값(92 몬스터 영혼 소멸)이어야 소리가 그대로다. 제작실 복제본도 같은 규칙이라 패턴 종류로 기대값을 정한다.
    // ponytail: 기획자가 DATA로 처치음을 따로 고르고 구우면 이 등가 검사는 틀린 실패를 낸다. 그때는 사자탈 셋 = 분열음만 남긴다.

    private static readonly string[] SplitDeathData = { "Monster LionMask", "Enemy Small Lion", "Enemy Small Mask" };

    private static void DeathSoundComesFromData()
    {
        int seen = 0, split = 0;
        foreach (var guid in AssetDatabase.FindAssets("t:EnemyMinionDataSO", new[] { "Assets/SOData" }))
        {
            var data = AssetDatabase.LoadAssetAtPath<EnemyMinionDataSO>(AssetDatabase.GUIDToAssetPath(guid));
            if (data == null) continue;
            seen++;
            if (Array.IndexOf(SplitDeathData, data.name) >= 0) split++;
            var expected = data.aiPattern is DualSplitAIPatternSO ? FeedbackCue.SplitDeath : FeedbackCue.EnemyDeath;
            Require(data.deathSound == expected, $"{data.name} 처치음 {expected} ({data.deathSound})");
        }
        Require(split == SplitDeathData.Length && seen > split, $"사자탈 {split}개 포함 적 데이터 {seen}개의 처치음을 봤다");
    }

    // ── X16-6b: 히트박스 시전음은 패턴이 실어 준 ActivateCue 하나, 판정이 켜질 때 한 번 ─────
    // 옛 BaseHitBox 는 활성화마다 공격자 브레인이 마법사 패턴인지 봤다(복제 패턴은 소리를 잃었다).
    // 상자는 플레이어 자리에 둔다: 시전음(90)은 들리는 거리 밖이면 SoundPlayed 전에 걸러져 '0번'이 늘 참이 된다.
    // 시전음 없는 상자를 먼저 켠다: 뒤에 켜면 MagicCast 최소 재생 간격이 옛 브레인 검사의 소리를 막아 버린다.
    // ponytail: 재생 수는 SoundManager·연출 카탈로그가 있을 때만 의미가 있다(없으면 둘 다 0). 한 번 소비는 ActivateCue 로 따로 본다.

    private static void HitBoxActivateCuePlaysOnce()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<BaseHitBox>("Assets/Prefabs/Effect/Combat/Skills/TelegraphHitbox Prefab.prefab");
        Require(prefab != null, "TelegraphHitbox Prefab 로드");
        int casts = 0;
        Action<FeedbackCue, AudioClip> count = (cue, _) => { if (cue == FeedbackCue.MagicCast) casts++; };
        var magician = ScriptableObject.CreateInstance<EnemyMagicianAIPatternSO>();
        var data = ScriptableObject.CreateInstance<EnemyMinionDataSO>();
        data.attack = 1; data.aiPattern = magician;
        var caster = Entity("시전음 마법사", new Vector2(-700, 0), data);
        var player = PolishFeedback.Player;
        Vector3 at = player != null ? player.transform.position : new Vector3(-700, 10);
        var cued = Object.Instantiate(prefab, at, Quaternion.identity);
        var plain = Object.Instantiate(prefab, at, Quaternion.identity);
        PolishFeedback.SoundPlayed += count;
        try
        {
            // 시전음 없는 상자: 공격자가 마법사 패턴이어도 소리를 고르지 않는다.
            plain.Init(new DamageInfo(1, DamageType.Physical, caster.gameObject), 0, .2f, 0f);
            Require(!plain.ActivateCue.HasValue && casts == 0, $"시전음 없는 상자는 공격자 브레인과 무관하게 조용하다 ({casts})");
            cued.ActivateCue = FeedbackCue.MagicCast;
            cued.Init(new DamageInfo(1, DamageType.Physical, caster.gameObject), 0, .2f, .1f);
            Require(cued.ActivateCue.HasValue && casts == 0, $"예고 중에는 시전음이 나지 않는다 ({casts})");
            cued.ForceActivate();
            cued.ForceActivate();
            Require(!cued.ActivateCue.HasValue && casts <= 1, $"판정이 켜질 때 시전음을 한 번 소비한다 ({casts})");
        }
        finally
        {
            PolishFeedback.SoundPlayed -= count;
            Object.Destroy(cued.gameObject); Object.Destroy(plain.gameObject);
            Discard(caster); Object.Destroy(data); Object.Destroy(magician);
        }
    }

    // ── U6: 풀에서 다시 꺼낸 히트박스는 이전 생에 때린 대상도 다시 때린다 ─────
    // 플레이어 평타·적 기본 예고가 같은 상자를 돌려 쓴다. 반납 때 1회 타격 목록(_hitTargets)·대상 캐시를 비우지 않으면
    // 같은 적을 두 번째 휘두르기부터 못 맞힌다. 실제 경로(OnTriggerStay2D)를 몰려고 물리 프레임을 돈다.
    // 장면의 평타가 이미 반납한 상자를 먼저 꺼내지 않도록 이 프리팹의 풀을 잠시 비워 두고 끝에 되돌린다.

    private static IEnumerator ReusedHitBoxHitsAgain(GameObject attacker)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<BaseHitBox>("Assets/Prefabs/Effect/Combat/Skills/TelegraphHitbox Prefab.prefab");
        Require(prefab != null, "TelegraphHitbox Prefab 로드");
        var health = Enemy("재사용 히트박스 대상", new Vector2(-800, 0), collider: true);
        var rb = health.transform.root.gameObject.AddComponent<Rigidbody2D>();
        rb.gravityScale = 0f;
        rb.sleepMode = RigidbodySleepMode2D.NeverSleep; // 잠든 몸에는 트리거 머묾이 오지 않는다
        var queue = SceneEffectPool<BaseHitBox>.For(prefab);
        var parked = queue.ToArray();
        queue.Clear();
        BaseHitBox first = null;
        int released = 0;
        Action<BaseHitBox> onReleased = _ => released++;
        try
        {
            for (int life = 0; life < 2; life++)
            {
                var box = BaseHitBox.Spawn(prefab, null, onReleased);
                if (life == 0) first = box;
                else Require(box == first, "반납된 히트박스를 풀에서 다시 꺼낸다");
                box.transform.position = health.transform.root.position;
                int calls = 0;
                box.Init(new DamageInfo(1, DamageType.Physical, attacker), Layers.EnemyMask, .1f, 0f, isAlly: true, onHitEnemy: _ => calls++);
                Physics2D.SyncTransforms();
                for (float end = Time.realtimeSinceStartup + 1f; calls == 0 && Time.realtimeSinceStartup < end;) yield return null;
                Require(calls == 1, life == 0 ? $"새 히트박스가 대상을 한 번 때린다 ({calls})"
                    : $"다시 쓴 히트박스는 이전 생에 때린 대상을 다시 때린다 ({calls})");
                for (float end = Time.realtimeSinceStartup + 1f; released == life && Time.realtimeSinceStartup < end;) yield return null;
                Require(released == life + 1 && !box.gameObject.activeSelf && box.transform.parent == null,
                    $"수명이 끝난 히트박스는 반납 알림 뒤 꺼져 풀로 돌아간다 (알림 {released})");
            }
        }
        finally
        {
            if (first != null) Object.Destroy(first.gameObject);
            Discard(health);
            queue.Clear();
            foreach (var item in parked) queue.Enqueue(item);
        }
    }

    private static void Require(bool success, string message)
    {
        if (!success) throw new Exception(Tag + "FAIL: " + message);
        passed++; Debug.Log(Tag + "OK: " + message);
    }
}
