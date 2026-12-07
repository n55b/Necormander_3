using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 모든 게임플레이 씬 카메라가 공유하는 설정.
/// 에셋 위치: Assets/Resources/CameraSettings.asset (Resources 이름 "CameraSettings")
///
/// 이 에셋 값을 바꾸면 열려 있는 모든 씬 카메라에 반영된다 (에디터/플레이 모두).
/// 씬이 로드될 때도 자동 적용되므로 씬마다 카메라를 따로 설정할 필요가 없다.
/// 적용 로직: CameraSettingsApplier (런타임) / CameraSettingsApplierEditor (에디터)
///
/// 월드와 UI는 PixelArtUpscaleRig의 640×360 프레임에서 함께 그린다.
/// </summary>
[CreateAssetMenu(fileName = "CameraSettings", menuName = "Settings/Camera Settings")]
public class CameraSettingsSO : ScriptableObject
{
    public const string ResourcesName = "CameraSettings";

    [Header("Lens (CinemachineCamera)")]
    [Tooltip("화면에 보이는 세로 절반 크기(월드 유닛). 아무 값이나 사용 가능.")]
    // 렌즈·PPU·제외 씬은 편집 모드에서 씬에 적용하는 저작 값이라 Unity(Sunyunie 화면 탭)에서 고친다. 제작실은 읽기만 한다(이관 계획 2장 6항).
    [WorkshopReadOnly, Min(0.01f)] public float orthographicSize = 5.625f;

    [Header("Pixel Art")]
    [Tooltip("아트 원본의 PPU. 이 값에 맞는 렌즈 크기는 Sunyunie Panel에서 적용할 수 있습니다.")]
    [WorkshopReadOnly, Min(1)] public int assetsPPU = 32;
    [Tooltip("게임 프레임 표시와 장면 팔레트 페이드 셰이더 (Hidden/PixelArt/IntegerUpscale).")]
    public Shader upscaleShader;

    [Header("벡터 이펙트")]
    public Shader vectorShapeShader;
    [Range(1, 3)] public int vectorIndicatorStrokePixels = 1;
    [Range(1, 3)] public int vectorTelegraphStrokePixels = 1;
    public Color vectorIndicatorStroke = new Color32(50, 60, 57, 255);
    [Min(4)] public int playerLocatorPixels = 30;
    [Min(4)] public int enemyLocatorPixels = 30;
    [Min(4)] public int offscreenArrowPixels = 18;
    [Min(0)] public int offscreenArrowInsetPixels = 22;

    [Header("연속 명중 줌")]
    [Range(0, 18)] public int comboZoomPixelsPerHit = 2;
    [Range(0, 40)] public int comboZoomMaxPixels = 6;
    [Min(.05f)] public float comboZoomHalfLife = .85f;

    [Header("표시 이동 단위")]
    public PixelMotionStep playerMotion = PixelMotionStep.Continuous;
    public PixelMotionStep cameraMotion = PixelMotionStep.Continuous;
    public PixelMotionStep enemyMotion = PixelMotionStep.Continuous;
    public PixelMotionStep summonMotion = PixelMotionStep.Continuous;

    // 아래 네 Header는 제작실 화면 보기의 묶음(같은 Header = 한 묶음)을 가른다. 직렬화와 DATA 키는 칸 이름이라 순서를 바꿔도 값은 그대로다.
    [Header("월드 분위기")]
    [Range(0, .65f)] public float edgeMistOpacity = .34f;
    [Range(0, 48)] public int edgeMistWidth = 44;
    [Range(0, 2)] public float edgeMistSpeed = .65f;
    [Range(0, 1)] public float mistStrength = .26f;
    [Range(0, 2)] public float bloomStrength = .94f;
    [Range(.65f, 1.6f)] public float occlusionMistSize = 1;

    [Header("전투 손맛")]
    [Range(0f, 1f)] public float playerPoseStrength = .36f;
    [Range(0f, 1f)] public float enemyPoseStrength = .8f;
    [Range(0f, 1f)] public float singleEnemyContactRadius = .42f;
    [Range(0f, .5f)] public float contactKnockbackBonus = .15f;
    [Range(0f, 5f)] public float enemyRecoilPixels = 3;
    [Range(0f, 1.5f)] public float hudMotionStrength = 1;

    [Header("스침·마무리 연출")]
    [Range(0f, .5f)] public float grazeDuration = .28f;
    [Range(.05f, 1f)] public float grazeTimeScale = .38f;
    [Range(.03f, .35f)] public float grazeMargin = .27f;
    [Range(.3f, 3f)] public float grazeCooldown = 1.4f;
    [Range(0f, 1.2f)] public float finalBlowDuration = .72f;
    [Range(.05f, 1f)] public float finalBlowTimeScale = .15f;

    [Header("그림자·바람")]
    [Range(0, 1)] public float groundShadowStrength = .60f;
    [Range(-180, 180)] public float groundShadowAngle = -32f;
    // F8 고도 20°~90°(길이 = 1/tan(고도)). F7 [던전 조명 저장]이 그 범위를 그대로 쓴다.
    [Range(0f, 2.75f)] public float groundShadowLength = .56f;
    [Range(0, 4)] public int canopyWindPixels = 2;

    // LightingPreview(F8)가 없을 때 렌더러가 쓰는 값. 기본값은 옛 상수라 칸이 없는 에셋은 전과 같다.
    // 마을 조명(WORLD/VILLAGES)을 저장하지 않은 씬은 모두 이 값을 쓴다. 범위는 F8 슬라이더와 같다.
    [Header("조명 기본값 (장면 · F8 장면 기본값)")]
    [Range(0, 2)] public float sunIntensity = 1;
    [Range(0, 1.5f)] public float sunHighlight = LightingPreview.DefaultHighlight;
    public Color sunColor = Color.white;
    [Range(.05f, .95f)] public float bloomThreshold = LightingPreview.DefaultThreshold;
    [Range(.5f, 3)] public float bloomRadius = LightingPreview.DefaultRadius;
    [Range(0, 3)] public float shaftScale = 1;
    [Range(0, 3)] public float mistWindScale = 1;
    [Range(0, 1)] public float depthSuppression;
    [Range(0, 1)] public float cloudSuppression;
    [Range(0, 1)] public float airSuppression;

        // 방별 카메라 범위의 전역 기본값. 방 편집기에서 박스를 따로 지정한 방은 그 박스를 쓴다. 적용: CameraRoomBounds.
    [Header("카메라 범위 (방)")]
    [Tooltip("켜면 카메라가 지금 있는 방의 범위 밖을 비추지 않는다.")]
    public bool roomBoundsEnabled = true;
    [Tooltip("기본 범위의 기준선. 방 그림 전체(벽 타일 끝) 또는 바닥 타일 끝.")]
    public CameraBoundsBasis roomBoundsBasis = CameraBoundsBasis.Ground;
    [Range(-40, 40)] public int roomBoundsMarginLeft;
    [Range(-40, 40)] public int roomBoundsMarginRight;
    [Range(-40, 40)] public int roomBoundsMarginBottom;
    [Range(-40, 40)] public int roomBoundsMarginTop;
    [Range(0, 12)] public int roomBoundsShakeOverflowPixels = 4;

[Header("제외")]
    [Tooltip("여기 적은 씬 이름에는 적용하지 않는다.")]
    [WorkshopReadOnly] public List<string> excludedScenes = new List<string>();

    /// <summary>값이 바뀌었을 때 (인스펙터 수정 등) 발생.</summary>
    public static event Action Changed;

    static CameraSettingsSO _instance;
    public static CameraSettingsSO Instance
    {
        get
        {
            if (_instance == null) _instance = Resources.Load<CameraSettingsSO>(ResourcesName);
            return _instance;
        }
    }

    void OnEnable()
    {
        if (_instance == null) _instance = this;
    }

#if UNITY_EDITOR
    void OnValidate()
    {
        // OnValidate 안에서 다른 오브젝트를 바로 수정하면 경고가 나므로 한 틱 미룬다.
        UnityEditor.EditorApplication.delayCall -= RaiseChanged;
        UnityEditor.EditorApplication.delayCall += RaiseChanged;
    }
#endif

    static void RaiseChanged() => Changed?.Invoke();
}

public enum CameraBoundsBasis
{
    [InspectorName("방 그림 전체 (벽 끝)")] Wall = 0,
    [InspectorName("바닥 끝")] Ground = 1
}

public enum PixelMotionStep
{
    [InspectorName("소수점 이동")] Continuous = 0,
    [InspectorName("¼ 픽셀")] Quarter = 4,
    [InspectorName("½ 픽셀")] Half = 2,
    [InspectorName("1 픽셀")] Whole = 1
}
