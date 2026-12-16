using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace FarmScene
{
    /// <summary>
    /// 可抓取的种子。抓住后拖到空地块上方松手即可种植；
    /// 落点无效时自动回到种子盘，不消耗种子。
    /// </summary>
    [RequireComponent(typeof(XRGrabInteractable))]
    [RequireComponent(typeof(Rigidbody))]
    public class FarmSeedItem : MonoBehaviour
    {
        [Tooltip("种子盘上的归位点。")]
        public Transform home;

        [Tooltip("所属种子盘（被消耗后负责补充）。")]
        public FarmSeedDispenser dispenser;

        [Tooltip("落点判定半径（米）。")]
        public float dropRadius = 0.48f;

        private XRGrabInteractable grab;
        private Rigidbody body;
        private Vector3 baseScale;
        private FarmPlot hoverPlot;
        private bool held;
        private bool consumed;

        private void Awake()
        {
            grab = GetComponent<XRGrabInteractable>();
            body = GetComponent<Rigidbody>();
            baseScale = transform.localScale;

            body.isKinematic = true;
            body.useGravity = false;

            grab.movementType = XRBaseInteractable.MovementType.Kinematic;
            grab.throwOnDetach = false;
            grab.selectEntered.AddListener(OnGrabbed);
            grab.selectExited.AddListener(OnReleased);
        }

        private void OnDestroy()
        {
            if (grab != null)
            {
                grab.selectEntered.RemoveListener(OnGrabbed);
                grab.selectExited.RemoveListener(OnReleased);
            }
        }

        private void OnGrabbed(SelectEnterEventArgs args)
        {
            if (consumed) return;
            held = true;
            transform.localScale = baseScale * 1.25f;
        }

        private void OnReleased(SelectExitEventArgs args)
        {
            if (consumed) return;
            held = false;
            transform.localScale = baseScale;
            ClearHighlight();

            var plot = FindPlotUnder();
            if (plot != null && plot.CanPlant)
            {
                if (plot.Plant())
                {
                    consumed = true;
                    if (dispenser != null) dispenser.OnSeedConsumed(this);
                    gameObject.SetActive(false);
                    return;
                }
            }

            if (plot != null && plot.State == PlotState.Locked)
                FarmManager.Instance?.Hint("这块地还在锁定状态，先用技能点解锁。");
            else
                FarmManager.Instance?.Hint("把种子放到空地块上方再松手。");

            ReturnHome();
        }

        private void Update()
        {
            if (!held || consumed) return;

            var plot = FindPlotUnder();
            if (plot == hoverPlot) return;

            ClearHighlight();
            hoverPlot = plot;
            if (hoverPlot != null) hoverPlot.SetHighlight(true);
        }

        private void ClearHighlight()
        {
            if (hoverPlot != null) hoverPlot.SetHighlight(false);
            hoverPlot = null;
        }

        /// <summary>优先用竖直射线命中地块顶面，其次用地块中心的水平距离兜底。</summary>
        private FarmPlot FindPlotUnder()
        {
            Vector3 origin = transform.position + Vector3.up * 0.30f;
            var hits = Physics.RaycastAll(origin, Vector3.down, 0.9f, ~0, QueryTriggerInteraction.Ignore);
            FarmPlot nearest = null;
            float nearestDistance = float.MaxValue;
            for (int i = 0; i < hits.Length; i++)
            {
                var hit = hits[i];
                if (hit.collider == null) continue;
                if (hit.collider.transform == transform || hit.collider.transform.IsChildOf(transform)) continue;
                var plot = hit.collider.GetComponentInParent<FarmPlot>();
                if (plot == null) continue;
                if (hit.distance < nearestDistance)
                {
                    nearestDistance = hit.distance;
                    nearest = plot;
                }
            }
            if (nearest != null) return nearest;

            var manager = FarmManager.Instance;
            return manager != null ? manager.FindPlantableAt(transform.position, dropRadius) : null;
        }

        /// <summary>没有种到地里时，回到种子盘的槽位。</summary>
        public void ReturnHome()
        {
            if (home == null) return;
            transform.SetPositionAndRotation(home.position, home.rotation);
            if (body != null)
            {
                body.velocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
                body.isKinematic = true;
            }
        }

        /// <summary>由种子盘在复活时调用，重新绑定归位点。</summary>
        public void BindHome(Transform slot, FarmSeedDispenser owner)
        {
            home = slot;
            dispenser = owner;
            consumed = false;
            held = false;
            transform.localScale = baseScale == Vector3.zero ? Vector3.one : baseScale;
            ReturnHome();
        }
    }
}
