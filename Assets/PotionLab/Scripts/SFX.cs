using UnityEngine;
using PotionLab.UI;

namespace PotionLab
{
    /// <summary>
    /// 轻量 2D 音效播放器：从 Resources/Audio/SFX 加载。
    /// 一次性音效用 PlayClipAtPoint；研磨是持续动作，用一个常驻循环 AudioSource。
    /// </summary>
    public static class SFX
    {
        private static AudioClip _click;
        private static AudioClip _bottleClink;
        private static AudioClip _sun;
        private static AudioClip _rain;
        private static AudioClip _grind;

        // 研磨循环音源（跨场景常驻）
        private static AudioSource _grindSource;
        private static AudioSource _rainSource;

        private static AudioClip Load(ref AudioClip cache, string name)
        {
            if (cache != null) return cache;
            cache = Resources.Load<AudioClip>("Audio/SFX/" + name);
            return cache;
        }

        /// <summary>UI/按钮清脆点击</summary>
        public static void Click()
        {
            var c = Load(ref _click, "click");
            if (c != null) AudioSource.PlayClipAtPoint(c, Camera.main != null ? Camera.main.transform.position : Vector3.zero, 0.5f * AudioVolumeSettings.SfxVolume);
        }

        /// <summary>生成魔药：玻璃瓶碰撞声</summary>
        public static void PotionBottleClink()
        {
            var c = Load(ref _bottleClink, "potion_bottle_clink");
            if (c != null) AudioSource.PlayClipAtPoint(c, Camera.main != null ? Camera.main.transform.position : Vector3.zero, 0.7f * AudioVolumeSettings.SfxVolume);
        }

        /// <summary>阳光法术施放（一次性）</summary>
        public static void Sun()
        {
            var c = Load(ref _sun, "sun_spell");
            if (c != null) AudioSource.PlayClipAtPoint(c, Camera.main != null ? Camera.main.transform.position : Vector3.zero, 0.8f * AudioVolumeSettings.SfxVolume);
        }

        /// <summary>下雨循环：手势保持期间循环播放，结束时停止。</summary>
        public static void SetRain(bool on)
        {
            if (on)
            {
                if (_rainSource != null && _rainSource.isPlaying) return;
                var c = Load(ref _rain, "rain_spell");
                if (c == null) return;
                if (_rainSource == null)
                {
                    var go = new GameObject("SFX_Rain");
                    Object.DontDestroyOnLoad(go);
                    _rainSource = go.AddComponent<AudioSource>();
                    _rainSource.loop = true;
                    _rainSource.playOnAwake = false;
                    _rainSource.spatialBlend = 0f;
                    _rainSource.volume = 0.6f;
                }
                _rainSource.clip = c;
                _rainSource.volume = 0.6f;
                AudioVolumeSettings.Apply();
                _rainSource.Play();
            }
            else if (_rainSource != null && _rainSource.isPlaying)
            {
                _rainSource.Stop();
            }
        }

        /// <summary>水法术施放（一次性）</summary>
        public static void Rain()
        {
            var c = Load(ref _rain, "rain_spell");
            if (c != null) AudioSource.PlayClipAtPoint(c, Camera.main != null ? Camera.main.transform.position : Vector3.zero, 0.7f * AudioVolumeSettings.SfxVolume);
        }

        /// <summary>研磨循环：stirring=true 时开始循环播放研磨声，false 时停止。</summary>
        public static void SetGrinding(bool stirring)
        {
            if (stirring)
            {
                if (_grindSource != null && _grindSource.isPlaying) return;
                var c = Load(ref _grind, "grind");
                if (c == null) return;
                if (_grindSource == null)
                {
                    var go = new GameObject("SFX_Grinder");
                    Object.DontDestroyOnLoad(go);
                    _grindSource = go.AddComponent<AudioSource>();
                    _grindSource.loop = true;
                    _grindSource.playOnAwake = false;
                    _grindSource.spatialBlend = 0f;
                    _grindSource.volume = 0.55f;
                }
                _grindSource.clip = c;
                _grindSource.volume = 0.55f;
                AudioVolumeSettings.Apply();   // 首次创建时按当前音效音量缩放
                _grindSource.Play();
            }
            else
            {
                if (_grindSource != null && _grindSource.isPlaying) _grindSource.Stop();
            }
        }
    }
}
