using System;

namespace ProjectZ.MapEdit
{
    public enum ZooReaction { Watch, Photo, Cheer }

    // Attraction is a live preference, independent of admission, set bonuses and feed rolls.
    public static class ZooPopularity
    {
        // Up to 40 points come from individual care.
        public static int Score(ZooAnimal animal) => animal != null && animal.Exhibited
            ? Math.Clamp(animal.appeal * 2 + (animal.affection * 2 + 2) / 5, 0, 100) : 0;

        public static int Score(ZooState park, ZooAnimal animal)
        {
            int score = Score(animal);
            if (score == 0 || !park.parkOpened) return score;
            long now = park.settledAt;
            int penalty = animal.Hungry(now) ? 20 : 0;
            if (park.KeeperFor(animal.habitatId)?.Strained(now, park.RestSeconds) == true) penalty += 10;
            return Math.Max(1, (score * (100 - penalty) + 50) / 100);
        }

        // Use the star resident, not the sum: a large herd already earns set rewards.
        public static int Score(ZooState park, string habitatId)
        {
            int best = 0;
            if (!string.IsNullOrEmpty(habitatId))
                foreach (var animal in park.animals)
                    if (animal.habitatId == habitatId) best = Math.Max(best, Score(park, animal));
            return best;
        }

        internal static int VisitWeight(ZooState park, string id, ZooPen pen)
        {
            int weight = Score(park, id);
            if (pen != null && (pen.District & ZooDistrict.Plaza) != 0) weight += weight / 4;
            if (pen != null && (pen.District & ZooDistrict.Garden) != 0) weight += weight / 5;
            return weight;
        }

        public static float WatchSeconds(int score) => 1.9f + .023f * Math.Clamp(score, 0, 100);

        public static ZooReaction Reaction(int score, int roll)
        {
            if (score <= 0 || roll < 0 || roll >= 100) return ZooReaction.Watch;
            int interest = Math.Min(100, score);
            if (roll < 10 + interest / 3) return ZooReaction.Photo;
            if (roll < 22 + interest * 2 / 3) return ZooReaction.Cheer;
            return ZooReaction.Watch;
        }
    }
}
