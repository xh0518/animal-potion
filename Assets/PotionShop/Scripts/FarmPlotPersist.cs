using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PotionShop
{
    /// <summary>
    /// 种植场景的存档：记录每块地的状态 / 草药 / 阳光 / 水分 / 成长时间，
    /// 离开场景时保存；回来时按真实经过的时间补上成长时间（同步时间）。
    /// </summary>
    public class FarmPlotPersist : MonoBehaviour
    {
        private const string PrefsKey = "FarmScene.Plots.v2";

        [Serializable]
        private class PlotSave
        {
            public int state;
            public string herbId;
            public float sun;
            public float water;
            public float growTimer;
        }

        [Serializable]
        private class SaveData
        {
            public List<PlotSave> plots = new List<PlotSave>();
            public long savedAtTicks;
        }

        private FarmScene.FarmPlot[] plots;
        private bool loaded;

        public static FarmPlotPersist Ensure()
        {
            var existing = FindObjectOfType<FarmPlotPersist>(true);
            if (existing != null) return existing;
            var go = new GameObject("FarmPlotPersist");
            return go.AddComponent<FarmPlotPersist>();
        }

        private void Start()
        {
            var manager = FindObjectOfType<FarmScene.FarmManager>();
            // 先确保地块已重置成初始状态，再按存档恢复 ——
            // 否则 FarmManager.Start 晚于本脚本执行时，会把刚恢复的植物重新清成空地块。
            if (manager != null) manager.ApplyInitialStates();
            plots = manager != null && manager.plots != null
                ? manager.plots
                : FindObjectsOfType<FarmScene.FarmPlot>();

            Debug.Log("[FarmPlotPersist] Start manager=" + (manager != null) + " plots=" + (plots != null ? plots.Length : -1));
            Load();
            loaded = true;
        }

        private void OnDestroy()
        {
            if (loaded) Save();
        }

        private void OnApplicationQuit()
        {
            if (loaded) Save();
        }

        private void OnApplicationPause(bool paused)
        {
            if (loaded && paused) Save();
        }

        public void Save()
        {
            if (plots == null) return;

            // 场景卸载时 OnDestroy 的保存顺序不确定：地块可能已经被销毁（Unity 空引用）。
            // 这时候如果照常保存，会把整份存档写成「全是空地块」，覆盖掉 LoadScene 里刚存好的数据。
            for (int i = 0; i < plots.Length; i++)
                if (plots[i] == null) return;

            var save = new SaveData { savedAtTicks = DateTime.UtcNow.Ticks };
            for (int i = 0; i < plots.Length; i++)
            {
                var plot = plots[i];
                if (plot == null)
                {
                    save.plots.Add(new PlotSave());
                    continue;
                }

                save.plots.Add(new PlotSave
                {
                    state = (int)plot.State,
                    herbId = plot.HerbId,
                    sun = plot.sun,
                    water = plot.water,
                    growTimer = plot.GrowTimer
                });
            }

            PlayerPrefs.SetString(PrefsKey, JsonUtility.ToJson(save));
            PlayerPrefs.Save();
        }

        public void Load()
        {
            if (plots == null) return;

            string json = PlayerPrefs.GetString(PrefsKey, string.Empty);
            Debug.Log("[FarmPlotPersist] Load jsonLen=" + json.Length);
            if (string.IsNullOrEmpty(json)) return;

            SaveData save = null;
            try { save = JsonUtility.FromJson<SaveData>(json); }
            catch (Exception ex) { Debug.LogWarning("[FarmPlotPersist] 存档解析失败：" + ex.Message); }
            if (save == null || save.plots == null) return;

            double elapsed = 0;
            if (save.savedAtTicks > 0)
            {
                elapsed = (DateTime.UtcNow - new DateTime(save.savedAtTicks, DateTimeKind.Utc)).TotalSeconds;
                if (elapsed < 0) elapsed = 0;
            }

            for (int i = 0; i < plots.Length && i < save.plots.Count; i++)
            {
                var plot = plots[i];
                var data = save.plots[i];
                if (plot == null || data == null) continue;

                bool growing = data.state == (int)FarmScene.PlotState.Growing
                               || data.state == (int)FarmScene.PlotState.Mature;
                if (!growing || string.IsNullOrEmpty(data.herbId))
                {
                    plot.SetState(FarmScene.PlotState.Empty, true);
                    continue;
                }

                plot.SetState(FarmScene.PlotState.Empty, true);
                plot.forcedHerbId = data.herbId;
                if (!plot.Plant()) continue;

                // 离开期间的时间按真实时间补上（同步时间）—— 但只有存档时阳光 / 水分都已满足的地块
                // 才算成长时间：和场景里的规则一致（阳光 / 水分满足时成长时间才推进）。
                // 否则「种下 → 去别的场景转一圈 → 回来补阳光水分」会跳过全部等待时间。
                bool conditionsMet = data.sun >= 0.999f && data.water >= 0.999f;
                float growthElapsed = conditionsMet ? (float)elapsed : 0f;
                plot.RestoreProgress(data.sun, data.water, data.growTimer + growthElapsed);
                Debug.Log("[FarmPlotPersist] restore " + plot.name + " state=" + data.state + " herb=" + data.herbId + " sun=" + data.sun + " water=" + data.water + " timer=" + data.growTimer + " elapsed=" + elapsed.ToString("F1") + " -> " + plot.State);
            }
        }
    }
}
