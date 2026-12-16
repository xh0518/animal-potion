using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR;
using Unity.XR.PXR;

namespace TransmigrationBureau.MR
{
    /// <summary>
    /// 混合现实「透视背景」：把主相机的纯色底换成 PICO 彩色透视（VST），
    /// 让真实房间成为背景，虚拟场景直接叠加在现实里。
    ///
    /// 生效条件：
    ///   1. 只对 PICO 真机（Android 打包运行）生效；编辑器 / 电脑模式保持原来的灰底，
    ///      所以编辑器预览、截图、PC 调试流程完全不受影响。
    ///   2. 工程设置里要勾选 Video Seethrough（打包时写入 AndroidManifest 的 enable_vst=1），
    ///      见菜单 MixedReality / 开启透视工程设置 与 Docs/混合现实_开启说明.md。
    ///
    /// 三个场景都不用手工挂：场景加载后会自动挂到主相机上（见 Bootstrap），
    /// 场景切换（种植园 / 商店 / 工坊）后也会自动补到新相机。
    /// 需要单独调参时，也可以手动把本组件挂到相机，并在 Inspector 里改参数。
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("TransmigrationBureau/Mixed Reality Passthrough")]
    public class MixedRealityPassthrough : MonoBehaviour
    {
        [Header("背景")]
        [Tooltip("透视底色：必须是纯黑 + alpha 0。PICO 运行时只把这部分像素让给摄像头画面，" +
                 "不透明的地方仍然显示虚拟物体。")]
        public Color passthroughBackground = new Color(0f, 0f, 0f, 0f);

        [Header("开关")]
        [Tooltip("进入场景时自动开启透视。")]
        public bool enableOnStart = true;
        [Tooltip("等待 XR 会话就绪的最长秒数；真机首帧头显可能还没注册。")]
        public float sessionWaitSeconds = 8f;
        [Tooltip("在控制台输出透视状态，真机排查时打开。")]
        public bool logState = true;

        /// <summary>当前是否已经打开透视（已下发开启指令）。</summary>
        public bool IsPassthroughEnabled { get; private set; }

        /// <summary>只有 Android 真机才可能用透视；编辑器与电脑模式一律跳过。</summary>
        public static bool IsSupported =>
            Application.isMobilePlatform && Application.platform == RuntimePlatform.Android;

        /// <summary>主相机上的透视组件（没有就返回 null）。</summary>
        public static MixedRealityPassthrough Instance { get; private set; }

        /// <summary>真机才会被 SDK 回调更新的最近一次透视状态。</summary>
        public PxrVstStatus VstStatus { get; private set; } = PxrVstStatus.Disabled;

        private Camera targetCamera;
        private CameraClearFlags savedClearFlags;
        private Color savedBackgroundColor;
        private bool cameraStateSaved;
        private Coroutine enableRoutine;
        private bool gotVstStatus;

        /// <summary>
        /// 场景加载完成后自动挂到主相机；同时监听后续的切场景，
        /// 让切到种植园 / 商店 / 工坊后新相机也能拿到透明底。
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (!IsSupported) return;

            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            EnsureOnMainCamera();
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            EnsureOnMainCamera();
        }

        /// <summary>确保主相机上有透视组件；返回挂上的组件（失败返回 null）。</summary>
        public static MixedRealityPassthrough EnsureOnMainCamera()
        {
            if (!IsSupported) return null;

            var camera = FindMainCamera();
            if (camera == null)
            {
                Debug.LogWarning("[MR] 没找到主相机，透视背景未启用。");
                return null;
            }

            var component = camera.GetComponent<MixedRealityPassthrough>();
            if (component == null) component = camera.gameObject.AddComponent<MixedRealityPassthrough>();
            Instance = component;
            return component;
        }

        private void Awake()
        {
            Instance = this;
            if (targetCamera == null) targetCamera = GetComponent<Camera>();
            if (targetCamera == null) targetCamera = FindMainCamera();
        }

        private void OnEnable()
        {
            PXR_Manager.VstDisplayStatusChanged += OnVstDisplayStatusChanged;
        }

        private void OnDisable()
        {
            PXR_Manager.VstDisplayStatusChanged -= OnVstDisplayStatusChanged;
            if (Instance == this) Instance = null;
        }

        private void Start()
        {
            if (!IsSupported)
            {
                // 编辑器 / 电脑模式：什么都不做，保留灰度底的调试视角。
                enabled = false;
                return;
            }

            if (targetCamera == null) targetCamera = FindMainCamera();
            if (targetCamera == null)
            {
                Debug.LogWarning("[MR] 没找到主相机，透视背景未启用。");
                enabled = false;
                return;
            }

            if (enableOnStart) enableRoutine = StartCoroutine(EnableWhenSessionReady());
        }

        /// <summary>打开透视：相机底改透明 + 下发 VST 开关。可被 UI 或外部流程调用。</summary>
        public void EnablePassthrough()
        {
            if (targetCamera == null || !IsSupported) return;

            SaveCameraState();
            targetCamera.clearFlags = CameraClearFlags.SolidColor;
            targetCamera.backgroundColor = passthroughBackground;

            try
            {
                // 内部会调用 UPxr_SetSeeThroughBackground(true)；
                // 会话刚起来时第一次可能不生效，后面再补一次原生调用。
                PXR_Manager.EnableVideoSeeThrough = true;
                PXR_Plugin.Boundary.UPxr_SetSeeThroughBackground(true);
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("[MR] 打开透视失败：" + ex.GetType().Name + " " + ex.Message);
            }

            IsPassthroughEnabled = true;
            if (logState) Debug.Log("[MR] 透视已请求开启（VST=" + VstStatus + "）。");
        }

        /// <summary>关闭透视并还原相机原来的底色，回到普通 VR 的纯色底。</summary>
        public void DisablePassthrough()
        {
            if (enableRoutine != null)
            {
                StopCoroutine(enableRoutine);
                enableRoutine = null;
            }

            if (targetCamera != null && cameraStateSaved)
            {
                targetCamera.clearFlags = savedClearFlags;
                targetCamera.backgroundColor = savedBackgroundColor;
            }

            try
            {
                PXR_Manager.EnableVideoSeeThrough = false;
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("[MR] 关闭透视失败：" + ex.GetType().Name + " " + ex.Message);
            }

            IsPassthroughEnabled = false;
            if (logState) Debug.Log("[MR] 透视已关闭，恢复原色底。");
        }

        /// <summary>透视开关（给界面按钮用）。</summary>
        public void TogglePassthrough()
        {
            if (IsPassthroughEnabled) DisablePassthrough();
            else EnablePassthrough();
        }

        /// <summary>
        /// 等 XR 会话就绪再开透视：首帧 XRSettings.isDeviceActive 可能还是 false，
        /// 太早调用会静默失败；等不到也不阻塞，直接尝试。
        /// </summary>
        private IEnumerator EnableWhenSessionReady()
        {
            // 先把底色换成透明黑，避免真机第一帧闪一下灰。
            SaveCameraState();
            if (targetCamera != null)
            {
                targetCamera.clearFlags = CameraClearFlags.SolidColor;
                targetCamera.backgroundColor = passthroughBackground;
            }

            float waited = 0f;
            while (!XRSettings.isDeviceActive && waited < sessionWaitSeconds)
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }

            EnablePassthrough();
            yield return new WaitForSecondsRealtime(0.5f);
            // 会话与 VST 服务刚起来时第一次下发可能被吞掉，补一次。
            EnablePassthrough();
            enableRoutine = null;

            yield return new WaitForSecondsRealtime(1.5f);
            if (!gotVstStatus)
            {
                Debug.LogWarning("[MR] 没收到 VST 状态回调，真机上看不到透视时请检查工程设置 enable_vst。");
            }
            else if (VstStatus == PxrVstStatus.Disabled)
            {
                Debug.LogWarning("[MR] VST 状态为 Disabled：确认打包时 Video Seethrough 已勾选并在系统里允许彩色透视。");
            }
        }

        private void OnVstDisplayStatusChanged(PxrVstStatus status)
        {
            VstStatus = status;
            gotVstStatus = true;
            if (logState) Debug.Log("[MR] VST 状态变化：" + status);
        }

        // 切后台回来时系统会重置透视背景，需要重新下发。
        private void OnApplicationPause(bool pause)
        {
            if (!pause && IsPassthroughEnabled) EnablePassthrough();
        }

        private void OnApplicationFocus(bool focus)
        {
            if (focus && IsPassthroughEnabled) EnablePassthrough();
        }

        private void SaveCameraState()
        {
            if (targetCamera == null || cameraStateSaved) return;
            savedClearFlags = targetCamera.clearFlags;
            savedBackgroundColor = targetCamera.backgroundColor;
            cameraStateSaved = true;
        }

        private static Camera FindMainCamera()
        {
            var main = Camera.main;
            if (main != null) return main;

            // 没打 MainCamera 标签时的兜底：XR 用的双眼相机（不是背包预览之类的截图相机）。
            var cameras = UnityEngine.Object.FindObjectsOfType<Camera>();
            Camera fallback = null;
            for (int i = 0; i < cameras.Length; i++)
            {
                var cam = cameras[i];
                if (cam == null || cam.targetTexture != null) continue;
                if (cam.stereoTargetEye == StereoTargetEyeMask.Both) return cam;
                if (fallback == null) fallback = cam;
            }

            return fallback;
        }
    }
}
