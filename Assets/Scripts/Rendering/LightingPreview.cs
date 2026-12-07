using UnityEngine;

// Play-session overrides. Room profiles and authoring assets continue to supply the defaults.
[System.Serializable]
public sealed class LightingPreview
{
    public static LightingPreview Active { get; internal set; }
    // 장면이 저작한 기본 모습(마을 DATA 조명). F7·F8 복원은 조정(Active)만 지우므로 그 뒤에도 이 모습으로 돌아간다. 렌더러는 Current를 읽는다.
    public static LightingPreview Base { get; internal set; }
    public static LightingPreview Current => Active ?? Base;
    public const float DefaultHighlight = .24f, DefaultThreshold = .53f, DefaultRadius = 1.35f;
    public float azimuth, elevation, intensity = 1, shadows, highlight = DefaultHighlight;
    public Color sun = Color.white;
    public float bloom, threshold = DefaultThreshold, radius = DefaultRadius, mist, shafts = 1, wind = 1, canopy;
    public float depthSuppression;
    public float cloudSuppression; // Missing in older lighting presets, which use the full room strength.
    public float airSuppression; // Zero keeps the authored density in previously saved lighting presets.
    public float borderOpacity, borderWidth, borderSpeed;

    public static LightingPreview From(CameraSettingsSO settings) => new LightingPreview
    {
        azimuth = Mathf.Repeat(settings.groundShadowAngle + 180,360),
        elevation = Mathf.Atan2(1,settings.groundShadowLength) * Mathf.Rad2Deg,
        shadows = settings.groundShadowStrength,
        bloom = settings.bloomStrength, mist = settings.mistStrength, canopy = settings.canopyWindPixels,
        borderOpacity = settings.edgeMistOpacity, borderWidth = settings.edgeMistWidth, borderSpeed = settings.edgeMistSpeed,
        intensity = settings.sunIntensity, highlight = settings.sunHighlight, sun = settings.sunColor,
        threshold = settings.bloomThreshold, radius = settings.bloomRadius, shafts = settings.shaftScale, wind = settings.mistWindScale,
        depthSuppression = settings.depthSuppression, cloudSuppression = settings.cloudSuppression, airSuppression = settings.airSuppression
    };

    // F8 초안은 Base를 직접 고치면 안 된다(복원할 곳이 사라진다). 필드가 모두 값 형식이라 얕은 복사로 충분하다.
    internal LightingPreview Copy() => (LightingPreview)MemberwiseClone();

    // From의 역변환: 카메라 설정 문서의 칸 19개(공개 필드 하나에 칸 하나). 정수 칸(외곽 폭·나무 바람)은 반올림한다(Parse가 "44.2"를 int로 바꾸지 못한다).
    // 소수 자릿수 정리는 저장하는 쪽(WorkshopTuning의 Format 단계)이 맡는다.
    internal (string path, object value)[] ToSettings() => new (string, object)[]
    {
        ("groundShadowAngle",Mathf.Repeat(azimuth,360)-180), ("groundShadowLength",Mathf.Clamp(1/Mathf.Tan(elevation*Mathf.Deg2Rad),0,2.75f)),
        ("groundShadowStrength",shadows), ("bloomStrength",bloom), ("mistStrength",mist), ("canopyWindPixels",Mathf.RoundToInt(canopy)),
        ("edgeMistOpacity",borderOpacity), ("edgeMistWidth",Mathf.RoundToInt(borderWidth)), ("edgeMistSpeed",borderSpeed),
        ("sunIntensity",intensity), ("sunHighlight",highlight), ("sunColor",sun), ("bloomThreshold",threshold), ("bloomRadius",radius),
        ("shaftScale",shafts), ("mistWindScale",wind), ("depthSuppression",depthSuppression), ("cloudSuppression",cloudSuppression),
        ("airSuppression",airSuppression),
    };

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset() { Active = null; Base = null; }
}
