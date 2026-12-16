using UnityEngine;
using UnityEngine.InputSystem;
using Unity.XR.PXR;

namespace PotionLab
{
    /// <summary>
    /// 左手「抬起 + 握拳」呼出/收起背包。
    /// 握拳阈值按多数手型放宽（2 根手指弯曲即可，并缩短确认时间），
    /// 避免和左手点击/捏合交互互相干扰（只认握拳，不认捏合）。
    /// 满足条件并持续 confirmDuration 才触发一次，避免握拳过程中抖动连发；
    /// 重新张开手后才允许再次触发。真机用 PICO 26 关节手部追踪，无设备时自动静默。
    /// 编辑器 / 电脑端用键盘 B 键做同等触发（便于测试）。
    /// </summary>
    public class LeftHandBackpackGesture : MonoBehaviour
    {
        [Header("触发")]
        [Tooltip("握拳保持多久后呼出背包（秒）。")]
        public float confirmDuration = 0.12f;
        [Tooltip("电脑端测试用按键。")]
        public Key toggleKey = Key.B;

        [Header("抬手")]
        [Tooltip("左手腕世界高度超过该值视为抬起（桌面约 y=0.75）。")]
        public float raisedHeight = 0.65f;
        [Tooltip("以头显高度为基准时，手腕至少低于头显多少米仍算抬起（坐姿冗余）。")]
        public float belowHeadTolerance = 1.5f;

        [Header("握拳")]
        [Tooltip("指尖到掌心距离 / 掌长，小于该比值算弯曲（握拳）。")]
        public float curlRatio = 1.35f;
        [Tooltip("指尖到手腕距离 / 掌长，小于该比值也算弯曲（不同手型兜底）。")]
        public float wristCurlRatio = 1.7f;
        [Tooltip("四指中至少几根弯曲才算握拳；2 根即可，手型差异更宽容。")]
        public int curledFingersRequired = 2;

        [Header("坐标系")]
        [Tooltip("XR Origin（PICO 关节坐标所在的追踪空间）。为空时按世界坐标处理。")]
        public Transform trackingSpace;

        [Tooltip("PICO 左手模型（骨骼 Transform 才是真实姿势）。由 HandInteractionBootstrap 自动接线。")]
        public PXR_Hand handModel;

        /// <summary>诊断用：最近一次判定失败的原因。</summary>
        public string FailReason { get; private set; } = "";

        /// <summary>手势（或 B 键）确认时触发，参数为本次是否打开。</summary>
        public event System.Action<bool> OnToggle;

        /// <summary>每次握拳确认触发一次（不看当前开合），主菜单用它做开/合切换。</summary>
        public event System.Action OnFist;

        /// <summary>电脑端 B 键触发（单独事件，主菜单用）。</summary>
        public event System.Action OnKeyToggle;

        public bool IsOpen { get; private set; }
        public bool GestureDetected { get; private set; }
        public bool HandTracked { get; private set; }

        [Header("松手收起")]
        [Tooltip("握拳呼出后，张开手掌（松手）多久收起背包。0 = 立即。")]
        public float releaseCloseDelay = 0.12f;
        [Tooltip("是否启用「松手收起」。关闭后与旧行为一致：只靠握拳 / B 键切换。")]
        public bool closeOnRelease = false;
        [Tooltip("调试 / 自测：-1 跟随真实手部；0 强制判定不成立；1 强制判定成立。")]
        public int debugForcePose = -1;

        private HandJointLocations joints = new HandJointLocations();
        private InputAction keyAction;
        private float holdTimer;
        private float logTimer;
        private bool firedForCurrentPose;

        /// <summary>本次背包是否由「握拳呼出」打开——只有这种打开方式才会在松手时收起。</summary>
        public bool OpenedByGesture { get; private set; }

        private float releaseTimer;
        private float releasePoseTimer;

        private void OnEnable()
        {
            if (!Application.isPlaying) return;
            keyAction = new InputAction("Backpack Toggle", InputActionType.Button,
                "<Keyboard>/" + toggleKey.ToString().ToLowerInvariant());
            keyAction.performed += OnKeyPressed;
            keyAction.Enable();
        }

        private void OnDisable()
        {
            if (keyAction != null)
            {
                keyAction.performed -= OnKeyPressed;
                keyAction.Disable();
                keyAction.Dispose();
                keyAction = null;
            }
        }

        private void OnKeyPressed(InputAction.CallbackContext ctx)
        {
            OnKeyToggle?.Invoke();
            Toggle();
        }

        /// <summary>外部（UI 关闭按钮等）直接设置开合状态。</summary>
        public void SetOpen(bool open)
        {
            if (IsOpen == open)
            {
                if (!open) { OpenedByGesture = false; releaseTimer = 0f; }
                return;
            }

            IsOpen = open;
            if (!open)
            {
                OpenedByGesture = false;
                releaseTimer = 0f;
            }
            OnToggle?.Invoke(IsOpen);
        }

        public void Toggle() => SetOpen(!IsOpen);

        private void Update()
        {
            if (!Application.isPlaying) return;

            bool pose = debugForcePose >= 0 ? debugForcePose == 1 : EvaluateHandPose(requireRaised: true);
            GestureDetected = pose;

            // 「是否还握着拳」：手放下来但拳头没松，不算松手。
            bool fistHeld = debugForcePose >= 0
                ? debugForcePose == 1
                : (pose || EvaluateHandPose(requireRaised: false));

            if (pose)
            {
                releaseTimer = 0f;
                releasePoseTimer = 0f;
                holdTimer += Time.deltaTime;
                if (!firedForCurrentPose && holdTimer >= confirmDuration)
                {
                    firedForCurrentPose = true;
                    OnFist?.Invoke();
                    // 握拳一次呼出，再握拳一次关闭（松手不关）。
                    if (IsOpen)
                    {
                        OpenedByGesture = false;
                        SetOpen(false);
                    }
                    else
                    {
                        OpenedByGesture = true;
                        SetOpen(true);
                    }

                }
            }
            else
            {
                // 手部关节偶发丢帧时不硬清零，给一个衰减窗口，避免 0.2s 永远凑不满。
                holdTimer = Mathf.Max(0f, holdTimer - Time.deltaTime * 1.2f);
                // 松拳保持一小段时间就允许下一次握拳（不再等 holdTimer 完全衰减），
                // 否则「再握一次拳关闭」这种快速二次握拳会被吞掉。
                releasePoseTimer += Time.deltaTime;
                if (releasePoseTimer >= 0.15f)
                {
                    firedForCurrentPose = false;
                    holdTimer = 0f;
                }

                // 松手收起：只收起「握拳呼出」的背包，B 键打开的不受影响。
                if (closeOnRelease && IsOpen && OpenedByGesture && !fistHeld)
                {
                    releaseTimer += Time.deltaTime;
                    if (releaseTimer >= releaseCloseDelay)
                    {
                        SetOpen(false);
                        Debug.Log("[Backpack] 松手，背包收起");
                    }
                }
                else
                {
                    releaseTimer = 0f;
                }
            }

            logTimer += Time.deltaTime;
            if (logTimer >= 1f)
            {
                logTimer = 0f;
                Debug.Log("[Backpack] tracked=" + HandTracked + " pose=" + GestureDetected +
                          " open=" + IsOpen + " byGesture=" + OpenedByGesture + " reason=" + FailReason);
            }
        }

        /// <summary>
        /// 用 PICO 关节判定。任一关节数据缺失（编辑器 / 无手部追踪）都返回 false，
        /// 此时呼出背包只走 B 键，不会误触发。
        /// </summary>
        /// <param name="requireRaised">
        /// true = 呼出手势（抬手 + 握拳）；false = 只判定「是否仍然握拳」，
        /// 用于「松手收起」——手放下来但还握着拳时不该收起。
        /// </param>
        private bool EvaluateHandPose(bool requireRaised = true)
        {
            bool ok = HandTrackingCache.TryGetJoints(HandType.HandLeft, ref joints);
            bool jointsOk = ok && joints.isActive != 0 && joints.jointLocations != null
                && joints.jointLocations.Length >= (int)HandJoint.JointMax;

            // 手部模型正在显示时，说明左手确实被追踪到，即使关节姿态数据被判无效也能继续。
            bool modelOk = handModel != null && handModel.gameObject.activeInHierarchy &&
                           ModelJoint(HandJoint.JointIndexTip) != null;

            HandTracked = jointsOk || modelOk;
            if (!HandTracked)
            {
                FailReason = "left hand not tracked";
                return false;
            }

            if (!HasJoint(HandJoint.JointPalm) ||
                !HasJoint(HandJoint.JointWrist) ||
                !HasJoint(HandJoint.JointMiddleMetacarpal))
            {
                FailReason = "palm/wrist joint invalid";
                return false;
            }

            Vector3 palm = JointPosition(HandJoint.JointPalm);
            Vector3 wrist = JointPosition(HandJoint.JointWrist);

            // ① 抬手：腕高超过固定阈值，或相对头显不算太低。
            var cam = Camera.main;
            float headY = cam != null ? cam.transform.position.y : wrist.y + 0.4f;
            bool raised = wrist.y >= raisedHeight ||
                          (cam != null && wrist.y >= headY - belowHeadTolerance);
            if (requireRaised && !raised)
            {
                FailReason = string.Format("hand not raised (wrist y={0:0.00}, head y={1:0.00})", wrist.y, headY);
                return false;
            }

            // ② 握拳：以掌长做归一化，指尖贴近掌心/手腕即视为弯曲（忽略拇指）。
            float handSize = Vector3.Distance(JointPosition(HandJoint.JointMiddleMetacarpal), wrist);
            if (handSize < 1e-4f)
            {
                FailReason = "hand size invalid";
                return false;
            }

            int curled = 0;
            int[] tips =
            {
                (int)HandJoint.JointIndexTip,
                (int)HandJoint.JointMiddleTip,
                (int)HandJoint.JointRingTip,
                (int)HandJoint.JointLittleTip
            };
            foreach (int tip in tips)
            {
                var joint = (HandJoint)tip;
                if (!HasJoint(joint)) continue;
                Vector3 tipPos = JointPosition(joint);
                float toPalm = Vector3.Distance(tipPos, palm) / handSize;
                float toWrist = Vector3.Distance(tipPos, wrist) / handSize;
                if (toPalm < curlRatio || toWrist < wristCurlRatio) curled++;
            }

            bool fist = curled >= curledFingersRequired;
            FailReason = fist ? "ok" : string.Format("not a fist ({0}/{1} fingers)", curled, curledFingersRequired);
            return fist;
        }

        private Vector3 ToWorld(Vector3 trackingPos) =>
            trackingSpace != null ? trackingSpace.TransformPoint(trackingPos) : trackingPos;

        private Quaternion ToWorldRotation(Quaternion trackingRot) =>
            trackingSpace != null ? trackingSpace.rotation * trackingRot : trackingRot;

        private Transform ModelJoint(HandJoint joint)
        {
            if (handModel == null || handModel.handJoints == null) return null;
            int index = (int)joint;
            if (index < 0 || index >= handModel.handJoints.Count) return null;
            return handModel.handJoints[index];
        }

        private bool HasJoint(HandJoint joint)
        {
            if (ModelJoint(joint) != null) return true;
            if (joints.jointLocations == null) return false;
            int index = (int)joint;
            if (index < 0 || index >= joints.jointLocations.Length) return false;
            return IsTracked(joints.jointLocations[index]);
        }

        private Vector3 JointPosition(HandJoint joint)
        {
            var model = ModelJoint(joint);
            if (model != null) return model.position;
            return ToWorld(joints.jointLocations[(int)joint].pose.Position.ToVector3());
        }

        private Quaternion JointRotation(HandJoint joint)
        {
            var model = ModelJoint(joint);
            if (model != null) return model.rotation;
            return ToWorldRotation(joints.jointLocations[(int)joint].pose.Orientation.ToQuat());
        }

        private static bool IsTracked(HandJointLocation loc) =>
            (loc.locationStatus & (HandLocationStatus.PositionValid | HandLocationStatus.PositionTracked)) != 0;
    }
}
