using UnityEngine;

/// <summary>
/// 릴리스 빌드에서 Debug.Log / LogWarning 출력을 끈다. 에러와 예외는 버그 리포트에 필요하므로 Player.log에 남긴다.
/// 에디터·Development Build·제작용 빌드(LEVEL_WORKSHOP)에서는 아무것도 하지 않는다. 제작판은 DATA 경고를 Player.log에 남겨야 한다.
/// </summary>
public static class ReleaseLogFilter
{
#if !UNITY_EDITOR && !DEVELOPMENT_BUILD && !LEVEL_WORKSHOP
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Apply()
    {
        Debug.unityLogger.filterLogType = LogType.Error;
    }
#endif
}
