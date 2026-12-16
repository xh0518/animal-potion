using UnityEngine;

namespace PotionShop
{
    /// <summary>
    /// 桌子被拖动时，让药水陈列架（槽位 + 已摆药水）跟着一起移动，
    /// 并同步 <see cref="ShopPotionShelf.tableCenter"/>，保证「桌面范围」判断仍然准确。
    /// 拖动手柄是一个单独的 3D 按钮（按钮的 Collider 挂在桌子的 XRGrabInteractable 上）。
    /// </summary>
    public class TableDragLink : MonoBehaviour
    {
        [Tooltip("跟随桌子一起移动的陈列架（PotionShelf）")]
        public Transform shelf;

        [Tooltip("拖动时锁住旋转，桌子保持水平")]
        public bool lockRotation = true;

        private ShopPotionShelf shelfData;
        private Vector3 lastPos;
        private Quaternion startRot;
        private bool ready;

        private void Start()
        {
            if (shelf == null)
            {
                var found = GameObject.Find("PotionShelf");
                if (found != null) shelf = found.transform;
            }

            if (shelf != null) shelfData = shelf.GetComponent<ShopPotionShelf>();

            lastPos = transform.position;
            startRot = transform.rotation;
            ready = true;
        }

        private void LateUpdate()
        {
            if (!ready || shelf == null) return;

            Vector3 delta = transform.position - lastPos;
            if (delta.sqrMagnitude > 1e-10f)
            {
                shelf.position += delta;
                if (shelfData != null) shelfData.tableCenter += delta;
                lastPos = transform.position;
            }

            if (lockRotation && transform.rotation != startRot)
                transform.rotation = startRot;
        }
    }
}
