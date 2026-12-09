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
    /// 최종 보스(MapGenerationDataSO.floorBosses의 가장 높은 층)를 잡았을 때 BossRoomEvent가 호출한다.
    /// 사망처럼 런을 끝낸다: 체크포인트를 지우고 시간을 멈춘다. 패널은 GameOverUI를 재사용하고 문구만 바꾼다.
    /// </summary>
    public void TriggerGameClear()
    {
        if (WorkshopTrial.Active && WorkshopTrial.Open()) return;
        SaveSystem.DeleteSave(); // 남기면 재시작·이어하기가 클리어한 런의 장비와 보스 층을 다시 연다.
        HitStopManager.SetPaused(true, HitStopManager.PauseOwner.GameOver);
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

    // 야전식당 페소 정산 결과를 패널 문구 아래에 붙인다(정산하지 않았으면 그대로). baseText가 있으면 그 문구로 먼저 되돌린다.
    private void AppendCoins(string baseText)
    {
        var label = gameOverPanel != null ? gameOverPanel.transform.Find("Text (TMP)")?.GetComponent<TextMeshProUGUI>() : null;
        if (label == null) return;
        if (baseText != null && label.text.Contains("\n페소")) label.text = label.text.Substring(0, label.text.IndexOf("\n페소"));
        if (RestaurantRun.LastSettledCoins > 0) label.text += "\n페소 +" + RestaurantRun.LastSettledCoins;
    }

    private void ClearCombatWarnings()
    {
        FeedbackOverlay.Instance?.SuppressCombatWarnings();
        GameManager.Instance?.ClearDamageScreenFeedback();
    }

    // 사망·클리어 때 체크포인트 삭제가 실패했으면(백신·클라우드 동기화의 잠금) 떠나기 전에 다시 지운다.
    // 남은 체크포인트는 마을(GameManager.Awake)과 이어하기가 끝난 런으로 다시 연다. 그래도 못 지우면 머물며 알린다.
    private bool LeaveRun()
    {
        if (SaveSystem.DeleteSave()) return true;
        var label = gameOverPanel != null ? gameOverPanel.transform.Find("Text (TMP)")?.GetComponent<TextMeshProUGUI>() : null;
        const string Notice = "\n세이브를 지우지 못했습니다. 잠시 후 다시 누르세요";
        if (label != null && !label.text.Contains(Notice)) label.text += Notice;
        return false;
    }

    public void RestartGame()
    {
        if (!LeaveRun()) return;
        HitStopManager.SetPaused(false, HitStopManager.PauseOwner.GameOver); // 게임 시간 재개
        // 튜토리얼에서 죽었으면 튜토리얼을 다시 연다. 마을로 가면 남은 IsRunning 때문에 던전 입구가 0층 저장을 거부한다.
        UnityNote.SceneLoader.Load(TutorialFlow.IsRunning ? SceneManager.GetActiveScene().name : "VillageScene");
    }

    public void GoToMainMenu()
    {
        if (!LeaveRun()) return;
        HitStopManager.SetPaused(false, HitStopManager.PauseOwner.GameOver); // 게임 시간 재개
        UnityNote.SceneLoader.Load("StartScene");
    }
}
