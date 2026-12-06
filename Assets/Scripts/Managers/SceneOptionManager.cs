using UnityEngine;
using UnityEngine.SceneManagement;

public class SceneOptionManager : MonoBehaviour
{
    public static SceneOptionManager Instance;

    public bool isOptionOpen = false;

    private void Awake()
    {
        Instance = this;
    }

    // 파괴된 주인을 정적 칸에 남기지 않는다(GameManager.OnDestroy와 같은 규약).
    private void OnDestroy() { if (Instance == this) Instance = null; }

    public void OpenOptionScene()
    {
        // 로딩 중에 옵션 씬을 Additive 로 얹으면 층 이동이 단계 없는 Single 경로로 바뀐다.
        if (UnityNote.SceneLoader.IsLoading) return;
        if (isOptionOpen || SceneManager.GetSceneByName("OptionScene").isLoaded) return;
        // 게임을 멈추고, 옵션 중에는 다른 창이 안 뜨게 한다(키로 여는 창은 거절, 보상 등 이벤트 창은 보류).
        isOptionOpen = UIPopUpManager.Instance == null || UIPopUpManager.Instance.OpenOption();
        if(isOptionOpen)
        {
            SceneManager.LoadScene("OptionScene", LoadSceneMode.Additive);
            UIEventBus.NotifyOpen("Option"); // UI 소리 설정의 창 이름
        }
    }

    public void CloseOptionScene()
    {
        var options = FindFirstObjectByType<OptionManager>();
        if (options != null) options.CloseOption();
    }

    internal void FinishClose()
    {
        if (isOptionOpen) UIEventBus.NotifyClose("Option");
        isOptionOpen = false;

        UIPopUpManager.Instance?.CloseOption(); // 게임 재개 + 보류된 창 띄우기
    }
}