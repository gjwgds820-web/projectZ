using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectZ.MapEdit
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(HuntingWildlifeArea))]
    public sealed class HuntingWildlifeSpawner : MonoBehaviour
    {
        public TextAsset tableJson;
        public WildlifeCatalog catalog;
        public HuntingWildlifeArea area;
        [Tooltip("Zero creates a new seed every Play. Nonzero is for reproducing a test.")]
        public int fixedSeed;
        public bool logSpawnDetails = true;
        public int SessionSeed { get; private set; }
        public string LastSpawnSummary { get; private set; }
        public readonly List<HuntingWildlifeAgent> Spawned = new List<HuntingWildlifeAgent>();
        Transform runtimeRoot;

        public sealed class SpawnChoice
        {
            public WildlifeTable.Animal animal;
            public WildlifeTable.Group group;
            public Vector3 position;
            public float yaw;
            public int seed;
            public int slot;
            public WildlifeTable.DrawResult draw;
        }
        void Start()
        {
            try { SpawnSession(); }
            catch (Exception e) { Debug.LogError("Wildlife spawn failed: " + e.Message, this); enabled = false; }
        }
        public List<SpawnChoice> BuildPlan(WildlifeTable table, System.Random random)
        {
            if (area == null) area = GetComponent<HuntingWildlifeArea>();
            if (area == null || catalog == null) throw new InvalidOperationException("Missing wildlife area/catalog.");
            catalog.Validate(table);
            var plan = new List<SpawnChoice>();
            var groups = table.Groups.Values.Where(g => g.Enabled && g.Scene == gameObject.scene.name).ToArray();
            if (groups.Length == 0) throw new InvalidOperationException("No enabled spawn groups for " + gameObject.scene.name);
            foreach (var group in groups)
            {
                var pool = table.Pool(group);
                var points = area.GetSpawnPoints(group.Habitat);
                var center = new Vector3(group.CenterX, 0, group.CenterZ);
                points.RemoveAll(p => HuntingWildlifeArea.HorizontalDistanceSquared(p, center) > group.SpawnRadius * group.SpawnRadius);
                for (int i = points.Count - 1; i > 0; i--)
                {
                    int j = random.Next(i + 1);
                    var temp = points[i]; points[i] = points[j]; points[j] = temp;
                }
                for (int n = 0; n < group.Count; n++)
                {
                    var draw = WildlifeTable.Draw(pool, random, group.Duplicates);
                    var animal = draw.Animal;
                    if (animal.Habitat == WildlifeHabitat.Land && animal.Radius + .3f > area.obstacleClearance)
                        throw new InvalidOperationException(animal.Id + ": body radius exceeds area obstacle clearance.");
                    int chosen = -1;
                    for (int i = 0; i < points.Count; i++)
                    {
                        bool separated = true;
                        foreach (var prior in plan)
                        {
                            float gap = Mathf.Max(group.MinSpacing, prior.group.MinSpacing, animal.Radius + prior.animal.Radius + .2f);
                            if (HuntingWildlifeArea.HorizontalDistanceSquared(points[i], prior.position) < gap * gap)
                            { separated = false; break; }
                        }
                        if (separated) { chosen = i; break; }
                    }
                    if (chosen < 0) throw new InvalidOperationException(group.Id + ": not enough safe spawn space; adjust SpawnRadius/MinSpacing.");
                    plan.Add(new SpawnChoice { animal = animal, group = group, position = points[chosen], draw = draw, slot = n + 1,
                        yaw = (float)random.NextDouble() * 360, seed = random.Next(1, int.MaxValue) });
                    points.RemoveAt(chosen);
                }
            }
            return plan;
        }
        
        public static string FormatDrawLog(SpawnChoice choice, int seed)
        {
            var d = choice.draw;
            var culture = System.Globalization.CultureInfo.InvariantCulture;
            return "[Wildlife][Draw] Seed=" + seed + " | " + choice.group.Id + " " +
                choice.slot + "/" + choice.group.Count + " | " + choice.animal.Name +
                " (" + choice.animal.Id + ") | 확률=" + (d.Probability * 100).ToString("F2", culture) +
                "% (" + d.Weight + "/" + d.TotalWeight + ") | 난수=" + d.Roll.ToString("R", culture) +
                " | 당첨구간=[" + d.RangeStart + ", " + d.RangeEnd + ")" +
                " | 중복=" + (choice.group.Duplicates ? "허용" : "금지") +
                " | 위치=" + choice.position.ToString("F2");
        }

        public void SpawnSession()
        {
            if (!Application.isPlaying) throw new InvalidOperationException("Wildlife spawns in Play mode.");
            if (runtimeRoot != null) return; // Exactly one generation per session.
            if (tableJson == null) throw new InvalidOperationException("Wildlife.json is not assigned.");
            var table = WildlifeTable.Parse(tableJson.text);
            if (area == null) area = GetComponent<HuntingWildlifeArea>();
            area.Rebuild();
            SessionSeed = fixedSeed != 0 ? fixedSeed : Guid.NewGuid().GetHashCode();
            var random = new System.Random(SessionSeed);
            var plan = BuildPlan(table, random); // Validate the complete plan before creating any GameObjects.
            if (logSpawnDetails) Debug.Log("[Wildlife][Session] JSON=" + tableJson.name + " | Seed=" + SessionSeed + " | " + (fixedSeed == 0 ? "매 Play 새 난수" : "고정 Seed 재현 모드") + " | 그룹별 가중치 추첨", this);
            runtimeRoot = new GameObject("Spawned_Wildlife").transform;
            runtimeRoot.SetParent(transform, false);
            runtimeRoot.gameObject.SetActive(false);
            var parents = new Dictionary<string, Transform>();
            foreach (var choice in plan)
            {
                if (!parents.TryGetValue(choice.group.Id, out var parent))
                {
                    parent = new GameObject(choice.group.Id).transform;
                    parent.SetParent(runtimeRoot, false);
                    parents.Add(choice.group.Id, parent);
                }
                var data = choice.animal;
                var binding = catalog.Find(data.PrefabKey);
                var go = Instantiate(binding.prefab, parent);
                go.name = data.Id + "_" + (Spawned.Count + 1).ToString("00");
                go.transform.SetPositionAndRotation(choice.position + Vector3.up * data.SurfaceOffset, Quaternion.Euler(0, choice.yaw, 0));
                go.transform.localScale = Vector3.one * data.Scale;
                var agent = go.AddComponent<HuntingWildlifeAgent>();
                agent.animalId = data.Id; agent.area = area; agent.habitat = data.Habitat;
                agent.animator = go.GetComponentInChildren<Animator>();
                agent.animator.runtimeAnimatorController = binding.controller;
                agent.animator.applyRootMotion = false;
                agent.moveSpeed = data.Speed; agent.turnSpeed = data.TurnSpeed; agent.bodyRadius = data.Radius;
                agent.restSeconds = new Vector2(data.RestMin, data.RestMax);
                agent.surfaceOffset = data.SurfaceOffset; agent.randomSeed = choice.seed;
                var target = go.AddComponent<HuntingCaptureTarget>();
                target.captureStage = binding.captureStage;
                target.Configure(data);
                if (logSpawnDetails) Debug.Log($"[Wildlife][Stats] {data.Id} | HP={data.MaxHp} | Strength={data.Strength}"
                    + $" | Resistance={data.CaptureResistance} | RopeResistanceType={data.RopeResistanceType}"
                    + $" | Move={data.Speed} | Flee={data.Speed * data.FleeMultiplier}", go);
                Spawned.Add(agent);
                if (logSpawnDetails) Debug.Log(FormatDrawLog(choice, SessionSeed), agent);
            }
            CurvedWorldController.ApplyTo(runtimeRoot.gameObject);
            runtimeRoot.gameObject.SetActive(true);
            LastSpawnSummary = string.Join(", ", plan.Select(p => p.animal.Name).ToArray());
            if (logSpawnDetails) Debug.Log("[Wildlife][Complete] Land=" + Spawned.Count(a => a.habitat == WildlifeHabitat.Land) + " | Sea=" + Spawned.Count(a => a.habitat == WildlifeHabitat.Sea) + " | " + LastSpawnSummary, this);
        }
    }
}
