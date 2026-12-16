using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace FarmScene
{
    /// <summary>
    /// 种子盘：按槽位摆放若干可抓取种子；种子被种下后延迟补回，保证不会卡关。
    /// </summary>
    public class FarmSeedDispenser : MonoBehaviour
    {
        [Tooltip("种子模板（场景中保持 inactive）。")]
        public FarmSeedItem seedTemplate;

        [Tooltip("归位槽位，数量决定同时存在的种子数。")]
        public Transform[] slots;

        [Tooltip("种子被消耗后多久补回（秒）。")]
        public float respawnDelay = 1.5f;

        private readonly List<FarmSeedItem> live = new List<FarmSeedItem>();
        private readonly HashSet<Transform> pendingSlots = new HashSet<Transform>();

        private void Start()
        {
            if (seedTemplate == null || slots == null) return;
            for (int i = 0; i < slots.Length; i++) SpawnAt(slots[i]);
        }

        public void OnSeedConsumed(FarmSeedItem seed)
        {
            live.Remove(seed);
            Transform slot = seed != null ? seed.home : null;
            if (slot != null) pendingSlots.Add(slot);
            StartCoroutine(RespawnAfterDelay(slot));
        }

        private IEnumerator RespawnAfterDelay(Transform slot)
        {
            yield return new WaitForSeconds(respawnDelay);
            pendingSlots.Remove(slot);
            if (slot != null) SpawnAt(slot);
        }

        private void SpawnAt(Transform slot)
        {
            if (slot == null || seedTemplate == null) return;
            for (int i = 0; i < live.Count; i++)
                if (live[i] != null && live[i].home == slot) return;

            var seed = Instantiate(seedTemplate, slot.position, slot.rotation, transform);
            seed.BindHome(slot, this);
            seed.gameObject.SetActive(true);
            live.Add(seed);
        }
    }
}
