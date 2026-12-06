using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

/// <summary>연출 호출과 설정 조회만 담당한다. 게임 판정은 호출한 원래 시스템이 소유한다.</summary>
public static class PolishFeedback
{
    private static FeedbackCatalog catalog;
    private static bool loaded;
    private static int accentFrame = -1;
    private static int frame, bursts, sounds, guardBursts;
    // 연출을 꺼도 전투/보상 추첨의 Unity Random 상태가 바뀌지 않는다.
    private static readonly System.Random visualRandom = new System.Random();
    internal static float VisualRange(float min, float max) => min+(max-min)*(float)visualRandom.NextDouble();
    // 효과 번호는 정수로 직렬화되어 중간이 비거나 끝에 새 번호가 붙을 수 있다. 실제 최댓값으로 잡아야 새 효과가 ResolvedHit에서 범위를 벗어나지 않는다.
    private static readonly int CueCount = System.Enum.GetValues(typeof(FeedbackCue)).Cast<int>().Max() + 1;
    private static readonly float[] next = new float[CueCount];
    public static event System.Action<FeedbackCue, AudioClip> SoundPlayed;
    public static FeedbackCatalog Catalog
    {
        get { if(!loaded) { catalog=Resources.Load<FeedbackCatalog>("FeedbackCatalog"); loaded=true; } return catalog; }
    }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        catalog=null; loaded=false; frame=accentFrame=-1; System.Array.Clear(next,0,next.Length); Shader.SetGlobalFloat("_FeedbackDitherDisabled", 0f);
        // 전투 연출(피격·처치·적 반동)은 플레이어 컴포넌트가 아니라 여기서 한 번 구독한다. 도메인 재로드가 켜져 있어 판마다 정적 이벤트가 비지만,
        // 빼고 다시 더해 두 번 구독되지 않게 한다.
        DamageEventBus.OnAttackHitResolved -= ResolvedHit; DamageEventBus.OnAttackHitResolved += ResolvedHit;
        DamageEventBus.OnEntityDied -= Killed; DamageEventBus.OnEntityDied += Killed;
    }
    public static bool ExistingEnabled(ExistingFeedbackCue cue) => Catalog == null || Catalog.ExistingEnabled(cue);
    public static void RefreshShaderSettings() => Shader.SetGlobalFloat("_FeedbackDitherDisabled", ExistingEnabled(ExistingFeedbackCue.Dither) ? 0f : 1f);
    public static bool Enabled(FeedbackCue cue)
    {
        var c=Catalog; var r=c!=null?c.Find(cue):null;
        return c!=null && c.enabled && c.intensity>0 && r!=null && r.enabled && r.intensity>0;
    }
    public static FeedbackBurst Play(FeedbackCue cue, Vector3 position, Vector2 direction=default, int tier=0,
        Transform target=null, Sprite sprite=null, Color? tint=null, bool playSound=true)
    {
        // Scene previews and Edit Mode combat checks do not run the effects pool lifecycle.
        if (!Application.isPlaying) return null;
        var c=Catalog;
        if(c==null || !c.enabled) return null;
        var r=c.Find(cue);
        if (playSound && r != null && tier >= r.minimumTier) PlaySound(cue, position);
        if(c.intensity<=0 || r==null || !r.enabled || r.intensity<=0) return null;
        if(tier<r.minimumTier) return null;
        if(frame!=Time.frameCount) { frame=Time.frameCount; bursts=0; sounds=0; guardBursts=0; }
        int id=(int)cue;
        // Reserve one marker for a decisive dodge or killing blow when the regular pool is saturated.
        // 보상 묶음은 한 프레임에 여러 개가 떨어진다. 착지·등급 빛이 아이템마다 나야 DropLanded가 불려 등급 연출이 빠지지 않는다.
        bool accent = cue == FeedbackCue.BossDeath || cue == FeedbackCue.LastEnemyImpact ||
            cue == FeedbackCue.DropLand || cue == FeedbackCue.RarityGlow ||
            (cue == FeedbackCue.ProjectileGraze && accentFrame != Time.frameCount);
        if(!accent && Time.time<next[id]) return null;
        // 성공을 알려주는 두 표시는 전투 이펙트가 몰린 프레임에도 누락하지 않는다.
        bool guardCue=cue==FeedbackCue.PerfectGuardFlash || cue==FeedbackCue.PerfectGuardRing;
        if(guardCue && guardBursts>=2) return null;
        if(!accent && !guardCue && (bursts>=c.burstsPerFrame || FeedbackBurst.ActiveCount>=c.simultaneousBursts)) return null;
        next[id]=Time.time+r.interval;
        if(cue==FeedbackCue.Distortion) FeedbackDistortionFeature.Add(position);
        if(r.prefab==null) return null;
        if(accent) accentFrame = Time.frameCount;
        bursts++;
        if(guardCue) guardBursts++;
        float angle=direction.sqrMagnitude>.001f?Mathf.Atan2(direction.y,direction.x)*Mathf.Rad2Deg:0;
        var burst=FeedbackBurst.Spawn(r.prefab,position,Quaternion.Euler(0,0,angle));
        burst.Begin(r,position+(Vector3)direction,target,tier,sprite,tint);
        return burst;
    }

    /// <summary>
    /// 시각 효과 풀 포화/강도와 별개로 실제 행동 시점에 소리를 낸다. 소리는 효과의 소리 묶음(audio) 하나뿐이고
    /// 카탈로그 intensity는 그림에만 적용된다. 재생 기록에는 (카탈로그, 효과 이름)으로 실린다.
    /// </summary>
    public static bool PlaySound(FeedbackCue cue, Vector3 position)
    {
        var c = Catalog;
        var r = c != null ? c.Find(cue) : null;
        if (c == null || !c.enabled || r == null || !r.enabled || SoundManager.Instance == null) return false;
        if (r.audio == null || !r.audio.HasClip) return false;
        if (frame != Time.frameCount) { frame=Time.frameCount; bursts=0; sounds=0; guardBursts=0; }
        if (sounds >= c.soundsPerFrame && r.audio.priority > 64) return false;
        if (!r.audio.Play(position, c, r.title)) return false;
        sounds++;
        SoundPlayed?.Invoke(cue, r.audio.LastPlayedClip);
        return true;
    }

    /// <summary>공용 효과와 현재 미니언의 타격 효과를 로딩 화면에서 조금씩 준비한다.</summary>
    public static IEnumerator Prewarm()
    {
        var c = Catalog;
        if (c == null || !c.enabled) yield break;
        int perFrame = 0;
        // 짧은 효과음은 미리 PCM으로 풀어 첫 발사/피격 순간의 압축 해제를 피한다.
        if (c.effects != null) foreach (var recipe in c.effects)
        {
            if (recipe == null || !recipe.enabled) continue;
            if (recipe.audio?.clips != null) foreach (var clip in recipe.audio.clips)
                if (clip != null && clip.loadState == AudioDataLoadState.Unloaded) clip.LoadAudioData();
            if (++perFrame >= 8) { perFrame = 0; yield return null; }
        }
        var prefabs = new HashSet<FeedbackBurst>();
        if (c.effects != null) foreach (var recipe in c.effects)
            if (recipe != null && recipe.enabled && recipe.prefab != null) prefabs.Add(recipe.prefab);
        foreach (var prefab in prefabs)
        {
            for (int i = 0; i < c.prewarmBurstCount; i++)
            {
                FeedbackBurst.PrewarmOne(prefab, c.prewarmBurstCount);
                if (++perFrame >= 2) { perFrame = 0; yield return null; }
            }
        }
        // 교체나 진화 후 처음 때릴 때도 같은 비용이 몰리지 않도록 등록된 소환수의 연출을 중복 없이 준비한다.
        var minions = new Queue<MainMinionDataSO>();
        var seen = new HashSet<MainMinionDataSO>();
        var impacts = new HashSet<ImpactFeedback>();
        var current = InventoryManager.Instance != null ? InventoryManager.Instance.MainSummon : null;
        if (current != null) minions.Enqueue(current);
        var data = GameManager.Instance != null ? GameManager.Instance.dataManager : null;
        var registry = data != null ? data.GET_GROWTH_REGISTRY() : null;
        if (registry != null && registry.minionDatas != null)
            foreach (var entry in registry.minionDatas) if (entry is MainMinionDataSO main) minions.Enqueue(main);
        while (minions.Count > 0)
        {
            var minion = minions.Dequeue();
            if (minion == null || !seen.Add(minion)) continue;
            if (minion.evolutions != null) foreach (var next in minion.evolutions) if (next != null) minions.Enqueue(next);
            var impact = minion.hitEffectPrefab != null ? minion.hitEffectPrefab.GetComponent<ImpactFeedback>() : null;
            if (impact != null) impacts.Add(impact);
        }
        foreach (var impact in impacts)
            for (int i = 0; i < c.prewarmImpactCount; i++)
            {
                ImpactFeedback.PrewarmOne(impact, c.prewarmImpactCount);
                if (++perFrame >= 2) { perFrame = 0; yield return null; }
            }
        if (c.prewarmHitPrefabs != null) foreach (var prefab in c.prewarmHitPrefabs)
        {
            if (prefab != null && c.prewarmHitCount > 0) PrepareHitMaterials(prefab);
            for (int i = 0; prefab != null && i < c.prewarmHitCount; i++)
            {
                PooledHitEffect.PrewarmOne(prefab, c.prewarmHitCount);
                if (++perFrame >= 2) { perFrame = 0; yield return null; }
            }
        }
    }

    // Disabled pool entries never submit a draw. Upload the actual hit atlases and
    // material passes to a private target while the dungeon is being prepared.
    private static void PrepareHitMaterials(PooledHitEffect prefab)
    {
        var target = RenderTexture.GetTemporary(4, 4, 0, RenderTextureFormat.ARGB32);
        var previous = RenderTexture.active;
        using var draw = new UnityEngine.Rendering.CommandBuffer { name = "Prepare pooled hit materials" };
        try
        {
            var quad = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            var properties = new MaterialPropertyBlock();
            draw.SetRenderTarget(target);
            foreach (var renderer in prefab.GetComponentsInChildren<Renderer>(true))
            {
                var material = renderer.sharedMaterial;
                if (material == null || !material.shader.isSupported || material.passCount == 0) continue;
                properties.Clear();
                if (renderer is SpriteRenderer sr && sr.sprite != null && material.HasProperty("_MainTex"))
                    properties.SetTexture("_MainTex", sr.sprite.texture);
                draw.DrawMesh(quad, Matrix4x4.identity, material, 0, 0, properties);
            }
            Graphics.ExecuteCommandBuffer(draw);
        }
        finally
        {
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(target);
        }
    }
    public static int WeaponTier => Mathf.Clamp(EquipmentInventoryManager.Instance?.Weapon?.upgradeStage??0,0,3);
    public static int MinionTier(MainMinionDataSO data=null)
    {
        var inventory=InventoryManager.Instance;
        // 소환수를 지정하면 그 소환수 칸의 강화를 쓴다(교대 직후 나가는 소환수의 타격이 새 활성 소환수 단계로 보이지 않게).
        int enhance = inventory == null ? 0 : data != null ? inventory.GetEnhanceLevelOf(data) : inventory.MainSummonEnhanceLevel;
        if(data==null) data=inventory!=null?inventory.MainSummon:null;
        return Mathf.Clamp((data!=null?data.feedbackTier:0)+enhance,0,3);
    }
    public static PlayerController Player => GameManager.Instance!=null?GameManager.Instance.PLAYERCONTROLLER:null;
    public static void AtPlayer(FeedbackCue cue, int tier=0, Sprite sprite=null)
    {
        if(Player!=null) Play(cue,Player.transform.position,Vector2.up,tier,sprite:sprite)?.FollowOrigin(Player.transform);
    }
    public static IEnumerator ChestOpening(Transform chest, Animator animator)
    {
        if (chest == null) yield break;
        var settings = Catalog;
        if (settings == null) yield break;
        if (animator != null && animator.isActiveAndEnabled)
        {
            // Animator.Play가 실제 상태에 반영된 뒤 재생 비율을 읽는다.
            yield return null;
            while (chest != null && animator != null && animator.isActiveAndEnabled &&
                   animator.GetCurrentAnimatorStateInfo(0).IsName("Chest_Open") &&
                   animator.GetCurrentAnimatorStateInfo(0).normalizedTime < Mathf.Clamp(settings.chestOpenAnimationTime, 0f, .95f))
                yield return null;
        }
        if (chest == null) yield break;
        var renderer = chest.GetComponent<SpriteRenderer>();
        // 원형 빛은 회전할 필요가 없다. 위쪽 drift까지 90도 회전해 옆으로 밀리지 않게 한다.
        Play(FeedbackCue.ChestOpen, chest.position + settings.chestOpenOffset, Vector2.right)?.FollowOrigin(chest, renderer);
    }
    public static void Pickup(Vector3 position, Sprite sprite, Vector3? sourceWorldScale=null)
    {
        Play(FeedbackCue.Pickup,position,Vector2.up);
        FeedbackOverlay.Instance?.Pulse(FeedbackCue.Pickup,position,sprite,sourceWorldScale:sourceWorldScale);
    }
    public static void ResolvedHit(CharacterHealth health, CharacterStat attacker, DamageInfo info, bool critical)
    {
        // 정적 구독은 플레이를 끝낸 Edit Mode에도 남는다. Edit Mode 전투 검사가 버스를 울려도 연출은 내지 않는다.
        if (!Application.isPlaying) return;
        if(health==null || !DamageRules.IsPlayerSourced(info.category)) return;
        // 적중마다 소리는 한 겹: 소환수가 자기 적중음을 가졌으면(간격에 막혔어도) 그것, 아니면 79 타격음(대쉬 공격 등).
        bool own = info.minionSource != null && info.minionSource.PlayHitSound(info.category);
        var body = health.HitBody;
        Vector3 pos = body != null ? body.bounds.center : health.transform.position;
        // 공격자도 맞은 방향도 없으면 아래에서 맞은 것으로 본다(Killed·입자와 같은 규칙).
        Vector2 origin = info.hitFrom ?? (info.attacker != null ? (Vector2)info.attacker.transform.position : (Vector2)pos - Vector2.up);
        Vector2 dir = (Vector2)health.transform.position - origin;
        bool strong = critical || info.feedbackComboFinish;
        // 적 반동은 그림 연출이라 여기서 낸다(입자 클래스를 바꾸거나 빼도 반동이 남는다). 문은 Squash 설정과 enemyRecoilPixels 그대로(D2).
        if (info.amount > 0 && !info.isRedirected)
        {
            var motion = health.GetComponentInParent<PixelActorMotion>();
            var settings = CameraSettingsSO.Instance;
            // 반동 방향은 옮기기 전(WorldSparkField.Hit)과 같다: 버스가 넘긴 attacker 스탯 위치, 길이 0이면 위.
            Vector2 recoil = (Vector2)health.transform.position - (info.hitFrom ?? (attacker != null ? (Vector2)attacker.transform.position : (Vector2)pos - Vector2.up));
            if (recoil.sqrMagnitude < .0001f) recoil = Vector2.up;
            if (motion != null) motion.Strike(body, recoil, (settings != null ? settings.enemyRecoilPixels : 3f) * (strong ? 2f : 1f));
        }
        bool minion=info.playerBasicAttack==null;
        // 소환수 타격은 친 소환수의 색·단계를 쓴다. 진입 일격처럼 소환수 출처가 없으면 지금 활성 소환수다.
        var minionData = minion && info.minionSource != null ? info.minionSource.Data as MainMinionDataSO : null;
        if (minion && minionData == null) minionData = InventoryManager.Instance != null ? InventoryManager.Instance.MainSummon : null;
        int tier=minion?MinionTier(minionData):WeaponTier;
        Play(FeedbackCue.DirectionHit,pos,dir,tier)?.FollowOrigin(health.transform);
        if(critical) Play(FeedbackCue.CriticalEcho,pos,dir,tier)?.FollowOrigin(health.transform);
        if(info.feedbackComboFinish) { Play(FeedbackCue.ComboFinish,pos,dir,tier)?.FollowOrigin(health.transform); Play(FeedbackCue.HeavyDust,pos,dir,tier); }
        var entity=health.GetComponentInParent<BaseEntity>();
        Color material=entity!=null&&entity.MinionData!=null?entity.MinionData.impactColor:Color.white;
        Play(FeedbackCue.MaterialHit,pos,dir,tier,tint:material,playSound:!own)?.FollowOrigin(health.transform);
        if(minion) Play(FeedbackCue.MinionFamily,pos,dir,tier,tint:minionData!=null?minionData.feedbackColor:(Color?)null)?.FollowOrigin(health.transform);
        if(info.feedbackHitIndex>0)
        {
            Play(FeedbackCue.MultiHit,pos,-dir,tier)?.FollowOrigin(health.transform);
            Play(FeedbackCue.MarionetteHit,pos,-dir,tier)?.FollowOrigin(health.transform);
        }
        Play(FeedbackCue.ImpactSound,pos,dir,tier,playSound:!own);
        if(strong) Play(FeedbackCue.Distortion,pos,dir,tier);
    }
    private static RoomInstance lastDefeatedRoom;
    private static Vector3 lastDefeatedAt;
    private static float lastDefeatedTime;
    internal static Vector3 RewardOrigin(Vector3 fallback)
    {
        var room = MapGenerator.Instance != null ? MapGenerator.Instance.CurrentRoom : null;
        return room != null && room == lastDefeatedRoom && Time.time - lastDefeatedTime < 2f ? lastDefeatedAt : fallback;
    }

    public static void Killed(CharacterHealth health, DamageInfo info)
    {
        if(!Application.isPlaying || health==null) return;
        var entity=health.GetComponentInParent<BaseEntity>();
        if(entity==null) return;
        var pos=entity.transform.position;
        if (entity.team == Team.Enemy)
        {
            lastDefeatedRoom = MapGenerator.Instance != null ? MapGenerator.Instance.CurrentRoom : null;
            lastDefeatedTime = Time.time;
            lastDefeatedAt = pos;
            // 처치음은 적 데이터가 정한다(X16-6a). 데이터 없는 적(보스가 부른 잡몹)은 기본 소멸음.
            var data = entity.MinionData;
            PlaySound(data != null ? data.deathSound : FeedbackCue.EnemyDeath, pos);
        }
        Play(FeedbackCue.KillHit,pos,Vector2.up,MinionTier());
        if(Player!=null) Play(FeedbackCue.SoulReturn,pos,Vector2.up,MinionTier(),Player.transform);
        if(entity.MinionData!=null&&entity.MinionData.tier==EnemyTier.Boss)
        {
            Vector2 point = health.HitBody != null ? (Vector2)health.HitBody.bounds.center : (Vector2)pos;
            Vector2 from = info.hitFrom ?? (info.attacker != null ? (Vector2)info.attacker.transform.position : point - Vector2.up);
            var direction = point - from;
            Play(FeedbackCue.BossDeath, point, direction.sqrMagnitude > .0001f ? direction.normalized : Vector2.up, 3);
        }
    }
}
