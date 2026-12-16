using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace PotionLab
{
    /// <summary>
    /// 电脑端控制模式：鼠标位置模拟眼部追踪（世界光标），左键抓取，右键长按握拳。
    /// F1 在「电脑控制 / XR 控制」之间切换；未接入 XR 设备时默认进入电脑控制。
    /// 光标同时充当手部代理，使研磨钵的「握拳悬于钵上方」判定在电脑端同样成立。
    /// </summary>
    public class PCControlMode : MonoBehaviour
    {
        [Header("引用")]
        public PCPointerInteractor pointer;
        public HandFistDetector fistDetector;
        public Camera targetCamera;

        [Header("开关")]
        [Tooltip("切换电脑控制 / XR 控制的按键。")]
        public Key toggleKey = Key.F1;
        [Tooltip("启动时直接进入电脑控制。")]
        public bool startInPCMode = false;
        [Tooltip("未检测到 XR 设备时自动进入电脑控制。")]
        public bool autoEnableWithoutXRDevice = true;
        [Tooltip("编辑器里即使接入了 XR 插件（但没有头显）也强制电脑控制，方便在 Game 视图里测试。真机 / 打包不受影响。")]
        public bool forcePCModeInEditor = true;

        [Header("光标")]
        [Tooltip("未命中任何物体时，光标距离相机的距离（米）。")]
        public float defaultCursorDistance = 2f;
        [Tooltip("光标小圆点直径（米）。")]
        public float cursorSize = 0.016f;

        [Header("握拳")]
        [Tooltip("右键长按多久算握拳（秒）。")]
        public float fistHoldDuration = 0.35f;
        [Tooltip("电脑端手部代理相对光标的高度偏移（米）。")]
        public float handOffset = 0.18f;

        [Tooltip("忽略比该距离更近的命中，避免相机自身附件挡住瞄准。")]
        public float minHitDistance = 0.15f;

        [Tooltip("被抓物挂接点相对光标沿视线前移的距离（米）。")]
        public float grabForwardOffset = 0.05f;

        [Header("电脑端取景")]
        [Tooltip("电脑控制时相机注视的工作区目标点（世界坐标）。")]
        public Vector3 pcViewTarget = new Vector3(0.10f, 1.05f, 0.60f);
        [Tooltip("电脑控制时相机相对原始位置的后退与抬高（米）。玩家不可移动，这里只调整观察视角。")]
        public Vector3 pcViewOffset = new Vector3(0f, 0.24f, -0.8f);

        [Tooltip("进入电脑控制时禁用其他 XR 交互器，避免与鼠标指针争抢同一物体。")]
        public bool disableOtherInteractors = true;

        /// <summary>当前是否处于电脑控制模式。</summary>
        public bool IsPCMode { get; private set; }

        /// <summary>最近一帧读到的鼠标坐标（已裁剪到相机视口内）。</summary>
        public Vector2 LastMousePosition { get; private set; }

        /// <summary>最近一帧的瞄准射线。</summary>
        public Ray LastPointerRay { get; private set; }

        private Transform cursor;
        private Transform handProxy;
        private Transform grabPoint;
        private GameObject cursorDot;

        private Vector3 savedCamLocalPos;
        private Quaternion savedCamLocalRot;
        private bool camStateSaved;

        private readonly List<XRBaseInteractor> suspendedInteractors = new List<XRBaseInteractor>();
        private readonly List<bool> suspendedStates = new List<bool>();

        private InputAction toggleAction;
        private InputAction clickAction;
        private InputAction fistAction;

        private float cursorDistance = 2f;
        private float rightHoldTime;
        private bool grabbing;
        private bool clickPressed;
        private bool clickReleased;

        private void Awake()
        {
            if (targetCamera == null) targetCamera = Camera.main;
            if (fistDetector == null) fistDetector = FindObjectOfType<HandFistDetector>();
            EnsureCursor();
            if (pointer != null)
            {
                pointer.cursor = cursor;
                pointer.grabPoint = grabPoint;
            }
        }

        private void OnEnable()
        {
            if (!Application.isPlaying) return;

            toggleAction = new InputAction("PC Toggle", InputActionType.Button, KeyBindingPath(toggleKey));
            clickAction = new InputAction("PC Click", InputActionType.Button, "<Mouse>/leftButton");
            fistAction = new InputAction("PC Fist", InputActionType.Button, "<Mouse>/rightButton");

            // 用回调而不是 WasPressedThisFrame：Editor 下输入更新与游戏帧不一定对齐，
            // 逐帧标志可能在游戏读到之前就被清掉，快捷键与左键会整帧丢失。
            toggleAction.performed += OnTogglePressed;
            clickAction.performed += OnClickPressed;
            clickAction.canceled += OnClickReleased;

            toggleAction.Enable();
            clickAction.Enable();
            fistAction.Enable();
        }

        private void OnDisable()
        {
            if (toggleAction != null) toggleAction.performed -= OnTogglePressed;
            if (clickAction != null)
            {
                clickAction.performed -= OnClickPressed;
                clickAction.canceled -= OnClickReleased;
            }

            toggleAction?.Disable();
            clickAction?.Disable();
            fistAction?.Disable();
            toggleAction?.Dispose();
            clickAction?.Dispose();
            fistAction?.Dispose();
            toggleAction = null;
            clickAction = null;
            fistAction = null;
        }

        private void Start()
        {
            IsPCMode = startInPCMode || (autoEnableWithoutXRDevice && !IsXRDeviceActive());
#if UNITY_EDITOR
            // 编辑器里 PICO loader 常驻，isDeviceActive 可能为 true 但根本没有头显；
            // 强制电脑控制，保证 Game 视图能用鼠标测试完整流程。
            if (!Application.isMobilePlatform && forcePCModeInEditor) IsPCMode = true;
#endif
            ApplyMode();
        }

        private void Update()
        {
            if (!IsPCMode)
            {
                ClearPointer();
                ReleaseGrab();
                SetFist(false);
                return;
            }

            UpdateCursor();
            UpdateGrab();
            UpdateFist();
        }

        private void OnTogglePressed(InputAction.CallbackContext ctx)
        {
            IsPCMode = !IsPCMode;
            ApplyMode();
        }

        private void OnClickPressed(InputAction.CallbackContext ctx) => clickPressed = true;

        private void OnClickReleased(InputAction.CallbackContext ctx) => clickReleased = true;

        private void ApplyMode()
        {
            if (cursorDot != null) cursorDot.SetActive(IsPCMode);
            if (handProxy != null) handProxy.gameObject.SetActive(IsPCMode);
            if (fistDetector != null)
            {
                fistDetector.handOverride = IsPCMode ? handProxy : null;
                if (!IsPCMode) fistDetector.ExternalFist = false;
            }
            if (disableOtherInteractors) SetOtherInteractorsEnabled(!IsPCMode);
            ApplyCameraView();
        }

        /// <summary>
        /// 电脑端用固定视角观察工作区：默认相机水平前视，桌面道具在视野下方约 30°，
        /// 屏幕里根本看不到。电脑控制时把相机后退抬高并俯视工作区，退出时恢复原状，
        /// 不影响 PICO 端的真实视角。
        /// </summary>
        private void ApplyCameraView()
        {
            if (targetCamera == null) return;
            var camT = targetCamera.transform;

            if (!camStateSaved)
            {
                savedCamLocalPos = camT.localPosition;
                savedCamLocalRot = camT.localRotation;
                camStateSaved = true;
            }

            if (!IsPCMode)
            {
                camT.localPosition = savedCamLocalPos;
                camT.localRotation = savedCamLocalRot;
                return;
            }

            camT.localPosition = savedCamLocalPos + pcViewOffset;

            Vector3 dir = pcViewTarget - camT.position;
            if (dir.sqrMagnitude < 1e-4f) return;
            Quaternion worldRot = Quaternion.LookRotation(dir.normalized, Vector3.up);
            camT.localRotation = Quaternion.Inverse(camT.parent.rotation) * worldRot;
        }

        /// <summary>
        /// 电脑控制时挂起场景里的其它 XR 交互器（凝视 / 近远 / 戳按 / 传送），
        /// 避免它们与鼠标指针同时选中同一个物体；退出电脑控制时恢复原启用状态。
        /// </summary>
        private void SetOtherInteractorsEnabled(bool enabled)
        {
            if (enabled)
            {
                for (int i = 0; i < suspendedInteractors.Count; i++)
                {
                    if (suspendedInteractors[i] != null)
                        suspendedInteractors[i].enabled = suspendedStates[i];
                }
                suspendedInteractors.Clear();
                suspendedStates.Clear();
                return;
            }

            suspendedInteractors.Clear();
            suspendedStates.Clear();
            foreach (var interactor in FindObjectsOfType<XRBaseInteractor>())
            {
                if (interactor == null || interactor == pointer) continue;
                suspendedInteractors.Add(interactor);
                suspendedStates.Add(interactor.enabled);
                interactor.enabled = false;
            }
        }

        private void EnsureCursor()
        {
            if (cursor == null)
            {
                var go = new GameObject("PCCursor");
                go.transform.SetParent(transform, false);
                cursor = go.transform;
            }
            if (handProxy == null)
            {
                var go = new GameObject("PCHandProxy");
                go.transform.SetParent(transform, false);
                handProxy = go.transform;
            }
            if (grabPoint == null)
            {
                var go = new GameObject("PCGrabPoint");
                go.transform.SetParent(cursor, false);
                grabPoint = go.transform;
            }
            if (cursorDot == null)
            {
                var dot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                dot.name = "CursorDot";
                var col = dot.GetComponent<Collider>();
                if (col != null)
                {
                    // 先禁用再销毁：避免光标自身被射线命中，形成自命中循环。
                    col.enabled = false;
                    Destroy(col);
                }
                dot.transform.SetParent(cursor, false);
                dot.transform.localScale = Vector3.one * cursorSize;
                var renderer = dot.GetComponent<Renderer>();
                var shader = Shader.Find("Universal Render Pipeline/Unlit");
                if (shader != null) renderer.material = new Material(shader);
                if (renderer.material != null)
                    renderer.material.color = new Color(0.95f, 0.85f, 0.55f, 0.85f);
                cursorDot = dot;
            }
        }

        private void UpdateCursor()
        {
            if (targetCamera == null)
            {
                targetCamera = Camera.main;
                if (targetCamera == null) return;
            }
            var mouse = Mouse.current;
            if (mouse == null) return;

            // Editor 下鼠标可能在 Game View 之外，Input System 报的是窗口坐标；
            // 裁剪到相机视口内，避免生成指向画面之外的荒谬射线。
            Rect view = targetCamera.pixelRect;
            Vector2 raw = mouse.position.ReadValue();
            Vector2 mp = new Vector2(
                Mathf.Clamp(raw.x, view.xMin, view.xMax),
                Mathf.Clamp(raw.y, view.yMin, view.yMax));
            LastMousePosition = mp;

            Ray ray = targetCamera.ScreenPointToRay(mp);
            LastPointerRay = ray;
            float maxDistance = pointer != null ? pointer.maxDistance : 12f;
            LayerMask mask = pointer != null ? pointer.hitMask : (LayerMask)~(1 << 2);
            QueryTriggerInteraction trigger = pointer != null
                ? pointer.triggerInteraction
                : QueryTriggerInteraction.Ignore;

            // 取最近的有效命中：可交互物优先，其次普通表面。
            // 视线可以掠过遮挡物瞄准可交互物，符合"眼动追踪"的直觉。
            // 拖拽时排除被抓物自身，否则光标会吸附到被拖动的物体上形成自反馈。
            // interactablesSelected 的元素是接口，这里显式收窄成 XRBaseInteractable，
            // 与射线命中的可交互物保持同一具体类型，避免接口与类的 == 重载歧义。
            var held = grabbing && pointer != null && pointer.hasSelection &&
                       pointer.interactablesSelected.Count > 0
                ? pointer.interactablesSelected[0] as UnityEngine.XR.Interaction.Toolkit.Interactables.XRBaseInteractable
                : null;

            RaycastHit[] hits = Physics.RaycastAll(ray, maxDistance, mask, trigger);
            RaycastHit? aimHit = null;
            RaycastHit? surfaceHit = null;
            for (int i = 0; i < hits.Length; i++)
            {
                if (hits[i].distance < minHitDistance) continue;
                // 相机所在的 XR Rig 上挂着玩家胶囊体，它永远挡在视线正前方，
                // 会把光标深度锁在玩家身上（导致投入缸体时物品落在缸外）。
                // 相机自身层级内的碰撞体一律忽略。
                if (hits[i].collider.transform.IsChildOf(targetCamera.transform)
                    || targetCamera.transform.IsChildOf(hits[i].collider.transform)) continue;
                var hitInteractable = hits[i].collider != null
                    ? hits[i].collider.GetComponentInParent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRBaseInteractable>()
                    : null;
                if (held != null && hitInteractable == held) continue;
                if (hitInteractable != null)
                {
                    if (aimHit == null) aimHit = hits[i];
                }
                else if (surfaceHit == null)
                {
                    surfaceHit = hits[i];
                }
            }

            RaycastHit? chosen = aimHit ?? surfaceHit;
            bool hasHit = chosen.HasValue;
            RaycastHit hit = chosen.GetValueOrDefault();

            // 深度：鼠标没有"手里距离"的概念，被抓物跟着指向的表面走，
            // 这样从任何距离抓起的素材都能投进钵口 / 缸口；无命中时保持上一次深度。
            float targetDistance;
            if (hasHit) targetDistance = hit.distance;
            else if (grabbing) targetDistance = cursorDistance;
            else targetDistance = defaultCursorDistance;

            if (grabbing)
                cursorDistance = Mathf.Lerp(cursorDistance, targetDistance, 1f - Mathf.Exp(-20f * Time.deltaTime));
            else
                cursorDistance = targetDistance;

            cursor.position = ray.GetPoint(cursorDistance);
            cursor.rotation = targetCamera.transform.rotation;
            handProxy.position = cursor.position + Vector3.up * handOffset;
            if (grabPoint != null)
                grabPoint.position = ray.GetPoint(cursorDistance + grabForwardOffset);

            if (pointer != null) pointer.UpdatePointer(ray, hasHit, hit);
        }

        private void UpdateGrab()
        {
            if (pointer == null) return;

            if (grabbing && !pointer.hasSelection)
            {
                grabbing = false;
                pointer.SelectHeld = false;
                pointer.ForceTarget = null;
            }

            if (clickPressed)
            {
                clickPressed = false;
                if (pointer.Target != null && !pointer.hasSelection)
                {
                    // 只有可抓取物（素材/药瓶）才进入抓取状态机。背包格子、桌面按钮等
                    // XRSimpleInteractable 只需要一次 select 事件来触发其回调，不能被抓住，
                    // 否则会占住交互器，导致背包取出时无法再抓真正的物品。
                    if (pointer.Target is
                        UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable)
                    {
                        // 先置位 select 状态，否则 XRI 的 SelectEnter 会被 isSelectActive 拦下。
                        pointer.SelectHeld = true;
                        pointer.StartManualInteraction(pointer.Target);
                        grabbing = true;
                    }
                    else
                    {
                        pointer.SelectHeld = true;
                        pointer.StartManualInteraction(pointer.Target);
                        // SimpleInteractable：当帧派发完 selectEntered 后立即结束，不保持抓取。
                        pointer.EndManualInteraction();
                        pointer.SelectHeld = false;
                    }
                }
            }

            if (clickReleased)
            {
                clickReleased = false;
                ReleaseGrab();
            }
        }

        private void ReleaseGrab()
        {
            if (pointer != null)
            {
                if (pointer.hasSelection)
                {
                    if (pointer.isPerformingManualInteraction)
                        pointer.EndManualInteraction();
                    else if (pointer.interactionManager != null && pointer.interactablesSelected.Count > 0)
                        pointer.interactionManager.SelectExit(pointer, pointer.interactablesSelected[0]);
                }
                pointer.SelectHeld = false;
            }
            pointer.ForceTarget = null;
            grabbing = false;
        }

        /// <summary>
        /// 供背包取出等非鼠标点击来源发起抓取：强制锁定目标并走手动交互，
        /// 与左键抓取共用同一状态机，玩家随后正常松开左键即可抛出 / 放回。
        /// </summary>
        public bool ExternalGrab(
            UnityEngine.XR.Interaction.Toolkit.Interactables.IXRSelectInteractable interactable)
        {
            if (pointer == null || interactable == null) return false;
            // 接入前若仍挂着刚点的格子/按钮（SimpleInteractable），先正常结束它，腾出交互器。
            if (pointer.hasSelection)
            {
                if (pointer.isPerformingManualInteraction) pointer.EndManualInteraction();
                else if (pointer.interactionManager != null && pointer.interactablesSelected.Count > 0)
                    pointer.interactionManager.SelectExit(pointer, pointer.interactablesSelected[0]);
            }
            pointer.SelectHeld = true;
            pointer.ForceTarget = interactable;
            pointer.StartManualInteraction(interactable);
            grabbing = true;
            return true;
        }

        private void UpdateFist()
        {
            bool held = fistAction != null && fistAction.IsPressed();
            rightHoldTime = held ? rightHoldTime + Time.deltaTime : 0f;
            SetFist(held && rightHoldTime >= fistHoldDuration);
        }

        private void SetFist(bool value)
        {
            if (fistDetector == null) return;
            fistDetector.ExternalFist = value;
        }

        private void ClearPointer()
        {
            if (pointer != null) pointer.UpdatePointer(default, false, default);
        }

        private static string KeyBindingPath(Key key) => "<Keyboard>/" + key.ToString().ToLowerInvariant();

        private static bool IsXRDeviceActive()
        {
            try
            {
                // 优先看 XR 运行时状态：真机首帧头设备可能还没注册，
                // 只看 InputDevices 会把真机误判成"没有 XR 设备"而强切电脑模式。
                if (UnityEngine.XR.XRSettings.isDeviceActive) return true;

                var device = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.Head);
                return device != null && device.isValid;
            }
            catch
            {
                return false;
            }
        }
    }
}
