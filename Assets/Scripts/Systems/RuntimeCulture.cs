using System.Globalization;
using UnityEngine;

/// <summary>
/// 숫자 표시 문화권을 Invariant로 고정한다(B-011). 아이템 효과 문구 같은 보간·ToString은 현재 문화권을 따르므로
/// de/fr/ru Windows에서는 툴팁 하나에 '1,5'와 '1.5'가 섞이고, fr의 P0는 비트맵 글꼴에 없는 NBSP를 넣는다.
/// 플레이어(SubsystemRegistration)와 에디터 편집 모드(제작실 미리보기·툴팁, 도메인 재로드마다)가 같은 훅 하나를 쓴다.
/// CurrentUICulture는 건드리지 않는다. 언어는 Localization 시작 선택기(명령줄 → PlayerPref → ko)가 정한다.
/// </summary>
public static class RuntimeCulture
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
#if UNITY_EDITOR
    [UnityEditor.InitializeOnLoadMethod]
#endif
    internal static void Apply()
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
    }
}
