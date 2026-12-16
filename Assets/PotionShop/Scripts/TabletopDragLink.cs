using System.Collections.Generic;
using UnityEngine;

namespace PotionShop
{
    /// <summary>
    /// 魔药工坊的桌子拖动：桌子被抓动时，把桌面上方、桌面范围内的 3D 物件
    /// （研磨钵、药杵、生成/清空按钮、药水展示区等）一起带动，保持相对位置。
    /// 与 <see cref="PlaceTableInFrontOfPlayer"/> 的桌面物件收集规则一致。
    /// 注意：挂了本组件后，请把 PlaceTableInFrontOfPlayer.moveTabletopItems 关掉，避免双重移动。
    /// </summary>
    public class TabletopDragLink : MonoBehaviour
    {
        [Tooltip("桌面物件的父容器（魔药工坊默认 PotionLab）")]
        public Transform tabletopRoot;

        [Tooltip("物件最低点要高于桌面这个距离")]
        public float aboveTableMargin = 0.12f;

        [Tooltip("物件水平中心允许超出桌面的余量")]
        public float horizontalMargin = 0.1f;

        private readonly List<Transform> items = new List<Transform>();
        private Vector3 lastPos;
        private Quaternion lastRot;

        private void Start()
        {
            if (tabletopRoot == null)
            {
                var lab = GameObject.Find("PotionLab");
                if (lab != null) tabletopRoot = lab.transform;
            }

            CollectItems();
            lastPos = transform.position;
            lastRot = transform.rotation;
        }

        private void CollectItems()
        {
            if (tabletopRoot == null) return;

            Bounds tableBounds;
            var box = GetComponent<Collider>();
            if (box != null)
            {
                tableBounds = box.bounds;
            }
            else
            {
                var rends = GetComponentsInChildren<Renderer>();
                if (rends.Length == 0) return;
                tableBounds = rends[0].bounds;
                for (int i = 1; i < rends.Length; i++) tableBounds.Encapsulate(rends[i].bounds);
            }

            foreach (Transform child in tabletopRoot)
            {
                if (child == null || child == transform || child.IsChildOf(transform)) continue;
                if (child is RectTransform ||
                    child.GetComponentInChildren<RectTransform>(true) != null ||
                    child.GetComponentInChildren<Canvas>(true) != null) continue;

                var renderers = child.GetComponentsInChildren<Renderer>(true);
                if (renderers.Length == 0) continue;

                Bounds b = renderers[0].bounds;
                for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);

                if (b.min.y < tableBounds.max.y - aboveTableMargin) continue;
                if (b.center.x < tableBounds.min.x - horizontalMargin || b.center.x > tableBounds.max.x + horizontalMargin) continue;
                if (b.center.z < tableBounds.min.z - horizontalMargin || b.center.z > tableBounds.max.z + horizontalMargin) continue;

                items.Add(child);
            }
        }

        private void LateUpdate()
        {
            Vector3 pos = transform.position;
            Quaternion rot = transform.rotation;
            if (pos == lastPos && rot == lastRot) return;

            Quaternion deltaRot = rot * Quaternion.Inverse(lastRot);
            for (int i = 0; i < items.Count; i++)
            {
                var item = items[i];
                if (item == null) continue;
                Vector3 offset = item.position - lastPos;
                item.position = pos + deltaRot * offset;
                item.rotation = deltaRot * item.rotation;
            }

            lastPos = pos;
            lastRot = rot;
        }
    }
}
