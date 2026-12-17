using System;

namespace ProjectZ.MapEdit
{
    // YDIK 0x0207AE48: SDK timer /64 ticks; fractional milliseconds discarded per call.
    public sealed class NdsHuntingClock
    {
        public const ulong BusClock = 33513982;
        public const uint MillisecondDivisor = 33514, MinuteInterval = 400, MinutesPerYear = 46080;
        public uint Minutes { get; private set; }
        public uint Carry { get; private set; }
        public uint AddedMinutes { get; private set; }
        public ulong PreviousTicks { get; private set; }
        public uint Year { get; private set; }
        public bool Running { get; private set; }
        public bool Paused { get; set; }
        public uint ExtraMinutes { get; set; }
        readonly uint closingHour;

        public NdsHuntingClock(uint minutes = 0, uint carry = 0, ulong previousTicks = 0,
            bool running = true, uint year = 0, uint closingHour = 22)
        {
            Minutes = minutes; Carry = carry; PreviousTicks = previousTicks;
            Running = running; Year = year; this.closingHour = closingHour;
        }

        public void Sample(ulong now)
        {
            if (Paused || !Running) return;
            if (PreviousTicks == 0) { PreviousTicks = now; return; }
            unchecked
            {
                // The original backwards-counter branch omits the extra +1.
                ulong delta = now >= PreviousTicks ? now - PreviousTicks : ulong.MaxValue - PreviousTicks + now;
                uint accumulated = Carry + (uint)((delta << 6) / MillisecondDivisor);
                AddedMinutes = accumulated / MinuteInterval;
                Carry = accumulated - AddedMinutes * MinuteInterval;
                Minutes += AddedMinutes;
                if (Minutes >= MinutesPerYear) { Minutes -= MinutesPerYear; Year = Math.Min(99u, Year + 1); }
                Minutes += ExtraMinutes;
                AddedMinutes += ExtraMinutes;
                ExtraMinutes = 0;
                if ((Minutes / 60) % 24 >= closingHour)
                { Running = false; Carry = 0; AddedMinutes = 0; }
                PreviousTicks = now;
            }
        }
    }
}
