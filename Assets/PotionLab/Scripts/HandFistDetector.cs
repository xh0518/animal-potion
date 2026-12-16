using UnityEngine;
using UnityEngine.InputSystem;

namespace PotionLab
{
    /// <summary>
    /// 检测右手"握拳"。真机应接 PICO 手部追踪手势；这里读右手 Grip 输入动作（场景接线），
    /// 并保留 InputSystem 调试按键，便于无设备时验证研磨流程。HandTransform 指向右手控制器。
    /// </summary>
    public class HandFistDetector : MonoBehaviour
    {
        [Tooltip("右手控制器 Transform；为空时自动在场景里找 Right Controller。")]
        public Transform rightHand;

        [Tooltip("右手 Grip 输入动作（由场景接线到 XR  rig 的输入资产）。")]
        public InputActionReference gripAction;

        [Tooltip("Grip 值超过该阈值视为握拳。")]
        [Range(0f, 1f)] public float fistThreshold = 0.6f;

        [Tooltip("编辑器调试：按住该键视为握拳（真机可关闭）。")]
        public Key debugFistKey = Key.Space;
        public bool enableDebugKey = true;

        [Tooltip("手部代理覆盖（电脑端控制时为鼠标光标）；为空时使用 rightHand。")]
        public Transform handOverride;

        [Header("徒手追踪（PICO 关节）")]
        [Tooltip("有手部关节数据时，直接用关节判握拳（徒手模式）。由 HandInteractionBootstrap 自动打开。")]
        public bool useJointFist = true;

        [Tooltip("手部关节驱动（运行时自动接线）。")]
        public HandPokeDriver jointDriver;

        /// <summary>外部握拳覆盖（电脑端右键长按），运行时由 PCControlMode 写入。</summary>
        public bool ExternalFist { get; set; }

        [Header("抓取吸附点校准（运行时可调）")]
        [Tooltip("抓取物沿手指方向前移（米）")]
        public float grabForward = 0.072f;
        [Tooltip("抓取物沿掌心法线抬升（米）")]
        public float grabLift = 0.012f;
        [Tooltip("抓取物沿掌心侧向偏移（米）")]
        public float grabSide = 0f;

        public bool IsFist { get; private set; }
        public float GripValue { get; private set; }

        /// <summary>握拳判定的手部位置：徒手时用掌心，否则用控制器 / 鼠标代理。</summary>
        public Transform HandTransform
        {
            get
            {
                if (useJointFist && jointDriver != null && jointDriver.Tracked && jointDriver.palm != null)
                    return jointDriver.palm;
                return handOverride != null ? handOverride : rightHand;
            }
        }

        private void Awake()
        {
            if (rightHand == null)
            {
                var go = GameObject.Find("Right Controller");
                if (go != null) rightHand = go.transform;
            }
            if (gripAction != null && gripAction.action != null)
                gripAction.action.Enable();
        }

        private void Update()
        {
            float grip = 0f;
            if (gripAction != null && gripAction.action != null && gripAction.action.enabled)
                grip = gripAction.action.ReadValue<float>();
            GripValue = grip;

            bool fist = grip >= fistThreshold;

            // 徒手模式：有手部关节就以关节判拳为准（grip 动作在真机徒手时恒为 0）。
            if (useJointFist && jointDriver != null && jointDriver.Tracked)
                fist = jointDriver.Fist;

            if (enableDebugKey && Keyboard.current != null && Keyboard.current[debugFistKey].isPressed)
                fist = true;
            if (ExternalFist) fist = true;
            IsFist = fist;
        }
    }
}