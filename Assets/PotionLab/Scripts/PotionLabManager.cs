using PotionLab.UI;
using UnityEngine;

namespace PotionLab
{
    /// <summary>
    /// 魔药制作场景中央管理器：聚合常驻六维图三层数据（黄=缸体确定 / 淡紫=研磨中 / 蓝=上限），
    /// 协调背包、缸体、研磨钵、展示区与生成流程。玩家不可移动，本组件不做任何位移。
    /// </summary>
    public class PotionLabManager : MonoBehaviour
    {
        private static PotionLabManager _instance;
        public static PotionLabManager Instance
        {
            get
            {
                if (_instance == null) _instance = FindObjectOfType<PotionLabManager>();
                return _instance;
            }
        }

        [Header("引用")]
        public Backpack Backpack;
        public MortarStation Mortar;
        public VatStation Vat;
        public PotionDisplayArea DisplayArea;
        public RadarChart BackgroundRadar;
        public HandFistDetector FistDetector;
        public PestleController Pestle;

        [Header("生成")]
        public PotionBottle bottlePrefab;

        [Header("生成烟雾（3D 烟团）")]
        [Tooltip("烟团用的着色器（PotionLab/Smoke3D）。")]
        public Shader smokeShader;
        [Tooltip("烟雾持续时间（秒）：烟雾放完后再弹奖励并摆出魔药。")]
        public float smokeDuration = 1.1f;
        [Tooltip("烟雾中心相对缸体（Vat）的位置偏移。")]
        public Vector3 smokeOffset = new Vector3(0f, 0.2f, 0f);
        [Tooltip("烟团尺寸（米）。")]
        public float smokeSize = 0.30f;
        [Tooltip("烟团数量。")]
        public int smokePuffCount = 5;
        [Tooltip("烟团上升速度（米/秒）。")]
        public float smokeRise = 0.25f;
        private Material smokeMat;
        private Mesh smokeMesh;
        private bool generating;

        // 常驻雷达三层。
        public PotionAttributes VatConfirmed = new PotionAttributes(); // 黄
        public PotionAttributes GrindCurrent = new PotionAttributes(); // 淡紫
        public PotionAttributes GrindCap = new PotionAttributes();     // 蓝

        private void Awake()
        {
            _instance = this;
            if (Backpack == null) Backpack = FindObjectOfType<Backpack>();
            if (Mortar == null) Mortar = FindObjectOfType<MortarStation>();
            if (Vat == null) Vat = FindObjectOfType<VatStation>();
            if (DisplayArea == null) DisplayArea = FindObjectOfType<PotionDisplayArea>();
            if (FistDetector == null) FistDetector = FindObjectOfType<HandFistDetector>();

            // 清掉场景里遗留的药瓶对象（关掉 Play 场景重载后上一局生成物会残留，
            // 造成展示区里瓶子叠在一起）。只保留背包里登记过的。
            var strays = FindObjectsOfType<PotionBottle>(true);
            int removed = 0;
            foreach (var b in strays)
            {
                if (b == null) continue;
                bool inBag = false;
                var bagItems = Backpack != null ? Backpack.Items : null;
                if (bagItems != null)
                    for (int i = 0; i < bagItems.Count; i++)
                        if (ReferenceEquals(bagItems[i], b)) { inBag = true; break; }
                if (inBag) continue;
                Destroy(b.gameObject);
                removed++;
            }
            if (removed > 0) Debug.Log("[PotionLab] 清理遗留药瓶 " + removed + " 个");
        }

        private void Update()
        {
            // 从缸体与研磨钵聚合雷达数据。
            if (Vat != null) VatConfirmed.CopyFrom(Vat.ConfirmedAttributes);
            if (Mortar != null && Mortar.HasMaterial)
            {
                GrindCurrent.CopyFrom(Mortar.CurrentAttributes);
                GrindCap.CopyFrom(Mortar.CapAttributes);
            }
            else
            {
                GrindCurrent = new PotionAttributes();
                GrindCap = new PotionAttributes();
            }

            if (BackgroundRadar != null)
                BackgroundRadar.SetLayers(VatConfirmed, GrindCurrent, GrindCap);
        }

        /// <summary>橙色按钮：先在缸体上方冒一团烟，烟散后再把属性生成为药水、摆到展示区并弹出奖励。</summary>
        public void GeneratePotion()
        {
            if (Vat == null || Vat.Count == 0) return;
            if (generating) return;
            generating = true;
            var attrs = Vat.ConfirmedAttributes.Clone();
            PlaySmoke();
            StartCoroutine(GeneratePotionCo(attrs));
        }

        private System.Collections.IEnumerator GeneratePotionCo(PotionAttributes attrs)
        {
            // 先让烟雾飘一会儿，再出现魔药、弹奖励。
            if (smokeDuration > 0f) yield return new WaitForSeconds(smokeDuration);
            SFX.PotionBottleClink();

            PotionBottle bottle = null;
            if (bottlePrefab != null)
            {
                bottle = Instantiate(bottlePrefab);
            }
            else
            {
                var go = new GameObject("PotionBottle");
                bottle = go.AddComponent<PotionBottle>();
            }
            bottle.SetAttributes(attrs);

            if (DisplayArea != null) DisplayArea.PlaceBottle(bottle);
            // 留一瓶在桌面展示（保留抓取/点击），同时记录到商店背包
            if (Backpack != null && bottle is IStorable storable) Backpack.Store(storable);

            // 新制作的魔药记成「新」：背包里这瓶 + 主菜单背包按钮亮红点。
            var record = PotionShop.PotionRecord.From(attrs, bottle.DisplayName);
            record.isNew = true;
            PotionShop.ShopSession.BackpackPotions.Add(record);
            bottle.isNew = true;
            PotionShop.ShopSession.MarkNewPotion(record);
            UIRewardView.Instance?.ShowPotion(bottle);
            Vat.ClearContents();

            // 放到最后再恢复：Store / 奖励弹窗都可能碰过这瓶的状态。
            // 展示中的这瓶要保留渲染器、碰撞和抓取，才能和桌面产生物理碰撞。
            bottle.OnLeaveBackpack();
            var rb = bottle.GetComponent<Rigidbody>();
            if (rb != null) { rb.isKinematic = false; rb.useGravity = true; }
            generating = false;
        }

        // ── 生成烟雾（3D 烟团）────────────────────────────────

        private void PlaySmoke()
        {
            if (Vat == null) return;
            if (smokeMat == null)
            {
                var shader = smokeShader != null ? smokeShader : Shader.Find("PotionLab/Smoke3D");
                if (shader == null)
                {
                    Debug.LogWarning("[PotionLab] 找不到烟雾着色器 PotionLab/Smoke3D");
                    return;
                }
                smokeMat = new Material(shader) { name = "PotionSmoke3D" };
            }
            if (smokeMesh == null) smokeMesh = BuildSmokeMesh();

            Vector3 center = Vat.transform.position + smokeOffset;
            for (int i = 0; i < smokePuffCount; i++)
            {
                var go = new GameObject("SmokePuff");
                go.transform.position = center + new Vector3(
                    Random.Range(-0.06f, 0.06f), Random.Range(-0.02f, 0.03f), Random.Range(-0.06f, 0.06f));
                var mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = smokeMesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = smokeMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;

                var puff = go.AddComponent<PotionSmokePuff>();
                puff.life = Mathf.Max(0.25f, smokeDuration * Random.Range(0.8f, 1f));
                puff.delay = Random.Range(0f, 0.22f);
                puff.velocity = new Vector3(Random.Range(-0.05f, 0.05f), smokeRise * Random.Range(0.7f, 1.3f), Random.Range(-0.05f, 0.05f));
                puff.drift = new Vector3(Random.Range(-0.08f, 0.08f), Random.Range(0.02f, 0.1f), Random.Range(-0.08f, 0.08f));
                puff.startScale = smokeSize * Random.Range(0.45f, 0.65f);
                puff.endScale = smokeSize * Random.Range(0.95f, 1.3f);
                puff.maxAlpha = Random.Range(0.35f, 0.6f);
                puff.spin = Random.Range(-24f, 24f);
                puff.seed = Random.value * 10f;
            }
        }

        private Mesh BuildSmokeMesh()
        {
            const int lon = 20, lat = 14;
            var verts = new System.Collections.Generic.List<Vector3>();
            var norms = new System.Collections.Generic.List<Vector3>();
            var tris = new System.Collections.Generic.List<int>();
            for (int y = 0; y <= lat; y++)
            {
                float theta = Mathf.PI * y / lat;
                for (int x = 0; x <= lon; x++)
                {
                    float phi = 2f * Mathf.PI * x / lon;
                    var n = new Vector3(Mathf.Sin(theta) * Mathf.Cos(phi), Mathf.Cos(theta), Mathf.Sin(theta) * Mathf.Sin(phi));
                    verts.Add(n);
                    norms.Add(n);
                }
            }
            for (int y = 0; y < lat; y++)
            {
                for (int x = 0; x < lon; x++)
                {
                    int a = y * (lon + 1) + x;
                    int b = a + lon + 1;
                    tris.Add(a); tris.Add(b); tris.Add(a + 1);
                    tris.Add(a + 1); tris.Add(b); tris.Add(b + 1);
                }
            }
            var mesh = new Mesh { name = "SmokePuffSphere" };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>蓝色按钮：清空缸体。被消耗的材料不回背包。</summary>
        public void ClearVat()
        {
            if (Vat != null) Vat.ClearContents();
        }
    }
}