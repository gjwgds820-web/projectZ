using System;

namespace ProjectZ.MapEdit
{
    // YDIK common update 0x02110988..0x02110A9C. Pending meat and active
    // poison are independent: another pending application does not suspend poison.
    public sealed class NdsWildlifePoison
    {
        const double TicksPerSecond = 60d;
        double tickCarry;
        public int DelayTicks { get; private set; }
        public int ActiveTicks { get; private set; }
        public int DurationTicks { get; private set; }
        public bool IsActive { get; private set; }
        // Unprocessed time, in seconds. Hidden actors do not call Advance.
        public double TickCarry => tickCarry;

        public NdsWildlifePoison() { }

        // State-loading constructor also permits deterministic integration fixtures.
        // Native inactive records can retain counters until activation or Clear.
        public NdsWildlifePoison(int delayTicks, int activeTicks, int durationTicks,
            bool isActive, double tickCarry = 0)
        {
            if (delayTicks < 0) throw new ArgumentOutOfRangeException(nameof(delayTicks));
            if (activeTicks < 0 || activeTicks == int.MaxValue) throw new ArgumentOutOfRangeException(nameof(activeTicks));
            if (durationTicks < 0 || durationTicks == int.MaxValue) throw new ArgumentOutOfRangeException(nameof(durationTicks));
            if (double.IsNaN(tickCarry) || double.IsInfinity(tickCarry) || tickCarry < 0 || tickCarry >= 1d / TicksPerSecond)
                throw new ArgumentOutOfRangeException(nameof(tickCarry));
            DelayTicks = delayTicks; ActiveTicks = activeTicks; DurationTicks = durationTicks;
            IsActive = isActive; this.tickCarry = tickCarry;
        }

        public bool Schedule()
        {
            if (DelayTicks > 0) return false;
            DelayTicks = 240;
            return true;
        }

        // Returns native damage events; the caller applies 3*floor(maxHP/100) per event.
        // durationRoll is the scaled native result in [0,49], drawn only at activation.
        public int Advance(double seconds, Func<int> durationRoll)
        {
            if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds <= 0) return 0;
            if (durationRoll == null) throw new ArgumentNullException(nameof(durationRoll));
            double total = (tickCarry + seconds) * TicksPerSecond;
            if (total >= int.MaxValue) throw new ArgumentOutOfRangeException(nameof(seconds));
            int ticks = (int)Math.Floor(total + 1e-7);
            tickCarry = Math.Max(0d, (total - ticks) / TicksPerSecond);
            int damageEvents = 0;
            for (int tick = 0; tick < ticks; tick++)
            {
                if (DelayTicks == 0 && !IsActive) break;
                if (DelayTicks > 0 && --DelayTicks == 0)
                {
                    int roll = durationRoll();
                    if ((uint)roll >= 50) throw new ArgumentOutOfRangeException(nameof(durationRoll));
                    ActiveTicks = 0;
                    DurationTicks = 60 * (10 + roll);
                    IsActive = true;
                }
                if (!IsActive) continue;
                ActiveTicks++;
                if (ActiveTicks > DurationTicks)
                {
                    ActiveTicks = DurationTicks = 0;
                    IsActive = false;
                    continue; // Expiration frames do not deal damage.
                }
                if (ActiveTicks % 180 == 0) damageEvents++;
            }
            return damageEvents;
        }

        public void Clear()
        {
            DelayTicks = ActiveTicks = DurationTicks = 0;
            IsActive = false;
            tickCarry = 0;
        }
    }
}
