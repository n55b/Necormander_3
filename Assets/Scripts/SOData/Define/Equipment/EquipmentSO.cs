using System.Collections.Generic;
using UnityEngine;

/// <summary>장비 정의. 패시브·평타 수치·세렌디피티·손 모양을 준다. 얻는 길은 시작 장비와 강화 트리(upgradeOptions)뿐이다(상점·보상에 나오지 않음).</summary>
[CreateAssetMenu(fileName = "Equipment", menuName = "Necromancer/Equipment/Equipment")]
public class EquipmentSO : ScriptableObject
{
    [Header("표시")]
    public string equipmentName;
    [TextArea] public string description;
    public Sprite icon;
    [Tooltip("세이브는 장비를 에셋 이름으로 저장한다. DATA 굽기가 새 콘텐츠의 옛 키(content_<id>)를 여기 남긴다.")]
    [WorkshopReadOnly] public string[] formerAssetNames = new string[0];

    [Header("손 애니메이션")]
    [Tooltip("선택 사항. Body Animator와 같은 기본 컨트롤러를 사용하는 손 애니메이션 오버라이드. 비어 있으면 기본 외형을 사용한다.")]
    public AnimatorOverrideController handAnimationOverride;

    [Header("패시브 (공격 관련. 유틸은 주머니 아이템 담당)")]
    [Tooltip("장비가 주는 패시브들(1개 이상). 스탯형·조건형·이벤트 버프(교대 템포·반응 추격)를 원하는 만큼 담을 수 있다.\n" +
             "인스펙터에서 + 로 종류를 골라 추가한다([SerializeReference]).")]
    [SerializeReference] public List<EquipmentPassive> passives = new List<EquipmentPassive>();

    [Header("강화")]
    [Tooltip("강화 상점이 카드로 보여 줄 다음 장비(카드는 3장까지). 비우면 최종 장비.")]
    public EquipmentSO[] upgradeOptions = new EquipmentSO[0];
    [Range(0, 3), Tooltip("강화 단계. 착용하면 강화 레벨이 이 값이다. 패시브의 단계당 값·강화 비용·설명창 '강화 단계 n/3'·강화 연출이 쓴다.")]
    public int upgradeStage;

    [Header("기본 공격")]
    public Vector3 comboMultipliers = new Vector3(1f, 1f, 1.5f);
    [Min(1)] public int basicHitsPerContact = 1;
    [Min(0f), Tooltip("플레이어·소환수 평타의 추가 타격 간격(초). 0이면 동시에 적용한다.")]
    public float basicRepeatHitInterval;
    [Min(0f)] public float basicDamagePerHit = 1f;
    [Min(0f)] public float minionDashDamageMultiplier = 1f;

    [Header("세렌디피티")]
    public bool serendipity;
    [Range(0f, 1f)] public float resetChance = 0.13f;
    [Min(0.01f)] public float guaranteedProcSeconds = 33f;
    [Min(0f)] public float moveBuffSeconds = 13f;
    [Min(0f)] public float moveBuffPercent = 0.03f;

    public float ComboMultiplier(int index) => comboMultipliers[Mathf.Clamp(index, 0, 2)];
    public float ResetChance(float luckPercent) => Mathf.Clamp01(resetChance + luckPercent / 100f);
    // 강화당 패시브 수치는 각 패시브가 자기 파라미터별로 관리한다
    // (StatEffect.valuePerLevel / EquipmentConditionBuffPassive.reapplyDelayPerLevel / EquipmentTriggerBuffPassive.damageBonusPerLevel).
    // 예전의 전역 passiveGrowthPerLevel 은 '특정 파라미터만 강화'를 못 해서 제거했다.

    private void OnValidate() => ProjectParameters.IssueKeys(this, passives);
}
