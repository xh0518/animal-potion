using System.Collections.Generic;
using UnityEngine;

namespace PotionLab
{
    /// <summary>
    /// 把草药数据「摆」到场景里：挂到任意空物体（例如桌面根节点），
    /// 运行时按 <see cref="HerbAttributeDatabase"/> 生成一排可抓取的草药素材。
    ///
    /// 六维自动配置：Base = 初始六维，Cap = 研磨后六维，可直接投入研磨钵与缸体。
    /// 也可以右键组件菜单 <b>Spawn Herbs</b> 在编辑模式下预览（生成物不会被保存）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HerbTraySpawner : MonoBehaviour
    {
        [Header("外观")]
        [Tooltip("草药可视模型，通常用 Assets/PotionLab/Models/Herb.prefab；留空则生成占位方块")]
        public GameObject visualPrefab;

        [Header("内容")]
        [Tooltip("按档位筛选：普通 / 优秀 / 精英 / 传说；留空表示全部 20 株")]
        public string tierFilter = "";

        [Tooltip("也可只生成指定的若干 id（留空则忽略）")]
        public List<string> onlyHerbIds = new List<string>();

        [Header("摆位")]
        public int columns = 5;
        public float spacingX = 0.09f;
        public float spacingZ = 0.09f;
        public Vector3 startOffset = new Vector3(-0.18f, 0.02f, -0.18f);

        [Header("生成")]
        [Tooltip("运行时自动生成")]
        public bool spawnOnStart = true;

        private readonly List<GameObject> spawned = new List<GameObject>();

        private void Start()
        {
            if (spawnOnStart) Spawn();
        }

        [ContextMenu("Spawn Herbs")]
        public void Spawn()
        {
            Clear();

            var entries = Collect();
            if (entries.Count == 0)
            {
                Debug.LogWarning("[HerbTraySpawner] 没有可生成的草药（检查 id / 档位筛选）。");
                return;
            }

            int index = 0;
            for (int row = 0; ; row++)
            {
                bool any = false;
                for (int col = 0; col < Mathf.Max(1, columns); col++)
                {
                    if (index >= entries.Count) break;
                    any = true;

                    var local = startOffset + new Vector3(col * spacingX, 0f, -row * spacingZ);
                    var item = HerbFactory.CreateHerb(entries[index], visualPrefab, transform, local);
                    if (item != null) spawned.Add(item.gameObject);
                    index++;
                }
                if (!any || index >= entries.Count) break;
            }

            Debug.Log($"[HerbTraySpawner] 已生成 {spawned.Count} 株草药（{(string.IsNullOrEmpty(tierFilter) ? "全部档位" : tierFilter)}）。");
        }

        [ContextMenu("Clear Spawned")]
        public void Clear()
        {
            for (int i = 0; i < spawned.Count; i++)
            {
                if (spawned[i] == null) continue;
                if (Application.isPlaying) Destroy(spawned[i]);
                else DestroyImmediate(spawned[i]);
            }
            spawned.Clear();
        }

        private List<HerbAttributeDatabase.HerbEntry> Collect()
        {
            HerbAttributeDatabase.EnsureLoaded();

            var result = new List<HerbAttributeDatabase.HerbEntry>();

            if (onlyHerbIds != null && onlyHerbIds.Count > 0)
            {
                for (int i = 0; i < onlyHerbIds.Count; i++)
                {
                    var entry = HerbAttributeDatabase.Get(onlyHerbIds[i]);
                    if (entry != null) result.Add(entry);
                }
                return result;
            }

            if (!string.IsNullOrEmpty(tierFilter)) return HerbAttributeDatabase.GetByTier(tierFilter);

            var all = HerbAttributeDatabase.Data;
            if (all != null && all.herbs != null) result.AddRange(all.herbs);
            return result;
        }
    }
}
