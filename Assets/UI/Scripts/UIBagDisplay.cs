using UnityEngine;

namespace PotionLab.UI
{
    /// <summary>
    /// 用新的 UIBag 世界空间面板替换旧的 3D 背包面板：
    ///  - 订阅 <see cref="LeftHandBackpackGesture.OnToggle"/>，握拳呼出 / 松手收起；
    ///  - 有左手时面板跟手，没有左手时出现在相机前方（B 键在 PC 上同效）；
    ///  - 启动时关闭旧的 <see cref="BackpackPanel"/>，避免两个背包同时出现。
    /// </summary>
    public class UIBagDisplay : MonoBehaviour
    {
        [Header("引用")]
        public Canvas canvas;
        public UIBagView bagView;
        public LeftHandBackpackGesture gesture;

        [Tooltip("是否由左握拳手势直接开合。主菜单自己处理手势时关掉，避免和菜单的切换逻辑打架。")]
        public bool bindToGesture = true;

        [Tooltip("是否跟随左手。关掉后固定在玩家前方（更适合点按钮），不会贴在手上。")]
        public bool followHand = true;

        [Tooltip("固定在相机前方时使用的缩放（不跟手时）")]
        public Vector3 fixedScale = new Vector3(0.55f, 0.55f, 0.55f);

        [Header("呼出位置（相对相机）")]
        public Vector3 spawnOffset = new Vector3(-0.12f, -0.05f, 1.18f);

        [Header("跟手")]
        [Tooltip("面板相对左手掌心的世界偏移（上抬高度 / 朝远离玩家方向前移）。")]
        public Vector3 handOffset = new Vector3(0f, 0.12f, 0.10f);
        [Tooltip("跟手平滑速度，越大越跟手。")]
        public float followSharpness = 14f;
        [Tooltip("跟手时的整体缩放（手边距离近，缩小一点才不挡视野）。")]
        public Vector3 handHeldScale = new Vector3(0.55f, 0.55f, 0.55f);

        private HandPokeDriver leftHand;
        private bool isOpen;
        private bool subscribed;

        private void Awake()
        {
            if (canvas == null) canvas = GetComponentInChildren<Canvas>(true);
            if (bagView == null && canvas != null) bagView = canvas.GetComponent<UIBagView>();
            if (gesture == null) gesture = FindObjectOfType<LeftHandBackpackGesture>();

            if (canvas != null)
            {
                canvas.renderMode = RenderMode.WorldSpace;
                canvas.worldCamera = Camera.main;
            }

            DisableLegacyPanel();
            SetCanvasActive(false);

            SubscribeGesture();
        }

        private void OnEnable()
        {
            SubscribeGesture();
        }

        private void OnDisable()
        {
            UnsubscribeGesture();
        }

        private void OnDestroy()
        {
            UnsubscribeGesture();
        }

        private void SubscribeGesture()
        {
            if (!bindToGesture) return;
            if (gesture == null) gesture = FindObjectOfType<LeftHandBackpackGesture>();
            if (gesture == null || subscribed) return;
            gesture.OnToggle += SetOpen;
            subscribed = true;
        }

        private void UnsubscribeGesture()
        {
            if (gesture == null || !subscribed) return;
            gesture.OnToggle -= SetOpen;
            subscribed = false;
        }

        public bool IsOpen => isOpen;

        /// <summary>与手势/B 键联动：true 呼出，false 收起。</summary>
        public void SetOpen(bool open)
        {
            isOpen = open;
            SetCanvasActive(open);

            if (!open) return;

            var cam = Camera.main;
            if (canvas != null) canvas.worldCamera = cam;

            FindLeftHand();
            if (followHand && HandAvailable) SnapToHand();
            else PlaceInFrontOfPlayer();
            FaceCamera();
        }

        private void Update()
        {
            if (!isOpen || canvas == null) return;
            if (!followHand) return;

            // 有左手时面板跟手；手丢失则停在最后位置，不会突然跳回眼前。
            if (HandAvailable)
            {
                Vector3 target = HandTargetPosition();
                float t = 1f - Mathf.Exp(-followSharpness * Time.deltaTime);
                transform.position = Vector3.Lerp(transform.position, target, t);
                transform.localScale = Vector3.Lerp(transform.localScale, handHeldScale, t);
            }

            FaceCamera();
        }

        private bool HandAvailable =>
            leftHand != null && leftHand.Tracked && leftHand.palm != null;

        private void SetCanvasActive(bool open)
        {
            if (canvas != null) canvas.gameObject.SetActive(open);
        }

        private void PlaceInFrontOfPlayer()
        {
            var cam = Camera.main;
            if (cam == null) return;

            transform.localScale = fixedScale;

            // 「头部正前方」：沿头部视线方向 0.62m 处，比桌子更近；使用视线方向避免在低头看桌子时面板跑到视野上方。
            transform.position = cam.transform.position
                + cam.transform.right * spawnOffset.x
                + cam.transform.up * spawnOffset.y
                + cam.transform.forward * spawnOffset.z;
        }

        /// <summary>面板跟手，但在左手的右侧展示（相对相机右方向偏移，避免和手重合）。</summary>
        private Vector3 HandTargetPosition()
        {
            Vector3 anchor = leftHand.palm.position;
            var cam = Camera.main;

            Vector3 awayFromPlayer = cam != null ? (anchor - cam.transform.position).normalized : Vector3.forward;
            Vector3 right = cam != null ? cam.transform.right : Vector3.right;
            Vector3 pos = anchor
                         + right * handOffset.x
                         + Vector3.up * handOffset.y
                         + awayFromPlayer * handOffset.z;

            // 离脸太近会糊住整个视野，强制推到 0.35m 以外。
            if (cam != null)
            {
                Vector3 toPanel = pos - cam.transform.position;
                const float minDistance = 0.35f;
                if (toPanel.magnitude < minDistance)
                    pos = cam.transform.position + toPanel.normalized * minDistance;
            }

            return pos;
        }

        private void SnapToHand()
        {
            transform.position = HandTargetPosition();
            transform.localScale = handHeldScale;
        }

        private void FaceCamera()
        {
            var cam = Camera.main;
            if (cam == null) return;
            transform.rotation = Quaternion.LookRotation(transform.position - cam.transform.position, Vector3.up);
        }

        private void FindLeftHand()
        {
            if (leftHand != null) return;

            var hands = FindObjectsOfType<HandPokeDriver>();
            for (int i = 0; i < hands.Length; i++)
            {
                if (hands[i] != null && hands[i].name.Contains("Left"))
                {
                    leftHand = hands[i];
                    return;
                }
            }
        }

        /// <summary>关掉旧的「抬起左手握拳」3D 背包面板。</summary>
        private static void DisableLegacyPanel()
        {
            var panels = FindObjectsOfType<BackpackPanel>(true);
            for (int i = 0; i < panels.Length; i++)
            {
                if (panels[i] == null) continue;
                // 只关组件，不要关 GameObject：工坊的 BackpackSystem 同一个物体上还挂着
                // LeftHandBackpackGesture，关掉 GameObject 会把呼出菜单的手势一起干掉。
                panels[i].enabled = false;
            }
        }
    }
}
