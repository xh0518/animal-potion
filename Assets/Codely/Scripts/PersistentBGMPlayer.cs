using UnityEngine;

/// <summary>
/// 跨场景常驻 BGM 播放器：AudioSource 不勾选 loop，播完一整首后静默 gapSeconds 秒再重播。
/// 由 BGMBootstrapper 在每个场景入口确保唯一实例存在并 DontDestroyOnLoad。
/// </summary>
public class PersistentBGMPlayer : MonoBehaviour
{
    [Tooltip("每遍播完后静默多少秒再重播")]
    public float gapSeconds = 5f;

    private AudioSource _source;
    private float _nextPlayTime;
    private bool _prepared;

    public void Setup(AudioClip clip)
    {
        _source = gameObject.GetComponent<AudioSource>();
        if (_source == null) _source = gameObject.AddComponent<AudioSource>();
        _source.clip = clip;
        _source.loop = false;
        _source.playOnAwake = false;
        _source.spatialBlend = 0f; // 2D
        _source.volume = 0.6f;
        _source.Play();
        _nextPlayTime = Time.time + clip.length + gapSeconds;
        _prepared = true;
    }

    private void Update()
    {
        if (!_prepared || _source == null) return;
        if (!_source.isPlaying && Time.time >= _nextPlayTime)
        {
            _source.Play();
            _nextPlayTime = Time.time + _source.clip.length + gapSeconds;
        }
    }
}
