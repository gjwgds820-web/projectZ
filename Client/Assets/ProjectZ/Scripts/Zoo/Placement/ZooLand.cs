using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using ProjectZ.MapAuthoring;
using UnityEngine;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooState
    {
        // An unplaced plot is a receipt only. Legacy parks may have open habitats
        // without installation edits, which remain at their saved positions.
        public List<string> landOrders = new();
        // Through v8 even unopened plots reserved their authored tiles. Only
        // this prefix of the edit log uses the original routing constraints.
        public int legacyLayoutCount;

        public bool IsLandPurchased(HabitatRegion region) =>
            IsOpen(region) || landOrders.Contains(region.habitatId);

        internal void SetLandOpen(HabitatRegion region, bool value)
        {
            // Only the original plots use the v8 flags. Each copy owns its
            // permanent installation edit, including when placed before the original.
            if (ZooStore.LandNumber(region.habitatId) > 1) return;
            switch (region.environment)
            {
                case HabitatEnvironment.Grassland: meadowOpen = value; break;
                case HabitatEnvironment.Forest: forestOpen = value; break;
                case HabitatEnvironment.Waterside: shoreOpen = value; break;
            }
        }

        internal bool ValidLand(Dictionary<string, HabitatRegion> habitats)
        {
            if (landOrders == null || FirstHunt && landOrders.Count > 1 ||
                legacyLayoutCount < 0 || legacyLayoutCount > edits.Count || customPark && legacyLayoutCount != 0) return false;
            if (FirstHunt)
            {
                if (forestOpen || shoreOpen || edits.Count != (meadowOpen ? 1 : 0)) return false;
                if (meadowOpen && (landOrders.Count > 0 || !edits[0].install ||
                    string.IsNullOrEmpty(edits[0].objectId) ||
                    !habitats.TryGetValue(edits[0].objectId, out var meadow) ||
                    meadow.environment != HabitatEnvironment.Grassland || ZooStore.LandNumber(meadow.habitatId) != 1))
                    return false;
            }
            var owned = new HashSet<string>();
            foreach (string id in landOrders)
                if (string.IsNullOrEmpty(id) || !habitats.TryGetValue(id, out var h) || IsOpen(h) || !owned.Add(id) ||
                    FirstHunt && (h.environment != HabitatEnvironment.Grassland || ZooStore.LandNumber(id) != 1)) return false;
            foreach (var step in edits)
            {
                if (!step.install || string.IsNullOrEmpty(step.objectId) || !habitats.TryGetValue(step.objectId, out var h)) continue;
                if (step.erase || step.roadCount != 0 || step.turns < 0 || step.turns >= 6 || !IsOpen(h) || !owned.Add(step.objectId)) return false;
            }
            return animals.All(a => !a.Exhibited || IsOpen(habitats[a.habitatId]));
        }

        internal IEnumerable<string> LandCopies()
        {
            foreach (string id in landOrders)
                if (ZooStore.LandNumber(id) > 1) yield return id;
            foreach (var step in edits)
                if (step.install && ZooStore.LandNumber(step.objectId) > 1) yield return step.objectId;
        }
    }

    public sealed partial class ZooStore
    {
        [Serializable] sealed class LandRow
        {
            public string environment = "";
            public int price = 0, initial = 0;
            [NonSerialized] public int limit;
        }
        [Serializable] sealed class LandSheet { public LandRow[] entries = null; }
        static Dictionary<HabitatEnvironment, LandRow> landRules;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ClearLandRules() => landRules = null;

        static Dictionary<HabitatEnvironment, LandRow> ReadLandRules()
        {
            var table = Resources.Load<TextAsset>("Tables/ZooLand");
            var rows = table ? JsonUtility.FromJson<LandSheet>(table.text)?.entries : null;
            if (rows == null || rows.Length != 3) throw new InvalidDataException("Missing zoo land rules");
            var result = new Dictionary<HabitatEnvironment, LandRow>();
            foreach (var row in rows)
            {
                if (row == null || row.price <= 0 || row.initial < 1 ||
                    !Enum.TryParse(row.environment, out HabitatEnvironment type) ||
                    type is not (HabitatEnvironment.Grassland or HabitatEnvironment.Forest or HabitatEnvironment.Waterside) ||
                    !result.TryAdd(type, row)) throw new InvalidDataException("Invalid zoo land rule");
            }
            // Several encounters can share one species. Match the collection and
            // the same-species enclosure rule, independent of rarity or season.
            foreach (string species in HuntingSpeciesTable.Load().Profiles.Values.Select(p => p.VisualPrefabKey).Distinct())
                ++result[ZooSpecies.EnvironmentFor(species)].limit;
            return result;
        }

        static LandRow LandRule(HabitatEnvironment type) =>
            (landRules ??= ReadLandRules()).TryGetValue(type, out var rule) ? rule : null;

        public static int LandPrice(HabitatEnvironment type) => LandRule(type)?.price ?? 0;
        public static int LandLimit(HabitatEnvironment type) => LandRule(type)?.limit ?? 0;
        public static int LandAtExpansion(HabitatEnvironment type, int opened)
        {
            var row = LandRule(type);
            if (row == null) return 0;
            return Math.Min(row.limit, row.initial + Math.Clamp(opened, 0, ZooExpansion.Count));
        }
        public int LandAvailable(HabitatEnvironment type) => LandAtExpansion(type, Data.expansions.Count);
        public int NextLandExpansion(HabitatEnvironment type)
        {
            int owned = LandOwned(type);
            for (int n = Data.expansions.Count + 1; n <= ZooExpansion.Count; n++)
                if (LandAtExpansion(type, n) > owned) return n;
            return 0;
        }
        public static int LandSlots(HabitatEnvironment type) => Math.Max(1, LandLimit(type));
        public int LandOwned(HabitatEnvironment type) =>
            habitats.Values.Count(h => h.environment == type && Data.IsLandPurchased(h));
        public bool CanBuyLand(HabitatEnvironment type) =>
            (!Data.FirstHunt || Data.NeedsFirstPurchase && type == HabitatEnvironment.Grassland) &&
            Data.hunting.HasHabitat(type) && LandOwned(type) < LandAvailable(type);

        public static string LandId(string originalId, int number) =>
            number <= 1 ? originalId : originalId + "#" + number.ToString(CultureInfo.InvariantCulture);

        public static int LandNumber(string id)
        {
            if (string.IsNullOrEmpty(id)) return 1;
            int marker = id.LastIndexOf('#');
            return marker > 0 && marker + 1 < id.Length && id[marker + 1] != '0' &&
                int.TryParse(id.AsSpan(marker + 1), NumberStyles.None, CultureInfo.InvariantCulture, out int n) && n > 1 ? n : 1;
        }

        // The catalog controls new purchases only. If its limit is reduced,
        // recreate every saved copy, even when the surviving numbers have gaps.
        public static IEnumerable<int> LandNumbers(string originalId, HabitatEnvironment type, ZooState state = null)
        {
            int limit = LandSlots(type);
            for (int i = 1; i < limit; ++i) yield return i + 1;
            if (state == null) yield break;
            string prefix = originalId + "#";
            foreach (string id in state.LandCopies())
            {
                int number = LandNumber(id);
                if (number > limit && id.StartsWith(prefix, StringComparison.Ordinal)) yield return number;
            }
        }

        void RestoreLandSlots(ZooState state)
        {
            if (state.landOrders == null) throw new InvalidDataException("Missing land receipts");
            if (!state.LandCopies().Any(id => !habitats.ContainsKey(id))) return;
            var map = habitats.Values.FirstOrDefault()?.Map;
            if (!map) throw new InvalidDataException("Missing habitat templates");
            ZooPlacement.PrepareLand(map, state);
            foreach (var h in map.GetHabitats()) habitats.TryAdd(h.habitatId, h);
        }

        internal bool PurchaseLand(HabitatRegion region)
        {
            if (!region || !habitats.TryGetValue(region.habitatId, out var registered) ||
                registered.environment != region.environment || Data.IsLandPurchased(region) || !CanBuyLand(region.environment)) return false;
            if (Data.FirstHunt && LandNumber(region.habitatId) != 1) return false;
            int price = LandPrice(region.environment);
            if (price <= 0 || Data.Gold < price) return false;
            long previousTime = Data.settledAt;
            Data.Settle(Now);
            Data.goldUnits -= price * 36000L;
            Data.landOrders.Add(region.habitatId);
            if (Save()) return true;
            Data.settledAt = previousTime;
            Data.landOrders.RemoveAt(Data.landOrders.Count - 1);
            Data.goldUnits += price * 36000L;
            return false;
        }

        internal bool InstallLand(HabitatRegion region, ZooEdit edit)
        {
            if (Data.HasWork || !HabitatRoom) return false;
            int index = Data.landOrders.IndexOf(region.habitatId);
            if (index < 0 || Data.FirstHunt && (!Data.NeedsLand ||
                region.environment != HabitatEnvironment.Grassland || LandNumber(region.habitatId) != 1) || !edit.install || edit.erase || edit.roadCount != 0 || edit.turns < 0 || edit.turns >= 6 ||
                edit.objectId != region.habitatId || Data.IsOpen(region)) return false;
            Data.landOrders.RemoveAt(index);
            Data.work = Order(ZooWorkKind.Habitat, region.habitatId);
            Data.SetLandOpen(region, true);
            Data.edits.Add(edit);
            if (Save()) return true;
            Data.edits.RemoveAt(Data.edits.Count - 1);
            Data.work = default;
            Data.SetLandOpen(region, false);
            Data.landOrders.Insert(index, region.habitatId);
            return false;
        }
    }
}
