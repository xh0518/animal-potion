using UnityEngine;

/// <summary>
/// 场景入口引导：每个场景加载时确保常驻 BGM 播放器存在（跨场景不销毁），并绑定指定音频。
/// 挂在每个场景的一个常驻对象上即可，自身不 DontDestroyOnLoad——只负责检查/唤醒真正的播放器。
/// </summary>
public class BGMBootstrapper : MonoBehaviour
{
    public AudioClip bgmClip;
    public float gapSeconds = 5f;

    private static bool _created;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Ensure()
    {
        // 背景音乐统一由 AudioVolumeSettings 的常驻 "BGM" 循环音源播放（受设置里的音乐音量控制）。
        // 这里原来的 PersistentBGMPlayer 会再起一个 AudioSource 播同一首曲子（播完间隔 5 秒再重播），
        // 与 BGM 循环源叠在一起 → 玩两分钟后就会“重复播出”。已停用这条旧链路，避免双份 BGM。
        _created = true;
    }
}