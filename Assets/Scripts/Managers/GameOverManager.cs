using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

public class GameOverManager : Singleton<GameOverManager>
{
    public GameObject gameOverPanel; // 게임오버 UI 패널

    // Instance 할당은 Singleton<T> 베이스가 Awake에서 처리(가드 포함). Start 레이스 해소.

    private void Start()
    {
        if(gameOverPanel != null)gameOverPanel.SetActive(false); // 게임 시작 시 게임오버 패널 비활성화
    }

    public void TriggerGameOver()
    {
        ClearCombatWarnings();
        AppendCoins("GameOver");
        UIOpenMotion.SetVisible(gameOverPanel, true); // 게임오버 패널 활성화
        UIEventBus.NotifyOpen("GameOver"); // UI 소리 설정의 창 이름
    }

    /// <summary>
    /// 던전 마지막 층(3층) 보스를 클리어했을 때 호출됩니다.
    /// 기존 GameOverUI(gameOverPanel)를 그대로 재사용하되, 자식 Text (TMP)의 문구만
    /// "GameClear!"로 바꿔서 띄웁니다.
    /// </summary>
    public void TriggerGameClear()
    {
        ClearCombatWarnings();
        if (gameOverPanel != null)
        {
            var textTransform = gameOverPanel.transform.Find("Text (TMP)");
            var tmp = textTransform != null ? textTransform.GetComponent<TextMeshProUGUI>() : null;
            if (tmp != null) tmp.text = "GameClear!";
            AppendCoins(null);

            UIOpenMotion.SetVisible(gameOverPanel, true);
            UIEventBus.NotifyOpen("GameClear"); // UI 소리 설정의 창 이름
        }
    }

    // 야전식당 금화 정산 결과를 패널 문구 아래에 붙인다(정산하지 않았으면 그대로). baseText가 있으면 그 문구로 먼저 되돌린다.
    private void AppendCoins(string baseText)
    {
        var label = gameOverPanel != null ? gameOverPanel.transform.Find("Text (TMP)")?.GetComponent<TextMeshProUGUI>() : null;
        if (label == null) return;
        if (baseText != null && label.text.Contains("\n금화")) label.text = label.text.Substring(0, label.text.IndexOf("\n금화"));
        if (RestaurantRun.LastSettledCoins > 0) label.text += "\n금화 +" + RestaurantRun.LastSettledCoins;
    }

    private void ClearCombatWarnings()
    {
        FeedbackOverlay.Instance?.SuppressCombatWarnings();
        GameManager.Instance?.ClearDamageScreenFeedback();
    }

    public void RestartGame()
    {
        HitStopManager.SetPaused(false, HitStopManager.PauseOwner.GameOver); // 게임 시간 재개
        UnityNote.SceneLoader.Load("VillageScene");
    }

    public void GoToMainMenu()
    {
        HitStopManager.SetPaused(false, HitStopManager.PauseOwner.GameOver); // 게임 시간 재개
        UnityNote.SceneLoader.Load("StartScene");
    }
}
