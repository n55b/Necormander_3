using UnityEngine;

/// <summary>장비 하나와 그 강화 레벨(= 장비의 upgradeStage).</summary>
[System.Serializable]
public class EquipmentInstance
{
    public EquipmentSO baseData;
    public int enhanceLevel;
    public static EquipmentInstance Roll(EquipmentSO so) => new EquipmentInstance { baseData = so, enhanceLevel = so != null ? so.upgradeStage : 0 };
}
