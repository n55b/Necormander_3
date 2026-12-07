using System;
using System.Reflection;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

/// <summary>
/// 에디터 검사가 함께 쓰는 작은 도구. 여기엔 실제 결함을 막는 것만 둔다(감사 X08-06).
/// 런타임 internal 훅은 AssemblyInfo의 InternalsVisibleTo로 직접 부르고, 그래도 남는 비공개 멤버만 Field·Method로 찾는다.
/// </summary>
public static class VerifyKit
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    // 이름이 바뀐 멤버를 null로 돌려주면 스위트에서 원인 모를 NRE가 난다. 찾지 못하면 그 자리에서 이름을 들어 실패한다.
    public static FieldInfo Field(Type type, string name)
        => type.GetField(name, Any) ?? throw new MissingMemberException(type.Name, name);

    public static MethodInfo Method(Type type, string name)
        => type.GetMethod(name, Any) ?? throw new MissingMemberException(type.Name, name);

    /// <summary>렌더 타깃을 CPU 텍스처로 읽는다. 실패해도 RenderTexture.active를 되돌린다(뒤 검사의 화면 읽기가 엉뚱한 타깃을 보지 않게).</summary>
    public static Texture2D Read(RenderTexture rt, TextureFormat format = TextureFormat.RGBA32)
    {
        var previous = RenderTexture.active;
        var image = new Texture2D(rt.width, rt.height, format, false);
        try
        {
            RenderTexture.active = rt;
            image.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            return image;
        }
        catch
        {
            Object.DestroyImmediate(image);
            throw;
        }
        finally { RenderTexture.active = previous; }
    }

    /// <summary>
    /// 배치 에디터는 저장되지 않은 Untitled 씬으로 시작하고, 그 옆에는 Additive 임시 씬을 만들 수 없다.
    /// 그때만 StartScene을 연다. 대화형 에디터의 작업 씬은 건드리지 않는다.
    /// </summary>
    public static void EnsureSavedActiveScene()
    {
        if (Application.isBatchMode && string.IsNullOrEmpty(SceneManager.GetActiveScene().path))
            EditorSceneManager.OpenScene("Assets/Scenes/StartScene.unity", OpenSceneMode.Single);
    }
}
