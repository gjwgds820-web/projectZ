using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace ProjectZ.MapEdit
{
    // Load only the eligible species during preparation. The departure seed
    // determines both the population and the placements when the hunt starts.
    [Serializable]
    internal sealed class FirstHuntRoster
    {
        public int minPopulation, maxPopulation;
        public int[] speciesIds;
        HuntingSpeciesTable.Profile[] profiles;

        internal static FirstHuntRoster Load()
        {
            var asset = Resources.Load<TextAsset>("Tables/FirstHunt");
            var roster = asset ? JsonUtility.FromJson<FirstHuntRoster>(asset.text) : null;
            if (roster?.speciesIds == null || roster.speciesIds.Length < 2 ||
                roster.minPopulation < 4 || roster.maxPopulation < roster.minPopulation || roster.maxPopulation > 12)
                throw new InvalidDataException("Invalid first hunt population. Two beginner pairs must fit.");
            var species = HuntingSpeciesTable.Load();
            var seen = new HashSet<string>();
            roster.profiles = new HuntingSpeciesTable.Profile[roster.speciesIds.Length];
            for (int i = 0; i < roster.speciesIds.Length; ++i)
            {
                var profile = species.Get(roster.speciesIds[i]);
                if (!seen.Add(profile.VisualPrefabKey) || profile.Stage != 1 ||
                    profile.Reactions[0] != 1 || profile.Reactions[1] != 1 ||
                    HuntingShop.GroundFor(ZooSpecies.EnvironmentFor(profile.VisualPrefabKey)) != 0 ||
                    (profile.VisualPrefabKey != "Rabbit" && profile.VisualPrefabKey != "Gazelle" && profile.VisualPrefabKey != "Zebra"))
                    throw new InvalidDataException("Invalid beginner meadow animal: " + profile.SpeciesId);
                roster.profiles[i] = profile;
            }
            return roster;
        }

        internal IEnumerable<HuntingSpeciesTable.Profile> Draw(System.Random random)
        {
            int count = random.Next(minPopulation, maxPopulation + 1);
            int first = random.Next(profiles.Length);
            int second = (first + random.Next(1, profiles.Length)) % profiles.Length;
            // A matching pair near the entrance can share the first habitat.
            // Keep another pair elsewhere so the player has a real choice.
            for (int i = 0; i < count; ++i)
                yield return profiles[i < 2 ? first : i < 4 ? second : random.Next(profiles.Length)];
        }
    }
}
