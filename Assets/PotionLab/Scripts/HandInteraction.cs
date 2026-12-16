using System.Collections.Generic;
using TMPro;
using Unity.XR.PXR;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace PotionLab
{
    /// <summary>
    /// 徒手模式的交互器：把"手部瞄准射线上的落点"当作 XRI 的交互点。
    /// 继承 XRBaseInteractor 复用 XRI 的 hover / select 派发——
    /// 胶囊抓取（XRGrabInteractable）、按钮（XRSimpleInteractable）、背包格子都靠这条链路。
    /// 目标与落点由 HandPokeDriver 每帧算好后写入，交互器本身不做射线检测。
    /// </summary>
    [DisallowMultipleComponent]
    public class HandPokeInteractor : XRBaseInteractor
    {
        [Tooltip("射线落点（按钮 / 格子的交互点）。")]
        public Transform probe;

        [Tooltip("抓取挂接点（手心里、手指前方）。抓到的物体吸附到这里，而不是留在射线落点。")]
        public Transform grabPoint;

        public LayerMask hitMask = ~(1 << 2);

        /// <summary>本帧是否处于捏合状态。</summary>
        public bool Pinching { get; set; }

        /// <summary>本帧瞄准的最近可交互物（可为 null）。</summary>
        public IXRSelectInteractable Target { get; set; }

        /// <summary>
        /// 强制优先目标（背包取出时使用）：在手还捏着的情况下，下一帧直接选中它，
        /// 让物品从背包/桌面吸附到手上，而不是等玩家再对准一次。
        /// </summary>
        public IXRSelectInteractable ForcedTarget { get; set; }

        /// <summary>射线命中信息（供调试/反馈使用）。</summary>
        public bool HasHit { get; set; }
        public Vector3 HitPoint { get; set; }

        public override bool isSelectActive => Pinching;

        public override void GetValidTargets(List<IXRInteractable> targets)
        {
            targets.Clear();
            if (!isActiveAndEnabled) return;

            if (ForcedTarget != null)
            {
                // 目标被销毁 / 禁用时清掉，避免一直往列表里塞失效对象。
                if (ForcedTarget is UnityEngine.Object forcedObj && forcedObj == null)
                {
                    ForcedTarget = null;
                }
                // 捏合已松开且没有选中：放弃强制目标，避免一直占着目标。
                else if (!Pinching && !hasSelection)
                {
                    ForcedTarget = null;
                }
                else
                {
                    targets.Add(ForcedTarget);
                    return;
                }
            }

            // 已抓住东西时锁定目标：既避免捏合中被别的物体抢走，
            // 也保证松手前 XRI 不会把选中判为失效。
            if (Pinching && hasSelection)
            {
                foreach (var selected in interactablesSelected)
                {
                    if (selected != null) targets.Add(selected);
                }
                return;
            }

            if (Target != null) targets.Add(Target);
        }

        public override Transform GetAttachTransform(IXRInteractable interactable)
        {
            // 抓取物吸附到手上；按钮 / 格子仍用射线落点（它们不需要跟随手）。
            if (grabPoint != null && interactable is XRGrabInteractable) return grabPoint;
            return probe != null ? probe : transform;
        }
    }

    /// <summary>
    /// 每帧只向 PICO 取一次关节/瞄准数据，多个脚本共用结果。
    /// 之前 HandPokeDriver ×2、LeftHandBackpackGesture、FarmSpellCaster 各自每帧调用，
    /// 一帧最多 7 次原生调用，造成明显卡顿和手部延迟。
    /// </summary>
    public static class HandTrackingCache
    {
        private static int cachedFrame = -1;
        private static readonly HandJointLocations[] jointData = new HandJointLocations[2];
        private static readonly bool[] jointOk = new bool[2];
        private static readonly HandAimState[] aimData = new HandAimState[2];
        private static readonly bool[] aimOk = new bool[2];

        private static int IndexOf(HandType hand) => hand == HandType.HandLeft ? 0 : 1;

        private static void BeginFrame()
        {
            int frame = Time.frameCount;
            if (frame == cachedFrame) return;
            cachedFrame = frame;
            jointOk[0] = jointOk[1] = false;
            aimOk[0] = aimOk[1] = false;
        }

        public static bool TryGetJoints(HandType hand, ref HandJointLocations result)
        {
            BeginFrame();
            int i = IndexOf(hand);
            if (!jointOk[i])
            {
                bool ok;
                try { ok = PXR_HandTracking.GetJointLocations(hand, ref jointData[i]); }
                catch { ok = false; }
                jointOk[i] = ok;
            }
            if (!jointOk[i]) return false;
            result = jointData[i];
            return true;
        }

        public static bool TryGetAim(HandType hand, ref HandAimState result)
        {
            BeginFrame();
            int i = IndexOf(hand);
            if (!aimOk[i])
            {
                bool ok;
                try { ok = PXR_HandTracking.GetAimState(hand, ref aimData[i]); }
                catch { ok = false; }
                aimOk[i] = ok;
            }
            if (!aimOk[i]) return false;
            result = aimData[i];
            return true;
        }
    }

    /// <summary>
    /// 单只手的输入驱动：
    /// 1) 读 PICO 手部瞄准射线（GetAimState）→ 射线命中点 / 捏合；
    /// 2) 瞄准射线无效时退化为关节捏合点（近距离戳按）；
    /// 3) 读 26 关节 → 握拳判定 + 掌心世界位姿（给研磨钵用）。
    /// </summary>
    public class HandPokeDriver : MonoBehaviour
    {
        [Header("手")]
        public HandType hand = HandType.HandRight;

        [Tooltip("XR Origin（PICO 追踪空间）。为空时按世界坐标处理。")]
        public Transform trackingSpace;

        [Header("交互")]
        public HandPokeInteractor interactor;
        public Transform probe;
        public Transform palm;
        [Tooltip("抓取挂接点（手心/指根前方）。抓到的物体吸附到这里。")]
        public Transform grabPoint;
        public LayerMask hitMask = ~(1 << 2);

        [Tooltip("PICO 手部模型（骨骼 Transform 是真实姿势来源）。由 HandInteractionBootstrap 自动接线。")]
        public PXR_Hand handModel;

        [Tooltip("瞄准射线最远距离（米）。")]
        public float maxRayDistance = 6f;
        [Tooltip("忽略比该距离更近的命中，避免打到自己/相机附近。")]
        public float minRayDistance = 0.01f;
        [Tooltip("射线无效时，指尖球形检测的抓取半径。")]
        public float pokeRadius = 0.12f;

        [Tooltip("校准源（场景里的 HandFistDetector，运行时调它的 grab* 值可立即生效）")]
        public HandFistDetector calibration;
        [Header("抓取吸附点偏移（相对手掌，沿关节方向）")]
        [Tooltip("沿手指方向前移（米）。")]
        public float grabForwardOffset = 0.072f;
        [Tooltip("沿掌心法线方向抬升（米），负值贴向掌心。")]
        public float grabLiftOffset = 0.012f;
        [Tooltip("沿掌心侧向偏移（米）。")]
        public float grabSideOffset = 0f;

        [Header("捏合阈值（关节兜底：拇指尖-食指尖（或中指尖）距离 / 掌长）")]
        [Tooltip("捏合进入阈值。PICO 虚拟手的手指模型捏合时指尖不一定真的贴在一起，留出余量方便拇指+食指捏合。")]
        public float pinchEnter = 0.58f;
        public float pinchExit = 0.75f;
        [Tooltip("捏合需要持续该时间才生效，过滤单帧抖动。")]
        public float pinchHoldTime = 0.05f;

        [Header("握拳阈值（双重判据，任一成立即算该指弯曲）")]
        [Tooltip("指尖到掌心距离 / 掌长 小于该值 → 弯曲。")]
        public float curlToPalm = 1.05f;
        [Tooltip("指尖到手腕距离 / 掌长 小于该值 → 弯曲。")]
        public float curlToWrist = 1.35f;
        public int curledFingersRequired = 3;

        public bool Tracked { get; private set; }
        public bool RayValid { get; private set; }
        public bool Pinching { get; private set; }
        public bool Fist { get; private set; }
        public int CurledCount { get; private set; }
        public float PinchRatio { get; private set; }
        /// <summary>本帧是否用拇指-中指捏合（否则拇指-食指）。</summary>
        public bool PinchUsingMiddle { get; private set; }
        /// <summary>诊断：食指"指尖到掌心 / 掌长"比值。</summary>
        public float IndexToPalm { get; private set; }
        /// <summary>诊断：食指"指尖到手腕 / 掌长"比值。</summary>
        public float IndexToWrist { get; private set; }
        public Vector3 PalmPosition { get; private set; }
        public Quaternion PalmRotation { get; private set; } = Quaternion.identity;
        public Ray AimRay { get; private set; }
        public string Status { get; private set; } = "no data";

        private HandJointLocations joints = new HandJointLocations();
        private HandAimState aim = new HandAimState();
        private readonly Collider[] hits = new Collider[24];
        private readonly RaycastHit[] rayHits = new RaycastHit[24];
        private float grabDistance;
        private float logTimer;
        private float pinchTimer;

        public string HandLabel => hand == HandType.HandLeft ? "L" : "R";

        private void Update()
        {
            ReadJoints();
            ReadAim();

            if (!Tracked)
            {
                ResetState();
                return;
            }

            // 关节位置优先取 PXR_Hand 骨骼 Transform（虚拟手就是用它摆出来的，反映真实姿势）；
            // jointLocations 里的指尖位置在真机上不随弯曲变化，只能作为兜底。
            Vector3 wrist = JointPosition(HandJoint.JointWrist);
            Vector3 palmPos = JointPosition(HandJoint.JointPalm);
            Vector3 middleMcp = JointPosition(HandJoint.JointMiddleMetacarpal);
            Vector3 thumbTip = JointPosition(HandJoint.JointThumbTip);
            Vector3 indexTip = JointPosition(HandJoint.JointIndexTip);
            Vector3 middleTip = JointPosition(HandJoint.JointMiddleTip);

            PalmPosition = palmPos;
            PalmRotation = handModel != null && ModelJoint(HandJoint.JointPalm) != null
                ? ModelJoint(HandJoint.JointPalm).rotation
                : ToWorldRotation(HandJoint.JointPalm);
            if (palm != null)
            {
                palm.position = PalmPosition;
                palm.rotation = PalmRotation;
            }
            if (grabPoint != null)
            {
                // 用真实关节方向（手腕 → 中指掌指关节）作为"手指朝向"，
                // 不依赖手掌关节的本地坐标轴约定（之前按 PalmRotation * (0,0.012,0.072) 算，
                // 某些 PICO 手模上 +Z 是掌心法线，抓取物就飘到手掌上方了）。
                Vector3 fingerDir = middleMcp - wrist;
                if (fingerDir.sqrMagnitude < 1e-6f) fingerDir = middleMcp - palmPos;
                fingerDir.Normalize();

                Vector3 palmNormal = PalmRotation * Vector3.up;
                palmNormal = Vector3.ProjectOnPlane(palmNormal, fingerDir);
                if (palmNormal.sqrMagnitude < 1e-6f) palmNormal = Vector3.up;
                palmNormal.Normalize();

                // 运行时可在 Inspector 里调 HandFistDetector 上的校准值，立即生效
                float forward = calibration != null ? calibration.grabForward : grabForwardOffset;
                float lift = calibration != null ? calibration.grabLift : grabLiftOffset;
                float side = calibration != null ? calibration.grabSide : grabSideOffset;
                grabPoint.position = palmPos
                    + fingerDir * forward
                    + palmNormal * lift
                    + Vector3.Cross(palmNormal, fingerDir) * side;
                grabPoint.rotation = Quaternion.LookRotation(fingerDir, palmNormal);
            }

            float palmLength = Vector3.Distance(wrist, middleMcp);
            if (palmLength < 1e-4f) palmLength = 0.09f;

            // 拇指-食指 或 拇指-中指，任一捏合都算，取更近的那个。
            float indexPinch = Vector3.Distance(thumbTip, indexTip) / palmLength;
            float middlePinch = Vector3.Distance(thumbTip, middleTip) / palmLength;
            PinchUsingMiddle = middlePinch < indexPinch;
            PinchRatio = Mathf.Min(indexPinch, middlePinch);

            // 握拳：指尖向掌心/腕部收拢（忽略拇指）。
            // 只统计 中指 / 无名指 / 小指 —— 食指在「拇指+食指捏合」时本来就会弯曲，
            // 把它算进握拳会把正常捏合误判成握拳，进而在 ApplyPinch 里被整个吞掉
            // （表现就是拇指+食指点不了，必须把中指也凑过去才行）。
            // 诊断用的 IndexToPalm / IndexToWrist 仍然更新。
            IsCurled(HandJoint.JointIndexTip, wrist, palmPos, palmLength);
            int curled = 0;
            curled += IsCurled(HandJoint.JointMiddleTip, wrist, palmPos, palmLength) ? 1 : 0;
            curled += IsCurled(HandJoint.JointRingTip, wrist, palmPos, palmLength) ? 1 : 0;
            curled += IsCurled(HandJoint.JointLittleTip, wrist, palmPos, palmLength) ? 1 : 0;
            Fist = curled >= curledFingersRequired;
            CurledCount = curled;

            // 指针方向恢复为 PICO 手部瞄准射线（ReadAim 里的 aimRayPose），不再用"掌心→捏合点"的夹角方向。
            // 指尖捏合点仍用于：射线无效时的近身戳按、以及射线没命中时指尖附近的兜底检测。
            Vector3 pinchTipPoint = PinchUsingMiddle ? middleTip : indexTip;
            Vector3 pinchPoint = (thumbTip + pinchTipPoint) * 0.5f;

            if (RayValid)
            {
                UpdateRayTarget(pinchPoint);
            }
            else
            {
                // 无手部方向数据时退化为指尖捏合（近身戳按），同样要真正捏合才生效。
                ApplyPinch(PinchRatio < (Pinching ? pinchExit : pinchEnter));
                UpdatePokeTarget(pinchPoint);
            }

            if (interactor != null)
            {
                // 自愈：PCControlMode 进电脑模式时会 disable 场景里其它交互器。
                if (!interactor.enabled) interactor.enabled = true;
                interactor.Pinching = Pinching;
            }

            Status = string.Format("aim={0} pinch={1} ratio={2:0.00} fist={3}/{4} ip={5:0.00} iw={6:0.00} grab={7}",
                RayValid ? 1 : 0,
                Pinching ? 1 : 0,
                PinchRatio,
                CurledCount,
                curledFingersRequired,
                IndexToPalm,
                IndexToWrist,
                interactor != null && interactor.hasSelection ? 1 : 0);

            LogThrottled();
        }

        // ---------- 射线 ----------

        private void ReadAim()
        {
            RayValid = false;
            if (!Tracked) return;

            bool ok = HandTrackingCache.TryGetAim(hand, ref aim);

            if (!ok) return;
            if ((aim.aimStatus & HandAimStatus.AimRayValid) == 0) return;

            Vector3 origin = ToWorld(aim.aimRayPose.Position.ToVector3());
            Quaternion rotation = ToWorldRotation(aim.aimRayPose.Orientation.ToQuat());

            // PICO 的 aimRayPose 可能给出无效姿态，做一次兜底。
            if (float.IsNaN(origin.x) || float.IsNaN(origin.y) || float.IsNaN(origin.z)) return;

            AimRay = new Ray(origin, rotation * Vector3.forward);
            RayValid = true;
        }

        private void UpdateRayTarget(Vector3 pinchPoint)
        {
            Ray ray = AimRay;
            float nearestHit = -1f;
            XRBaseInteractable bestTarget = null;
            float bestTargetDistance = float.MaxValue;

            // 用 NonAlloc 复用缓冲区，避免每帧分配 RaycastHit[]（否则频繁 GC 导致手部卡顿）。
            int count = Physics.RaycastNonAlloc(ray, rayHits, maxRayDistance, hitMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var hit = rayHits[i];
                if (hit.collider == null) continue;
                if (hit.distance < minRayDistance) continue;
                if (IsCameraOwnCollider(hit.collider)) continue;

                if (nearestHit < 0f || hit.distance < nearestHit) nearestHit = hit.distance;

                var interactable = hit.collider.GetComponentInParent<XRBaseInteractable>();
                if (interactable == null || !interactable.isActiveAndEnabled) continue;
                if (hit.distance >= bestTargetDistance) continue;

                bestTargetDistance = hit.distance;
                bestTarget = interactable;
            }

            // 指尖已经戳进/贴上碰撞体时，射线起点在碰撞体内部会打不到（或距离小于 minRayDistance），
            // 用指尖附近的小范围检测兜底，保证"戳上去"能选中（滑块 / 近身按钮）。
            if (bestTarget == null)
            {
                int nearCount = Physics.OverlapSphereNonAlloc(
                    pinchPoint, pokeRadius, hits, hitMask, QueryTriggerInteraction.Ignore);
                XRBaseInteractable nearBest = null;
                float nearBestDist = float.MaxValue;
                float nearHitDistance = -1f;
                for (int j = 0; j < nearCount; j++)
                {
                    var col = hits[j];
                    if (col == null || IsCameraOwnCollider(col)) continue;
                    var interactable = col.GetComponentInParent<XRBaseInteractable>();
                    if (interactable == null || !interactable.isActiveAndEnabled) continue;

                    Vector3 closest = col.ClosestPoint(pinchPoint);
                    float sqr = (closest - pinchPoint).sqrMagnitude;
                    if (sqr >= nearBestDist) continue;
                    nearBestDist = sqr;
                    nearBest = interactable;
                    nearHitDistance = Vector3.Distance(ray.origin, closest);
                }
                if (nearBest != null)
                {
                    bestTarget = nearBest;
                    nearestHit = nearHitDistance;
                }
            }

            // 只认真正的食指-拇指捏合：不再把"射线触摸/靠近"当作按下，
            // 否则手悬在物体上、没有捏合也会被选中。关节比值收紧 + 保持 0.05s 防抖。
            bool trackerPinch = (aim.aimStatus & HandAimStatus.AimIndexPinching) != 0;
            bool rawPinch = trackerPinch || PinchRatio < (Pinching ? pinchExit : pinchEnter);
            ApplyPinch(rawPinch, trackerPinch);

            bool holding = interactor != null && interactor.hasSelection;
            if (holding)
            {
                if (grabDistance <= 0f) grabDistance = nearestHit > 0f ? nearestHit : 1.2f;
            }
            else
            {
                grabDistance = 0f;
            }

            float distance = grabDistance > 0f ? grabDistance : (nearestHit > 0f ? nearestHit : 1.2f);
            Vector3 point = ray.GetPoint(distance);

            if (probe != null)
            {
                probe.position = point;
                probe.rotation = Quaternion.LookRotation(ray.direction);
            }

            if (interactor != null)
            {
                interactor.Target = bestTarget;
                interactor.HasHit = nearestHit >= 0f;
                interactor.HitPoint = point;
            }
        }

        // ---------- 关节兜底 ----------

        private void UpdatePokeTarget(Vector3 point)
        {
            if (probe != null) probe.position = point;
            if (interactor == null) return;

            int count = Physics.OverlapSphereNonAlloc(
                point, pokeRadius, hits, hitMask, QueryTriggerInteraction.Ignore);

            XRBaseInteractable best = null;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                var col = hits[i];
                if (col == null || IsCameraOwnCollider(col)) continue;

                var interactable = col.GetComponentInParent<XRBaseInteractable>();
                if (interactable == null || !interactable.isActiveAndEnabled) continue;

                float distance = (col.ClosestPoint(point) - point).sqrMagnitude;
                if (distance >= bestDistance) continue;

                bestDistance = distance;
                best = interactable;
            }

            interactor.Target = best;
            interactor.HasHit = best != null;
            interactor.HitPoint = point;
        }

        /// <summary>
        /// 捏合防抖：真正捏合需要持续 pinchHoldTime 才生效，松开立即失效。
        /// 这样手只是悬在物体上方不会选中，瞬间的单帧关节抖动也不会误抓。
        /// </summary>
        private void ApplyPinch(bool rawPinch, bool trackerPinch = false)
        {
            // 握拳（例如呼出背包的手势）不当作捏合，避免手一握拳就把准星里的东西抓走；
            // 但 PICO 直接给出的捏合标志（AimIndexPinching）优先，不能被其它手指自然弯曲
            // 造成的握拳误判吞掉。
            if (Fist && !trackerPinch) rawPinch = false;

            if (rawPinch)
            {
                pinchTimer += Time.deltaTime;
                if (pinchTimer >= pinchHoldTime) Pinching = true;
            }
            else
            {
                pinchTimer = 0f;
                Pinching = false;
            }
        }

        // ---------- 数据 ----------

        private void ResetState()
        {
            Pinching = false;
            pinchTimer = 0f;
            Fist = false;
            PinchRatio = 1f;
            RayValid = false;
            grabDistance = 0f;

            if (interactor != null)
            {
                interactor.Pinching = false;
                interactor.Target = null;
                interactor.HasHit = false;
            }
        }

        private void ReadJoints()
        {
            bool ok = HandTrackingCache.TryGetJoints(hand, ref joints);

            bool valid = ok && joints.isActive != 0 && joints.jointLocations != null &&
                         joints.jointLocations.Length >= (int)HandJoint.JointMax;

            bool jointsUsable = valid &&
                                IsValid(HandJoint.JointPalm) &&
                                IsValid(HandJoint.JointWrist) &&
                                IsValid(HandJoint.JointThumbTip) &&
                                IsValid(HandJoint.JointIndexTip) &&
                                IsValid(HandJoint.JointMiddleMetacarpal);

            // 手部模型可用时（虚拟手正在显示），即使关节姿态数据被判无效也能继续用骨骼 Transform。
            Tracked = jointsUsable || ModelAvailable;

            if (!Tracked) Status = "hand not tracked";
        }

        private bool IsCurled(HandJoint tip, Vector3 wrist, Vector3 palmPoint, float palmLength)
        {
            if (!HasJoint(tip)) return false;

            Vector3 tipPos = JointPosition(tip);
            float toPalm = Vector3.Distance(tipPos, palmPoint) / palmLength;
            float toWrist = Vector3.Distance(tipPos, wrist) / palmLength;

            if (tip == HandJoint.JointIndexTip)
            {
                IndexToPalm = toPalm;
                IndexToWrist = toWrist;
            }

            return toPalm < curlToPalm || toWrist < curlToWrist;
        }

        /// <summary>PXR_Hand 手部模型上的关节 Transform（在头显里看到的那只手）。</summary>
        private Transform ModelJoint(HandJoint joint)
        {
            if (handModel == null || handModel.handJoints == null) return null;
            int index = (int)joint;
            if (index < 0 || index >= handModel.handJoints.Count) return null;
            return handModel.handJoints[index];
        }

        /// <summary>手部模型是否正在显示（说明这只手真的被追踪到了）。</summary>
        private bool ModelAvailable =>
            handModel != null &&
            handModel.gameObject.activeInHierarchy &&
            ModelJoint(HandJoint.JointIndexTip) != null;

        private bool HasJoint(HandJoint joint) => ModelJoint(joint) != null || IsValid(joint);

        private Vector3 JointPosition(HandJoint joint)
        {
            var model = ModelJoint(joint);
            if (model != null) return model.position;
            return ToWorld(joint);
        }

        private bool IsValid(HandJoint joint)
        {
            if (joints.jointLocations == null) return false;
            int index = (int)joint;
            if (index < 0 || index >= joints.jointLocations.Length) return false;

            var location = joints.jointLocations[index];
            return (location.locationStatus &
                    (HandLocationStatus.PositionValid | HandLocationStatus.PositionTracked)) != 0;
        }

        private bool IsCameraOwnCollider(Collider collider)
        {
            var cam = Camera.main;
            if (cam == null || collider == null) return false;
            var t = collider.transform;
            return t.IsChildOf(cam.transform) || cam.transform.IsChildOf(t);
        }

        private Vector3 ToWorld(HandJoint joint)
        {
            return ToWorld(joints.jointLocations[(int)joint].pose.Position.ToVector3());
        }

        private Vector3 ToWorld(Vector3 local)
        {
            return trackingSpace != null ? trackingSpace.TransformPoint(local) : local;
        }

        private Quaternion ToWorldRotation(HandJoint joint)
        {
            var local = joints.jointLocations[(int)joint].pose.Orientation.ToQuat();
            return trackingSpace != null ? trackingSpace.rotation * local : local;
        }

        private Quaternion ToWorldRotation(Quaternion local) =>
            trackingSpace != null ? trackingSpace.rotation * local : local;

        private void LogThrottled()
        {
            logTimer += Time.deltaTime;
            if (logTimer < 1f) return;
            logTimer = 0f;
            Debug.Log("[Hand" + HandLabel + "] " + Status +
                      (interactor != null && interactor.Target != null
                          ? " target=" + interactor.Target.transform.name
                          : " target=-"));
        }
    }

    /// <summary>
    /// 头显里可见的状态面板（世界空间 Canvas + TMP）。
    /// IMGUI 的 OnGUI 在 VR 里看不到，所以这里用和雷达图/背包面板同一套已验证的画法。
    /// </summary>
    public class HandDebugPanel : MonoBehaviour
    {
        private TextMeshProUGUI label;

        public static HandDebugPanel Create(Transform cameraTransform, float distance = 0.62f)
        {
            var root = new GameObject("HandDebugCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasRenderer));
            root.transform.SetParent(cameraTransform, false);
            root.transform.localPosition = new Vector3(0f, 0.17f, distance);
            root.transform.localRotation = Quaternion.identity;

            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = Camera.main;

            var rootRect = root.GetComponent<RectTransform>();
            rootRect.sizeDelta = new Vector2(560f, 220f);
            root.transform.localScale = Vector3.one * 0.00055f;

            var bg = new GameObject("Bg", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            bg.transform.SetParent(root.transform, false);
            var bgRect = bg.GetComponent<RectTransform>();
            bgRect.anchorMin = Vector2.zero;
            bgRect.anchorMax = Vector2.one;
            bgRect.offsetMin = Vector2.zero;
            bgRect.offsetMax = Vector2.zero;
            var image = bg.GetComponent<Image>();
            image.color = new Color(0f, 0f, 0f, 0.55f);
            image.raycastTarget = false;

            var textGo = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            textGo.transform.SetParent(root.transform, false);
            var textRect = textGo.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(14f, 10f);
            textRect.offsetMax = new Vector2(-14f, -10f);

            var text = textGo.GetComponent<TextMeshProUGUI>();
            text.fontSize = 26f;
            text.color = Color.white;
            text.alignment = TextAlignmentOptions.TopLeft;
            text.enableWordWrapping = true;
            text.raycastTarget = false;
            if (TMP_Settings.defaultFontAsset != null) text.font = TMP_Settings.defaultFontAsset;

            var panel = root.AddComponent<HandDebugPanel>();
            panel.label = text;
            return panel;
        }

        public void SetText(string value)
        {
            if (label != null) label.text = value;
        }
    }

    /// <summary>
    /// 运行时自举：场景不需要任何手工接线，进游戏后自动给左右手各配一个
    /// 瞄准射线交互器，并把右手交给 HandFistDetector（握拳研磨）。
    ///
    /// 注意：RuntimeInitializeOnLoadMethod 只在应用启动时执行一次。原来切到种植园 /
    /// 商店后，这个对象会随旧场景一起销毁且不再重建，表现为"只有魔药工坊有手控"。
    /// 这里监听 sceneLoaded，每个场景都重建一份；没有 PICO 手部模型的场景会从
    /// PICO SDK 的 Resources/Prefabs/HandLeft|HandRight 自动补上手模（含 26 关节）。
    /// </summary>
    public class HandInteractionBootstrap : MonoBehaviour
    {
        [Tooltip("是否在头显里显示手部状态面板。")]
        public bool showOverlay = false;

        public HandPokeDriver Left { get; private set; }
        public HandPokeDriver Right { get; private set; }

        private LeftHandBackpackGesture backpackGesture;
        private HandDebugPanel panel;
        private float refreshTimer;
        private static HandInteractionBootstrap instance;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoCreate()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            EnsureInstance();
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => EnsureInstance();

        private static void EnsureInstance()
        {
            if (instance != null) return;
            if (FindObjectOfType<HandInteractionBootstrap>() != null) return;

            var go = new GameObject("HandInteraction");
            instance = go.AddComponent<HandInteractionBootstrap>();
        }

        private void Awake()
        {
            instance = this;
        }

        private void Start()
        {
            float __t0 = Time.realtimeSinceStartup;
            // 手部追踪总开关在 Resources/PXR_ProjectSetting.asset；关掉时头显里不会有手模。
            var projectConfig = PXR_ProjectSetting.GetProjectConfig();
            if (projectConfig != null)
            {
                if (!projectConfig.handTracking)
                    Debug.LogWarning("[Hand] PICO 项目设置未开启手部追踪（Resources/PXR_ProjectSetting.asset → handTracking），头显里不会显示手模。");
                else
                    Debug.Log("[Hand] PICO 手部追踪已开启，supportType=" + projectConfig.handTrackingSupportType);
            }

            Transform tracking = FindTrackingSpace();

            // 种植园 / 商店原本没有 PICO 手部模型，这里补上；手模骨骼才是真实姿势来源。
            PXR_Hand leftModel = EnsureHandModel(HandType.HandLeft, tracking);
            PXR_Hand rightModel = EnsureHandModel(HandType.HandRight, tracking);

            Left = CreateHand(HandType.HandLeft, "LeftHandPointer", tracking);
            Right = CreateHand(HandType.HandRight, "RightHandPointer", tracking);

            if (Left != null) Left.handModel = leftModel;
            if (Right != null) Right.handModel = rightModel;

            var fist = FindObjectOfType<HandFistDetector>();
            if (fist != null && Right != null)
            {
                fist.useJointFist = true;
                fist.jointDriver = Right;
                // 把场景里可调的校准值同步给运行时创建的手部驱动
                Right.grabForwardOffset = fist.grabForward;
                Right.grabLiftOffset = fist.grabLift;
                Right.grabSideOffset = fist.grabSide;
                Right.calibration = fist;
                if (Left != null) Left.calibration = fist;
            }

            backpackGesture = FindObjectOfType<LeftHandBackpackGesture>();
            if (backpackGesture != null)
            {
                if (backpackGesture.trackingSpace == null) backpackGesture.trackingSpace = tracking;
                backpackGesture.handModel = leftModel;
            }

            var backpackPanel = FindObjectOfType<BackpackPanel>();
            if (backpackPanel != null) backpackPanel.leftHand = Left;

            // 手部调试面板只在魔药工坊显示；种植园 / 商店里它会挡住 HUD。
            var cam = Camera.main;
            bool labScene = FindObjectOfType<PotionLabManager>() != null;
            if (showOverlay && labScene && cam != null)
                panel = HandDebugPanel.Create(cam.transform);

            Debug.Log("[HandTiming] Start took " + (Time.realtimeSinceStartup - __t0).ToString("F3") + "s");
            Debug.Log("[Hand] bootstrap ready, scene=" + SceneManager.GetActiveScene().name +
                      ", trackingSpace=" + (tracking != null ? tracking.name : "world") +
                      ", models L=" + (leftModel != null) + " R=" + (rightModel != null) +
                      ", overlay=" + (panel != null));
        }

        private void LateUpdate()
        {
            if (panel == null) return;

            refreshTimer += Time.deltaTime;
            if (refreshTimer < 0.2f) return;
            refreshTimer = 0f;

            string gesture = backpackGesture == null
                ? "-"
                : backpackGesture.FailReason + (backpackGesture.IsOpen ? " [open]" : "");

            panel.SetText(
                "R " + Describe(Right) + "\n" +
                "L " + Describe(Left) + "\n" +
                "Bag " + gesture);
        }

        private static string Describe(HandPokeDriver hand)
        {
            if (hand == null) return "-";
            return hand.Tracked ? hand.Status : "not tracked";
        }

        private HandPokeDriver CreateHand(HandType hand, string name, Transform tracking)
        {
            var root = new GameObject(name);
            root.transform.SetParent(transform, false);

            var probe = new GameObject(name + "Probe");
            probe.transform.SetParent(root.transform, false);

            var palm = new GameObject(name + "Palm");
            palm.transform.SetParent(root.transform, false);

            var grab = new GameObject(name + "GrabPoint");
            grab.transform.SetParent(root.transform, false);

            var interactor = root.AddComponent<HandPokeInteractor>();
            interactor.probe = probe.transform;
            interactor.grabPoint = grab.transform;

            var driver = root.AddComponent<HandPokeDriver>();
            driver.hand = hand;
            driver.trackingSpace = tracking;
            driver.interactor = interactor;
            driver.probe = probe.transform;
            driver.palm = palm.transform;
            driver.grabPoint = grab.transform;

            return driver;
        }

        /// <summary>
        /// 保证场景里有 PICO 手部模型：优先用场景里已有的，没有就从 PICO SDK 的
        /// Resources/Prefabs/HandLeft|HandRight 实例化一份。手模的 26 个关节 Transform
        /// 是虚拟手和捏合 / 握拳判定最真实的姿势来源。
        /// </summary>
        private static PXR_Hand EnsureHandModel(HandType type, Transform tracking)
        {
            foreach (var model in FindObjectsOfType<PXR_Hand>(true))
            {
                if (model == null || model.handType != type) continue;
                if (!model.gameObject.activeSelf) model.gameObject.SetActive(true);
                return model;
            }

            string resourcePath = type == HandType.HandLeft ? "Prefabs/HandLeft" : "Prefabs/HandRight";
            var prefab = Resources.Load<GameObject>(resourcePath);
            if (prefab == null)
            {
                Debug.LogWarning("[Hand] 找不到 PICO 手部模型 " + resourcePath + "，手控将退回纯关节数据。");
                return null;
            }

            Transform parent = tracking;
            if (tracking != null)
            {
                // 与 PICO Building Block 一致：挂在 Camera Offset 下，追踪空间原点为零。
                var cameraOffset = tracking.Find("Camera Offset");
                if (cameraOffset != null) parent = cameraOffset;
            }

            var go = Instantiate(prefab, parent, false);
            go.name = type == HandType.HandLeft
                ? "[Building Block] PICO Hand Tracking Left"
                : "[Building Block] PICO Hand Tracking Right";
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            go.SetActive(true);

            var hand = go.GetComponent<PXR_Hand>();
            if (hand != null) hand.handType = type;
            return hand;
        }

        private static Transform FindTrackingSpace()
        {
            var origin = FindObjectOfType<Unity.XR.CoreUtils.XROrigin>();
            if (origin != null) return origin.transform;

            var cam = Camera.main;
            return cam != null ? cam.transform.root : null;
        }
    }
}
