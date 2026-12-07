using UnityEditor;
using UnityEngine;

// Tools/제작실/자동 점검: enters play mode in the room workshop and runs the self check there.
// RunBatch is the -Suite Workshop entry (Tools/Invoke-UnityVerification.ps1): the same check plus the content screens, then exit 0/1.
public static class WorkshopSelfCheckMenu
{
    // 런타임 어셈블리의 키를 직접 쓴다(InternalsVisibleTo, Assets/Scripts/AssemblyInfo.cs). 사본을 두면 한쪽만 바뀌어 점검이 조용히 시작하지 않는다.
    private const string Pending = WorkshopSelfCheck.PendingKey;

    [MenuItem("Tools/제작실/자동 점검 (Self Check)")]
    private static void Run()
    {
        if (EditorApplication.isPlaying || EditorApplication.isCompiling)
        {
            EditorUtility.DisplayDialog("자동 점검", "플레이 모드를 끄고, 컴파일이 끝난 뒤 실행해 주세요.", "확인");
            return;
        }
        SessionState.SetBool(Pending, true);
        if (!EditorApplication.ExecuteMenuItem("Tools/제작실/플레이 모드에서 열기"))
            SessionState.SetBool(Pending, false);
    }

    // The content stage saves to DATA, so only the isolated copy (company name set by the runner) may start it.
    public static void RunBatch()
    {
        if (!Application.isBatchMode || PlayerSettings.companyName != "NecromanderVerification" || !WorkshopBuild.CanOpenInPlayMode())
        {
            Debug.LogError("[자동 점검] 격리 검증 복사본(-Suite Workshop)의 배치 모드 편집 상태에서만 실행합니다.");
            EditorApplication.Exit(1);
            return;
        }
        SessionState.SetBool(Pending, true);
        WorkshopBuild.OpenInPlayMode();
    }
}
