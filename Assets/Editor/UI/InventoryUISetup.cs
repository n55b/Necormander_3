using System;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

/// <summary>0928 C/V UI 프리팹 검증. 저작 메뉴(Apply·ApplyArtwork)는 2026-12-02 Legacy/Editor/UI/InventoryUISetup.Apply.cs.txt로 보관했다.</summary>
public static class InventoryUISetup
{
    private const string Explain = "Assets/Prefabs/UI/SkillExplainUI.prefab";
    private const string Pouch = "Assets/Prefabs/UI/PouchUI.prefab";
    private const string Picker = "Assets/Prefabs/UI/Hand Slot Selection/HandSlotSelectionUI.prefab";
    private const string Ground = "Assets/Resources/GroundItem.prefab";

    [MenuItem("Tools/UI/0928/Validate inventory UI")]
    public static void Validate()
    {
        const string groundMinion = "Assets/Resources/GroundMinion.prefab";
        foreach (string path in new[] { Explain, Pouch, Picker, Ground, groundMinion })
        {
            var root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (root == null) throw new Exception("누락: " + path);
            foreach (var behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (behaviour == null) throw new Exception("Missing Script: " + path);
                if (!(behaviour is PouchUI || behaviour is MainMinionSelectionUI || behaviour is SkillExplainSlotUI || behaviour is GroundItem)) continue;
                var so = new SerializedObject(behaviour); var p = so.GetIterator();
                while (p.NextVisible(true))
                {
                    if (behaviour is GroundItem && (p.name == "iconRenderer" ||
                        (path == groundMinion && (p.name == "itemDropSprite" || p.name == "fallbackItemIcon"))))
                        continue;
                    if (p.propertyType == SerializedPropertyType.ObjectReference && p.name != "m_Script" && p.objectReferenceValue == null)
                        throw new Exception($"누락된 참조: {path}/{behaviour.name}/{p.propertyPath}");
                }
            }
        }
        Debug.Log("[InventoryUI] VALIDATE PASS — 프리팹 실제 자식/참조 확인.");
    }
}
