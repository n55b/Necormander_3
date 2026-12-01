using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 애니 페이즈 하나에 '위치'를 얹은 것. animSequence 의 특정 태그가 재생되는 '동안'
/// 미니언 인형을 offset 으로 이동시킨다 (진입 지점 ≠ 종료 지점 연출).
///
/// - tag    : 이동을 걸 태그 이름. 이게 곧 '재생할 클립'이기도 하다(MinionAnimSet.sequence 항목).
///            코드는 특정 네이밍에 하드 의존하지 않는다 — 여기 적은 이름이 aseprite 태그와 같기만 하면 된다.
/// - offset : 이 페이즈가 '끝날 때' 인형의 위치(스폰 지점 기준 오프셋, 유닛). x 는 바라보는 방향에 맞춰 자동 반전
///            (오른쪽을 볼 때 기준으로 적으면 됨). 0 이면 이 태그에선 안 움직인다(= 순수 재생).
/// - snap   : true = 페이즈 시작 시 즉시 이동(순간이동), false = 이전 위치 → offset 부드럽게(lerp).
///
/// 여러 페이즈를 순서대로 이으면 스폰 → o1 → o2 … 로 연쇄 이동한다.
/// </summary>
[System.Serializable]
public class AnimPhase
{
    public string tag;
    public Vector2 offset;
    public bool snap = false;

    [Tooltip("위치 이동 그래프. X=이 태그의 경과 시간(0~1), Y=이전 위치에서 offset까지의 이동량(0~1). " +
             "직선은 등속, 초반을 가파르게 하면 빠르게 나갔다 감속한다. snap이면 사용하지 않는다. 그림/타격 이벤트 시간은 유지된다.")]
    public AnimationCurve movementCurve = AnimationCurve.Linear(0f, 0f, 1f, 1f);
}

/// <summary>
/// 미니언 한 '행동'(우클릭 스킬 / 자동 공격)의 애니메이션 설정 한 벌.
///
/// [왜 여기 있나] 예전엔 이 필드들이 MinionSkillSO(스킬)와 MinionFinisher(마무리)에 '똑같이 중복'돼
/// 있었다. 이제 미니언(MainMinionDataSO)이 skillAnim / basicAnim 두 벌을 들고, 스킬·마무리 로직은
/// 여기서 읽는다 → 기획자가 애니메이션을 미니언 한 곳에서 전부 설정한다.
///
/// [sequence] 재생할 태그 순서 + (태그별 선택적) 위치 이동을 '한 리스트'에 담는다.
/// 예전의 animSequence(string[]) + movePhases(별도 리스트, 문자열 매칭)를 합친 것 — 태그 이름을
/// 두 군데 적을 필요가 없어졌다. 1개면 그거 한 번, 여러 개면 순서대로 연속 재생.
/// aseprite 임포터는 태그마다 상태를 만들고 트랜지션을 하나도 안 걸어, 여기 안 적은 태그는 영원히 안 나온다.
/// </summary>
[System.Serializable]
// 애니메이터 상태·이벤트 배선([WorkshopReadOnly])은 Unity가 원본이다. 제작실(DATA)은 duration만 고친다.
public class MinionAnimSet
{
    [Tooltip("재생할 aseprite 프리팹(애니메이터 포함). 비우면 인형은 안 보이고 히트박스만 나간다.")]
    public GameObject visual;

    [Tooltip("전체 시전 시간(초). 애니 전체가 이 길이에 정확히 맞도록 재생 속도가 조절된다. 속도 손잡이. " +
             "0 이면 1초로 친다. 공속 등으로 시전이 빨라지면 이 값만 줄이면 애니와 타격이 같이 따라온다.")]
    public float duration = 0f;

    [Tooltip("재생할 태그 순서 + (선택) 태그별 이동. 1개=한 번, 여러 개=순서대로 연속. " +
             "여기 안 적은 태그는 영원히 재생되지 않는다. 각 항목 offset 이 0 이면 안 움직이고(순수 재생), " +
             "값을 주면 그 태그가 재생되는 '동안' 그 위치로 이동한다(snap 체크 시 즉시).")]
    [WorkshopReadOnly] public List<AnimPhase> sequence = new List<AnimPhase>();

    [Tooltip("동시에 '겹쳐' 재생할 이펙트 태그 — 타이밍이 아니라 연출 레이어다. 코드가 visual 을 한 벌 더 복제해 " +
             "본체 뒤에 깔고 시전시간에 맞춰 같이 굴린다. 예: DashDoll 의 Skill_Attack_Effect(본체 Skill_Attack 과 겹쳐 재생). " +
             "숨은 기능: OnHitEvent 를 본체가 아니라 이 이펙트 클립에 박아도 타격 타이밍으로 인식한다. 이펙트 레이어 없으면 비움.")]
    [WorkshopReadOnly] public string effectState = "";

    [Tooltip("판정을 열 '타이밍'을 태그로 지정 — 이 태그가 재생되는 '동안'만 히트박스가 열린다. " +
             "예: MeleeDoll 이 Start(준비)/Slash(때리는 중)/End(마무리)면 Slash 를 적는다(준비·마무리엔 안 맞음). " +
             "★폴백용★ — hitEvent 를 클립에 실제로 박아뒀으면 그게 이기고 이 값은 무시된다. 이벤트를 아직 안 박았을 때만 쓴다. " +
             "hitEvent·damageState 둘 다 비면 시퀀스 전체를 판정창으로 친다(부정확, 경고 뜸).")]
    [WorkshopReadOnly] public string damageState = "";

    [Tooltip("(이벤트 방식, 권장) 보통 OnHitEvent. Aseprite 타격 프레임 셀 user data 에 `event:OnHitEvent` 를 " +
             "박아야 실제로 동작한다. OnHitEvent 하나 = 1타(2타면 2번 박음). 없으면 damageState(태그) 방식으로 폴백. 적으면 이쪽이 우선.")]
    [WorkshopReadOnly] public string hitEvent = "";

    [Range(0f, 1f)]
    [Tooltip("판정 창 길이 = 전체 시전시간(duration) × 이 비율. 예: 1s × 0.15 = 0.15초. " +
             "★대부분 안 쓰인다★: OnHitEvent 마다 1타(단발)면 이 값 무관. OnHitEvent+OnAttackEndEvent 둘 다 박으면 " +
             "그 '두 이벤트 사이 실제 간격'을 창으로 쓴다. 이 비율이 실제로 쓰이는 건 애니메이터/컨트롤러가 없는 " +
             "정적·임시 미니언일 때뿐(그림에 타이밍 정보가 없어서 이 길이만큼 판정을 연다. 다단히트면 그 창에 hitCount 균등 배분). " +
             "애니가 제대로 박힌 미니언이면 신경 안 써도 됨.")]
    [WorkshopReadOnly] public float hitWindowRatio = 0.15f;

    /// <summary>0 이면 1초로 친다(기존 skillAnimDuration / castDuration 폴백과 동일).</summary>
    public float ResolvedDuration => duration > 0f ? duration : 1f;

    /// <summary>hitEvent 방식일 때 판정이 열려 있는 시간(초).</summary>
    public float EventHitWindow => Mathf.Max(0.02f, ResolvedDuration * Mathf.Clamp01(hitWindowRatio));

    /// <summary>
    /// 시퀀스의 태그 이름만 순서대로 뽑아 배열로. 캐스터 내부 헬퍼들이 string[] 를 받기 때문.
    /// 빈/공백 태그 항목은 건너뛴다 — 인스펙터에서 리스트에 항목만 추가하고 태그를 안 적은 '빈 칸'이
    /// 끼어도, 그게 '태그 하나짜리 시퀀스'로 취급돼 자동 클립 선택 폴백을 막는 일이 없도록.
    /// (빈 칸만 있으면 결과가 빈 배열 → 캐스터가 OnHitEvent 클립을 자동으로 골라 재생하고 relay 를 붙인다.)
    /// </summary>
    public string[] SequenceTags()
    {
        if (sequence == null || sequence.Count == 0) return System.Array.Empty<string>();
        var list = new List<string>(sequence.Count);
        foreach (var p in sequence)
            if (p != null && !string.IsNullOrWhiteSpace(p.tag)) list.Add(p.tag);
        return list.ToArray();
    }
}

/// <summary>
/// 메인 소환수의 '대쉬' 연출. 대쉬 판정/히트박스와 무관한 순수 비주얼이다
/// (대쉬 데미지는 MinionDashModifier + MeleeDodgeController 가 따로 낸다).
///
/// 두 종류의 대쉬를 한 구조로 다룬다:
///  · 출발점 판정형(hitAtOrigin, 네크 인형): 히트박스가 출발 지점에 생기므로 그 자리에 클립 하나만 재생한다 → startClip 만 채운다.
///  · 경로 판정형: 히트박스가 대쉬 영역을 훑으므로 출발 / 히트박스중앙 / 종료 세 지점에 각각 클립을 재생한다 → 세 칸을 채운다.
/// 빈 칸은 건너뛰고, 채워진 것만 '하나 끝나면 다음' 순서로 재생한다(대쉬보다 길어질 수 있어 인형이 늦게까지 남는다).
/// </summary>
[System.Serializable]
// 클립 배선([WorkshopReadOnly])은 Unity가 원본이다. 제작실(DATA)은 clipDuration만 고친다.
public class MinionDashAnim
{
    [Tooltip("재생할 aseprite 프리팹(애니메이터 포함). 비우면 대쉬 연출 없음(히트박스만 — 기존 동작).")]
    public GameObject visual;

    [Tooltip("각 클립 재생 시간(초). 0 이면 클립의 자연 길이 그대로 재생한다. 속도 손잡이.")]
    public float clipDuration = 0f;

    [Header("클립 (빈 칸은 건너뜀)")]
    [Tooltip("대쉬 '출발 지점'에서 재생할 클립. hitAtOrigin(네크 인형)은 이것만 쓰면 된다(출발점=히트박스).")]
    [WorkshopReadOnly] public string startClip = "";

    [Tooltip("대쉬 '히트박스 위치'(경로 박스 중앙)에서 재생할 클립. hitAtOrigin 대쉬에서는 무시된다.")]
    [WorkshopReadOnly] public string hitBoxClip = "";

    [Tooltip("hitBoxClip 을 대쉬 방향(= 히트박스 회전)에 맞춰 통째로 회전시킨다. 직선형 대쉬 연출(빔/궤적)이 " +
             "대각선·위 대쉬에서 그 방향으로 눕도록. 끄면 좌우 반전만(기존).")]
    [WorkshopReadOnly] public bool rotateHitBoxClipToDir = false;

    [Tooltip("대쉬 '종료 지점'에서 재생할 클립. hitAtOrigin 대쉬에서는 무시된다.")]
    [WorkshopReadOnly] public string endClip = "";

    public bool HasVisual => visual != null;
}
