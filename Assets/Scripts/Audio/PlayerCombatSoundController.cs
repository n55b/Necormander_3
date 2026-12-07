using UnityEngine;

/// <summary>
/// 플레이어 전투 사운드: 휘두르기·구르기·피격.
/// 적을 맞힌 소리는 여기서 내지 않는다. 적중마다 한 겹만 나도록 연출 '79 타격음 층 분리'(PolishFeedback.ResolvedHit)가 맡는다.
/// 콤보 카운트는 MeleeCombatController가 관리하므로 여기선 중복 추적하지 않는다.
/// 소리 데이터는 Player Melee 프리팹이 직접 들고 있어 HUD가 없는 씬에서도 난다.
/// </summary>
[RequireComponent(typeof(PlayerController))]
public class PlayerCombatSoundController : MonoBehaviour
{
    [Header("사운드 데이터")]
    [SerializeField] private PlayerAttackSoundData soundData;

    // 재생 기록(SoundLog)에 실리는 이름. 매 재생 문자열을 만들지 않도록 상수다.
    private const string AttackWhat = "공격", DodgeWhat = "구르기", HurtWhat = "피격";

    private MeleeCombatController _melee;
    private MeleeDodgeController  _dodge;
    private CharacterHealth       _health;

    /// <summary>로딩 화면이 피격음을 미리 풀 때 읽는다(GameManager).</summary>
    internal PlayerAttackSoundData Data => soundData;

    private void Awake()
    {
        _melee  = GetComponent<MeleeCombatController>();
        _dodge  = GetComponent<MeleeDodgeController>();
        _health = GetComponentInChildren<CharacterHealth>();
    }

    private void Start()
    {
        if (_melee  != null) _melee.OnAttackExecuted += OnMeleeAttack;
        if (_dodge  != null) _dodge.OnDodgeStarted  += OnDodge;
        if (_health != null) _health.OnDamageTaken  += OnPlayerHurt;
    }

    private void OnDestroy()
    {
        if (_melee  != null) _melee.OnAttackExecuted -= OnMeleeAttack;
        if (_dodge  != null) _dodge.OnDodgeStarted  -= OnDodge;
        if (_health != null) _health.OnDamageTaken  -= OnPlayerHurt;
    }

    // ─── 근접 공격 → 휘두르는 소리 (콤보 단계마다 음높이 상승) ─────────
    private void OnMeleeAttack(int comboStep)
    {
        if (soundData == null) return;
        SoundClipGroup.PlayClip(soundData.GetAttackClip(), soundData.attackVolume, soundData.GetPitch(comboStep), 128, soundData, AttackWhat);
    }

    // ─── 구르기 → 연출 '20 대시 출발'에 소리가 있으면 그것, 없으면 구르기 소리 ───
    private void OnDodge()
    {
        var catalog = PolishFeedback.Catalog;
        var dash = catalog != null ? catalog.Find(FeedbackCue.DashStart) : null;
        if (dash != null && dash.audio != null && dash.audio.HasClip)
        {
            PolishFeedback.PlaySound(FeedbackCue.DashStart, transform.position);
            return;
        }
        if (soundData == null) return;
        SoundClipGroup.PlayClip(soundData.GetDodgeClip(), soundData.dodgeVolume, 1f, 128, soundData, DodgeWhat);
    }

    // ─── 플레이어 피격 → 피격 소리 ───────────────────────────────────
    private void OnPlayerHurt(float damage)
    {
        if (damage <= 0f || soundData == null) return;
        SoundClipGroup.PlayClip(soundData.GetPlayerHurtClip(), soundData.playerHurtVolume, 1f, 128, soundData, HurtWhat);
    }
}
