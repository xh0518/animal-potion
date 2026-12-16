using UnityEngine;

namespace PotionLab.UI
{
    /// <summary>
    /// 为背包格子里的 Panel_3d_effect 渲染道具 3D 模型。
    /// 场景远端（y = -5000）搭一个不可见的拍摄台：一个相机 + 一盏点光；
    /// 每次渲染时把道具的可视子树克隆到台上，摆好角度与大小，渲染进格子的 RenderTexture。
    /// 只按需渲染（打开/刷新背包时），不常驻相机，开销可控。
    /// </summary>
    public class UIBagPreviewRenderer : MonoBehaviour
    {
        private const float StageY = -5000f;
        private const float PreviewSize = 0.42f;

        private static UIBagPreviewRenderer instance;

        private Camera previewCamera;
        private Transform stage;

        public static UIBagPreviewRenderer Instance
        {
            get
            {
                if (instance != null) return instance;

                var go = new GameObject("UIBagPreviewRenderer");
                instance = go.AddComponent<UIBagPreviewRenderer>();
                DontDestroyOnLoad(go);
                instance.Build();
                return instance;
            }
        }

        private void Build()
        {
            stage = new GameObject("Stage").transform;
            stage.SetParent(transform, false);
            stage.position = new Vector3(0f, StageY, 0f);

            var camGo = new GameObject("PreviewCamera");
            camGo.transform.SetParent(transform, false);
            previewCamera = camGo.AddComponent<Camera>();
            previewCamera.enabled = false; // 只在 Render() 时手动渲染
            previewCamera.clearFlags = CameraClearFlags.SolidColor;
            previewCamera.backgroundColor = new Color(0f, 0f, 0f, 0f);
            previewCamera.fieldOfView = 30f;
            previewCamera.nearClipPlane = 0.01f;
            previewCamera.farClipPlane = 5f;
            previewCamera.allowHDR = false;
            previewCamera.allowMSAA = false;
            camGo.transform.position = new Vector3(0f, StageY + 0.16f, -0.95f);
            camGo.transform.LookAt(new Vector3(0f, StageY + 0.05f, 0f));

            var lightGo = new GameObject("PreviewLight");
            lightGo.transform.SetParent(transform, false);
            lightGo.transform.position = new Vector3(0.35f, StageY + 0.9f, -0.75f);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.range = 4f;
            light.intensity = 2f;
            light.color = new Color(1f, 0.97f, 0.92f);
        }

        /// <summary>把道具的可视模型渲染到目标贴图。</summary>
        public void Render(IStorable item, RenderTexture target, float yaw = 200f)
        {
            if (item == null || target == null) return;

            ClearStageExcept(null);   // 每次渲染前先把舞台清干净
            var clone = CloneVisual(item);
            if (clone == null) return;

            RenderClone(clone, target, yaw);
        }

        /// <summary>把任意模型（预制体或场景实例，例如动物）渲染到目标贴图；可选覆盖材质。</summary>
        public void RenderPrefab(GameObject model, RenderTexture target, Material overrideMaterial = null)
        {
            RenderPrefab(model, target, overrideMaterial, 200f);
        }

        public void RenderPrefab(GameObject model, RenderTexture target, Material overrideMaterial, float yaw)
        {
            if (model == null || target == null) return;

            ClearStageExcept(null);   // 每次渲染前先把舞台清干净
            var clone = Instantiate(model, stage, false);
            clone.name = model.name + " (Preview)";
            clone.SetActive(true);

            foreach (var collider in clone.GetComponentsInChildren<Collider>(true))
                Remove(collider);
            foreach (var body in clone.GetComponentsInChildren<Rigidbody>(true))
                Remove(body);
            foreach (var renderer in clone.GetComponentsInChildren<Renderer>(true))
            {
                renderer.enabled = true;
                if (overrideMaterial != null) renderer.sharedMaterial = overrideMaterial;
            }

            RenderClone(clone, target, yaw);
        }

        private void RenderClone(GameObject clone, RenderTexture target, float yaw)
        {
            if (clone == null || target == null) return;

            // Destroy(clone) 会延迟到帧末；同一帧连续渲染多个道具时，
            // 上一件的克隆还留在拍摄台上，会挡住 / 混进这一张图。先清掉。
            ClearStageExcept(clone);

            try
            {
                if (!clone.transform.IsChildOf(stage))
                    clone.transform.SetParent(stage, false);
                clone.transform.localPosition = Vector3.zero;
                clone.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
                Fit(clone, PreviewSize);

                previewCamera.targetTexture = target;
                previewCamera.Render();
            }
            finally
            {
                previewCamera.targetTexture = null;
                // 预览克隆必须立刻销毁：用延迟 Destroy 的话，同一帧里下一次渲染时
                // 上一只动物还留在舞台上，会被下一次 Fit 一起算进包围盒，混进别的卡片的预览里。
                if (clone != null) DestroyImmediate(clone);
                ClearStageExcept(null);   // 兜底：舞台清空，不留下任何模型
            }
        }

        private void ClearStageExcept(GameObject keep)
        {
            if (stage == null) return;
            for (int i = stage.childCount - 1; i >= 0; i--)
            {
                var child = stage.GetChild(i);
                if (child == null || (keep != null && child.gameObject == keep)) continue;
                DestroyImmediate(child.gameObject);
            }
        }

        private GameObject CloneVisual(IStorable item)
        {
            Transform source = null;

            if (item is IngredientItem herb)
            {
                if (herb.IsBall && herb.ballVisual != null) source = herb.ballVisual.transform;
                else if (!herb.IsBall && herb.herbVisual != null) source = herb.herbVisual.transform;

                if (source == null)
                    source = herb.transform.Find("HerbVisual") ?? herb.transform.Find("BallVisual");
            }
            else if (item is PotionBottle bottle)
            {
                source = bottle.transform.Find("BottleVisual");
            }

            if (source == null && item is MonoBehaviour mb)
            {
                var renderer = mb.GetComponentInChildren<Renderer>(true);
                if (renderer != null) source = renderer.transform;
            }

            if (source == null) return null;

            var clone = Instantiate(source.gameObject, stage, false);
            clone.name = source.name + " (Preview)";
            clone.SetActive(true);

            foreach (var collider in clone.GetComponentsInChildren<Collider>(true))
                Remove(collider);
            foreach (var body in clone.GetComponentsInChildren<Rigidbody>(true))
                Remove(body);

            // 克隆出来的 PotionBottleSkin 在 Awake 里会关掉全部瓶身模型，
            // 必须按原瓶属性重新 Apply 一次，否则预览永远是空的。
            if (item is PotionBottle potion)
            {
                var skin = clone.GetComponentInChildren<PotionBottleSkin>(true);
                if (skin != null)
                {
                    // 直接沿用原瓶已经选好的轴，不能再 Apply：
                    // Apply 在六维并列最高时会随机挑瓶型，预览会每帧换造型。
                    int axis = potion.skin != null ? potion.skin.currentAxis : -1;
                    if (axis >= 0) skin.Show(axis);
                    else skin.Apply(potion.Attributes);
                }
            }

            foreach (var renderer in clone.GetComponentsInChildren<Renderer>(true))
                renderer.enabled = true;

            return clone;
        }

        private static void Remove(Component component)
        {
            if (component == null) return;
            if (Application.isPlaying) Destroy(component);
            else DestroyImmediate(component);
        }

        /// <summary>等比缩放到目标尺寸，并把包围盒中心对齐到拍摄台原点。</summary>
        private static void Fit(GameObject clone, float size)
        {
            var all = clone.GetComponentsInChildren<Renderer>(true);
            var visible = new System.Collections.Generic.List<Renderer>();
            foreach (var r in all)
            {
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                // 粒子渲染器的包围盒极大（粒子系统默认 1e4 量级），会把缩放彻底带偏。
                if (r is ParticleSystemRenderer) continue;
                visible.Add(r);
            }
            // 只用真正会显示的网格算包围盒；未启用的备选瓶身停在原位也会把包围盒拉偏。
            if (visible.Count == 0)
                foreach (var r in all) if (r != null && !(r is ParticleSystemRenderer)) visible.Add(r);
            if (visible.Count == 0) return;

            Bounds bounds = visible[0].bounds;
            for (int i = 1; i < visible.Count; i++)
                bounds.Encapsulate(visible[i].bounds);

            float max = Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z));
            if (max > 1e-5f)
                clone.transform.localScale *= size / max;

            bounds = visible[0].bounds;
            for (int i = 1; i < visible.Count; i++)
                bounds.Encapsulate(visible[i].bounds);

            Vector3 stagePos = new Vector3(0f, StageY, 0f);
            clone.transform.position += stagePos - bounds.center;
        }
    }
}
