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
        internal const int PairSize = 2;
        public int[] speciesIds;
        HuntingSpeciesTable.Profile[] profiles;

        internal static FirstHuntRoster Load()
        {
            var asset = Resources.Load<TextAsset>("Tables/FirstHunt");
            var roster = asset ? JsonUtility.FromJson<FirstHuntRoster>(asset.text) : null;
            if (roster?.speciesIds == null || roster.speciesIds.Length == 0)
                throw new InvalidDataException("The first hunt needs a beginner meadow species.");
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
            // Both animals can live in the single starter habitat. Each still
            // gets its own stats at spawn and its own grade when collected.
            var species = profiles[random.Next(profiles.Length)];
            for (int i = 0; i < PairSize; ++i) yield return species;
        }
    }
}
