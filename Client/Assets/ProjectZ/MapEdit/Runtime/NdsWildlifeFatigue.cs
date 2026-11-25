using System;

namespace ProjectZ.MapEdit
{
    public enum NdsFatigueActivity { Idle, Walk, Flee, Paused }

    // YDIK species +0x22; actor +0x51C maximum, data +0x0C counter,
    // actor +0x10C reduced-alert flag. These are independent of world time.
    // The 3D agent maps idle/walk/flee to the corresponding native callbacks.
    public sealed class NdsWildlifeFatigue
    {
        static readonly int[] MaximumByStage = { 360, 2520, 3960, 6120, 7920, 7920, 7920 };
        double tickCarry;
        public int Maximum { get; }
        public int Value { get; private set; }
        public int RestTicksRemaining { get; private set; }
        public bool IsResting => RestTicksRemaining > 0;
        public bool IsDrowsy { get; private set; }

        public NdsWildlifeFatigue(int nativeStage)
        {
            if (nativeStage < 0 || nativeStage >= MaximumByStage.Length)
                throw new ArgumentOutOfRangeException(nameof(nativeStage));
            Maximum = MaximumByStage[nativeStage];
        }

        public static int RestDurationTicks(int roll)
        {
            if (roll < 0 || roll >= 20) throw new ArgumentOutOfRangeException(nameof(roll));
            return 60 * (10 + roll);
        }

        // Sleep ammunition changes the counter, not a fixed-duration sleep timer.
        public void ApplySleepAmmunition() => Value = 8 * (Maximum / 10);

        public void InterruptRest(bool clearDrowsiness = true)
        {
            if (IsResting) Value = Math.Min(Value, 7 * (Maximum / 10));
            RestTicksRemaining = 0;
            if (clearDrowsiness) IsDrowsy = false;
        }

        public void Advance(double seconds, NdsFatigueActivity activity, bool full, Func<int> restRoll)
        {
            if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds <= 0 || activity == NdsFatigueActivity.Paused)
                return;
            if (restRoll == null) throw new ArgumentNullException(nameof(restRoll));
            tickCarry += seconds * 60;
            int ticks = (int)Math.Floor(tickCarry + 1e-7);
            tickCarry -= ticks;
            for (int i = 0; i < ticks; i++) Step(activity, full, restRoll);
        }

        public void Step(NdsFatigueActivity activity, bool full, Func<int> restRoll)
        {
            if (activity == NdsFatigueActivity.Paused) return;
            Value = Math.Max(0, Math.Min(Maximum, Value));
            if (IsResting)
            {
                if (--RestTicksRemaining == 0) { Value = 0; IsDrowsy = false; }
                return;
            }
            if (activity == NdsFatigueActivity.Flee)
            {
                if (Value > 0) Value--;
                return;
            }
            // State 1/2 adds another tick when the animal is completely full.
            if (full) Value++;
            if (Value >= 8 * (Maximum / 10)) IsDrowsy = true;
            if (Value <= Maximum / 2) IsDrowsy = false;
            if (Value >= Maximum)
            {
                if (restRoll == null) throw new ArgumentNullException(nameof(restRoll));
                RestTicksRemaining = RestDurationTicks(restRoll());
                Value = Maximum;
                return;
            }
            Value++; // Idle/walk callbacks 0x02113140 / 0x021134B0.
        }
    }
}