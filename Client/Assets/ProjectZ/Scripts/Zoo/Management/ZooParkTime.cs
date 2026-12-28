using System;
using System.IO;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooStore
    {
        // One park tick is the same unit used by ZooVisits.playSeconds. Only a
        // cold return uses a wall-clock delta. The absolute epoch lets existing
        // timestamps and zero (no timer) keep their meaning.
        readonly Func<long> simulationClock, readTime;
        long parkOrigin;
        long Offset => Math.Clamp(Data?.testClockOffset ?? 0L, 0L, 315360000L);
        long WallNow => readTime() + Offset;

        public long Now
        {
            get
            {
                if (Data == null) return WallNow;
                // An explicitly supplied simulation clock drives deterministic
                // store-only simulations that have no live ZooVisitors object.
                if (simulationClock != null) return Math.Max(Data.settledAt, simulationClock() + Offset);
                if (AwayPending)
                {
                    long elapsed = Math.Max(0L, WallNow - Data.savedWallTime);
                    return Math.Max(Data.settledAt, awayFrom + elapsed);
                }
                return Math.Max(Data.settledAt, parkOrigin + (long)Data.visits.playSeconds);
            }
        }

        void AlignParkTime()
        {
            long stamp = AwayPending ? awayFrom : Data.settledAt;
            parkOrigin = stamp - (long)Data.visits.playSeconds;
        }

        // v13 and earlier used UTC durations for some timers. Convert elapsed
        // fractions at the last save, then apply the absence at the new rate.
        static void MigrateParkTime(ZooState s)
        {
            if (s.settledAt <= 0 || s.animals == null || s.care == null) return;
            if (s.version < 3) s.visits ??= new ZooVisits();
            if (s.visits == null) return;
            s.savedWallTime = s.onlineThrough;
            s.MigrateStaffClock();
            long saved = s.settledAt;
            long Converted(long stamp)
            {
                if (stamp <= 0) return stamp;
                // Round future deadlines up to the next whole tick.
                long difference = stamp - saved;
                long scale = 60 / ZooVisits.SecondsPerMinute;
                return saved + difference / scale + (difference % scale > 0 ? 1 : 0);
            }
            foreach (var animal in s.animals)
            {
                if (animal == null) throw new InvalidDataException("Missing animal");
                animal.MigrateFoodMeter(saved);
                animal.hatchedAt = Converted(animal.hatchedAt);
                animal.careUntil = Converted(animal.careUntil);
                animal.autoCareFrom = Converted(animal.autoCareFrom);
                animal.lastSnackAt = Converted(animal.lastSnackAt);
                animal.lastPlayAt = Converted(animal.lastPlayAt);
                animal.shelterSince = Converted(animal.shelterSince);
                animal.shelterBilledAt = Converted(animal.shelterBilledAt);
            }
            foreach (var care in s.care)
                if (care != null) care.until = Converted(care.until);

            void ResizeJob(ref long start, ref long finish, int newDuration)
            {
                if (newDuration <= 0 || start <= 0 || start > saved || finish <= start ||
                    finish - start > 86400) return;
                long oldDuration = finish - start;
                long elapsed = Math.Min(saved - start, oldDuration);
                start = Math.Max(1, saved - elapsed * newDuration / oldDuration);
                finish = start + newDuration;
            }
            if (s.work.Active)
                ResizeJob(ref s.work.start, ref s.work.finish, ZooWork.Duration(s.work.kind));
            if (s.HasRenovation)
            {
                var target = s.care.Find(c => c != null && c.habitatId == s.renovationHabitat);
                ResizeJob(ref s.renovationStarted, ref s.renovationUntil, target?.RenovationSeconds ?? 0);
            }
        }
    }
}
