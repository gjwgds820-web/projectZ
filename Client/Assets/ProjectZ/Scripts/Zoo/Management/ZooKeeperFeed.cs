using System;
using System.Collections.Generic;
using Habitat = ProjectZ.MapAuthoring.HabitatEnvironment;

namespace ProjectZ.MapEdit
{
    // The save order is fixed independently of the values in HabitatEnvironment.
    public sealed class ZooKeeperFeed
    {
        public const int Types = 9;
        public static readonly IReadOnlyList<ZooKeeperFeed> All = Array.AsReadOnly(new[]
        {
            new ZooKeeperFeed(Habitat.Grassland, 1), new ZooKeeperFeed(Habitat.Grassland, 2), new ZooKeeperFeed(Habitat.Grassland, 3),
            new ZooKeeperFeed(Habitat.Forest, 1), new ZooKeeperFeed(Habitat.Forest, 2), new ZooKeeperFeed(Habitat.Forest, 3),
            new ZooKeeperFeed(Habitat.Waterside, 1), new ZooKeeperFeed(Habitat.Waterside, 2), new ZooKeeperFeed(Habitat.Waterside, 3)
        });

        public readonly Habitat Environment;
        public readonly int Grade;
        public readonly string Sku;
        internal int Index => Offset(Environment) + Grade - 1;
        public int Price => 5 + 5 * Grade;
        public int FullnessGain => Gain(Grade);
        public static int Gain(int grade) => grade switch { 1 => 5, 2 => 10, 3 => 20, _ => 0 };

        ZooKeeperFeed(Habitat habitat, int grade)
        {
            Environment = habitat;
            Grade = grade;
            Sku = "Feed" + habitat + grade;
        }

        internal static int Offset(Habitat habitat) => habitat switch
        {
            Habitat.Grassland => 0,
            Habitat.Forest => 3,
            Habitat.Waterside => 6,
            _ => -1
        };

        public static ZooKeeperFeed For(Habitat habitat, int grade)
        {
            int offset = Offset(habitat);
            return offset >= 0 && grade >= 1 && grade <= 3 ? All[offset + grade - 1] : null;
        }

        public string Name(bool ko)
        {
            string region = Environment == Habitat.Grassland ? (ko ? "초원" : "Grassland") :
                Environment == Habitat.Forest ? (ko ? "숲" : "Forest") : (ko ? "수변" : "Wetland");
            string quality = Grade == 1 ? (ko ? "일반" : "Basic") :
                Grade == 2 ? (ko ? "고급" : "Fine") : (ko ? "특급" : "Prime");
            return ko ? $"{region} {quality} 사료" : $"{region} {quality} Feed";
        }
    }

    public sealed partial class ZooAnimal
    {
        public const int SecondsPerPoint = ZooVisits.SecondsPerHour;
        public const int MealSeconds = 100 * SecondsPerPoint;

        // Track remaining seconds, not just whole points. Feeding partway through
        // a game hour preserves the unfinished fraction.
        int FoodSeconds(long now)
        {
            long start = needs.fullnessAt > 0 ? needs.fullnessAt : lastMealAt;
            int amount = needs.fullnessAt > 0 ? needs.foodSeconds : MealSeconds;
            if (start <= 0 || now <= start) return amount;
            return (int)Math.Max(0L, amount - (now - start));
        }

        public int Fullness(long now) => !Exhibited ? 100 : (FoodSeconds(now) + SecondsPerPoint - 1) / SecondsPerPoint;
        public bool Hungry(long now) => Fullness(now) <= 33;
        public bool CanEat(long now) => Exhibited && Fullness(now) < 100;
        public bool HasMeal(long now) => fed;

        internal long MissingPointsAt(int points)
        {
            long start = needs.fullnessAt > 0 ? needs.fullnessAt : lastMealAt;
            int amount = needs.fullnessAt > 0 ? needs.foodSeconds : MealSeconds;
            int remaining = Math.Max(0, amount - (100 - points) * SecondsPerPoint);
            return start <= 0 || start > long.MaxValue - remaining ? long.MaxValue : start + remaining;
        }

        internal void SetFullness(long now, int seconds)
        {
            needs.fullnessAt = now;
            needs.foodSeconds = Math.Clamp(seconds, 0, MealSeconds);
        }

        internal void GiveMeal(long now, int grade, bool fromKeeper = false)
        {
            int after = FoodSeconds(now) + ZooKeeperFeed.Gain(grade) * SecondsPerPoint;
            SetFullness(now, after);
            lastMealAt = now;
            needs.keeperMeal = fromKeeper ? now : 0;
            needs.feedGrade = grade;
        }

        // Called once for pre-v14 saves before translating their time anchors.
        // Normalize at the save boundary, keeping the existing displayed
        // percentage and the partial progress toward its next drop.
        internal void MigrateFoodMeter(long savedAt)
        {
            const int oldSecondsPerPoint = 120;
            if (needs.fullnessAt == 0)
            {
                RestoreNutrition(savedAt);
                return;
            }
            if (needs.fullnessAt < 0 || needs.fullnessAt > savedAt ||
                needs.foodSeconds < 0 || needs.foodSeconds > oldSecondsPerPoint * 100)
                throw new System.IO.InvalidDataException("Invalid legacy food meter");
            long remaining = Math.Max(0, needs.foodSeconds - (savedAt - needs.fullnessAt));
            SetFullness(savedAt, (int)((remaining * SecondsPerPoint + oldSecondsPerPoint - 1) / oldSecondsPerPoint));
        }

        internal void RestoreNutrition(long savedAt)
        {
            if (needs.fullnessAt > 0 || lastMealAt <= 0 || lastMealAt > savedAt) return;
            // Previously each ration refilled the entire gauge for 60/75/90 min.
            // Preserve the percentage at the save boundary, then age at the new rate.
            int duration = needs.keeperMeal == lastMealAt && needs.feedGrade is 2 or 3
                ? 3600 + (needs.feedGrade - 1) * 900 : 3600;
            long remaining = Math.Max(0, duration - (savedAt - lastMealAt));
            SetFullness(savedAt, (int)(remaining * MealSeconds / duration));
        }
    }

    public sealed partial class ZooState
    {
        public int[] feedStock = new int[ZooKeeperFeed.Types];
        public long[] feedAvailableAt = new long[ZooKeeperFeed.Types];

        public int FeedCount(ZooKeeperFeed feed) => feed == null ? 0 : feedStock[feed.Index];

        public int CompatibleFeed(Habitat habitat)
        {
            int first = ZooKeeperFeed.Offset(habitat);
            return first < 0 ? 0 : keeperFeed + feedStock[first] + feedStock[first + 1] + feedStock[first + 2];
        }

        internal bool ValidFeedStock()
        {
            // Saves predating regional feed retain their remaining universal portions.
            if ((feedStock == null || feedStock.Length == 0) &&
                (feedAvailableAt == null || feedAvailableAt.Length == 0))
            {
                feedStock = new int[ZooKeeperFeed.Types];
                feedAvailableAt = new long[ZooKeeperFeed.Types];
            }
            if (feedStock?.Length != ZooKeeperFeed.Types || feedAvailableAt?.Length != ZooKeeperFeed.Types) return false;
            for (int i = 0; i < feedStock.Length; i++)
                if (feedStock[i] < 0 || feedStock[i] > ZooStore.MaxKeeperFeed ||
                    feedAvailableAt[i] < 0 || feedAvailableAt[i] > settledAt) return false;
            return true;
        }

        internal long EarliestFeed(Habitat habitat)
        {
            int first = ZooKeeperFeed.Offset(habitat);
            if (first < 0) return long.MaxValue;
            long earliest = keeperFeed > 0 ? keeperFeedSince : long.MaxValue;
            for (int i = first; i < first + 3; ++i)
                if (feedStock[i] > 0) earliest = Math.Min(earliest, feedAvailableAt[i]);
            return earliest;
        }

        // Wait until a whole portion fits. Stock purchased later in a long
        // simulation cannot be used before its own acquisition timestamp.
        internal long NextKeeperPortion(ZooAnimal animal, Habitat habitat)
        {
            int first = ZooKeeperFeed.Offset(habitat);
            if (first < 0) return long.MaxValue;
            long earliest = keeperFeed > 0
                ? Math.Max(keeperFeedSince, animal.MissingPointsAt(ZooKeeperFeed.Gain(1)))
                : long.MaxValue;
            for (int i = first; i < first + 3; ++i)
            {
                if (feedStock[i] <= 0) continue;
                int gain = ZooKeeperFeed.Gain(i - first + 1);
                earliest = Math.Min(earliest, Math.Max(feedAvailableAt[i], animal.MissingPointsAt(gain)));
            }
            return earliest;
        }

        // Use the highest compatible grade available when this round actually ran.
        public int NextFeedGrade(Habitat habitat, long when)
        {
            int first = ZooKeeperFeed.Offset(habitat);
            if (first < 0) return 0;
            for (int i = first + 2; i >= first; --i)
            {
                if (feedStock[i] <= 0 || feedAvailableAt[i] > when) continue;
                return i - first + 1;
            }
            return keeperFeed > 0 && keeperFeedSince <= when ? 1 : 0;
        }

        internal int TakeFeed(Habitat habitat, long when)
        {
            int grade = NextFeedGrade(habitat, when);
            if (grade == 0) return 0;
            return TakePortion(ZooKeeperFeed.Offset(habitat), grade, when);
        }

        // Give out one portion at a time so the other residents due at this
        // instant get their turn before this animal receives more food.
        internal int TakeKeeperPortion(Habitat habitat, long when, int missing)
        {
            int first = ZooKeeperFeed.Offset(habitat);
            if (first < 0 || missing <= 0) return 0;
            int Stock(int offset) => feedAvailableAt[first + offset] <= when ? feedStock[first + offset] : 0;
            int basic = Stock(0) + (keeperFeedSince <= when ? keeperFeed : 0);
            int fine = Stock(1), prime = Stock(2);
            int total = basic + 2 * fine + 4 * prime;
            if (total == 0) return 0;

            // Rations are 1, 2 and 4 units of five percentage points. Try
            // exact totals in ascending order, using the fewest portions for
            // each total. For example, 15 points needs a fine and a basic,
            // while a single prime is better than a fine plus a prime.
            int target = Math.Min(total, (missing + 4) / 5);
            for (int units = target; units <= target + 3; ++units)
            {
                int large = Math.Min(prime, units / 4);
                int medium = Math.Min(fine, (units - large * 4) / 2);
                if (units - 4 * large - 2 * medium > basic) continue;
                return TakePortion(first, large > 0 ? 3 : medium > 0 ? 2 : 1, when);
            }
            return 0;
        }

        int TakePortion(int first, int grade, long when)
        {
            int i = first + grade - 1;
            if (feedStock[i] > 0 && feedAvailableAt[i] <= when) --feedStock[i];
            else --keeperFeed;
            return grade;
        }
    }

    public sealed partial class ZooStore
    {
        public bool BuyKeeperFeed(ZooKeeperFeed feed, int amount = 1)
        {
            if (feed == null || amount <= 0 || amount > MaxKeeperFeed - Data.FeedCount(feed) || Data.FirstHunt)
                return false;
            int i = feed.Index;
            var before = (Data.feedStock[i], Data.feedAvailableAt[i]);
            return Trade(-feed.Price * amount, () =>
            {
                if (Data.feedStock[i] == 0) Data.feedAvailableAt[i] = Now;
                Data.feedStock[i] += amount;
            }, () => (Data.feedStock[i], Data.feedAvailableAt[i]) = before);
        }
    }
}
