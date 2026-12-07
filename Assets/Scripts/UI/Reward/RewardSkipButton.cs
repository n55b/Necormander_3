using UnityEngine.UI;

/// <summary>
/// 보상 창의 건너뛰기 버튼 표지. 동작은 일반 Button과 같다.
/// UIHoverMotion은 이 타입을 보고 호버 연출을 붙이지 않고(키트 판은 호버 표시가 없다),
/// RewardSelectionUI.prefab과 Presentation 검사가 이 컴포넌트로 버튼을 찾는다. GUID를 지키려고 파일을 남긴다.
/// </summary>
public sealed class RewardSkipButton : Button {}
