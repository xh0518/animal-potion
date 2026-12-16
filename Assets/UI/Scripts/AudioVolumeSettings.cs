using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PotionLab.UI
{
    /// <summary>
    /// 音乐 / 音效音量设置：存 PlayerPrefs，并实时应用到场景里的 AudioSource。
    /// 音乐源的判定：循环播放，或物体名里带 music / bgm；其余都按音效处理。
    /// 没有音频源时也会正常保存，后续场景的音频会按保存的值应用。
    /// </summary>
    public static class AudioVolumeSettings
    {
        private const string MusicKey = "settings.audio.music";
        private const string SfxKey = "settings.audio.sfx";
        public const float DefaultVolume = 0.7f;

        private static readonly Dictionary<int, float> BaseVolumes = new Dictionary<int, float>();
        private static AudioSource musicSource;
        private static bool initialized;

        public static float MusicVolume => PlayerPrefs.GetFloat(MusicKey, DefaultVolume);

        public static float SfxVolume => PlayerPrefs.GetFloat(SfxKey, DefaultVolume);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Initialize()
        {
            if (initialized) return;
            initialized = true;

            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            EnsureMusic();
            Apply();
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            // 不能清 BaseVolumes：清掉后会把「已经缩放过的音量」当成基准再乘一次，
            // 每切一次场景音量就变小（越来越小）。跨场景的 BGM 实例 ID 不变，基准保留即可。
            EnsureMusic();
            Apply();
        }

        /// <summary>背景音乐：跨场景常驻，音量由 MusicVolume 控制。</summary>
        private static void EnsureMusic()
        {
            // 先找场景里已有的 BGM（跨场景常驻 / 关闭域重载后重新进 Play 的残留），
            // 避免每次都新建一个导致背景音乐叠在一起播。
            AudioSource existing = null;
            var all = Object.FindObjectsOfType<AudioSource>(true);
            for (int i = 0; i < all.Length; i++)
            {
                var s = all[i];
                if (s == null || s.gameObject.name != "BGM") continue;
                if (existing == null) existing = s;
                else Object.Destroy(s.gameObject);
            }
            if (existing != null)
            {
                musicSource = existing;
                if (!existing.isPlaying) existing.Play();
                return;
            }

            var clip = Resources.Load<AudioClip>("BGM/bgm_cheerful_2min");
            if (clip == null) return;

            var go = new GameObject("BGM");
            Object.DontDestroyOnLoad(go);
            musicSource = go.AddComponent<AudioSource>();
            musicSource.clip = clip;
            musicSource.loop = true;
            musicSource.playOnAwake = false;
            musicSource.spatialBlend = 0f;
            musicSource.volume = 0.45f;
            musicSource.Play();
        }

        public static void SetMusicVolume(float value)
        {
            PlayerPrefs.SetFloat(MusicKey, Mathf.Clamp01(value));
            PlayerPrefs.Save();
            Apply();
        }

        public static void SetSfxVolume(float value)
        {
            PlayerPrefs.SetFloat(SfxKey, Mathf.Clamp01(value));
            PlayerPrefs.Save();
            Apply();
        }

        /// <summary>把保存的音量应用到当前场景所有 AudioSource。</summary>
        public static void Apply()
        {
            var sources = Object.FindObjectsOfType<AudioSource>(true);
            for (int i = 0; i < sources.Length; i++)
            {
                var source = sources[i];
                if (source == null) continue;

                int id = source.GetInstanceID();
                if (!BaseVolumes.TryGetValue(id, out float baseVolume))
                {
                    baseVolume = source.volume;
                    BaseVolumes[id] = baseVolume;
                }

                source.volume = baseVolume * (IsMusic(source) ? MusicVolume : SfxVolume);
            }
        }

        public static void Save()
        {
            PlayerPrefs.Save();
        }

        private static bool IsMusic(AudioSource source)
        {
            // 只按名字判定：循环音源也可能是音效（例如研磨声）。
            string name = source.gameObject.name;
            return name.IndexOf("music", System.StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("bgm", System.StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
