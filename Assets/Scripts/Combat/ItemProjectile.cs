using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 아이템 투사체('발동: 투사체', 26/12/05). 적 탄(Projectile)과 따로 둔다 — 그쪽은 플레이어 스침 판정·폭탄 항아리·첫 대상 소멸이 붙어 있다.
///   · 직선으로 날아가며 매 프레임 지나간 길을 상자로 훑어(BoxCast) 적을 맞힌다. 충돌 행렬·레이어 설정이 필요 없고 빨라도 건너뛰지 않는다.
///   · 관통이면 길 위의 적을 한 번씩 모두 맞히고, 아니면 첫 적에서 사라진다. 벽에 닿으면 멈춘다. 사거리를 다 날면 사라진다.
///   · 피해 갈래는 아이템(DamageCategory.Item): 치명타가 없고 평타·스킬 갈래 효과를 일으키지 않는다. 공격자는 플레이어라 물리 증폭·방어는 평소대로다.
/// </summary>
public sealed class ItemProjectile : MonoBehaviour
{
    private const float MinThickness = .7f;   // 맞는 폭(유닛). 그림이 얇아도 이만큼은 맞는다
    private const string DefaultSheet = "Sprites/Effect/Slash_Effect";
    private static Sprite defaultSprite;
    private static readonly RaycastHit2D[] buffer = new RaycastHit2D[32];

    private GameObject shooter;
    private Vector2 direction, size;
    private float angle, speed, remaining, damage;
    private bool pierce, windBlade;
    private long actionId;   // 투사체 하나 = 동작 하나(다음 공격 강화가 1회로 센다)
    private readonly HashSet<CharacterHealth> struck = new HashSet<CharacterHealth>();

    /// <summary>그림 칸이 비었을 때 쓰는 임시 그림(베기 이펙트의 가는 줄).</summary>
    public static Sprite DefaultSprite
    {
        get
        {
            if (defaultSprite == null)
            {
                var frames = Resources.LoadAll<Sprite>(DefaultSheet);
                defaultSprite = frames.Length > 2 ? frames[2] : frames.Length > 0 ? frames[0] : null;
            }
            return defaultSprite;
        }
    }

    public static ItemProjectile Launch(GameObject shooter, Vector2 origin, Vector2 direction, float damage, float speed, float range, bool pierce, Sprite sprite, bool windBlade = false)
    {
        if (direction.sqrMagnitude < 1e-6f || speed <= 0f || range <= 0f) return null;
        direction.Normalize();
        var go = new GameObject("Item projectile");
        go.transform.position = origin;
        float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
        go.transform.rotation = Quaternion.AngleAxis(angle, Vector3.forward);
        var picture = go.AddComponent<SpriteRenderer>();
        picture.sprite = sprite != null ? sprite : DefaultSprite;
        var shooterPicture = shooter != null ? shooter.GetComponentInChildren<SpriteRenderer>() : null;
        if (shooterPicture != null) { picture.sortingLayerID = shooterPicture.sortingLayerID; picture.sortingOrder = shooterPicture.sortingOrder + 1; }
        var bounds = picture.sprite != null ? picture.sprite.bounds.size : Vector3.one * .5f;
        var projectile = go.AddComponent<ItemProjectile>();
        projectile.shooter = shooter;
        projectile.direction = direction;
        projectile.angle = angle;
        projectile.size = new Vector2(Mathf.Max(.3f, bounds.x), Mathf.Max(MinThickness, bounds.y));
        projectile.speed = speed;
        projectile.remaining = range;
        projectile.damage = damage;
        projectile.pierce = pierce;
        projectile.windBlade = windBlade;
        projectile.actionId = DamageInfo.NewStatusAction();
        projectile.Sweep(.01f);   // 나오자마자 겹친 적
        return projectile;
    }

    private void Update()
    {
        float step = Mathf.Min(speed * Time.deltaTime, remaining);
        if (!Sweep(step)) return;
        transform.position += (Vector3)(direction * step);
        remaining -= step;
        if (remaining <= 0f) Destroy(gameObject);
    }

    /// <summary>지금 자리에서 step 만큼 훑는다. 사라졌으면 false.</summary>
    private bool Sweep(float step)
    {
        Vector2 at = transform.position;
        var wall = Physics2D.BoxCast(at, size, angle, direction, step, Layers.WallMask);
        float reach = wall.collider != null ? wall.distance : step;
        int count = Physics2D.BoxCastNonAlloc(at, size, angle, direction, buffer, reach, Layers.EnemyMask);
        System.Array.Sort(buffer, 0, count, Comparer<RaycastHit2D>.Create((a, b) => a.distance.CompareTo(b.distance)));
        for (int i = 0; i < count; i++)
        {
            var health = buffer[i].collider.GetComponentInParent<CharacterHealth>();
            if (health == null) health = buffer[i].collider.GetComponentInChildren<CharacterHealth>();
            if (health == null || health.IsDead || !struck.Add(health)) continue;
            var info = new DamageInfo(damage, DamageType.Physical, shooter, category: DamageCategory.Item, hitFrom: at - direction * 2f);
            info.windBlade = windBlade;
            info.statusActionId = actionId;
            health.TakeDamage(info);
            PolishFeedback.Play(FeedbackCue.PierceHit, buffer[i].point, direction);
            if (!pierce) { Destroy(gameObject); return false; }
        }
        if (wall.collider == null) return true;
        PolishFeedback.Play(FeedbackCue.WallHit, wall.point, -direction);
        Destroy(gameObject);
        return false;
    }
}
