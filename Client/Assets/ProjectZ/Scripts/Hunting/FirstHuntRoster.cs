using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace ProjectZ.MapEdit
{
    // The lesson order is independent of seasonal tickets and of the order in
    // older FirstHunt tables, which also listed Gazelle as an eligible species.
    [Serializable]
    internal sealed class FirstHuntRoster
    {
        internal const int PairSize = 2;
        internal const int Rabbit = 8, Zebra = 13;
        internal const int PracticeSeed = 813;
        public int[] speciesIds;
        internal IReadOnlyList<HuntingSpeciesTable.Profile> Profiles { get; private set; }

        internal static FirstHuntRoster Load()
        {
            var asset = Resources.Load<TextAsset>("Tables/FirstHunt");
            var roster = asset ? JsonUtility.FromJson<FirstHuntRoster>(asset.text) : null;
            if (roster?.speciesIds == null)
                throw new InvalidDataException("Missing first hunt species.");
            var species = HuntingSpeciesTable.Load();
            HuntingSpeciesTable.Profile Require(int id, string model)
            {
                var profile = species.Get(id);
                if (Array.IndexOf(roster.speciesIds, id) < 0 || profile.VisualPrefabKey != model ||
                    profile.Stage != 1 ||
                    profile.Reactions[0] != 1 || profile.Reactions[1] != 1 ||
                    HuntingShop.GroundFor(ZooSpecies.EnvironmentFor(profile.VisualPrefabKey)) != 0)
                    throw new InvalidDataException("Invalid beginner meadow animal: " + profile.SpeciesId);
                return profile;
            }
            roster.Profiles = new[] { Require(Rabbit, "Rabbit"), Require(Zebra, "Zebra") };
            return roster;
        }
    }
}
