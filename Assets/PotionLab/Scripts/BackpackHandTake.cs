using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace PotionLab
{
    /// <summary>
    /// 「从背包直接拿到手上」的公共逻辑。
    ///
    /// 背包格子被捏合选中时，格子本身先退出选中，把同一只手的捏合让给刚取出的物品：
    /// 物品瞬移到手心抓取点，并设为该手的强制目标，下一帧由 XRI 直接选中。
    /// 玩家松开捏合时 XRI 会正常取消选中，物品自然掉落/抛出。
    /// 没有再启动一套手动交互，因此不会出现「松手后物品还黏在手上」的问题。
    /// </summary>
    public static class BackpackHandTake
    {
        public static bool TryTake(IStorable item, IXRSelectInteractor interactor, SelectEnterEventArgs args)
        {
            if (!(interactor is HandPokeInteractor hand)) return false;
            var mb = item as MonoBehaviour;
            if (mb == null) return false;

            var grab = mb.GetComponent<XRGrabInteractable>();
            if (grab == null) return false;

            // 先结束背包格子自身的选中，腾出这只手。
            if (args != null && args.manager != null && args.interactorObject != null &&
                args.interactableObject != null && args.interactorObject.hasSelection)
            {
                args.manager.SelectExit(args.interactorObject, args.interactableObject);
            }

            Transform point = hand.grabPoint != null
                ? hand.grabPoint
                : (hand.probe != null ? hand.probe : hand.transform);

            mb.transform.SetPositionAndRotation(point.position, point.rotation);
            var rb = mb.GetComponent<Rigidbody>();
            if (rb != null) { rb.velocity = Vector3.zero; rb.angularVelocity = Vector3.zero; }
            var col = mb.GetComponent<Collider>();
            if (col != null) col.enabled = true;
            grab.enabled = true;

            // 同一只手的捏合状态仍是按下的，下一帧直接选中它。
            hand.ForcedTarget = grab;
            return true;
        }
    }
}
