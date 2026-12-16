using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PotionLab.UI
{
    /// <summary>
    /// 设置界面：Slider_1 音乐音量、Slider_2 音效音量、Button_esc 保存并退出、Button_back 返回主菜单。
    /// 数值保存到 <see cref="AudioVolumeSettings"/>，并实时应用。
    /// </summary>
    public class UISetUpPanel : MonoBehaviour
    {
        [Header("音量")]
        public Slider musicSlider;     // Slider_1
        public Slider sfxSlider;       // Slider_2
        public TMP_Text musicValueText; // Text_des_num_1
        public TMP_Text sfxValueText;   // Text_des_num_2

        [Header("按钮")]
        public Button backButton;      // Button_back
        public Button escButton;       // Button_esc

        private void Awake()
        {
            AutoFind();
            InitSlider(musicSlider, AudioVolumeSettings.MusicVolume, OnMusicChanged);
            InitSlider(sfxSlider, AudioVolumeSettings.SfxVolume, OnSfxChanged);
            UpdateLabels();

            // 徒手拖动音量条（uGUI Slider 原本只响应 EventSystem 鼠标/射线）。
            HandSliderDrag.Attach(musicSlider);
            HandSliderDrag.Attach(sfxSlider);

            if (backButton != null)
            {
                backButton.onClick.RemoveListener(Back);
                backButton.onClick.AddListener(Back);
            }
            if (escButton != null)
            {
                escButton.onClick.RemoveListener(QuitGame);
                escButton.onClick.AddListener(QuitGame);
            }
        }

        private void AutoFind()
        {
            if (musicSlider == null) musicSlider = FindSlider("Canvas/Slider_1");
            if (sfxSlider == null) sfxSlider = FindSlider("Canvas/Slider_2");
            if (musicValueText == null) musicValueText = FindText("Canvas/Text_des_num_1");
            if (sfxValueText == null) sfxValueText = FindText("Canvas/Text_des_num_2");
            if (backButton == null) backButton = FindButton("Canvas/Button_back");
            if (escButton == null) escButton = FindButton("Canvas/Button_esc");
        }

        private Slider FindSlider(string path)
        {
            var t = transform.Find(path);
            return t != null ? t.GetComponent<Slider>() : null;
        }

        private TMP_Text FindText(string path)
        {
            var t = transform.Find(path);
            return t != null ? t.GetComponent<TMP_Text>() : null;
        }

        private Button FindButton(string path)
        {
            var t = transform.Find(path);
            return t != null ? t.GetComponent<Button>() : null;
        }

        private static void InitSlider(Slider slider, float value, UnityEngine.Events.UnityAction<float> onChanged)
        {
            if (slider == null) return;
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.SetValueWithoutNotify(Mathf.Clamp01(value));
            slider.onValueChanged.RemoveListener(onChanged);
            slider.onValueChanged.AddListener(onChanged);
        }

        private void OnMusicChanged(float value)
        {
            AudioVolumeSettings.SetMusicVolume(value);
            UpdateLabels();
        }

        private void OnSfxChanged(float value)
        {
            AudioVolumeSettings.SetSfxVolume(value);
            UpdateLabels();
        }

        private void UpdateLabels()
        {
            if (musicValueText != null)
                musicValueText.text = Mathf.RoundToInt(AudioVolumeSettings.MusicVolume * 100f) + "%";
            if (sfxValueText != null)
                sfxValueText.text = Mathf.RoundToInt(AudioVolumeSettings.SfxVolume * 100f) + "%";
        }

        /// <summary>Button_back：返回上一层（主菜单）。</summary>
        public void Back()
        {
            var menu = FindObjectOfType<UIManualMenu>();
            if (menu != null)
            {
                menu.BackToMenu();
                return;
            }

            // 没有主菜单时（单独实例化这个界面），只收起自己。
            var display = GetComponent<UIBagDisplay>();
            if (display != null) display.SetOpen(false);
        }

        /// <summary>Button_esc：保存设置并关闭游戏（编辑器里退出播放模式）。</summary>
        public void QuitGame()
        {
            AudioVolumeSettings.Save();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
