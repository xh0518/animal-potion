using System;
using System.Collections.Generic;

namespace QuirkySeries.Spawning
{
    /// <summary>
    /// 刷出导演：每轮固定 20 个槽位，随机但带硬性保证。
    ///
    /// 保证（每轮必然成立，可在 <see cref="Validate"/> 中复核）：
    /// 1. 20 个槽位全部有值；
    /// 2. 20 个生态区各至少出现 1 只动物；
    /// 3. 恰好 1 个槽位是「全 9」目标（9:9:9:9:9:9），由 2–3 只不同生境动物叠加达成；
    /// 4. 恰好 1 个槽位是「全 0」目标（0:0:0:0:0:0），为空配方（不投入素材的空瓶）。
    ///
    /// 随机性来自三处：极端槽位的位置、每个槽位的动物、以及普通槽位是「单只」还是「缸体叠加」。
    /// 所有随机都走显式种子，同一个种子必得同一轮。
    /// </summary>
    public sealed class AnimalSpawnDirector
    {
        public const int SlotsPerRound = 20;
        public const string TagAllNine = "ALL_9";
        public const string TagAllZero = "ALL_0";
        public const string TagCoverage = "BIOME_COVERAGE";

        private const int MaxBuildAttempts = 8;

        private readonly List<AnimalProfile> pool = new List<AnimalProfile>();
        private readonly Dictionary<string, List<AnimalProfile>> byBiome =
            new Dictionary<string, List<AnimalProfile>>(StringComparer.Ordinal);
        private readonly List<string> biomes = new List<string>();
        private readonly Random rng;

        private int roundCounter;

        public int Seed { get; }

        /// <summary>普通槽位里变成「缸体叠加（2–3 只）」的百分比。</summary>
        public int ComposeChancePercent { get; set; } = 35;

        /// <summary>单个槽位最多几只动物（普通槽位）。</summary>
        public int MaxAnimalsPerPlan { get; set; } = 3;

        /// <summary>全 9 槽位最多可叠加几只动物。数值整体下调后，需要更多只才能把六维顶满。</summary>
        public int MaxAnimalsPerAllNine { get; set; } = 6;

        /// <summary>最近一次构建若校验失败，这里保留问题列表，便于排查。</summary>
        public List<string> LastValidationProblems { get; private set; } = new List<string>();

        public IReadOnlyList<AnimalProfile> Pool => pool;

        public string[] Biomes => biomes.ToArray();

        public int RoundCounter => roundCounter;

        public AnimalSpawnDirector(IEnumerable<AnimalProfile> animals, int seed = 0)
        {
            Seed = seed;
            rng = new Random(seed);

            if (animals != null)
            {
                foreach (var animal in animals)
                {
                    if (animal == null || !animal.IsValid) continue;
                    pool.Add(animal);
                    if (!byBiome.TryGetValue(animal.biome, out var list))
                    {
                        list = new List<AnimalProfile>();
                        byBiome[animal.biome] = list;
                    }
                    list.Add(animal);
                }
            }

            if (pool.Count == 0)
            {
                throw new InvalidOperationException("[AnimalSpawnDirector] 动物表为空，无法刷出。");
            }

            biomes.AddRange(byBiome.Keys);
            biomes.Sort(StringComparer.Ordinal);
        }

        /// <summary>按内部计数器刷下一轮。</summary>
        public SpawnRound RollNextRound()
        {
            int roundSeed = rng.Next();
            var round = RollRound(roundCounter, roundSeed);
            roundCounter++;
            return round;
        }

        /// <summary>用指定种子刷一轮（同种子必得同一结果）。</summary>
        public SpawnRound RollRound(int roundIndex, int roundSeed)
        {
            SpawnRound last = null;

            for (int attempt = 0; attempt < MaxBuildAttempts; attempt++)
            {
                int attemptSeed = unchecked(roundSeed + attempt * 7919);
                var round = BuildRound(roundIndex, attemptSeed);
                var problems = Validate(round);
                if (problems.Count == 0)
                {
                    LastValidationProblems = problems;
                    return round;
                }
                LastValidationProblems = problems;
                last = round;
            }

            return last;
        }

        private SpawnRound BuildRound(int roundIndex, int seed)
        {
            var r = new Random(seed);
            var slots = new SpawnPlan[SlotsPerRound];

            // ---- 1) 选出两个槽位承载极端值 ----
            int allNineSlot = r.Next(SlotsPerRound);
            int allZeroSlot = NextSlotExcept(allNineSlot, r);

            // ---- 2) 全 9：2–3 只不同生境动物叠加 ----
            var nineAnimals = SolveAllNine(r);
            slots[allNineSlot] = NewPlan(allNineSlot, nineAnimals, r, TagAllNine, true);

            // ---- 3) 全 0：空配方 ----
            slots[allZeroSlot] = new SpawnPlan
            {
                slotIndex = allZeroSlot,
                biome = null,
                kind = SpawnPlanKind.Void,
                target = PotionProfile.Zero(),
                animals = new List<AnimalProfile>(),
                guaranteed = true,
                guaranteeTag = TagAllZero,
                seed = r.Next()
            };

            // ---- 4) 生态区覆盖：18 个普通槽位各自绑定不同生态区 ----
            // 优先覆盖「全 9 组合没用到」的生态区，再从全 9 用到的区里补满 18 个，
            // 这样每个生态区要么有专属槽位，要么已经被全 9 组合覆盖。
            var nineBiomes = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < nineAnimals.Count; i++) nineBiomes.Add(nineAnimals[i].biome);

            var freeSlots = new List<int>(SlotsPerRound);
            for (int i = 0; i < SlotsPerRound; i++)
            {
                if (i != allNineSlot && i != allZeroSlot) freeSlots.Add(i);
            }

            var slotBiomes = new HashSet<string>(StringComparer.Ordinal);

            var notInNine = new List<string>();
            for (int i = 0; i < biomes.Count; i++)
            {
                if (!nineBiomes.Contains(biomes[i])) notInNine.Add(biomes[i]);
            }
            Shuffle(notInNine, r);
            for (int i = 0; i < notInNine.Count && slotBiomes.Count < freeSlots.Count; i++) slotBiomes.Add(notInNine[i]);

            var nineBiomeList = new List<string>(nineBiomes);
            Shuffle(nineBiomeList, r);
            for (int i = 0; i < nineBiomeList.Count && slotBiomes.Count < freeSlots.Count; i++) slotBiomes.Add(nineBiomeList[i]);

            var leftoverBiomes = new List<string>();
            for (int i = 0; i < biomes.Count; i++)
            {
                if (!slotBiomes.Contains(biomes[i])) leftoverBiomes.Add(biomes[i]);
            }
            Shuffle(leftoverBiomes, r);
            for (int i = 0; i < leftoverBiomes.Count && slotBiomes.Count < freeSlots.Count; i++) slotBiomes.Add(leftoverBiomes[i]);

            var assignment = new List<string>(slotBiomes);
            Shuffle(assignment, r);
            while (assignment.Count < freeSlots.Count) assignment.Add(biomes[r.Next(biomes.Count)]);

            for (int i = 0; i < freeSlots.Count; i++)
            {
                slots[freeSlots[i]] = BuildNormalPlan(freeSlots[i], assignment[i], r, true);
            }

            // ---- 5) 兜底修补：极少数情况下仍有生态区没覆盖，挂到还能追加动物的槽位上 ----
            for (int i = 0; i < biomes.Count; i++)
            {
                string biome = biomes[i];
                if (IsCovered(slots, biome)) continue;
                if (!TryAppendAnimal(slots, biome, r, allZeroSlot)) break;
            }

            var round = new SpawnRound
            {
                roundIndex = roundIndex,
                seed = seed,
                plans = new List<SpawnPlan>(slots)
            };
            return round;
        }

        private SpawnPlan BuildNormalPlan(int slot, string biome, Random r, bool forcedCoverage)
        {
            byBiome.TryGetValue(biome, out var candidates);
            if (candidates == null || candidates.Count == 0) candidates = pool;

            var animals = new List<AnimalProfile> { candidates[r.Next(candidates.Count)] };

            int extra = 0;
            if (r.Next(100) < ComposeChancePercent) extra = 1;
            if (extra > 0 && MaxAnimalsPerPlan > 2 && r.Next(100) < 25) extra = 2;

            for (int i = 0; i < extra && animals.Count < MaxAnimalsPerPlan; i++)
            {
                var other = pool[r.Next(pool.Count)];
                if (!animals.Contains(other)) animals.Add(other);
            }

            return NewPlan(slot, animals, r, forcedCoverage ? TagCoverage : null, forcedCoverage);
        }

        private static SpawnPlan NewPlan(int slot, List<AnimalProfile> animals, Random r, string tag, bool guaranteed)
        {
            var targets = new List<PotionProfile>(animals.Count);
            for (int i = 0; i < animals.Count; i++) targets.Add(animals[i].attributes);

            return new SpawnPlan
            {
                slotIndex = slot,
                biome = animals.Count > 0 ? animals[0].biome : null,
                kind = animals.Count > 1 ? SpawnPlanKind.Compose : SpawnPlanKind.Single,
                target = PotionProfile.Sum(targets),
                animals = new List<AnimalProfile>(animals),
                guaranteed = guaranteed,
                guaranteeTag = tag,
                seed = r.Next()
            };
        }

        private bool TryAppendAnimal(SpawnPlan[] slots, string biome, Random r, int allZeroSlot)
        {
            if (!byBiome.TryGetValue(biome, out var candidates) || candidates.Count == 0) return false;

            // 优先挂在普通槽位上，且优先挂在还没有满员的槽位
            for (int i = 0; i < slots.Length; i++)
            {
                if (i == allZeroSlot) continue;
                var plan = slots[i];
                if (plan == null || plan.kind == SpawnPlanKind.Void) continue;
                if (plan.animals.Count >= MaxAnimalsPerPlan) continue;

                var animal = candidates[r.Next(candidates.Count)];
                if (plan.animals.Contains(animal)) continue;

                plan.animals.Add(animal);
                plan.kind = SpawnPlanKind.Compose;
                var targets = new List<PotionProfile>(plan.animals.Count);
                for (int k = 0; k < plan.animals.Count; k++) targets.Add(plan.animals[k].attributes);
                plan.target = PotionProfile.Sum(targets);
                return true;
            }

            return false;
        }

        private static bool IsCovered(SpawnPlan[] slots, string biome)
        {
            for (int i = 0; i < slots.Length; i++)
            {
                var plan = slots[i];
                if (plan == null) continue;
                for (int k = 0; k < plan.animals.Count; k++)
                {
                    if (plan.animals[k] != null && plan.animals[k].biome == biome) return true;
                }
            }
            return false;
        }

        /// <summary>
        /// 求一组（2–4 只）动物，使其逐轴叠加钳制后六维全部达到 9。
        /// 贪心 + 生态区多样性偏好；失败时回退到已验证的三元组（大象 + 鹰 + 虎鲸）。
        /// </summary>
        public List<AnimalProfile> SolveAllNine(Random r)
        {
            var chosen = new List<AnimalProfile>();
            var sum = new float[PotionProfile.AxisCount];
            var usedBiomes = new HashSet<string>(StringComparer.Ordinal);

            for (int step = 0; step < MaxAnimalsPerAllNine; step++)
            {
                // 打乱候选顺序，让评分相同的动物随机胜出
                var candidates = new List<AnimalProfile>(pool);
                Shuffle(candidates, r);

                var scored = new List<KeyValuePair<AnimalProfile, float>>(candidates.Count);

                for (int i = 0; i < candidates.Count; i++)
                {
                    var candidate = candidates[i];
                    if (chosen.Contains(candidate)) continue;

                    float score = 0f;
                    for (int axis = 0; axis < PotionProfile.AxisCount; axis++)
                    {
                        float need = PotionProfile.MaxValue - sum[axis];
                        if (need <= 0.0001f) continue;
                        score += Math.Min(need, candidate.attributes[axis]);
                    }

                    if (score <= 0.0001f) continue;
                    if (!usedBiomes.Contains(candidate.biome)) score += 0.75f;

                    scored.Add(new KeyValuePair<AnimalProfile, float>(candidate, score));
                }

                if (scored.Count == 0) break;

                scored.Sort((x, y) => y.Value.CompareTo(x.Value));

                // 在「接近最优」的前几名里随机取，避免每轮都固定选同一只（例如天鹅）
                float threshold = scored[0].Value * 0.88f;
                int pickCount = 1;
                while (pickCount < scored.Count && pickCount < 4 && scored[pickCount].Value >= threshold) pickCount++;

                var best = scored[r.Next(pickCount)].Key;

                chosen.Add(best);
                usedBiomes.Add(best.biome);
                for (int axis = 0; axis < PotionProfile.AxisCount; axis++)
                {
                    sum[axis] = Math.Min(PotionProfile.MaxValue, sum[axis] + best.attributes[axis]);
                }

                if (ReachesAllNine(chosen)) break;
            }

            if (!ReachesAllNine(chosen) || DistinctBiomes(chosen) < 2)
            {
                var fallback = FallbackAllNine();
                if (fallback != null && ReachesAllNine(fallback)) return fallback;
            }

            return chosen;
        }

        private static bool ReachesAllNine(List<AnimalProfile> animals)
        {
            if (animals == null || animals.Count == 0) return false;
            var targets = new List<PotionProfile>(animals.Count);
            for (int i = 0; i < animals.Count; i++) targets.Add(animals[i].attributes);
            return PotionProfile.Sum(targets).IsAllMax();
        }

        private static int DistinctBiomes(List<AnimalProfile> animals)
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < animals.Count; i++) set.Add(animals[i].biome);
            return set.Count;
        }

        /// <summary>确定性兜底：大象（陆地/力量）+ 鹰（天空/优雅）+ 虎鲸（海洋/力量）。</summary>
        private List<AnimalProfile> FallbackAllNine()
        {
            var ids = new[] { "Elephant", "Eagle", "Orca" };
            var result = new List<AnimalProfile>(ids.Length);
            for (int i = 0; i < ids.Length; i++)
            {
                var found = FindById(ids[i]);
                if (found == null) return null;
                result.Add(found);
            }
            return result;
        }

        private AnimalProfile FindById(string id)
        {
            for (int i = 0; i < pool.Count; i++)
            {
                if (string.Equals(pool[i].id, id, StringComparison.OrdinalIgnoreCase)) return pool[i];
            }
            return null;
        }

        /// <summary>校验一轮是否满足全部硬性保证；返回空表示通过。</summary>
        public List<string> Validate(SpawnRound round)
        {
            var problems = new List<string>();

            if (round == null || round.plans == null)
            {
                problems.Add("round/plans 为空");
                return problems;
            }

            if (round.plans.Count != SlotsPerRound)
            {
                problems.Add("槽位数量=" + round.plans.Count + "，应为 " + SlotsPerRound);
            }

            int taggedNine = 0;
            int taggedZero = 0;
            var covered = new HashSet<string>(StringComparer.Ordinal);

            for (int i = 0; i < round.plans.Count; i++)
            {
                var plan = round.plans[i];
                if (plan == null)
                {
                    problems.Add("槽位 " + i + " 为空");
                    continue;
                }

                if (plan.target == null)
                {
                    problems.Add("槽位 " + i + " 缺少目标属性");
                    continue;
                }

                if (plan.guaranteeTag == TagAllNine)
                {
                    taggedNine++;
                    if (!plan.target.IsAllMax()) problems.Add("全 9 槽目标不是 9:9:9:9:9:9，实际 " + plan.target.Signature());
                }

                if (plan.guaranteeTag == TagAllZero)
                {
                    taggedZero++;
                    if (!plan.target.IsZero()) problems.Add("全 0 槽目标不是 0:0:0:0:0:0");
                    if (plan.animals != null && plan.animals.Count != 0) problems.Add("全 0 槽应为空配方，却带了动物");
                }

                if (plan.kind == SpawnPlanKind.Void)
                {
                    if (plan.animals != null && plan.animals.Count != 0) problems.Add("空配方槽位带了动物");
                    if (!plan.target.IsZero()) problems.Add("空配方槽位目标不是全 0");
                    continue;
                }

                if (plan.animals == null || plan.animals.Count == 0)
                {
                    problems.Add("槽位 " + i + " 没有动物");
                    continue;
                }

                if (plan.animals.Count > (plan.guaranteeTag == TagAllNine ? MaxAnimalsPerAllNine : MaxAnimalsPerPlan))
                {
                    problems.Add("槽位 " + i + " 动物数超过上限");
                }

                var profiles = new List<PotionProfile>(plan.animals.Count);
                for (int k = 0; k < plan.animals.Count; k++)
                {
                    var animal = plan.animals[k];
                    if (animal == null || animal.attributes == null)
                    {
                        problems.Add("槽位 " + i + " 第 " + k + " 只动物数据为空");
                        continue;
                    }
                    profiles.Add(animal.attributes);
                    covered.Add(animal.biome);
                }

                var expected = PotionProfile.Sum(profiles);
                plan.deviation = expected.DistanceTo(plan.target);
                if (plan.deviation > 0.001f)
                {
                    problems.Add("槽位 " + i + " 目标与叠算不一致 dev=" + plan.deviation.ToString("0.000"));
                }
            }

            if (taggedNine != 1) problems.Add("全 9 槽数量=" + taggedNine + "，应为 1");
            if (taggedZero != 1) problems.Add("全 0 槽数量=" + taggedZero + "，应为 1");

            for (int i = 0; i < biomes.Count; i++)
            {
                if (!covered.Contains(biomes[i])) problems.Add("生态区未覆盖：" + biomes[i]);
            }

            return problems;
        }

        // ---------- 工具 ----------

        private static int NextSlotExcept(int except, Random r)
        {
            int slot = r.Next(SlotsPerRound - 1);
            return slot >= except ? slot + 1 : slot;
        }

        private static void Shuffle<T>(IList<T> list, Random r)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = r.Next(i + 1);
                var tmp = list[i];
                list[i] = list[j];
                list[j] = tmp;
            }
        }
    }
}
