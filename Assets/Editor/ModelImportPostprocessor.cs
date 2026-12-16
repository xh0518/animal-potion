using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace TransmigrationBureau.EditorTools
{
    /// <summary>
    /// Blender 道具的统一导入管线。
    ///
    /// 规则（与 Tools/Blender/gen_props.py 对齐）：
    ///   * 只作用于 Assets/FarmScene/Models/ 下的模型，其它 FBX（示例包、商店资源）不动
    ///   * 1 世界单位 = 1 米，Scale Factor 1，Convert Units 开，Bake Axis Conversion 关
    ///     （Blender 导出时已把 Y-up 烘焙进顶点，这里再烘一次会躺倒）
    ///   * 法线导入 + 切法线计算，网格优化开，压缩关（VR 压缩变形明显），Read/Write 关（省内存）
    ///   * 不导入相机/灯光/动画，不自动生成碰撞体
    ///   * 从 FBX 提取的材质自动换成 URP/Lit，保留基础色与粗糙度
    /// </summary>
    public class ModelImportPostprocessor : AssetPostprocessor
    {
        public const string ModelsRoot = "Assets/FarmScene/Models/";
        const string UrpLitShader = "Universal Render Pipeline/Lit";

        // ------------------------------------------------------------------ //
        // 导入前：统一网格设置
        // ------------------------------------------------------------------ //
        void OnPreprocessModel()
        {
            if (!IsManagedModel(assetPath)) return;
            var mi = (ModelImporter)assetImporter;
            ApplyModelSettings(mi);
        }

        static bool IsManagedModel(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            if (!path.StartsWith(ModelsRoot, StringComparison.OrdinalIgnoreCase)) return false;
            return path.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase)
                || path.EndsWith(".glb", StringComparison.OrdinalIgnoreCase)
                || path.EndsWith(".gltf", StringComparison.OrdinalIgnoreCase)
                || path.EndsWith(".obj", StringComparison.OrdinalIgnoreCase);
        }

        public static void ApplyModelSettings(ModelImporter mi)
        {
            // 尺度与朝向
            mi.globalScale = 1f;
            mi.useFileUnits = true;         // Convert Units
            mi.useFileScale = true;         // 使用 FBX 内嵌的 1 unit = 1 m
            mi.bakeAxisConversion = false;  // Blender 已烘焙，二次烘焙会翻车

            // 网格数据
            mi.importNormals = ModelImporterNormals.Import;
            mi.importTangents = ModelImporterTangents.CalculateMikk;
            mi.optimizeMeshPolygons = true;
            mi.optimizeMeshVertices = true;
            mi.meshCompression = ModelImporterMeshCompression.Off;
            mi.isReadable = false;          // 不需要 CPU 读取就关掉，省一半内存

            // 不导入用不到的数据
            mi.importCameras = false;
            mi.importLights = false;
            mi.importAnimation = false;
            mi.animationType = ModelImporterAnimationType.None;
            mi.importBlendShapes = false;
            mi.importVisibility = false;

            // 材质：提取成外部资源，方便统一切 URP/Lit
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            mi.materialLocation = ModelImporterMaterialLocation.External;
            mi.materialSearch = ModelImporterMaterialSearch.RecursiveUp;
        }

        // ------------------------------------------------------------------ //
        // 导入后：Standard -> URP/Lit
        // ------------------------------------------------------------------ //
        void OnPostprocessAllAssets(string[] importedAssets, string[] deletedAssets,
                                    string[] movedAssets, string[] movedFromAssetPaths)
        {
            foreach (var path in importedAssets)
            {
                if (!path.StartsWith(ModelsRoot, StringComparison.OrdinalIgnoreCase)) continue;
                if (!path.EndsWith(".mat", StringComparison.OrdinalIgnoreCase)) continue;
                var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null) continue;
                ConvertToUrpLit(mat);
            }
        }

        static void ConvertToUrpLit(Material mat)
        {
            if (mat.shader != null &&
                mat.shader.name != "Standard" &&
                mat.shader.name != "Standard (Specular setup)") return;

            var urp = Shader.Find(UrpLitShader);
            if (urp == null)
            {
                Debug.LogWarning($"[ModelPipe] 找不到 {UrpLitShader}，跳过 {mat.name}");
                return;
            }

            var baseColor = mat.HasProperty("_Color") ? mat.GetColor("_Color") : Color.white;
            var metallic = mat.HasProperty("_Metallic") ? mat.GetFloat("_Metallic") : 0f;
            var smoothness = mat.HasProperty("_Glossiness") ? mat.GetFloat("_Glossiness") : 0.5f;
            var mainTex = mat.HasProperty("_MainTex") ? mat.GetTexture("_MainTex") : null;

            mat.shader = urp;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseColor);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (mainTex != null && mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", mainTex);

            EditorUtility.SetDirty(mat);
            Debug.Log($"[ModelPipe] {mat.name}: Standard -> URP/Lit");
        }

        // ------------------------------------------------------------------ //
        // 菜单：手动规范化 / 体检
        // ------------------------------------------------------------------ //
        [MenuItem("Tools/道具管线/规范化选中的模型导入设置", priority = 100)]
        static void NormalizeSelected()
        {
            var paths = Selection.assetGUIDs
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => p.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase)
                         || p.EndsWith(".glb", StringComparison.OrdinalIgnoreCase))
                .Distinct()
                .ToList();

            if (paths.Count == 0)
            {
                EditorUtility.DisplayDialog("道具管线", "请先在 Project 窗口里选中一个或多个 FBX。", "好");
                return;
            }

            try
            {
                AssetDatabase.StartAssetEditing();
                foreach (var path in paths)
                {
                    var mi = AssetImporter.GetAtPath(path) as ModelImporter;
                    if (mi == null) continue;
                    ApplyModelSettings(mi);
                    mi.SaveAndReimport();
                    Debug.Log($"[ModelPipe] 已规范化 {path}");
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
                AssetDatabase.Refresh();
            }
        }

        [MenuItem("Tools/道具管线/检查选中模型规格", priority = 101)]
        static void AuditSelected()
        {
            var fbxPaths = Selection.assetGUIDs
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => p.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase))
                .Distinct()
                .ToList();

            if (fbxPaths.Count == 0)
            {
                EditorUtility.DisplayDialog("道具管线", "请先在 Project 窗口里选中一个或多个 FBX。", "好");
                return;
            }

            var report = new StringBuilder();
            foreach (var path in fbxPaths)
            {
                var mi = AssetImporter.GetAtPath(path) as ModelImporter;
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (mi == null || asset == null) continue;

                var renderers = asset.GetComponentsInChildren<MeshRenderer>();
                var meshes = asset.GetComponentsInChildren<MeshFilter>()
                    .Select(f => f.sharedMesh).Where(m => m != null).ToList();

                var tris = meshes.Sum(m => m.triangles.Length / 3);
                var hasUv = meshes.All(m => m.uv.Length > 0);
                var hasNormals = meshes.All(m => m.normals.Length > 0);
                var verts = meshes.SelectMany(m => m.vertices).ToList();
                var bounds = new Bounds(Vector3.zero, Vector3.zero);
                if (verts.Count > 0)
                {
                    bounds = new Bounds(verts[0], Vector3.zero);
                    foreach (var v in verts) bounds.Encapsulate(v);
                }

                var size = asset.transform.localScale;
                var warnings = new List<string>();
                if (mi.globalScale != 1f) warnings.Add($"Scale Factor={mi.globalScale}（应为 1）");
                if (mi.bakeAxisConversion) warnings.Add("Bake Axis Conversion 开着（Blender 管线应为关）");
                if (Mathf.Abs(size.x - size.y) > 1e-4f || Mathf.Abs(size.y - size.z) > 1e-4f)
                    warnings.Add("非等比缩放，顶点法线会歪");
                if (!hasUv) warnings.Add("缺 UV");
                if (!hasNormals) warnings.Add("缺法线");
                if (tris > 20000) warnings.Add($"面数 {tris} 偏高（移动 VR 单件建议 <15k）");
                if (renderers.Any(r => r.sharedMaterial == null)) warnings.Add("有子网格没材质");
                if (renderers.Any(r => r.sharedMaterial != null &&
                                       r.sharedMaterial.shader.name == "Standard"))
                    warnings.Add("材质还是 Standard，URP 下会变紫");

                report.AppendLine($"■ {path}");
                report.AppendLine($"   三角面: {tris}   子网格: {meshes.Count}   Bounds: {bounds.size.x:F2} x {bounds.size.y:F2} x {bounds.size.z:F2} m");
                report.AppendLine($"   缩放: {size.x:F3},{size.y:F3},{size.z:F3}   UV:{(hasUv ? "有" : "无")}   法线:{(hasNormals ? "有" : "无")}");
                report.AppendLine(warnings.Count == 0
                    ? "   ✔ 符合规范"
                    : "   ⚠ " + string.Join("\n   ⚠ ", warnings));
                report.AppendLine();
            }

            Debug.Log("[ModelPipe] 模型体检结果：\n" + report);
            EditorUtility.DisplayDialog("道具管线", "检查完成，详情见 Console。", "好");
        }

        // ------------------------------------------------------------------ //
        // 批处理入口（unity/Tuanjie -batchmode -executeMethod 用）
        //   Tuanjie.exe -batchmode -quit -projectPath <项目> ^
        //     -executeMethod TransmigrationBureau.EditorTools.ModelImportPostprocessor.BatchAuditProps
        // ------------------------------------------------------------------ //
        public static void BatchAuditProps()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);

            var guids = AssetDatabase.FindAssets("t:Model", new[] { ModelsRoot.TrimEnd('/') });
            var report = new StringBuilder();
            var failures = 0;

            foreach (var guid in guids)
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase)) continue;

                var mi = AssetImporter.GetAtPath(path) as ModelImporter;
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (mi == null || go == null)
                {
                    report.AppendLine($"[FAIL] {path}: 导入失败");
                    failures++;
                    continue;
                }

                var meshes = go.GetComponentsInChildren<MeshFilter>()
                                .Select(f => f.sharedMesh).Where(m => m != null).ToList();
                var tris = meshes.Sum(m => m.triangles.Length / 3);
                var mats = go.GetComponentsInChildren<MeshRenderer>()
                             .SelectMany(r => r.sharedMaterials).Where(m => m != null)
                             .Select(m => m.shader.name + "/" + m.name).Distinct().ToList();
                var verts = meshes.SelectMany(m => m.vertices).ToList();
                var b = new Bounds(Vector3.zero, Vector3.zero);
                if (verts.Count > 0)
                {
                    b = new Bounds(verts[0], Vector3.zero);
                    foreach (var v in verts) b.Encapsulate(v);
                }

                var stdMat = go.GetComponentsInChildren<MeshRenderer>()
                    .SelectMany(r => r.sharedMaterials)
                    .Any(m => m != null && m.shader != null && m.shader.name == "Standard");
                if (stdMat) failures++;

                report.AppendLine($"[OK] {path}");
                report.AppendLine($"     tris={tris} meshes={meshes.Count} " +
                                  $"size={b.size.x:F3}x{b.size.y:F3}x{b.size.z:F3}m " +
                                  $"scaleFactor={mi.globalScale} bakeAxis={mi.bakeAxisConversion} " +
                                  $"readable={mi.isReadable} compression={mi.meshCompression}");
                report.AppendLine($"     materials={string.Join(", ", mats)}");
            }

            Debug.Log("[ModelPipe][BATCH] 共 " + guids.Length + " 个模型，失败 " + failures + "\n" + report);
            EditorApplication.Exit(failures == 0 ? 0 : 2);
        }
    }
}
