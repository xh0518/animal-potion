using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using PotionLab;

namespace FarmScene.Editor
{
    /// <summary>
    /// 一键搭建可玩的种植场景（菜单 FarmScene/搭建种植场景）：
    /// 3x3 地块（初始开放 2 块、其余锁定，技能点解锁）、种子盘、阳光/降雨法术、
    /// 植物头顶成长进度条、点击/握拳收割、背包 HUD、PC 调试模式。
    /// </summary>
    public static class FarmSceneBuilder
    {
        const string ScenePath = "Assets/Scenes/FarmScene.unity";
        const string RigPrefabPath =
            "Assets/Samples/XR Interaction Toolkit/3.2.2-t2/Starter Assets/Prefabs/XR Origin (XR Rig).prefab";
        const string ArtDir = "Assets/FarmScene/Art";
        const string MushroomPath = "Assets/FarmScene/Models/Mushroom.fbx";
        const string FontPath = "Assets/Codely/Fonts/NotoSansSC-Regular SDF.asset";

        const float PlotSize = 0.62f;
        // 3x3 地块的整体间距：3 * 0.66 ≈ 2m，整片田控制在 2x2m 内。
        const float PlotSpacing = 0.66f;
        // 地块整体向玩家方向前移，避免站在田边够不到植物。需与场景里的地块位置一致。
        const float PlotZOffset = -1.13f;
        const float PlantHeight = 0.22f;

        // 解锁顺序：前 2 块初始开放，之后每消耗 1 技能点开放下一块。
        static readonly int[,] PlotOrder =
        {
            { 2, 0 }, { 2, 1 },                 // 初始开放（近排左、中）
            { 2, 2 }, { 1, 2 }, { 1, 1 }, { 1, 0 },
            { 0, 2 }, { 0, 1 }, { 0, 0 }
        };

        private sealed class Art
        {
            public Material tile, soil, lockIconMat, sun, rain, mushroom, board, highlight;
            public Material buttonGold, buttonBlue, seedShell, seedSprout, trayWood, trayDish;
        }

        [MenuItem("FarmScene/搭建种植场景")]
        public static void Build()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var lightGo = new GameObject("Directional Light");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1f;
            light.shadows = LightShadows.Soft;
            lightGo.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            var managerGo = new GameObject("XR Interaction Manager");
            var xrManager = managerGo.AddComponent<XRInteractionManager>();

            var rigPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(RigPrefabPath);
            if (rigPrefab == null)
            {
                Debug.LogError($"[FarmSceneBuilder] 找不到 XR Rig prefab: {RigPrefabPath}");
                return;
            }
            var rig = (GameObject)PrefabUtility.InstantiatePrefab(rigPrefab);
            rig.name = "XR Origin (XR Rig)";
            rig.transform.position = new Vector3(0f, 0f, -2.6f);
            StabilizeRig(rig);

            var camera = rig.GetComponentInChildren<Camera>(true);
            if (camera != null)
            {
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.5f, 0.5f, 0.5f, 1f);
            }

            // 编辑器 / 电脑模式下 rig 自带的控制器与射线可视化会形成灰点伪影，只关渲染保留交互。
            foreach (var renderer in rig.GetComponentsInChildren<Renderer>(true))
                renderer.enabled = false;

            var art = CreateArt();
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
            var mushroomPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(MushroomPath);
            if (mushroomPrefab == null)
                Debug.LogWarning("[FarmSceneBuilder] 蘑菇模型缺失，种植态只显示土壤贴片。");

            var farmRoot = new GameObject("FarmRoot");
            var grid = new GameObject("FarmGrid");
            grid.transform.SetParent(farmRoot.transform, false);

            var plots = new FarmPlot[PlotOrder.GetLength(0)];
            for (int i = 0; i < plots.Length; i++)
            {
                int row = PlotOrder[i, 0];
                int col = PlotOrder[i, 1];
                var position = new Vector3((col - 1) * PlotSpacing, 0f, (1 - row) * PlotSpacing + PlotZOffset);
                string plotName = $"Plot_{row}{col}";
                plots[i] = CreatePlot(grid.transform, position, plotName, i,
                    art, font, mushroomPrefab, xrManager);
                plots[i].SetState(PlotState.Empty, true); // 所有地块默认开放
            }

            var logicGo = new GameObject("FarmLogic");
            logicGo.transform.SetParent(farmRoot.transform, false);
            var backpack = logicGo.AddComponent<FarmBackpack>();
            var manager = logicGo.AddComponent<FarmManager>();
            manager.plots = plots;
            manager.initiallyUnlocked = PlotOrder.GetLength(0);
            manager.unlockCost = 1;

            var fistGo = new GameObject("FarmHands");
            fistGo.transform.SetParent(farmRoot.transform, false);
            var fistDetector = fistGo.AddComponent<HandFistDetector>();
            fistDetector.useJointFist = true;
            fistDetector.enableDebugKey = false;



            var caster = logicGo.AddComponent<FarmSpellCaster>();
            caster.manager = manager;


            // 电脑端控制：鼠标点空地块随机种植 / 点按钮，F1 切换。
            var pcGo = new GameObject("PCControl");
            var pointer = pcGo.AddComponent<PCPointerInteractor>();
            pointer.interactionManager = xrManager;
            var pcMode = pcGo.AddComponent<PCControlMode>();
            pcMode.pointer = pointer;
            pcMode.targetCamera = camera;
            pcMode.fistDetector = fistDetector;
            pcMode.pcViewTarget = new Vector3(0f, 0.10f, -1.05f);
            pcMode.pcViewOffset = new Vector3(0f, 0.75f, -1.0f);

            AddSceneToBuildSettings();

            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log($"[FarmSceneBuilder] 场景已生成并保存：{ScenePath}");
        }

        private static void AddSceneToBuildSettings()
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            if (scenes.Exists(s => s.path == ScenePath)) return;
            scenes.Add(new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        /// <summary>
        /// 固定取景的种植场景不需要重力：rig 自带 GravityProvider，没有地面时会让整个
        /// XR Origin 以几十米/秒坠落，PC 取景相机也跟着沉到地下。这里关掉重力。
        /// </summary>
        private static void StabilizeRig(GameObject rig)
        {
            foreach (var behaviour in rig.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (behaviour == null) continue;
                if (behaviour.GetType().Name == "GravityProvider")
                    behaviour.enabled = false;
            }
        }

        // ---------- 美术 ----------

        private static Art CreateArt()
        {
            var art = new Art
            {
                tile = MakeUnlitMat($"{ArtDir}/plot_tile.png"),
                soil = MakeSpriteMat($"{ArtDir}/soil_tile.png"),
                lockIconMat = MakeSpriteMat($"{ArtDir}/lock_icon.png"),
                sun = MakeSpriteMat($"{ArtDir}/sun_icon.png"),
                rain = MakeSpriteMat($"{ArtDir}/rain_icon.png"),
                mushroom = MakeUnlitMat($"{ArtDir}/mushroom_shaded.png"),
                board = MakeColorUnlit(new Color(0.965f, 0.96f, 0.945f)),
                highlight = MakeColorSprite(new Color(1f, 0.88f, 0.32f, 0.32f)),
                buttonGold = MakeSpriteMat($"{ArtDir}/button_gold.png"),
                buttonBlue = MakeSpriteMat($"{ArtDir}/button_blue.png"),
                seedShell = MakeColorUnlit(new Color(0.55f, 0.36f, 0.2f)),
                seedSprout = MakeColorUnlit(new Color(0.42f, 0.72f, 0.32f)),
                trayWood = MakeColorUnlit(new Color(0.55f, 0.42f, 0.3f)),
                trayDish = MakeColorUnlit(new Color(0.86f, 0.82f, 0.72f))
            };
            return art;
        }

        // ---------- 地块 ----------

        private static FarmPlot CreatePlot(Transform parent, Vector3 position, string name, int index,
            Art art, TMP_FontAsset font, GameObject mushroomPrefab, XRInteractionManager xrManager)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.localPosition = position;

            var collider = root.AddComponent<BoxCollider>();
            collider.size = new Vector3(PlotSize, 0.08f, PlotSize);
            collider.center = new Vector3(0f, 0.01f, 0f);

            var interactable = root.AddComponent<XRSimpleInteractable>();
            interactable.interactionManager = xrManager;

            var board = GameObject.CreatePrimitive(PrimitiveType.Cube);
            board.name = "Board";
            Object.DestroyImmediate(board.GetComponent<Collider>());
            board.transform.SetParent(root.transform, false);
            board.transform.localScale = new Vector3(PlotSize * 0.98f, 0.02f, PlotSize * 0.98f);
            board.GetComponent<MeshRenderer>().sharedMaterial = art.board;

            var tile = MakeQuad(root.transform, "TileTop", PlotSize * 0.98f, art.tile);
            tile.transform.localPosition = new Vector3(0f, 0.011f, 0f);
            tile.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);

            var highlight = MakeQuad(root.transform, "Highlight", PlotSize * 0.94f, art.highlight);
            highlight.transform.localPosition = new Vector3(0f, 0.0115f, 0f);
            highlight.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            highlight.SetActive(false);

            var soil = MakeQuad(root.transform, "Soil", PlotSize * 0.62f, art.soil);
            soil.transform.localPosition = new Vector3(0f, 0.0125f, 0f);
            soil.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            soil.SetActive(false);

            GameObject plant = null;
            if (mushroomPrefab != null)
            {
                plant = Object.Instantiate(mushroomPrefab, root.transform);
                plant.name = "Plant";
                SetMaterial(plant, art.mushroom);
                NormalizeToHeight(plant, PlantHeight);
                plant.SetActive(false);
            }

            var lockIcon = MakeQuad(root.transform, "LockIcon", 0.22f, art.lockIconMat);
            lockIcon.transform.localPosition = new Vector3(0f, 0.30f, 0f);
            lockIcon.SetActive(false);

            var status = CreateStatusCanvas(root.transform, font);

            var plot = root.AddComponent<FarmPlot>();
            plot.soilVisual = soil;
            plot.plantVisual = plant;
            plot.lockVisual = lockIcon;
            plot.highlightVisual = highlight;
            plot.status = status;

            root.name = $"{name}_{index}";
            return plot;
        }

        private static FarmPlotStatus CreateStatusCanvas(Transform parent, TMP_FontAsset font)
        {
            var go = new GameObject("StatusCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasRenderer));
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, 0.42f, 0f);
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one * 0.0011f;

            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = Camera.main;

            var rect = go.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(300f, 118f);

            var bg = CreateImage(go.transform, "Bg", new Color(0.04f, 0.05f, 0.06f, 0.66f));
            Stretch(bg.rectTransform);

            var sunLabel = CreateText(go.transform, "SunLabel", "阳光 0%", font, 23f,
                new Vector2(110f, 26f), new Vector2(10f, -10f), TextAlignmentOptions.Left);
            sunLabel.color = new Color(1f, 0.86f, 0.4f);

            var sunBar = CreateImage(go.transform, "SunBar", new Color(0.14f, 0.14f, 0.14f, 0.92f));
            PlaceTopLeft(sunBar.rectTransform, new Vector2(168f, 18f), new Vector2(120f, -13f));

            var sunFill = CreateImage(sunBar.transform, "SunFill", new Color(1f, 0.78f, 0.22f));
            var sunFillRect = sunFill.rectTransform;
            sunFillRect.anchorMin = new Vector2(0f, 0f);
            sunFillRect.anchorMax = new Vector2(0f, 1f);
            sunFillRect.pivot = new Vector2(0f, 0.5f);
            sunFillRect.anchoredPosition = Vector2.zero;
            sunFillRect.sizeDelta = Vector2.zero;

            var waterLabel = CreateText(go.transform, "WaterLabel", "水分 0%", font, 23f,
                new Vector2(110f, 26f), new Vector2(10f, -44f), TextAlignmentOptions.Left);
            waterLabel.color = new Color(0.55f, 0.8f, 1f);

            var waterBar = CreateImage(go.transform, "WaterBar", new Color(0.14f, 0.14f, 0.14f, 0.92f));
            PlaceTopLeft(waterBar.rectTransform, new Vector2(168f, 18f), new Vector2(120f, -47f));

            var waterFill = CreateImage(waterBar.transform, "WaterFill", new Color(0.36f, 0.72f, 1f));
            var waterFillRect = waterFill.rectTransform;
            waterFillRect.anchorMin = new Vector2(0f, 0f);
            waterFillRect.anchorMax = new Vector2(0f, 1f);
            waterFillRect.pivot = new Vector2(0f, 0.5f);
            waterFillRect.anchoredPosition = Vector2.zero;
            waterFillRect.sizeDelta = Vector2.zero;

            var statusLabel = CreateText(go.transform, "StatusLabel", "生长 0%", font, 22f,
                new Vector2(280f, 30f), new Vector2(10f, -80f), TextAlignmentOptions.Left);
            statusLabel.color = Color.white;

            var status = go.AddComponent<FarmPlotStatus>();
            status.canvas = canvas;
            status.sunFill = sunFill;
            status.waterFill = waterFill;
            status.sunLabel = sunLabel;
            status.waterLabel = waterLabel;
            status.statusLabel = statusLabel;
            status.barWidth = 168f;

            go.SetActive(false);
            return status;
        }

        // ---------- 种子盘 ----------

        private static void CreateSeedTray(Transform parent, Art art, XRInteractionManager xrManager,
            FarmManager manager)
        {
            var trayRoot = new GameObject("SeedTray");
            trayRoot.transform.SetParent(parent, false);
            trayRoot.transform.localPosition = new Vector3(-1.70f, 0f, -1.75f);

            var pedestal = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pedestal.name = "Pedestal";
            pedestal.transform.SetParent(trayRoot.transform, false);
            pedestal.transform.localPosition = new Vector3(0f, 0.25f, 0f);
            pedestal.transform.localScale = new Vector3(0.28f, 0.25f, 0.28f);
            pedestal.GetComponent<MeshRenderer>().sharedMaterial = art.trayWood;

            var dish = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            dish.name = "Dish";
            dish.transform.SetParent(trayRoot.transform, false);
            dish.transform.localPosition = new Vector3(0f, 0.51f, 0f);
            dish.transform.localScale = new Vector3(0.26f, 0.012f, 0.26f);
            dish.GetComponent<MeshRenderer>().sharedMaterial = art.trayDish;

            var slots = new Transform[3];
            Vector3[] slotPositions =
            {
                new Vector3(-0.08f, 0.55f, -0.03f),
                new Vector3(0.07f, 0.55f, -0.04f),
                new Vector3(0.00f, 0.55f, 0.06f)
            };
            for (int i = 0; i < slots.Length; i++)
            {
                var slot = new GameObject($"SeedSlot{i}");
                slot.transform.SetParent(trayRoot.transform, false);
                slot.transform.localPosition = slotPositions[i];
                slots[i] = slot.transform;
            }

            var template = new GameObject("SeedTemplate");
            template.transform.SetParent(trayRoot.transform, false);
            template.transform.localPosition = new Vector3(0f, 0.55f, 0f);
            template.transform.localRotation = Quaternion.identity;

            var shell = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            shell.name = "Shell";
            Object.DestroyImmediate(shell.GetComponent<Collider>());
            shell.transform.SetParent(template.transform, false);
            shell.transform.localScale = new Vector3(0.09f, 0.06f, 0.09f);
            shell.GetComponent<MeshRenderer>().sharedMaterial = art.seedShell;

            var sprout = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            sprout.name = "Sprout";
            Object.DestroyImmediate(sprout.GetComponent<Collider>());
            sprout.transform.SetParent(template.transform, false);
            sprout.transform.localPosition = new Vector3(0.015f, 0.05f, 0f);
            sprout.transform.localRotation = Quaternion.Euler(0f, 0f, -22f);
            sprout.transform.localScale = new Vector3(0.015f, 0.035f, 0.015f);
            sprout.GetComponent<MeshRenderer>().sharedMaterial = art.seedSprout;

            var body = template.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;

            var seedCollider = template.AddComponent<SphereCollider>();
            seedCollider.radius = 0.065f;

            var grab = template.AddComponent<XRGrabInteractable>();
            grab.interactionManager = xrManager;
            grab.movementType = XRBaseInteractable.MovementType.Kinematic;
            grab.throwOnDetach = false;

            var seed = template.AddComponent<FarmSeedItem>();
            seed.home = slots[0];

            var dispenser = trayRoot.AddComponent<FarmSeedDispenser>();
            dispenser.seedTemplate = seed;
            dispenser.slots = slots;

            template.SetActive(false);
        }

        // ---------- 悬浮按钮 ----------

        private static GameObject CreateFloatingButton(Transform parent, Camera camera, string name,
            Vector3 localOffset, Material baseMaterial, XRInteractionManager xrManager)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            if (camera != null)
            {
                root.transform.SetPositionAndRotation(
                    camera.transform.TransformPoint(localOffset), camera.transform.rotation);
            }

            var collider = root.AddComponent<BoxCollider>();
            collider.size = new Vector3(0.18f, 0.18f, 0.02f);

            var interactable = root.AddComponent<XRSimpleInteractable>();
            interactable.interactionManager = xrManager;

            var anchor = root.AddComponent<FarmCameraAnchor>();
            anchor.targetCamera = camera;
            anchor.localOffset = localOffset;

            var baseQuad = MakeQuad(root.transform, "Base", 0.16f, baseMaterial);
            baseQuad.transform.localPosition = Vector3.zero;

            return root;
        }

        private static void CreateSpellButton(Transform parent, Camera camera, Art art,
            XRInteractionManager xrManager, FarmManager manager)
        {
            var root = CreateFloatingButton(parent, camera, "SpellButton",
                new Vector3(0.40f, 0.07f, 1.0f), art.buttonGold, xrManager);

            var sun = MakeQuad(root.transform, "SunIcon", 0.105f, art.sun);
            sun.transform.localPosition = new Vector3(0f, 0f, -0.002f);

            var rain = MakeQuad(root.transform, "RainIcon", 0.105f, art.rain);
            rain.transform.localPosition = new Vector3(0f, 0f, -0.002f);
            rain.SetActive(false);

            var button = root.AddComponent<FarmSpellButton>();
            button.manager = manager;
            button.sunIcon = sun;
            button.rainIcon = rain;
            button.currentSpell = FarmSpellType.Sun;

            CreateButtonLabel(root.transform, "切换施法", 0.0008f, new Vector3(0f, -0.13f, 0f));
        }

        private static void CreateSkillButton(Transform parent, Camera camera, Art art,
            XRInteractionManager xrManager, FarmManager manager)
        {
            var root = CreateFloatingButton(parent, camera, "SkillButton",
                new Vector3(0.40f, -0.16f, 1.0f), art.buttonBlue, xrManager);

            var lockIcon = MakeQuad(root.transform, "LockIcon", 0.095f, art.lockIconMat);
            lockIcon.transform.localPosition = new Vector3(0f, 0f, -0.002f);

            var button = root.AddComponent<FarmSkillUnlock>();
            button.manager = manager;

            CreateButtonLabel(root.transform, "解锁地块", 0.0008f, new Vector3(0f, -0.13f, 0f));
        }

        private static void CreateButtonLabel(Transform parent, string text, float scale, Vector3 localPosition)
        {
            var go = new GameObject("Label", typeof(RectTransform), typeof(Canvas), typeof(CanvasRenderer));
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one * scale;

            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = Camera.main;

            var rect = go.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(220f, 54f);

            var bg = CreateImage(go.transform, "Bg", new Color(0f, 0f, 0f, 0.35f));
            Stretch(bg.rectTransform);

            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
            var label = CreateText(go.transform, "Text", text, font, 30f,
                new Vector2(220f, 54f), Vector2.zero, TextAlignmentOptions.Center);
            Stretch(label.rectTransform);
        }


        // ---------- 通用 ----------

        private static Material MakeSpriteMat(string texPath)
        {
            var mat = new Material(Shader.Find("Sprites/Default"));
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            if (tex != null) mat.mainTexture = tex;
            return mat;
        }

        private static Material MakeUnlitMat(string texPath)
        {
            var mat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            if (tex != null) mat.SetTexture("_BaseMap", tex);
            return mat;
        }

        private static Material MakeColorUnlit(Color color)
        {
            var mat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            mat.color = color;
            return mat;
        }

        private static Material MakeColorSprite(Color color)
        {
            var mat = new Material(Shader.Find("Sprites/Default"));
            mat.mainTexture = Texture2D.whiteTexture;
            mat.color = color;
            return mat;
        }

        private static void SetMaterial(GameObject root, Material material)
        {
            foreach (var renderer in root.GetComponentsInChildren<Renderer>())
                renderer.sharedMaterial = material;
        }

        private static void NormalizeToHeight(GameObject root, float targetHeight)
        {
            var renderers = root.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return;
            var bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
            float scale = targetHeight / Mathf.Max(bounds.size.y, 1e-4f);
            root.transform.localScale = root.transform.localScale * scale;
            bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
            var p = root.transform.position;
            root.transform.position = new Vector3(p.x, p.y - bounds.min.y, p.z);
        }

        private static GameObject MakeQuad(Transform parent, string name, float size, Material material)
        {
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Object.DestroyImmediate(quad.GetComponent<Collider>());
            quad.name = name;
            quad.transform.SetParent(parent, false);
            quad.transform.localScale = new Vector3(size, size, 1f);
            quad.GetComponent<MeshRenderer>().sharedMaterial = material;
            return quad;
        }

        private static Image CreateImage(Transform parent, string name, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(parent, false);
            var image = go.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private static TMP_Text CreateText(Transform parent, string name, string text,
            TMP_FontAsset font, float fontSize, Vector2 size, Vector2 position,
            TextAlignmentOptions alignment)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var rect = go.GetComponent<RectTransform>();
            PlaceTopLeft(rect, size, position);

            var label = go.GetComponent<TextMeshProUGUI>();
            if (font != null)
            {
                label.font = font;
                label.fontMaterial = font.material;
            }
            label.fontSize = fontSize;
            label.text = text;
            label.alignment = alignment;
            label.color = Color.white;
            label.raycastTarget = false;
            label.enableWordWrapping = true;
            return label;
        }

        private static void PlaceTopLeft(RectTransform rect, Vector2 size, Vector2 position)
        {
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.sizeDelta = size;
            rect.anchoredPosition = position;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }
    }
}
