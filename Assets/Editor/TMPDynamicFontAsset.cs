using System;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace TransmigrationBureau.EditorTools
{
    /// <summary>
    /// 用 Assets/Font/normal.ttf 生成一个「动态」TMP 字体资源（SDF），
    /// 并把它挂到背包 UI 预制体（Assets/UIPrefabe/UIBag.prefab）里的 TMP 文本上。
    /// 菜单：Tools/字体/生成 normal 动态字体资源
    /// 批处理：-executeMethod TransmigrationBureau.EditorTools.TMPDynamicFontAsset.CreateDynamicFontAsset
    /// </summary>
    public static class TMPDynamicFontAsset
    {
        private const string SourceFontPath = "Assets/Font/normal.ttf";
        private const string OutputAssetPath = "Assets/Font/normal SDF.asset";
        private const string UIBagPrefabPath = "Assets/UIPrefabe/UIBag.prefab";

        // 预热：ASCII + 背包 UI 里常见的中文字，避免第一次打开面板时缺字或卡顿。
        private const string WarmupText =
            "0123456789" +
            "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz" +
            "，。！？：；、（）·…—" +
            "素材药草药水战利品道具背包打开关闭确定取消交付价格金币满意度" +
            "握拳呼出松手收起点格子取出放置桌面魔药工坊商店种植园" +
            "一二三四五六七八九十每次最多瓶株个";

        [MenuItem("Tools/字体/生成 normal 动态字体资源", false, 10)]
        public static void CreateDynamicFontAsset()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogError("[TMPFont] 请先退出播放模式，再生成字体资源。");
                return;
            }

            var sourceFont = AssetDatabase.LoadAssetAtPath<Font>(SourceFontPath);
            if (sourceFont == null)
            {
                Debug.LogError($"[TMPFont] 找不到字体文件：{SourceFontPath}");
                return;
            }

            var existing = AssetDatabase.LoadMainAssetAtPath(OutputAssetPath);
            if (existing != null && !(existing is TMP_FontAsset))
            {
                Debug.LogError($"[TMPFont] 路径已被其它资源占用：{OutputAssetPath}（{existing.GetType().Name}）");
                return;
            }

            var fontAsset = existing as TMP_FontAsset;
            bool created = false;

            if (fontAsset == null)
            {
                fontAsset = TMP_FontAsset.CreateFontAsset(
                    sourceFont,
                    90,
                    9,
                    GlyphRenderMode.SDFAA,
                    2048,
                    2048,
                    AtlasPopulationMode.Dynamic,
                    true);

                if (fontAsset == null)
                {
                    Debug.LogError("[TMPFont] 创建失败：请确认 normal.ttf 的 Import Settings 里勾选了 Include Font Data。");
                    return;
                }

                fontAsset.name = "normal SDF";
                fontAsset.isMultiAtlasTexturesEnabled = true;
                AssetDatabase.CreateAsset(fontAsset, OutputAssetPath);

                if (fontAsset.material != null && !EditorUtility.IsPersistent(fontAsset.material))
                {
                    fontAsset.material.name = "normal Atlas Material";
                    AssetDatabase.AddObjectToAsset(fontAsset.material, fontAsset);
                }

                foreach (var atlas in fontAsset.atlasTextures ?? Array.Empty<Texture2D>())
                {
                    if (atlas == null || EditorUtility.IsPersistent(atlas)) continue;
                    atlas.name = "normal Atlas";
                    AssetDatabase.AddObjectToAsset(atlas, fontAsset);
                }

                created = true;
            }

            fontAsset.atlasPopulationMode = AtlasPopulationMode.Dynamic;
            fontAsset.isMultiAtlasTexturesEnabled = true;

            // 动态模式下按需生成字形；这里先烘一批常用字，保证首帧就能显示。
            if (fontAsset.TryAddCharacters(WarmupText, out string missingCharacters))
                Debug.Log("[TMPFont] 常用字预热完成，无缺字。");
            else
                Debug.LogWarning($"[TMPFont] 字体缺少以下字符（其余已预热）：{missingCharacters}");

            EditorUtility.SetDirty(fontAsset);
            AssetDatabase.SaveAssets();

            AssignToBagUI(fontAsset);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Selection.activeObject = fontAsset;

            Debug.Log($"[TMPFont] 已{(created ? "创建" : "更新")}动态字体资源：{OutputAssetPath}");
        }

        /// <summary>把字体挂到背包 UI 预制体的全部 TMP 文本上。</summary>
        private static void AssignToBagUI(TMP_FontAsset fontAsset)
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(UIBagPrefabPath) == null)
            {
                Debug.LogWarning($"[TMPFont] 未找到背包预制体：{UIBagPrefabPath}，跳过挂载。");
                return;
            }

            var root = PrefabUtility.LoadPrefabContents(UIBagPrefabPath);
            try
            {
                int changed = 0;
                foreach (var text in root.GetComponentsInChildren<TMP_Text>(true))
                {
                    if (text.font == fontAsset) continue;
                    text.font = fontAsset;
                    EditorUtility.SetDirty(text);
                    changed++;
                }

                if (changed == 0)
                {
                    Debug.Log($"[TMPFont] 背包预制体里的 TMP 文本已经使用 {fontAsset.name}，未改动。");
                    return;
                }

                PrefabUtility.SaveAsPrefabAsset(root, UIBagPrefabPath, out bool saved);
                Debug.Log(saved
                    ? $"[TMPFont] 已把 {changed} 个 TMP 文本改用 {fontAsset.name}：{UIBagPrefabPath}"
                    : $"[TMPFont] 保存背包预制体失败：{UIBagPrefabPath}");
            }
            catch (Exception e)
            {
                Debug.LogError($"[TMPFont] 挂载到背包预制体失败：{e.Message}");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }
    }
}
