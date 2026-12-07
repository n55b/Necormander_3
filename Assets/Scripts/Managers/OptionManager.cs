using UnityEngine;
using UnityEngine.UI;
using System.Collections;

public class OptionManager : MonoBehaviour
{
    // 정적(Static) 변수: 다른 씬(StartScene 등)에서 옵션 씬을 열 때, 설정 패널로 직행할지 여부
    public static bool OpenDirectlyToSettings = false;

    [Header("메뉴 패널")]
    public GameObject pauseMenuPanel;
    public GameObject settingsMenuPanel;

    [Header("음량 슬라이더")]
    public Slider bgmSlider;
    public Slider sfxSlider;

    // 언어 선택 줄은 뺐다(X26-5 A, 한국어 우선). 영어는 메뉴·보상만 번역돼 화면이 섞인다. 번역이 갖춰지기 전에는
    // '-language=en' 실행 인수로만 미리 본다(Localization Settings의 시작 선택기).

    private void Start()
    {
        // 옵션 직행 플래그에 따른 패널 초기화
        if (pauseMenuPanel != null) pauseMenuPanel.SetActive(false);
        if (settingsMenuPanel != null) settingsMenuPanel.SetActive(false);
        if (OpenDirectlyToSettings)
        {
            SwitchToSettingsPanel();
            // 직행 후 플래그 초기화 (다음에 인게임에서 ESC 누를 때 정상 작동하도록)
            OpenDirectlyToSettings = false;
        }
        else
        {
            SwitchToPausePanel();
        }

        // 초기 볼륨 설정 (SoundManager가 있으면 거기서, 없으면 PlayerPrefs에서 직접)
        float currentBgmVolume = (SoundManager.Instance != null) ? SoundManager.Instance.globalBgmVolume : PlayerPrefs.GetFloat(SoundManager.BgmVolumeKey, SoundManager.DefaultVolume);
        float currentSfxVolume = (SoundManager.Instance != null) ? SoundManager.Instance.globalSfxVolume : PlayerPrefs.GetFloat(SoundManager.SfxVolumeKey, SoundManager.DefaultVolume);

        if (bgmSlider != null)
        {
            bgmSlider.value = currentBgmVolume;
            bgmSlider.onValueChanged.AddListener(OnBgmSliderChanged);
        }

        if (sfxSlider != null)
        {
            sfxSlider.value = currentSfxVolume;
            sfxSlider.onValueChanged.AddListener(OnSfxSliderChanged);
        }
    }

    public void SwitchToSettingsPanel()
    {
        if (closing) return;
        UIOpenMotion.SetVisible(pauseMenuPanel, false);
        UIOpenMotion.SetVisible(settingsMenuPanel, true);
    }

    public void SwitchToPausePanel()
    {
        if (closing) return;
        UIOpenMotion.SetVisible(pauseMenuPanel, true);
        UIOpenMotion.SetVisible(settingsMenuPanel, false);
    }

    public void OnBgmSliderChanged(float value)
    {
        if (SoundManager.Instance != null)
        {
            SoundManager.Instance.UpdateBgmVolume(value);
        }
        else
        {
            PlayerPrefs.SetFloat(SoundManager.BgmVolumeKey, value);
        }
    }

    public void OnSfxSliderChanged(float value)
    {
        if (SoundManager.Instance != null)
        {
            SoundManager.Instance.UpdateSfxVolume(value);
        }
        else
        {
            PlayerPrefs.SetFloat(SoundManager.SfxVolumeKey, value);
        }
    }

    private bool closing;

    // 슬라이더는 눈금마다 값만 바꾸고 디스크에는 창이 사라질 때 한 번 쓴다. 옵션 씬은 닫기에서 언로드,
    // 메인 메뉴로 가기에서 파괴되므로 모든 출구가 여기를 지난다(종료 때는 Unity도 저장한다).
    private void OnDestroy() => PlayerPrefs.Save();

    public void CloseOption()
    {
        if (closing) return;
        closing = true;
        StartCoroutine(FadeAndUnload());
    }

    private IEnumerator FadeAndUnload()
    {
        UIOpenMotion.SetVisible(pauseMenuPanel, false);
        UIOpenMotion.SetVisible(settingsMenuPanel, false);
        while ((pauseMenuPanel != null && pauseMenuPanel.activeInHierarchy)
            || (settingsMenuPanel != null && settingsMenuPanel.activeInHierarchy))
            yield return null;

        var manager = SceneOptionManager.Instance;
        if (manager != null) manager.FinishClose();
        else HitStopManager.SetPaused(false, HitStopManager.PauseOwner.Options);
        UnityEngine.SceneManagement.SceneManager.UnloadSceneAsync(gameObject.scene);
    }

    // 설정 창의 'X' 또는 'Back' 버튼용 함수
    public void OnBackButtonClicked()
    {
        // SceneOptionManager가 없다는 것은 스타트씬 등에서 직행(Direct)으로 열렸다는 의미
        if (SceneOptionManager.Instance == null)
        {
            Debug.Log("<color=yellow>[OptionManager]</color> 스타트 씬에서 열렸으므로 창을 완전히 닫습니다.");
            CloseOption();
        }
        else
        {
            Debug.Log("<color=yellow>[OptionManager]</color> 인게임에서 열렸으므로 일시정지 메뉴로 돌아갑니다.");
            SwitchToPausePanel();
        }
    }

public void LoadMainMenu()
    {
        // 정지는 SceneLoader가 새 씬을 활성화하기 직전에 푼다. 여기서 풀면 페이드 동안 전투가 다시 돈다.
        UnityNote.SceneLoader.Load("StartScene");
    }
}
