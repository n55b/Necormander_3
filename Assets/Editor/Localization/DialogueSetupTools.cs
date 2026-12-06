using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// 대화 시스템 셋업 도구.
///
/// 메뉴 1(프리팹 만들기)·3(씬에 배치)은 2026-12-02 Legacy/Editor/Localization/DialogueSetupTools.CreateAndPlace.cs.txt로 보관.
/// 프리팹·배치는 `Assets/Prefabs/UI/Dialogue/DialogueUI.prefab`과 각 씬에서 직접 고친다.
/// 2) 대사 테이블 검증 — 프로젝트 대사와 흔한 저작 실수를 리포트로 뽑는다.
///
/// BoneMaster 툴과 같은 방식(메뉴 → Temp/*.txt 리포트)이다.
/// </summary>
public static class DialogueSetupTools
{
    private const string SO_DIR      = "Assets/SOData/Dialogue";
    private const string TABLE_PATH  = SO_DIR + "/DialogueTable.asset";
    private const string CAST_PATH   = SO_DIR + "/DialogueCast.asset";

    // ══════════════════════════════════════════════════════════════════
    [MenuItem("Tools/Dialogue/2. 대사 테이블 검증")]
    public static void Validate()
    {
        var table = AssetDatabase.LoadAssetAtPath<DialogueTableSO>(TABLE_PATH);
        var cast  = AssetDatabase.LoadAssetAtPath<DialogueCastSO>(CAST_PATH);

        var sb = new StringBuilder();
        int problems = 0;

        if (table == null)
        {
            Debug.LogError($"<color=orange>[DialogueSetup]</color> {TABLE_PATH} 가 없다. 대사 테이블 에셋을 Git에서 복구할 것.");
            return;
        }

        table.Invalidate();

        var ids = new List<string>(table.AllIds);
        ids.Sort();
        sb.AppendLine($"대화 {ids.Count} 개");
        sb.AppendLine(new string('-', 60));

        foreach (var id in ids)
        {
            var lines = table.Get(id);
            // ProjectDialogue.Apply는 줄이 0개인 대화도 만들 수 있다. 첫 줄을 읽다 멈추지 말고 문제로 센다(D2-097).
            if (lines == null || lines.Count == 0)
            {
                sb.AppendLine($"[{id}]  0 줄   | (빈 대화)");
                sb.AppendLine($"NG  {id}: 줄이 하나도 없다 — 재생하면 아무것도 안 뜨고 바로 끝난다.");
                problems++;
                continue;
            }
            // 첫 줄을 같이 찍는다. 어느 대화인지 알아보기도 쉽고,
            // 따옴표 안의 쉼표가 제대로 한 칸으로 붙었는지 여기서 눈으로 확인된다.
            sb.AppendLine($"[{id}]  {lines.Count} 줄   | {lines[0].text}");

            var stage = new List<string>();
            for (int i = 0; i < lines.Count; i++)
            {
                var line = lines[i];
                string where = $"  {id} {i + 1}번째 줄";

                if (line.cast != null)
                {
                    stage.Clear();

                    // @자리 오타는 조용히 자동 배치로 떨어져서 눈으로는 절대 못 잡는다. 여기서 잡는다.
                    var claimed = new HashSet<int>();
                    foreach (var c in line.cast)
                    {
                        DialogueCastSO.SplitKey(c, out string ck, out _, out string slotName);
                        if (!string.IsNullOrEmpty(ck)) stage.Add(ck);
                        if (string.IsNullOrEmpty(slotName)) continue;

                        int idx = DialogueUI.SlotIndexOf(slotName);
                        if (idx < 0)
                        {
                            sb.AppendLine($"NG{where}: '{ck}' 의 자리 '{slotName}' 을 모르겠다 — 왼쪽/가운데/오른쪽 (left/center/right).");
                            problems++;
                        }
                        else if (!claimed.Add(idx))
                        {
                            sb.AppendLine($"NG{where}: 자리 '{slotName}' 을 둘 이상이 찍었다 — 뒤엣놈이 남는 칸으로 밀려난다.");
                            problems++;
                        }
                    }
                }

                if (i == 0 && line.cast == null)
                {
                    sb.AppendLine($"NG{where}: 첫 줄인데 cast 가 비었다 — 무대가 텅 빈 채로 시작한다.");
                    problems++;
                }

                if (stage.Count > DialogueUI.SLOT_COUNT)
                {
                    sb.AppendLine($"NG{where}: 무대에 {stage.Count} 명 — 슬롯은 {DialogueUI.SLOT_COUNT} 칸뿐이라 뒤가 잘린다.");
                    problems++;
                }

                if (string.IsNullOrEmpty(line.text))
                {
                    sb.AppendLine($"NG{where}: 대사가 비었다.");
                    problems++;
                }

                DialogueCastSO.SplitKey(line.speaker, out string sk, out string sexpr);
                if (!string.IsNullOrEmpty(sk))
                {
                    // 제일 흔한 저작 실수. 무대에 없는 캐릭터가 말하면 아무도 강조되지 않는다.
                    if (!stage.Contains(sk))
                    {
                        sb.AppendLine($"NG{where}: 화자 '{sk}' 가 무대(cast)에 없다 — 아무도 강조되지 않는다.");
                        problems++;
                    }
                    if (cast != null && cast.GetEntry(sk) == null)
                    {
                        sb.AppendLine($"NG{where}: 화자 키 '{sk}' 가 DialogueCast 명부에 없다.");
                        problems++;
                    }
                    if (cast != null && !string.IsNullOrEmpty(sexpr) &&
                        cast.GetEntry(sk) != null && cast.GetPortrait(sk, sexpr) == null)
                    {
                        sb.AppendLine($"주의{where}: '{sk}' 의 표정 '{sexpr}' 초상화가 없다 — 플레이스홀더로 뜬다.");
                    }
                }

                foreach (var key in stage)
                {
                    if (cast != null && cast.GetEntry(key) == null)
                    {
                        sb.AppendLine($"NG{where}: cast 키 '{key}' 가 DialogueCast 명부에 없다.");
                        problems++;
                    }
                }
            }
        }

        sb.AppendLine(new string('-', 60));
        sb.AppendLine(problems == 0 ? "문제 없음" : $"문제 {problems} 건");

        Directory.CreateDirectory("Temp");
        File.WriteAllText("Temp/Dialogue_Validate.txt", sb.ToString(), Encoding.UTF8);

        if (problems == 0)
            Debug.Log($"<color=cyan>[DialogueSetup]</color> 검증 통과 — 대화 {ids.Count} 개.\n{sb}");
        else
            Debug.LogError($"<color=orange>[DialogueSetup]</color> 문제 {problems} 건.\n{sb}");
    }

    // ══════════════════════════════════════════════════════════════════
    /// <summary>
    /// 지금 열려 있는 씬의 대화 UI 를 켜서 Game 뷰에서 레이아웃을 보게 한다.
    /// 플레이 모드에 들어가지 않으므로 던전 로딩을 기다릴 필요가 없다.
    /// 한 번 더 누르면 꺼진다. (끄는 걸 잊고 씬을 저장해도 DialogueUI 가
    /// Awake 에서 패널을 꺼주므로 게임에는 영향이 없다)
    /// </summary>
    [MenuItem("Tools/Dialogue/4. 레이아웃 미리보기 토글")]
    public static void TogglePreview()
    {
        var ui = Object.FindFirstObjectByType<DialogueUI>(FindObjectsInactive.Include);
        if (ui == null)
        {
            Debug.LogError("<color=orange>[DialogueSetup]</color> 지금 씬에 DialogueUI 가 없다. " +
                           "DialogueUI 프리팹이 배치된 씬(BattleScene·VillageScene 등)을 열었는지 확인할 것.");
            return;
        }

        bool on = ui.EditorPreviewToggle();

        // 끌 때는 미리보기가 건드린 오브젝트의 프리팹 오버라이드만 되돌린다. 그냥 패널만 끄면 견본 문장("본 마스터" 등)이
        // 씬 인스턴스의 오버라이드로 눌러앉아 나중에 프리팹을 고쳐도 안 따라온다. 인스턴스 전체를 되돌리면 씬에서만 고친
        // 다른 값까지 실행 취소 없이 지워졌다(D2-046). 건드린 오브젝트에 디자이너가 직접 둔 오버라이드는 함께 되돌아간다.
        if (!on)
        {
            foreach (var target in ui.EditorPreviewTargets())
                if (PrefabUtility.IsPartOfPrefabInstance(target))
                    PrefabUtility.RevertObjectOverride(target, InteractionMode.UserAction);
        }

        EditorUtility.SetDirty(ui);
        EditorSceneManager.MarkSceneDirty(ui.gameObject.scene);

        Selection.activeGameObject = ui.gameObject;
        Debug.Log($"<color=cyan>[DialogueSetup]</color> 레이아웃 미리보기 {(on ? "켬" : "끔")} — " +
                  "Game 뷰에서 확인하고, 값은 DialogueUI 인스펙터에서 바로 조정하면 된다.");
    }
}
