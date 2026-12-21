using UnityEngine;

/// <summary>
/// 타이틀 '수정구슬' 연출 설정. (TitleCrystalBall 이 읽는다)
/// 에셋이라서 Play 중에 바꾼 값도 Play 를 꺼도 그대로 남는다.
/// 거리 단위: 특별한 말이 없으면 '그림 높이 대비 비율' (0.1 = 그림 높이의 10%).
/// </summary>
[CreateAssetMenu(fileName = "TitleCrystalBallSettings", menuName = "Settings/Title Crystal Ball Settings")]
public class TitleCrystalBallSettingsSO : ScriptableObject
{
    // 칸 이름·범위는 [KoLabel]이 한 벌로 가진다(D2-088). TitleCrystalBallEditor가 이 SO를 공용 한글 인스펙터
    // (DesignerAssetInspector)로 그리므로 칸을 더하거나 이름을 바꿔도 에디터를 고칠 필요가 없다. [Range]와 함께 달지 않는다
    // (속성 그리기는 하나만 적용된다).
    [System.Serializable]
    public class GlassLayer
    {
        [KoLabel("켜기"), Tooltip("이 원을 켜고 끈다")]
        public bool enabled = true;
        [KoLabel("위치"), Tooltip("구슬 중심 기준 위치 (구슬 반지름 대비). X- 왼쪽 / + 오른쪽, Y- 아래 / + 위. 보통 -1.5 ~ 1.5")]
        public Vector2 offset;
        [KoLabel("크기", 0.1f, 1.5f), Tooltip("원 크기 (구슬 반지름 대비). 1 = 구슬과 같은 크기. 이 원 안쪽이 밝게 남는다")]
        public float radius = 0.85f;
        [KoLabel("바깥 덮는 색"), Tooltip("원 바깥을 덮는 색 (보통 검정)")]
        public Color color = Color.black;
        [KoLabel("바깥 어둡기", 0f, 1f), Tooltip("원 바깥을 얼마나 어둡게 덮을지. 0 = 효과 없음, 1 = 완전히 덮음")]
        public float alpha = 0.3f;
        [KoLabel("이동량", 0f, 0.3f), Tooltip("마우스에 따라 움직이는 최대 거리. 클수록 '앞쪽' 층처럼 보인다")]
        public float parallax = 0.04f;
    }

    [Header("그림 / 색")]
    [KoLabel("그림"), Tooltip("구슬 안에 보일 그림 (Title_Image)")]
    public Sprite titleSprite;
    [KoLabel("그림 밝기", 0f, 2f), Tooltip("1 = 원본. 낮추면 어둡게, 높이면 밝게")]
    public float imageBrightness = 1f;
    [KoLabel("그림 색조"), Tooltip("그림에 곱해지는 색 (흰색 = 원본)")]
    public Color imageTint = Color.white;

    [Header("구슬 바깥 (어둡게)")]
    [KoLabel("테두리 바깥 밝기", 0f, 1f), Tooltip("구슬 테두리 바로 바깥의 그림 밝기. 0 = 바로 검정, 1 = 구슬 안과 같은 밝기")]
    public float outsideBrightness = 0.35f;
    [KoLabel("어두워지는 거리", 0.01f, 2f), Tooltip("구슬 테두리에서 이만큼 멀어지면 완전히 배경색이 된다 (그림 높이 대비). 작을수록 빨리 깜깜해짐")]
    public float outsideFade = 0.5f;
    [KoLabel("어두워지는 곡선", 0.2f, 4f), Tooltip("1 = 일정하게, 클수록 테두리 근처는 밝게 유지되다가 멀리서 급하게 어두워짐")]
    public float outsideFadeCurve = 1.5f;
    [KoLabel("가장 먼 곳 색"), Tooltip("구슬에서 멀어질수록 이 색으로 사라진다")]
    public Color backgroundColor = Color.black;

    [Header("구슬 위치 / 크기")]
    [KoLabel("위치"), Tooltip("구슬 기본 위치. (0,0) = 그림 왼쪽 아래, (1,1) = 오른쪽 위. 보통 -0.5 ~ 1.5")]
    public Vector2 orbCenter = new Vector2(0.735f, 0.5f);
    [KoLabel("크기 (반지름)", 0.05f, 1.5f), Tooltip("구슬 반지름 (그림 높이 대비). 0.5 = 화면 위아래에 딱 닿음")]
    public float orbRadius = 0.61f;

    [Header("둘러보기 (마우스 따라 움직임)")]
    [KoLabel("반응 거리", 0.05f, 2f), Tooltip("마우스가 구슬 중심에서 이만큼 떨어지면 최대로 둘러본다. 작을수록 예민, 더 멀어져도 더 움직이지 않음")]
    public float lookRadius = 0.6f;
    [KoLabel("구슬 이동량", 0f, 0.3f), Tooltip("구슬 테두리가 그림보다 더 움직이는 거리. 그림에 구슬 가장자리가 그려져 있으면 0 (테두리는 그림 이동을 항상 따라간다)")]
    public float orbMove = 0.03f;
    [KoLabel("그림 이동량", 0f, 0.3f), Tooltip("구슬 안 그림이 움직이는 최대 거리. 마우스 쪽 풍경이 더 드러난다")]
    public float imagePan = 0.06f;
    [KoLabel("따라오는 느긋함 (초)", 0.01f, 2f), Tooltip("클수록 천천히 따라온다")]
    public float smoothTime = 0.35f;
    [KoLabel("떠다님 세기", 0f, 1f), Tooltip("가만히 있어도 살짝 떠다니는 정도 (0 = 끔)")]
    public float idleBob = 0.08f;
    [KoLabel("떠다님 속도", 0f, 3f), Tooltip("떠다니는 속도")]
    public float idleBobSpeed = 1f;

    // 묶음 칸(GlassLayer)에는 [KoLabel]을 달지 않는다. 공용 인스펙터가 묶음을 직접 펼쳐 그리는데 속성 그리기가 붙으면
    // 머리줄 자리에 자식까지 겹쳐 그린다. 그래서 펼침 머리 이름은 DesignerInspectorLabels의 표 행이 맡고 Header가 묶음을 알린다.
    [Header("어둠 원 1 (원 바깥이 어두워짐, 뒤쪽)")]
    public GlassLayer layer1 = new GlassLayer
        { offset = new Vector2(-0.15f, 0.01f), radius = 0.85f, alpha = 0.3f, parallax = 0.03f };
    [Header("어둠 원 2 (원 바깥이 어두워짐, 앞쪽 · 2겹이 겹친 안쪽이 가장 밝음)")]
    public GlassLayer layer2 = new GlassLayer
        { offset = new Vector2(-0.30f, 0.05f), radius = 0.70f, alpha = 0.3f, parallax = 0.07f };

    /// <summary>처음 기본값으로 되돌린다 (그림은 유지).</summary>
    public void ResetToDefaults()
    {
        var sprite = titleSprite;
        var fresh = CreateInstance<TitleCrystalBallSettingsSO>();
        JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(fresh), this);
        titleSprite = sprite;
        if (Application.isPlaying) Destroy(fresh); else DestroyImmediate(fresh);
        // 다시 그리기는 호출부(TitleCrystalBallEditor)의 ball.Refresh()가 맡는다.
    }
}
