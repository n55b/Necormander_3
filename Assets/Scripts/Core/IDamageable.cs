/// <summary>
/// 모든 피격 가능한 오브젝트(캐릭터, 함정 등)가 구현해야 하는 데미지 처리 인터페이스입니다.
/// </summary>
public interface IDamageable
{
    /// <summary>피해의 유일한 입구. 사망·무적·회피 관문을 지나 실제로 맞았으면 true(히트박스 적중 콜백·타격 이펙트가 이 값을 본다).</summary>
    bool TakeDamage(DamageInfo info);
    bool IsDead { get; }
}
