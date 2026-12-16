using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace PotionLab
{
    /// <summary>
    /// 电脑端指针交互器：把鼠标射线当作 XR 交互器的瞄准射线。
    /// 继承 XRBaseInteractor 是为了复用 XRI 的 hover / select 机制——覆写
    /// GetValidTargets 之后，XRInteractionManager 会自动为命中的可交互物派发
    /// hover 与 select 事件（药瓶弹窗雷达、桌面按钮、抓取都靠这条链路）。
    /// 抓取挂接点为世界光标，因此被抓物会跟随光标移动。
    /// </summary>
    [DisallowMultipleComponent]
    public class PCPointerInteractor : XRBaseInteractor
    {
        [Tooltip("世界光标（鼠标指向的点）。")]
        public Transform cursor;

        [Tooltip("抓取挂接点。通常是光标前方的一个空物体，让被抓物悬在光标前而不是嵌进物体表面。")]
        public Transform grabPoint;

        [Tooltip("可交互物所在层。默认排除 Ignore Raycast 层，避免命中相机自身附件。")]
        public LayerMask hitMask = ~(1 << 2);

        [Tooltip("是否命中触发器。默认忽略，避免误抓场景中的触发器。")]
        public QueryTriggerInteraction triggerInteraction = QueryTriggerInteraction.Ignore;

        [Tooltip("射线最大距离（米）。")]
        public float maxDistance = 12f;

        /// <summary>电脑端"左键按住"状态。为 true 时本交互器处于 select 状态。</summary>
        public bool SelectHeld { get; set; }

        /// <inheritdoc />
        /// <remarks>
        /// 基类实现恒为 true，XRInteractionManager 会每帧自动选中悬停目标，
        /// 结果是"抓住之后无法松开"。这里改由左键按住状态驱动。
        /// </remarks>
        public override bool isSelectActive => SelectHeld;

        /// <summary>本帧的瞄准射线。</summary>
        public Ray PointerRay { get; private set; }

        /// <summary>当前瞄准的可交互物（可为 null）。</summary>
        public IXRSelectInteractable Target { get; private set; }

        /// <summary>
        /// 临时强制目标（如从背包取出时）：在真正建立选中前，让本交互器优先选中它，
        /// 而不依赖鼠标射线是否指到物体。一旦选中成功即可清空，后续走拖拽锁定分支。
        /// </summary>
        public IXRSelectInteractable ForceTarget { get; set; }

        /// <summary>由 PCControlMode 每帧调用，更新瞄准目标。</summary>
        public void UpdatePointer(Ray ray, bool hasHit, RaycastHit hit)
        {
            PointerRay = ray;
            Target = null;
            if (!hasHit || hit.collider == null) return;

            var interactable = hit.collider.GetComponentInParent<XRBaseInteractable>();
            if (interactable != null) Target = interactable;
        }

        /// <inheritdoc />
        public override void GetValidTargets(List<IXRInteractable> targets)
        {
            targets.Clear();
            if (!isActiveAndEnabled) return;

            // 外部强制目标（背包取出）最优先：直到它真正进入已选列表才解除。
            if (ForceTarget != null)
            {
                bool reached = false;
                foreach (var s in interactablesSelected)
                    if (s == ForceTarget) { reached = true; break; }
                if (reached) ForceTarget = null;
                else { targets.Add(ForceTarget); return; }
            }

            // 拖拽过程中锁定已选目标：既保证 XRI 不会把选中判为失效，
            // 也避免光标扫过别的物体时被同时选中。
            if (SelectHeld && hasSelection)
            {
                foreach (var selected in interactablesSelected)
                {
                    if (selected != null) targets.Add(selected);
                }
                return;
            }

            if (Target != null) targets.Add(Target);
        }

        /// <inheritdoc />
        public override Transform GetAttachTransform(IXRInteractable interactable)
        {
            if (grabPoint != null) return grabPoint;
            return cursor != null ? cursor : transform;
        }
    }
}
