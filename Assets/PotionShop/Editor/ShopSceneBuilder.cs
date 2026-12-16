using System.Collections.Generic;
using PotionLab;
using QuirkySeries;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace PotionShop.Editor
{
    /// <summary>
    /// 一键搭建「魔药商店」整合场景（菜单 PotionShop/搭建售卖场景）：
    ///
    ///  ① 柜台（药水区）：复用魔药场景的桌子，台面上 6 个药水槽；背包选中药水自动摆上来。
    ///  ② 客人：柜台对面一位客人 + 需求气泡；交付药水后按六维判定满意度、发奖励，
    ///     客人模型换成对应动物，动物走掉后迎来下一位客人。
    ///  ③ 种植区：右侧一块 2×2 苗床，点击空地播种（消耗会话里的种子），成熟后点击收获草药。
    ///  ④ 场景入口：三个场景互相切换，金币 / 种子 / 草药 / 药水库存跨场景保留。
    /// </summary>
    public static class ShopSceneBuilder
    {
        public const string ScenePath = "Assets/Scenes/PotionShopScene.unity";
        public const string CatalogPath = "Assets/Resources/ShopAnimalCatalog.asset";
        private const string LegacyCatalogPath = "Assets/PotionShop/Data/ShopAnimalCatalog.asset";
        public const string NavigatorPrefabPath = "Assets/Resources/ShopSceneNavigator.prefab";

        private const string RigPrefabPath =
            "Assets/Samples/XR Interaction Toolkit/3.2.2-t2/Starter Assets/Prefabs/XR Origin (XR Rig).prefab";
        private const string TablePrefabPath = "Assets/PotionLab/Models/Table.prefab";
        private const string BottlePrefabPath = "Assets/PotionLab/Prefabs/PotionBottle.prefab";
        private const string CustomerModelPath = "Assets/PotionShop/Models/ShopCustomer.fbx";
        private const string CustomerTexPath = "Assets/PotionShop/Art/ShopCustomer.png";
        private const string BubbleTexPath = "Assets/PotionShop/Art/speech_bubble.png";

        // 桌子（与魔药场景一致：台面高约 0.75m，宽 1.8m）。
        private static readonly Vector3 TablePos = new Vector3(0f, 0.375f, 0.7f);
        private static readonly Vector3 TableScale = new Vector3(1f, 1.133f, 0.862f);
        private const float TableTopY = 0.748f;
        private const float BottleY = 0.848f;

        private static readonly Vector3[] BottleSlots =
        {
            new Vector3(-0.30f, BottleY, 0.56f),
            new Vector3(0.00f, BottleY, 0.56f),
            new Vector3(0.30f, BottleY, 0.56f),
            new Vector3(-0.30f, BottleY, 0.84f),
            new Vector3(0.00f, BottleY, 0.84f),
            new Vector3(0.30f, BottleY, 0.84f),
        };

        // 客人：站在柜台对面，底部落地。
        private static readonly Vector3 CustomerPos = new Vector3(0f, 0f, 1.62f);
        private const float CustomerYaw = 180f;
        private const float CustomerHeight = 1.55f;
        private static readonly Vector3 PlayerEye = new Vector3(0f, 1.361f, 0f);
        private static readonly Vector3 BubblePos = new Vector3(-0.56f, 1.62f, 1.60f);
        private static readonly Vector3 BubbleOffsetFromCustomer = new Vector3(-0.56f, 1.62f, -0.02f);

        private const float PxPerMeter = 1000f;

        // ── 菜单入口 ─────────────────────────────────────────────

        [MenuItem("PotionShop/搭建售卖场景", false, 1)]
        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            var catalog = EnsureAnimalCatalog();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            BuildLighting();
            var manager = BuildInteractionManager();
            var camera = BuildXRRig(manager);

            var bottlePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BottlePrefabPath);
            if (bottlePrefab == null)
            {
                Debug.LogError("[ShopSceneBuilder] 找不到药水瓶 prefab：" + BottlePrefabPath);
                return;
            }

            var customer = BuildCustomer(catalog);

            var backpackSystem = BuildBackpackSystem();
            BuildPCControl(manager, camera, backpackSystem.panel);

            var hud = BuildHud();
            var navigator = BuildNavigator();
            SaveNavigatorPrefab(navigator);

            var service = BuildService(null, customer, hud, backpackSystem.backpack, catalog, bottlePrefab);
            WireBackpackPanel(backpackSystem, service);

            EnsureBuildSettings();

            // 先落盘资源，再用「刚导入的目录实例」重新接线，避免场景保存到已被重导入替换的引用。
            AssetDatabase.SaveAssets();
            var freshCatalog = AssetDatabase.LoadAssetAtPath<ShopAnimalCatalog>(CatalogPath);
            if (freshCatalog != null)
            {
                service.animalCatalog = freshCatalog;
                customer.animalCatalog = freshCatalog;
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();

            Debug.Log("[ShopSceneBuilder] 售卖场景已生成并保存：" + ScenePath);
        }

        [MenuItem("PotionShop/刷新动物目录", false, 20)]
        public static void RefreshCatalogMenu()
        {
            EnsureAnimalCatalog();
            AssetDatabase.SaveAssets();
            Debug.Log("[ShopSceneBuilder] 动物目录已刷新：" + CatalogPath);
        }

        [MenuItem("PotionShop/运行售卖流程自测", false, 40)]
        public static void RunSelfTest()
        {
            if (EditorApplication.isPlaying)
            {
                Debug.LogError("[ShopSceneBuilder] 请先退出 Play 模式再运行自测。");
                return;
            }
            if (!System.IO.File.Exists(ScenePath))
            {
                Debug.LogError("[ShopSceneBuilder] 场景不存在，先执行「搭建售卖场景」。");
                return;
            }

            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            ShopSession.ResetSession();
            PlayerPrefs.SetInt(ShopSelfTest.RunFlagPrefsKey, 1);
            PlayerPrefs.Save();
            Debug.Log("[ShopSceneBuilder] 进入 Play 模式运行售卖流程自测…");
            EditorApplication.isPlaying = true;
        }

        [MenuItem("PotionShop/运行种植联动自测", false, 41)]
        public static void RunFarmLinkTest()
        {
            if (EditorApplication.isPlaying)
            {
                Debug.LogError("[ShopSceneBuilder] 请先退出 Play 模式再运行自测。");
                return;
            }
            const string farmScene = "Assets/Scenes/FarmScene.unity";
            if (!System.IO.File.Exists(farmScene))
            {
                Debug.LogError("[ShopSceneBuilder] 找不到 " + farmScene);
                return;
            }

            EditorSceneManager.OpenScene(farmScene, OpenSceneMode.Single);
            ShopSession.ResetSession();
            PlayerPrefs.SetInt(FarmSeedTest.RunFlagPrefsKey, 1);
            PlayerPrefs.Save();
            Debug.Log("[ShopSceneBuilder] 进入 Play 模式运行种植联动自测（种一颗种子 → 收一株植物）…");
            EditorApplication.isPlaying = true;
        }

        // ── 基础场景 ─────────────────────────────────────────────

        private static void BuildLighting()
        {
            var lightGo = new GameObject("Directional Light");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1f;
            lightGo.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
        }

        private static XRInteractionManager BuildInteractionManager()
        {
            var go = new GameObject("XR Interaction Manager");
            return go.AddComponent<XRInteractionManager>();
        }

        private static Camera BuildXRRig(XRInteractionManager manager)
        {
            var rigPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(RigPrefabPath);
            if (rigPrefab == null)
            {
                Debug.LogError("[ShopSceneBuilder] 找不到 XR Rig prefab：" + RigPrefabPath);
                return null;
            }

            var rig = (GameObject)PrefabUtility.InstantiatePrefab(rigPrefab);
            rig.name = "XR Origin (XR Rig)";
            rig.transform.position = Vector3.zero;

            var camera = rig.GetComponentInChildren<Camera>(true);
            if (camera != null)
            {
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.5f, 0.5f, 0.5f, 1f);
            }

            // rig 自带的控制器 / 捏合指针可视化会悬在视线中央形成灰点伪影：只关渲染、保留交互功能。
            foreach (var rend in rig.GetComponentsInChildren<Renderer>(true))
                rend.enabled = false;

            // 玩家固定站在柜台前：禁用移动与传送。
            foreach (var tr in rig.GetComponentsInChildren<Transform>(true))
            {
                if (tr.name == "Locomotion" || tr.name == "Teleport Interactor")
                    tr.gameObject.SetActive(false);
            }

            return camera;
        }

        private static GameObject BuildTable()
        {
            var tablePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(TablePrefabPath);
            if (tablePrefab == null) return null;

            var table = (GameObject)PrefabUtility.InstantiatePrefab(tablePrefab);
            table.name = "Table";
            table.transform.position = TablePos;
            table.transform.localScale = TableScale;

            var bounds = ComputeRendererBounds(table);
            var box = table.AddComponent<BoxCollider>();
            var t = table.transform;
            box.center = t.InverseTransformPoint(bounds.center);
            var scale = t.lossyScale;
            box.size = new Vector3(
                bounds.size.x / Mathf.Max(scale.x, 1e-5f),
                bounds.size.y / Mathf.Max(scale.y, 1e-5f),
                bounds.size.z / Mathf.Max(scale.z, 1e-5f));
            return table;
        }

        // ── 药水陈列区 ───────────────────────────────────────────

        private static ShopPotionShelf BuildShelf(GameObject table)
        {
            var root = new GameObject("PotionShelf");
            root.transform.position = Vector3.zero;

            var slots = new GameObject("Slots").transform;
            slots.SetParent(root.transform, false);
            float y = BottleY - 0.001f;
            for (int i = 0; i < BottleSlots.Length; i++)
            {
                var slot = new GameObject("Slot_" + i).transform;
                slot.SetParent(slots, false);
                slot.position = new Vector3(BottleSlots[i].x, y, BottleSlots[i].z);
            }

            var shelf = root.AddComponent<ShopPotionShelf>();
            shelf.maxBottles = 6;
            shelf.slotsRoot = slots;
            shelf.tableCenter = new Vector3(0f, 0.90f, 0.70f);
            shelf.tableSize = new Vector3(1.80f, 0.62f, 0.80f);

            // 台面边缘的小提示牌（静态朝向玩家）。
            var sign = MakePanel(root.transform, "ShelfSign", new Vector2(0.42f, 0.075f),
                new Color(0.24f, 0.20f, 0.16f, 1f));
            var signPos = new Vector3(0f, TableTopY + 0.02f, 0.30f);
            sign.transform.position = signPos;
            sign.transform.rotation = Quaternion.LookRotation(signPos - PlayerEye, Vector3.up);
            var signCanvas = CreateCanvas(sign.transform, "SignText", new Vector2(0.40f, 0.065f), new Vector3(0f, 0f, -0.007f));
            AddText(signCanvas, "Label", "药水柜台 · 最多 6 瓶", 26f, new Vector2(390f, 60f), Vector2.zero,
                new Color(0.96f, 0.92f, 0.82f), TextAlignmentOptions.Center);

            return shelf;
        }

        // ── 客人 ────────────────────────────────────────────────

        private static ShopCustomer BuildCustomer(ShopAnimalCatalog catalog)
        {
            var root = new GameObject("ShopCustomer");
            root.transform.position = CustomerPos;
            root.transform.rotation = Quaternion.Euler(0f, CustomerYaw, 0f);

            var modelPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CustomerModelPath);
            GameObject model = null;
            if (modelPrefab == null)
            {
                Debug.LogWarning("[ShopSceneBuilder] 顾客模型缺失：" + CustomerModelPath);
            }
            else
            {
                model = (GameObject)PrefabUtility.InstantiatePrefab(modelPrefab);
                model.name = "Model";
                model.transform.SetParent(root.transform, false);

                // FBX 内材质引用易丢失：统一覆盖为烘焙贴图材质。
                var mat = MakeTexturedMaterial("Mat_ShopCustomer", CustomerTexPath);
                foreach (var r in model.GetComponentsInChildren<Renderer>())
                    r.sharedMaterial = mat;

                NormalizeChildToHeight(root.transform, model, CustomerHeight);
            }

            var bubble = BuildSpeechBubble();
            bubble.SetFollow(root.transform, BubbleOffsetFromCustomer);

            var customer = root.AddComponent<ShopCustomer>();
            customer.humanModel = model;
            customer.spawnAnchor = root.transform;
            customer.animalCatalog = catalog;
            customer.bubble = bubble;
            customer.bubbleOffset = BubbleOffsetFromCustomer;
            customer.humanHeight = CustomerHeight;

            return customer;
        }

        private static ShopSpeechBubble BuildSpeechBubble()
        {
            var root = new GameObject("SpeechBubble");
            root.transform.position = BubblePos;

            var visual = MakeQuad(root.transform, "BubbleVisual", 0.70f, MakeSpriteMaterial("Mat_SpeechBubble", BubbleTexPath));

            var canvas = CreateCanvas(root.transform, "BubbleText", new Vector2(0.46f, 0.20f),
                new Vector3(0f, 0.022f, -0.006f));

            var label = AddText(canvas, "Label", "希望自己可爱一点", 38f,
                new Vector2(440f, 190f), Vector2.zero, new Color(0.23f, 0.17f, 0.23f), TextAlignmentOptions.Center);
            label.enableWordWrapping = true;
            label.lineSpacing = -8f;

            var bubble = root.AddComponent<ShopSpeechBubble>();
            bubble.visual = visual.transform;
            bubble.canvas = canvas;
            bubble.label = label;
            bubble.bubbleSize = 0.70f;
            bubble.fontSize = 38;
            return bubble;
        }


        // ── 背包 / 控制 ──────────────────────────────────────────

        private sealed class BackpackBundle
        {
            public GameObject root;
            public Backpack backpack;
            public BackpackPanel panel;
            public ShopBackpackSink sink;
        }

        private static BackpackBundle BuildBackpackSystem()
        {
            var bundle = new BackpackBundle();

            var root = new GameObject("BackpackSystem");
            bundle.root = root;
            bundle.backpack = root.AddComponent<Backpack>();
            var gesture = root.AddComponent<LeftHandBackpackGesture>();
            bundle.sink = root.AddComponent<ShopBackpackSink>();

            var panelGo = new GameObject("BackpackPanel");
            bundle.panel = panelGo.AddComponent<BackpackPanel>();
            bundle.panel.backpack = bundle.backpack;
            bundle.panel.gesture = gesture;
            bundle.panel.slotSink = bundle.sink;

            return bundle;
        }

        private static void BuildPCControl(XRInteractionManager manager, Camera camera, BackpackPanel panel)
        {
            var go = new GameObject("PCControl");
            var pointer = go.AddComponent<PCPointerInteractor>();
            pointer.interactionManager = manager;

            var mode = go.AddComponent<PCControlMode>();
            mode.pointer = pointer;
            mode.targetCamera = camera;
            mode.pcViewTarget = new Vector3(0.10f, 1.02f, 0.95f);
            mode.pcViewOffset = new Vector3(0f, 0.26f, -0.92f);

            if (panel != null) panel.pcPointer = pointer;
        }

        private static void WireBackpackPanel(BackpackBundle bundle, ShopPotionService service)
        {
            if (bundle == null) return;
            bundle.sink.service = service;
            if (bundle.panel != null) bundle.panel.slotSink = bundle.sink;
        }

        // ── HUD / 场景入口 ──────────────────────────────────────

        private static ShopHud BuildHud()
        {
            var root = new GameObject("ShopHud");
            var follower = root.AddComponent<CameraFollower>();
            follower.localOffset = new Vector3(-0.40f, -0.245f, 0.92f);

            MakePanel(root.transform, "Backplate", new Vector2(0.32f, 0.15f),
                new Color(0.10f, 0.12f, 0.16f, 0.92f));

            var canvas = CreateCanvas(root.transform, "HudText", new Vector2(0.30f, 0.14f), new Vector3(0f, 0f, -0.008f));

            var title = AddText(canvas, "Title", "魔药商店", 20f, new Vector2(280f, 34f),
                new Vector2(0f, 46f), new Color(0.98f, 0.90f, 0.66f), TextAlignmentOptions.Center);

            var stats = AddText(canvas, "Stats",
                "金币 0    种子 0    草药 0\n满意 0 · 普通 0 · 失望 0", 16f,
                new Vector2(292f, 46f), new Vector2(0f, 12f), Color.white, TextAlignmentOptions.Center);

            var hint = AddText(canvas, "Hint",
                "从背包取出药水 → 向前甩手扔给客人", 14f,
                new Vector2(292f, 40f), new Vector2(0f, -42f), new Color(0.82f, 0.88f, 0.95f), TextAlignmentOptions.Center);
            hint.enableWordWrapping = true;

            var hud = root.AddComponent<ShopHud>();
            hud.titleText = title;
            hud.statsText = stats;
            hud.hintText = hint;
            return hud;
        }

        private static ShopSceneNavigator BuildNavigator()
        {
            var root = new GameObject("SceneNavigator");
            var follower = root.AddComponent<CameraFollower>();
            follower.localOffset = new Vector3(0.40f, 0.165f, 0.92f);

            MakePanel(root.transform, "Backplate", new Vector2(0.30f, 0.13f),
                new Color(0.10f, 0.12f, 0.16f, 0.92f));

            var canvas = CreateCanvas(root.transform, "NavText", new Vector2(0.29f, 0.12f),
                new Vector3(0f, 0f, -0.026f));
            AddText(canvas, "Header", "场景入口", 18f, new Vector2(280f, 28f),
                new Vector2(0f, 44f), new Color(0.98f, 0.90f, 0.66f), TextAlignmentOptions.Center);

            var buttons = new List<ShopNavButton>();
            buttons.Add(MakeNavButton(root.transform, canvas, "BtnLab", "魔药工坊", ShopSceneFlow.LabSceneName, -95f));
            buttons.Add(MakeNavButton(root.transform, canvas, "BtnFarm", "种植园", ShopSceneFlow.FarmSceneName, 0f));
            buttons.Add(MakeNavButton(root.transform, canvas, "BtnShop", "魔药商店", ShopSceneFlow.ShopSceneName, 95f));

            var nav = root.AddComponent<ShopSceneNavigator>();
            nav.buttons = buttons.ToArray();
            return nav;
        }

        private static ShopNavButton MakeNavButton(Transform root, Canvas canvas, string name, string label,
            string sceneName, float xPx)
        {
            var holder = new GameObject(name);
            holder.transform.SetParent(root, false);
            holder.transform.localPosition = new Vector3(xPx / PxPerMeter, -0.012f, -0.014f);

            var frame = MakeCube(holder.transform, "Frame", Vector3.zero, new Vector3(0.088f, 0.042f, 0.012f),
                Mat("Mat_ShopNavButton", new Color(0.22f, 0.45f, 0.68f, 1f)));
            // 按钮必须带碰撞体，否则射线 / 手势选不中，表现为"场景切换点了没反应"。
            var box = frame.AddComponent<BoxCollider>();
            box.center = Vector3.zero;
            box.size = new Vector3(1.05f, 1.35f, 2f);
            box.isTrigger = false;
            var interactable = frame.AddComponent<XRSimpleInteractable>();
            interactable.colliders.Add(box);

            var text = AddText(canvas, name + "Text", label, 15f, new Vector2(86f, 36f),
                new Vector2(xPx, -12f), Color.white, TextAlignmentOptions.Center);

            var button = holder.AddComponent<ShopNavButton>();
            button.sceneName = sceneName;
            button.label = label;
            button.interactable = interactable;
            button.frame = frame.GetComponent<Renderer>();
            button.text = text;
            return button;
        }

        private static void SaveNavigatorPrefab(ShopSceneNavigator navigator)
        {
            if (navigator == null) return;

            EnsureFolder("Assets", "Resources");
            var prefab = PrefabUtility.SaveAsPrefabAsset(navigator.gameObject, NavigatorPrefabPath);
            if (prefab != null)
                Debug.Log("[ShopSceneBuilder] 场景入口预制体已保存：" + NavigatorPrefabPath);
        }

        // ── 服务 ────────────────────────────────────────────────

        private static ShopPotionService BuildService(ShopPotionShelf shelf, ShopCustomer customer, ShopHud hud,
            Backpack backpack, ShopAnimalCatalog catalog, GameObject bottlePrefab)
        {
            var root = new GameObject("ShopService");
            var bottleRoot = new GameObject("Bottles");
            bottleRoot.transform.SetParent(root.transform, false);

            var service = root.AddComponent<ShopPotionService>();
            service.shelf = shelf;
            service.customer = customer;
            service.hud = hud;
            service.backpack = backpack;
            service.animalCatalog = catalog;
            service.bottleRoot = bottleRoot.transform;
            service.bottlePrefab = bottlePrefab.GetComponent<PotionBottle>();
            return service;
        }

        // ── 动物目录 ─────────────────────────────────────────────

        private static ShopAnimalCatalog EnsureAnimalCatalog()
        {
            EnsureFolder("Assets", "Resources");
            if (AssetDatabase.LoadAssetAtPath<ShopAnimalCatalog>(LegacyCatalogPath) != null)
                AssetDatabase.DeleteAsset(LegacyCatalogPath);

            var catalog = AssetDatabase.LoadAssetAtPath<ShopAnimalCatalog>(CatalogPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<ShopAnimalCatalog>();
                AssetDatabase.CreateAsset(catalog, CatalogPath);
            }

            AnimalAttributeDatabase.EnsureLoaded();
            var database = AnimalAttributeDatabase.Data;
            if (database == null || database.animals == null)
            {
                Debug.LogError("[ShopSceneBuilder] 读不到 AnimalAttributes.json，动物目录为空。");
                return catalog;
            }

            catalog.entries = new List<ShopAnimalCatalog.Entry>();
            int missing = 0;
            for (int i = 0; i < database.animals.Count; i++)
            {
                var entry = database.animals[i];
                if (entry == null) continue;

                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(entry.prefab);
                if (prefab == null) missing++;

                // 记录贴图：动物预制体自带 shader 在 URP 下会变洋红，运行时按贴图重建材质。
                Texture2D albedo = null;
                var renderer = prefab != null ? prefab.GetComponentInChildren<Renderer>() : null;
                var material = renderer != null ? renderer.sharedMaterial : null;
                if (material != null)
                {
                    if (material.HasProperty("_MainTex")) albedo = material.GetTexture("_MainTex") as Texture2D;
                    if (albedo == null && material.HasProperty("_BaseMap")) albedo = material.GetTexture("_BaseMap") as Texture2D;
                }

                catalog.entries.Add(new ShopAnimalCatalog.Entry
                {
                    id = entry.id,
                    nameZh = entry.nameZh,
                    biome = entry.biome,
                    prefabPath = entry.prefab,
                    prefab = prefab,
                    albedo = albedo,
                    attributes = entry.ToPotionAttributes()
                });
            }

            catalog.AssignRelativeQualities();

            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            Debug.Log($"[ShopSceneBuilder] 动物目录 {catalog.entries.Count} 只（缺预制体 {missing}），品质已按六维总和排名分 1–5。");
            return catalog;
        }

        private static void EnsureBuildSettings()
        {
            var wanted = new[] { "Assets/Scenes/BasicScene.unity", "Assets/Scenes/FarmScene.unity", ScenePath };
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            bool changed = false;
            foreach (var path in wanted)
            {
                if (!System.IO.File.Exists(path)) continue;
                bool exists = false;
                for (int i = 0; i < scenes.Count; i++)
                    if (scenes[i].path == path) { exists = true; break; }
                if (exists) continue;
                scenes.Add(new EditorBuildSettingsScene(path, true));
                changed = true;
            }
            if (changed) EditorBuildSettings.scenes = scenes.ToArray();
        }

        // ── 素材 / 几何工具 ──────────────────────────────────────

        private static void EnsureFolder(string parent, string child)
        {
            if (!AssetDatabase.IsValidFolder(parent + "/" + child))
                AssetDatabase.CreateFolder(parent, child);
        }

        private static Material Mat(string name, Color color)
        {
            EnsureFolder("Assets/PotionShop/Art", "Materials");
            string path = "Assets/PotionShop/Art/Materials/" + name + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 0f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material MakeTexturedMaterial(string name, string texPath)
        {
            EnsureFolder("Assets/PotionShop/Art", "Materials");
            string path = "Assets/PotionShop/Art/Materials/" + name + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                AssetDatabase.CreateAsset(mat, path);
            }
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            if (tex != null)
            {
                if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
                if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material MakeSpriteMaterial(string name, string texPath)
        {
            EnsureFolder("Assets/PotionShop/Art", "Materials");
            string path = "Assets/PotionShop/Art/Materials/" + name + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Sprites/Default"));
                AssetDatabase.CreateAsset(mat, path);
            }
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            if (tex != null) mat.mainTexture = tex;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Canvas CreateCanvas(Transform parent, string name, Vector2 sizeMeters, Vector3 localPos)
        {
            var go = new GameObject(name, typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            go.transform.SetParent(parent, false);
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = Camera.main;
            var rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(sizeMeters.x * PxPerMeter, sizeMeters.y * PxPerMeter);
            go.transform.localScale = Vector3.one / PxPerMeter;
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.identity;
            return canvas;
        }

        private static TextMeshProUGUI AddText(Canvas canvas, string name, string text, float fontSize,
            Vector2 sizePx, Vector2 anchoredPosPx, Color color, TextAlignmentOptions alignment)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(canvas.transform, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = sizePx;
            rt.anchoredPosition = anchoredPosPx;

            var tmp = go.GetComponent<TextMeshProUGUI>();
            if (TMP_Settings.defaultFontAsset != null) tmp.font = TMP_Settings.defaultFontAsset;
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.color = color;
            tmp.alignment = alignment;
            tmp.raycastTarget = false;
            tmp.enableWordWrapping = true;
            return tmp;
        }

        private static GameObject MakePanel(Transform parent, string name, Vector2 size, Color color)
        {
            // 容器本身不缩放：文字 Canvas 挂在容器下，只让底盘 cube 承担非等比缩放。
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = "Plate";
            Object.DestroyImmediate(cube.GetComponent<Collider>());
            cube.transform.SetParent(root.transform, false);
            cube.transform.localScale = new Vector3(size.x, size.y, 0.01f);
            cube.GetComponent<Renderer>().sharedMaterial = Mat("Mat_Panel_" + name, color);
            return root;
        }

        private static GameObject MakeCube(Transform parent, string name, Vector3 localPos, Vector3 localScale, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        private static GameObject MakeQuad(Transform parent, string name, float size, Material mat)
        {
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = name;
            Object.DestroyImmediate(quad.GetComponent<Collider>());
            quad.transform.SetParent(parent, false);
            quad.transform.localScale = new Vector3(size, size, 1f);
            quad.GetComponent<Renderer>().sharedMaterial = mat;
            return quad;
        }

        private static Bounds ComputeRendererBounds(GameObject root)
        {
            var renderers = root.GetComponentsInChildren<Renderer>();
            var bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
            return bounds;
        }

        /// <summary>
        /// 把子模型缩放到目标身高、脚底落在 root 原点、水平居中。
        /// 与旧版「直接改根节点」不同，这里只动模型自身，root 保持在地面位置，
        /// 这样客人的世界坐标可以直接给气泡 / 动物使用。
        /// </summary>
        private static void NormalizeChildToHeight(Transform root, GameObject model, float targetHeight)
        {
            var renderers = model.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return;

            var bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);

            float scale = targetHeight / Mathf.Max(1e-4f, bounds.size.y);
            var t = model.transform;
            // FBX 根节点带导入缩放（100 倍），必须乘算而不是覆盖。
            t.localScale = Vector3.Scale(t.localScale, new Vector3(scale, scale, scale));

            bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);

            var center = bounds.center;
            var offset = new Vector3(root.position.x - center.x, root.position.y - bounds.min.y, root.position.z - center.z);
            t.position += offset;
        }
    }
}
