using System.Collections;
using System.IO;
using System.Text;
using FarmScene;
using PotionLab;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PotionShop
{
    /// <summary>
    /// 种植联动自测（Play 模式，FarmScene）：
    ///  1. 20 株草药目录完整（六维 + 4 状态模型 + 品质对应的成长时间）；
    ///  2. 播一颗种子 → 会话种子 -1，地块显示该草药的嫩芽模型；
    ///  3. 没有种子时播种被拒绝，地块退回空置；
    ///  4. 阳光 / 水分满足后仍需等待成长时间；成熟后换成成熟模型；
    ///  5. 收割 → 植物 +1（种一颗种子，收一株植物）。
    /// 由菜单「PotionShop/运行种植联动自测」通过 PlayerPrefs 开关拉起。
    /// </summary>
    public class FarmSeedTest : MonoBehaviour
    {
        public const string RunFlagPrefsKey = "PotionShop.FarmTest.Run.v1";
        public const string ResultFileName = "farm_seedtest_result.json";

        private readonly System.Collections.Generic.List<string> steps = new System.Collections.Generic.List<string>();
        private readonly System.Collections.Generic.List<string> errors = new System.Collections.Generic.List<string>();
        private string sessionSnapshot;
        private bool finished;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (PlayerPrefs.GetInt(RunFlagPrefsKey, 0) != 1) return;
            if (SceneManager.GetActiveScene().name != ShopSceneFlow.FarmSceneName) return;
            PlayerPrefs.DeleteKey(RunFlagPrefsKey);
            PlayerPrefs.Save();
            if (FindObjectOfType<FarmSeedTest>() != null) return;
            var go = new GameObject("FarmSeedTest");
            go.AddComponent<FarmSeedTest>();
        }

        private void Start()
        {
            sessionSnapshot = PlayerPrefs.GetString(ShopSession.PrefsKey, string.Empty);
            StartCoroutine(Run());
        }

        private IEnumerator Run()
        {
            yield return new WaitForSeconds(1.0f); // 等 FarmManager.Start 把地块状态铺好

            // ── 0. 草药目录完整性 ──
            var catalog = HerbCatalog.Load();
            int withModels = 0;
            bool growOk = true;
            if (catalog != null && catalog.entries != null)
            {
                foreach (var entry in catalog.entries)
                {
                    if (entry == null) continue;
                    if (entry.models != null && entry.models.sprout != null && entry.models.mature != null
                        && entry.models.grind != null && entry.models.ball != null) withModels++;
                    float expected = entry.tierRank == 0 ? 12f : entry.tierRank == 1 ? 24f : entry.tierRank == 2 ? 40f : 60f;
                    if (Mathf.Abs(entry.growSeconds - expected) > 0.01f) growOk = false;
                }
            }
            Step("20 株草药目录完整", catalog != null && catalog.entries.Count == 20 && withModels == 20,
                $"entries={(catalog != null ? catalog.entries.Count : -1)} withAllModels={withModels}");
            Step("成熟时间按品质配置", growOk, "普通 12s / 优秀 24s / 精英 40s / 传说 60s");

            var manager = FarmManager.Instance;
            var bridge = FarmSeedBridge.Ensure();
            Step("种植园就绪", manager != null && manager.plots != null && manager.plots.Length > 0 && bridge != null,
                $"manager={manager != null} bridge={bridge != null}");

            var emptyPlots = new System.Collections.Generic.List<FarmPlot>();
            if (manager != null && manager.plots != null)
                foreach (var p in manager.plots)
                    if (p != null && p.CanPlant) emptyPlots.Add(p);

            Step("初始有空地块", emptyPlots.Count >= 1, $"empty={emptyPlots.Count} seeds={ShopSession.Seeds}");
            if (emptyPlots.Count == 0)
            {
                Finish(false);
                yield break;
            }

            // ── 1. 播种：扣种子 + 嫩芽模型 ──
            int seedsBefore = ShopSession.Seeds;
            var plot = emptyPlots[0];
            plot.debugGrowSecondsOverride = 1.0f; // 自测加速：正常按品质 12–60 秒
            plot.Plant();
            yield return new WaitForSeconds(0.5f);

            var herb = plot.Herb;
            bool sproutShown = herb != null && plot.transform.Find("HerbSprout_" + herb.id) != null;
            Step("播种扣除 1 颗种子", ShopSession.Seeds == seedsBefore - 1,
                $"seeds {seedsBefore}->{ShopSession.Seeds} state={plot.State}");
            Step("种下后显示对应草药的嫩芽模型", sproutShown,
                $"herb={plot.HerbName} tier={plot.HerbTier} model={(herb != null ? herb.id : "null")}");
            Step("草药六维已接入", plot.HerbGround != null && !plot.HerbGround.IsZero(),
                "研磨后六维=" + HerbCatalog.Describe(plot.HerbGround));

            // ── 2. 没有种子时不能播种 ──
            if (emptyPlots.Count >= 2)
            {
                int restore = ShopSession.Seeds;
                ShopSession.AddSeeds(-restore);
                var plot2 = emptyPlots[1];
                plot2.Plant();
                yield return new WaitForSeconds(0.5f);
                Step("没有种子时播种被拒绝", plot2.State == PlotState.Empty && ShopSession.Seeds == 0,
                    $"state={plot2.State} seeds={ShopSession.Seeds}");
                ShopSession.AddSeeds(restore);
            }
            else
            {
                Step("没有种子时播种被拒绝", false, "没有第二块空地块");
            }

            // ── 3. 成熟需求：阳光/水分满足后还要等时间 ──
            plot.AddSun(1f);
            plot.AddWater(1f);
            yield return null;
            Step("阳光水分满后仍需等待成长时间", plot.State == PlotState.Growing,
                $"state={plot.State} time={plot.TimeProgress:0.00} grow={plot.GrowSeconds:0.0}s");

            float wait = 0f;
            while (plot.State != PlotState.Mature && wait < 5f)
            {
                wait += Time.deltaTime;
                yield return null;
            }
            Step("作物成熟", plot.IsMature, $"state={plot.State} time={plot.TimeProgress:0.00}");
            bool matureShown = herb != null && plot.transform.Find("HerbMature_" + herb.id) != null;
            Step("成熟后换成成熟模型", matureShown, "model=" + (herb != null ? herb.id : "null"));

            // ── 4. 收割：植物 +1 ──
            int plantsBefore = ShopSession.Herbs;
            string harvestedName = plot.HerbName;
            manager.Harvest(plot);
            yield return new WaitForSeconds(0.5f);
            Step("收割返还 1 株植物", ShopSession.Herbs == plantsBefore + 1 && plot.State == PlotState.Empty,
                $"plants {plantsBefore}->{ShopSession.Herbs} herb={harvestedName} state={plot.State}");


            Finish(errors.Count == 0);
        }

        private void Step(string name, bool ok, string detail)
        {
            steps.Add((ok ? "[PASS] " : "[FAIL] ") + name + " · " + detail);
            if (!ok) errors.Add(name + " · " + detail);
            Debug.Log("[FarmSeedTest] " + (ok ? "PASS " : "FAIL ") + name + " · " + detail);
        }

        private void Finish(bool ok)
        {
            if (finished) return;
            finished = true;

            var sb = new StringBuilder();
            sb.AppendLine("{");
            sb.AppendLine("  \"ok\": " + (ok ? "true" : "false") + ",");
            sb.AppendLine("  \"scene\": \"" + SceneManager.GetActiveScene().name + "\",");
            sb.AppendLine("  \"pass\": " + (steps.Count - errors.Count) + ",");
            sb.AppendLine("  \"fail\": " + errors.Count + ",");
            sb.AppendLine("  \"steps\": [");
            for (int i = 0; i < steps.Count; i++)
            {
                sb.AppendLine("    \"" + steps[i].Replace("\\", "/").Replace("\"", "'") + "\"" + (i == steps.Count - 1 ? "" : ","));
            }
            sb.AppendLine("  ],");
            sb.AppendLine("  \"errors\": [");
            for (int i = 0; i < errors.Count; i++)
            {
                sb.AppendLine("    \"" + errors[i].Replace("\\", "/").Replace("\"", "'") + "\"" + (i == errors.Count - 1 ? "" : ","));
            }
            sb.AppendLine("  ]");
            sb.AppendLine("}");

            var path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Temp", ResultFileName));
            try
            {
                File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
                Debug.Log("[FarmSeedTest] 结果写入 " + path);
            }
            catch (System.Exception ex)
            {
                Debug.LogError("[FarmSeedTest] 写入结果失败：" + ex.Message);
            }

            if (!string.IsNullOrEmpty(sessionSnapshot))
            {
                PlayerPrefs.SetString(ShopSession.PrefsKey, sessionSnapshot);
                PlayerPrefs.Save();
            }

#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#endif
        }
    }
}
