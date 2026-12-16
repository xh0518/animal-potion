using Unity.XR.CoreUtils;
using Unity.XR.PXR;
using UnityEngine;
using UnityEngine.InputSystem;
using PotionLab;

namespace FarmScene
{
    /// <summary>
    /// 手势施法：
    ///  阳光 —— 双手靠在一起（距离 &lt; 45cm）→ 一起上抬 → 施放。不再要求翻掌朝上，
    ///          并跳过掌心正对头显的姿态，避免和 PICO 系统手势（看手掌 + 捏合 = 返回大厅）冲突。
    ///  降雨 —— 右手手背朝外、手腕向下、五指自然下垂；雨滴从指尖沿手指方向滴落。
    ///
    /// 数据来自 PICO 26 关节手部追踪（PXR_HandTracking）。编辑器 / 电脑端没有关节数据时，
    /// 提供 1 / 2 键做同等施法，便于验证数值与进度条。
    /// </summary>
    public class FarmSpellCaster : MonoBehaviour
    {
        [Header("目标")]
        public FarmManager manager;

        [Header("数值")]
        [Tooltip("阳光手势一次增加的量。")]
        [Range(0.1f, 1f)] public float sunAmount = 0.5f;

        [Header("阳光：拍巴掌")]
        [Tooltip("双掌靠近到这个距离算拍上")]
        public float clapContactDistance = 0.18f;
        [Tooltip("拍上后再分开到这个距离算一次拍巴掌")]
        public float clapReleaseDistance = 0.30f;
        [Tooltip("从拍上到分开的允许时间")]
        public float clapWindow = 0.7f;
        [Tooltip("拍巴掌时双掌靠近的速度（m/s），够快才算拍击")]
        public float clapSpeed = 1.2f;
        [Tooltip("降雨手势每秒增加的水量。")]
        public float rainPerSecond = 0.5f;
        [Tooltip("降雨从田地上方多高处落下（米）")]
        public float rainSkyHeight = 2.6f;
        [Tooltip("阳光手势冷却（秒）。")]
        public float sunCooldown = 0f;

        [Header("手势阈值")]
        [Tooltip("双掌距离小于该值视为双手靠在一起（米）。")]
        public float palmsTogetherDistance = 0.45f;
        [Tooltip("双手靠在一起后，一起上抬至少该高度触发阳光（米）。")]
        public float sunRiseDistance = 0.05f;
        [Tooltip("上抬条件连续保持多久触发阳光（秒）。")]
        public float sunHoldTime = 0.08f;
        [Tooltip("掌心正对头显超过该点积时跳过阳光手势，避免和 PICO 系统手势（看手掌 + 捏合 = 返回大厅）撞车。")]
        public float palmFacingHeadDot = 0.45f;
        [Tooltip("五指下垂判定：手指方向与下方向的点积阈值。")]
        public float fingerDownDot = -0.25f;
        [Tooltip("手腕高于该高度才响应降雨（米）。")]
        public float rainMinWristHeight = 0.20f;

        [Header("PC 调试")]
        public bool enableKeyboardShortcuts = true;

        private Transform trackingSpace;
        private HandJointLocations leftJoints = new HandJointLocations();
        private HandJointLocations rightJoints = new HandJointLocations();

        private struct HandData
        {
            public bool tracked;
            public Vector3 wrist;
            public Vector3 palm;
            public Quaternion palmRotation;
            public Vector3 indexTip;
            public Vector3 middleTip;
            public Vector3 ringTip;
            public Vector3 littleTip;
            public Vector3 middleMcp;
        }

        private HandData left;
        private HandData right;

        private bool sunArmed;
        private float clapContactAt = -1f;
        private float lastPalmDistance = -1f;
        private float sunBaseY;
        private float sunHold;
        private float sunCooldownLeft;
        private float sunBlockedHintTimer;

        private bool rainActive;
        private float rainHold;
        private bool rainHinted;

        private ParticleSystem rainSystem;
        private InputAction sunKey;
        private InputAction rainKey;

        public bool SunGestureArmed => sunArmed;
        public bool RainGestureActive => rainActive;

        private void Start()
        {
            if (manager == null) manager = FarmManager.Instance;

            var origin = FindObjectOfType<XROrigin>();
            trackingSpace = origin != null ? origin.transform
                : (Camera.main != null ? Camera.main.transform.root : null);

            CreateRainVfx();
        }

        private void OnEnable()
        {
            if (!Application.isPlaying || !enableKeyboardShortcuts) return;

            sunKey = new InputAction("Farm Sun", InputActionType.Button, "<Keyboard>/1");
            rainKey = new InputAction("Farm Rain", InputActionType.Button, "<Keyboard>/2");
            sunKey.performed += OnSunKey;
            rainKey.performed += OnRainKey;
            sunKey.Enable();
            rainKey.Enable();
        }

        private void OnDisable()
        {
            if (sunKey != null)
            {
                sunKey.performed -= OnSunKey;
                sunKey.Disable();
                sunKey.Dispose();
                sunKey = null;
            }
            if (rainKey != null)
            {
                rainKey.performed -= OnRainKey;
                rainKey.Disable();
                rainKey.Dispose();
                rainKey = null;
            }
        }

        private void OnSunKey(InputAction.CallbackContext ctx) => CastSunDebug();
        private void OnRainKey(InputAction.CallbackContext ctx) => CastRainDebug();

        private void Update()
        {
            if (manager == null) manager = FarmManager.Instance;
            if (sunCooldownLeft > 0f) sunCooldownLeft -= Time.deltaTime;

            left.tracked = ReadHand(HandType.HandLeft, ref leftJoints, out left);
            right.tracked = ReadHand(HandType.HandRight, ref rightJoints, out right);

            UpdateSunGesture();
            UpdateRainGesture();
        }

        // ---------- 阳光：双手靠在一起 → 一起上抬 ----------

        private void UpdateSunGesture()
        {
            if (sunBlockedHintTimer > 0f) sunBlockedHintTimer -= Time.deltaTime;

            if (sunCooldownLeft > 0f || !left.tracked || !right.tracked)
            {
                sunArmed = false;
                clapContactAt = -1f;
                return;
            }

            Vector3 between = right.palm - left.palm;
            float distance = between.magnitude;

            // 掌心正对头显时 PICO 会弹主页图标；拍巴掌时掌心朝侧面，正常不会触发。
            var cam = Camera.main;
            if (cam != null)
            {
                Vector3 head = cam.transform.position;
                Vector3 leftNormal = left.palmRotation * Vector3.up;
                Vector3 rightNormal = right.palmRotation * Vector3.up;
                float leftToHead = Vector3.Dot(leftNormal, (head - left.palm).normalized);
                float rightToHead = Vector3.Dot(rightNormal, (head - right.palm).normalized);
                if (leftToHead > palmFacingHeadDot || rightToHead > palmFacingHeadDot)
                {
                    sunArmed = false;
                    clapContactAt = -1f;
                    if (sunBlockedHintTimer <= 0f)
                    {
                        manager?.Hint("阳光手势：拍一下巴掌（掌心不要朝向自己）。");
                        sunBlockedHintTimer = 2.5f;
                    }
                    return;
                }
            }

            // 拍巴掌：双掌快速靠近到接触距离，一次拍击 = 一次阳光。
            float closingSpeed = lastPalmDistance >= 0f && Time.deltaTime > 1e-4f
                ? (lastPalmDistance - distance) / Time.deltaTime
                : 0f;
            lastPalmDistance = distance;

            if (distance <= clapContactDistance && closingSpeed >= clapSpeed)
            {
                sunArmed = false;
                clapContactAt = -1f;
                CastSun();
                return;
            }

            if (distance > 0.9f)
            {
                clapContactAt = -1f;
                sunArmed = false;
            }
        }

        private void CastSun()
        {
            if (sunCooldownLeft > 0f) return;
            sunCooldownLeft = sunCooldown;

            int affected = manager != null ? manager.CastSun(sunAmount) : 0;
            SpawnSunBurst((left.palm + right.palm) * 0.5f);
            SFX.Sun();
            if (manager != null && affected > 0)
                manager.Hint($"阳光手势施法成功：{affected} 块地阳光 +{Mathf.RoundToInt(sunAmount * 100f)}%");
        }

        // ---------- 降雨：手指下垂即可，左右手都行（雨从田地上方落下） ----------

        private void UpdateRainGesture()
        {
            bool pose = IsRainPose(right) || IsRainPose(left);

            if (pose)
            {
                rainHold += Time.deltaTime;
                if (!rainActive && rainHold >= 0.10f)
                {
                    rainActive = true;
                    rainHinted = false;
                    SFX.SetRain(true);   // 下雨循环音效
                    manager?.Hint("降雨手势生效：雨会从天上落到田里。");
                }

                if (rainActive)
                {
                    UpdateRainVfx();
                    if (manager != null && rainPerSecond > 0f)
                        manager.AddRainContinuous(rainPerSecond * Time.deltaTime);
                }
            }
            else
            {
                rainHold = 0f;
                if (rainActive)
                {
                    rainActive = false;
                    SFX.SetRain(false);
                    StopRainVfx();
                    manager?.Hint("降雨结束。");
                }
            }
        }

        /// <summary>降雨姿态：手指朝下、手背朝外、手腕抬高。判定放宽，左右手都行。</summary>
        private bool IsRainPose(in HandData hand)
        {
            if (!hand.tracked) return false;
            Vector3 finger = hand.middleTip - hand.middleMcp;
            if (finger.sqrMagnitude < 1e-6f) return false;
            finger.Normalize();

            Vector3 palmNormal = hand.palmRotation * Vector3.up;
            bool fingersDown = finger.y < fingerDownDot &&
                               hand.middleTip.y < hand.wrist.y + 0.04f;
            bool backOut = Mathf.Abs(palmNormal.y) < 0.85f;
            bool raised = hand.wrist.y > rainMinWristHeight;
            return fingersDown && backOut && raised;
        }

        // ---------- PC 调试 ----------

        private void CastSunDebug()
        {
            if (manager == null) return;
            sunCooldownLeft = 0f;
            int affected = manager.CastSun(sunAmount);
            SpawnSunBurst(transform.position + Vector3.up * 0.4f);
            SFX.Sun();
            if (affected > 0) manager.Hint($"[PC] 阳光 +{Mathf.RoundToInt(sunAmount * 100f)}%（{affected} 块地）");
        }

        private void CastRainDebug()
        {
            if (manager == null) return;
            int affected = manager.AddRainContinuous(0.5f);
            SFX.Rain();
            if (affected > 0) manager.Hint($"[PC] 水分 +50%（{affected} 块地）");
        }

        // ---------- PICO 关节 ----------

        private bool ReadHand(HandType hand, ref HandJointLocations joints, out HandData data)
        {
            data = default;
            bool ok = PotionLab.HandTrackingCache.TryGetJoints(hand, ref joints);
            bool valid = ok && joints.isActive != 0 && joints.jointLocations != null &&
                         joints.jointLocations.Length >= (int)HandJoint.JointMax;
            if (!valid) return false;

            if (!IsValid(joints, HandJoint.JointPalm) || !IsValid(joints, HandJoint.JointWrist) ||
                !IsValid(joints, HandJoint.JointMiddleTip) || !IsValid(joints, HandJoint.JointMiddleMetacarpal))
                return false;

            data.wrist = ToWorld(joints, HandJoint.JointWrist);
            data.palm = ToWorld(joints, HandJoint.JointPalm);
            data.palmRotation = ToWorldRotation(joints, HandJoint.JointPalm);
            data.middleTip = ToWorld(joints, HandJoint.JointMiddleTip);
            data.middleMcp = ToWorld(joints, HandJoint.JointMiddleMetacarpal);
            data.indexTip = ToWorld(joints, HandJoint.JointIndexTip);
            data.ringTip = ToWorld(joints, HandJoint.JointRingTip);
            data.littleTip = ToWorld(joints, HandJoint.JointLittleTip);
            data.tracked = true;
            return true;
        }

        private static bool IsValid(HandJointLocations joints, HandJoint joint)
        {
            if (joints.jointLocations == null) return false;
            int index = (int)joint;
            if (index < 0 || index >= joints.jointLocations.Length) return false;
            var location = joints.jointLocations[index];
            return (location.locationStatus &
                    (HandLocationStatus.PositionValid | HandLocationStatus.PositionTracked)) != 0;
        }

        private Vector3 ToWorld(HandJointLocations joints, HandJoint joint)
        {
            var local = joints.jointLocations[(int)joint].pose.Position.ToVector3();
            return trackingSpace != null ? trackingSpace.TransformPoint(local) : local;
        }

        private Quaternion ToWorldRotation(HandJointLocations joints, HandJoint joint)
        {
            var local = joints.jointLocations[(int)joint].pose.Orientation.ToQuat();
            return trackingSpace != null ? trackingSpace.rotation * local : local;
        }

        // ---------- 简易 VFX ----------

        private void CreateRainVfx()
        {
            var go = new GameObject("RainDrips");
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();

            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.startLifetime = 2.0f;
            main.startSpeed = 0.8f;
            main.startSize = 0.02f;
            main.startColor = new Color(0.55f, 0.8f, 1f, 0.9f);
            main.gravityModifier = 1.1f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 800;

            var emission = ps.emission;
            emission.enabled = false;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(2f, 0.05f, 2f);


            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            var mat = new Material(Shader.Find("Sprites/Default"));
            mat.mainTexture = PotionLab.SoftDot.Texture;
            renderer.material = mat;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;

            rainSystem = ps;
            rainSystem.Stop();
        }
        private void UpdateRainVfx()
        {
            if (rainSystem == null) return;

            // 雨从田地上方落下，不再从指尖滴落。
            GetRainArea(out var center, out var size);
            rainSystem.transform.position = center + Vector3.up * rainSkyHeight;
            rainSystem.transform.rotation = Quaternion.identity;

            var shape = rainSystem.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(size.x, 0.05f, size.z);

            if (!rainSystem.isPlaying) rainSystem.Play();
            rainSystem.Emit(Mathf.Max(2, Mathf.CeilToInt(220f * Time.deltaTime)));
        }

        /// <summary>所有地块的包围范围，雨就落在这个区域上方。</summary>
        private void GetRainArea(out Vector3 center, out Vector3 size)
        {
            center = transform.position;
            size = new Vector3(2f, 0f, 2f);
            if (manager == null || manager.plots == null || manager.plots.Length == 0) return;

            bool has = false;
            Bounds bounds = default;
            for (int i = 0; i < manager.plots.Length; i++)
            {
                var plot = manager.plots[i];
                if (plot == null) continue;
                if (!has) { bounds = new Bounds(plot.transform.position, Vector3.zero); has = true; }
                else bounds.Encapsulate(plot.transform.position);
            }
            if (!has) return;

            center = bounds.center;
            size = new Vector3(Mathf.Max(1.6f, bounds.size.x + 0.9f), 0f, Mathf.Max(1.6f, bounds.size.z + 0.9f));
        }

        private void StopRainVfx()
        {
            if (rainSystem != null && rainSystem.isPlaying) rainSystem.Stop();
        }

        private void SpawnSunBurst(Vector3 position)
        {
            var go = new GameObject("SunBurst");
            go.transform.position = position;
            var ps = go.AddComponent<ParticleSystem>();

            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = 0.6f;
            main.startSpeed = 1.0f;
            main.startSize = 0.035f;
            main.startColor = new Color(1f, 0.85f, 0.35f, 1f);
            main.gravityModifier = -0.15f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 60;

            var emission = ps.emission;
            emission.enabled = false;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.12f;

            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            var mat = new Material(Shader.Find("Sprites/Default"));
            mat.mainTexture = PotionLab.SoftDot.Texture;
            renderer.material = mat;

            ps.Play();
            ps.Emit(36);
            Destroy(go, 1.4f);
        }
    }
}
