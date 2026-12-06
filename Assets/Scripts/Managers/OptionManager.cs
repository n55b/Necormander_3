using UnityEngine;
using UnityEngine.UI;
using TMPro;
using UnityEngine.Localization.Settings;
using System.Collections;
using System.Linq;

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

    [Header("다국어")]
    public TMP_Dropdown languageDropdown;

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

        StartCoroutine(InitLanguageDropdown());
    }

    private IEnumerator InitLanguageDropdown()
    {
        // 로컬라이제이션 초기화 대기
        yield return LocalizationSettings.InitializationOperation;

        if (languageDropdown != null)
        {
            // 현재 선택된 언어의 인덱스를 찾아 드롭다운에 설정
            var locales = LocalizationSettings.AvailableLocales.Locales;
            var currentLocale = LocalizationSettings.SelectedLocale;

            // 항목을 언어 목록으로 다시 만들어 i번째 항목 == locales[i]를 보장한다 (한국어 / English).
            languageDropdown.ClearOptions();
            languageDropdown.AddOptions(locales.Select(l => l.Identifier.CultureInfo != null ? l.Identifier.CultureInfo.NativeName : l.LocaleName).ToList());
            
            for (int i = 0; i < locales.Count; i++)
            {
                if (locales[i] == currentLocale)
                {
                    languageDropdown.SetValueWithoutNotify(i);
                    break;
                }
            }

            // 값이 바뀔 때 언어 변경 이벤트 등록
            languageDropdown.onValueChanged.AddListener(OnLanguageChanged);
        }
    }

    public void OnLanguageChanged(int index)
    {
        StartCoroutine(ChangeLanguageCoroutine(index));
    }

    private IEnumerator ChangeLanguageCoroutine(int index)
    {
        yield return LocalizationSettings.InitializationOperation;
        var locales = LocalizationSettings.AvailableLocales.Locales;
        if (index >= 0 && index < locales.Count)
        {
            LocalizationSettings.SelectedLocale = locales[index];
            Debug.Log($"<color=cyan>[OptionManager]</color> 언어가 변경되었습니다: {locales[index].Identifier.Code}");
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
