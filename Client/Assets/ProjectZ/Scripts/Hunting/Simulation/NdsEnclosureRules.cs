using System;
using System.Collections.Generic;
namespace ProjectZ.MapEdit
{
    public readonly struct NdsEnclosurePoint
    {
        public readonly int X, Y;
        public NdsEnclosurePoint(int xQ12, int yQ12) { X = xQ12; Y = yQ12; }
        public static NdsEnclosurePoint Pixels(int x, int y) => new NdsEnclosurePoint(x << 12, y << 12);
    }
    public struct NdsEnclosureSlot
    {
        public NdsEnclosurePoint Point;
        public bool Active;
        public NdsEnclosureSlot(NdsEnclosurePoint point) { Point = point; Active = true; }
    }
    // Static translation of YDIK 0x021178FC..0x02117B44. Coordinates are
    // Q20.12, right/down, in the 20-slot memory order (not chronological order).
    public static class NdsEnclosureRules
    {
        public const int SlotCount = 20, MinimumSamples = 6, HitHalfSize = 48;
        public static bool Classify(IReadOnlyList<NdsEnclosureSlot> slots, int sampleCounter, out NdsEnclosurePoint center)
        {
            center = default;
            if (slots == null || sampleCounter < MinimumSamples) return false;
            int minX = int.MaxValue, minY = int.MaxValue, maxX = 0, maxY = 0;
            var extreme = new NdsEnclosurePoint[4];
            int[] index = { -1, -1, -1, -1 };
            for (int i = 0; i < slots.Count && i < SlotCount; i++)
            {
                if (!slots[i].Active) continue;
                var point = slots[i].Point;
                if (point.X < minX) { minX = point.X; extreme[0] = point; index[0] = i; }
                if (point.Y < minY) { minY = point.Y; extreme[1] = point; index[1] = i; }
                if (point.X > maxX) { maxX = point.X; extreme[2] = point; index[2] = i; }
                if (point.Y > maxY) { maxY = point.Y; extreme[3] = point; index[3] = i; }
            }
            bool ordered = false;
            for (int i = 0; i < 4; i++)
            {
                int a = index[i], b = index[(i + 1) & 3], c = index[(i + 2) & 3], d = index[(i + 3) & 3];
                if ((a < b && b < c && c < d) || (a > b && b > c && c > d)) { ordered = true; break; }
            }
            if (!ordered) return false;
            int first = Distance(extreme[0], extreme[1]);
            int second = Distance(extreme[2], extreme[3]);
            if (first <= 25 * 4096 || (Math.Abs(first - second) >= 15 * 4096 && Math.Abs(first - second * 2) >= 15 * 4096)) return false;
            // Original FX_Div/2 rounding and deliberately asymmetric center.
            center = new NdsEnclosurePoint(extreme[0].X + ((first + 1) >> 1), extreme[1].Y + ((second + 1) >> 1));
            return true;
        }
        internal static int Distance(NdsEnclosurePoint a, NdsEnclosurePoint b)
        {
            long x = (long)a.X - b.X, y = (long)a.Y - b.Y;
            return (int)((IntegerSqrt((ulong)(x * x + y * y) * 4) + 1) >> 1);
        }
        internal static ulong IntegerSqrt(ulong value)
        {
            ulong root = (ulong)Math.Sqrt(value);
            while (root > 0 && root > value / root) root--;
            while (root < uint.MaxValue && root + 1 <= value / (root + 1)) root++;
            return root;
        }
        internal static NdsEnclosurePoint NormalizedStep10(NdsEnclosurePoint from, NdsEnclosurePoint to)
        {
            long x = (long)to.X - from.X, y = (long)to.Y - from.Y;
            ulong square = (ulong)(x * x + y * y);
            if (square == 0) return default;
            // VEC_Normalize 0x02002A74: exact integer divide/sqrt/multiply-high.
            long factor = (long)(((1UL << 56) / square) * IntegerSqrt(square * 4));
            return new NdsEnclosurePoint((int)(((factor * x >> 32) + 4096) >> 13) * 10,
                (int)(((factor * y >> 32) + 4096) >> 13) * 10);
        }
        public static bool Overlaps(int x, int y, int left, int top, int right, int bottom)
            => right >= x - HitHalfSize && left <= x + HitHalfSize && bottom >= y - HitHalfSize && top <= y + HitHalfSize;
    }
    // 0x02117500 sampling. Counter and active slots are intentionally separate:
    // overwriting a slot increments the native counter without decrementing it.
    public sealed class NdsEnclosureStroke
    {
        public const int SampleLifetimeTicks = 20;
        readonly int[] age = new int[NdsEnclosureRules.SlotCount];
        readonly NdsEnclosureSlot[] slots = new NdsEnclosureSlot[NdsEnclosureRules.SlotCount];
        int cursor, idleTicks;
        bool started;
        NdsEnclosurePoint last;
        public int SampleCounter { get; private set; }
        public int NextSlot => cursor;
        public IReadOnlyList<NdsEnclosureSlot> Slots => slots;
        // Drawing-state entry/exit clears samples, but the native write cursor
        // (+0x1118) is initialized only when the tool is created (0x02117B50).
        public void Clear() { Array.Clear(slots, 0, slots.Length); Array.Clear(age, 0, age.Length); idleTicks = SampleCounter = 0; started = false; last = default; }
        public void Expire(int index)
        {
            if ((uint)index >= slots.Length || !slots[index].Active) return;
            slots[index].Active = false;
            SampleCounter--;
        }
        // Rope NANR sequences 0/1: ten frames of two ticks, non-looping.
        // Native update samples first, then advances and expires its particles.
        public void AdvanceFrame(int x, int y)
        {
            Sample(x, y);
            for (int i = 0; i < slots.Length; i++)
                if (slots[i].Active && ++age[i] >= SampleLifetimeTicks) Expire(i);
        }
        public void Sample(int x, int y)
        {
            var point = NdsEnclosurePoint.Pixels(x, y);
            if (!started) { started = true; last = point; idleTicks = 60; }
            int distance = NdsEnclosureRules.Distance(last, point);
            if (distance <= 5 * 4096 && ++idleTicks <= 60) return;
            idleTicks = 0;
            if (distance > 20 * 4096)
            {
                var step = NdsEnclosureRules.NormalizedStep10(last, point);
                do
                {
                    last = new NdsEnclosurePoint(last.X + step.X, last.Y + step.Y);
                    Add(last);
                    distance -= 20 * 4096;
                } while (distance > 20 * 4096);
                last = NdsEnclosurePoint.Pixels(last.X >> 12, last.Y >> 12);
            }
            else { last = point; Add(point); }
        }
        void Add(NdsEnclosurePoint point)
        {
            slots[cursor] = new NdsEnclosureSlot(point);
            age[cursor] = 0;
            cursor = (cursor + 1) % NdsEnclosureRules.SlotCount;
            SampleCounter++;
        }
    }
}