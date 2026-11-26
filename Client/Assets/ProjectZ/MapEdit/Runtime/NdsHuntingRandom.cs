using System;

namespace ProjectZ.MapEdit
{
    // YDIK 0x02042668/0x020426D4: 217 indexed cyclic streams, not uniform Random.Next.
    // 0x0210EB84 chooses stream178/179 using stream0, then scales by (limit-1)/102.
    // A seed reproduces this generator. Global game call ordering is a separate concern.
    public sealed class NdsHuntingRandom
    {
        public const int StreamCount = 217;
        static readonly int[] Cycle = {
            67,85,40,33,31,36,56,1,96,70,7,30,83,10,92,16,19,62,73,41,75,82,57,15,90,21,
            101,25,86,22,91,9,12,13,24,14,3,2,26,38,95,71,37,34,97,50,66,74,27,65,28,42,
            29,55,43,72,0,99,32,8,48,77,53,76,68,59,23,6,39,54,11,35,80,99,60,61,0,51,
            87,89,93,5,64,98,45,47,52,44,58,79,78,4,69,94,18,84,49,50,20,63,81,88,17
        };
        readonly int[] cursor = new int[StreamCount], offset = new int[StreamCount];
        public NdsHuntingRandom(int seed)
        {
            // Native callers seed from a positive RTC value. Normalize authored seeds
            // outside that range; native arithmetic itself is unchanged for valid seeds.
            seed = (int)((uint)seed % (int.MaxValue - StreamCount * 102));
            if (seed == 0) seed = 1;
            cursor[0] = seed % 103; offset[0] = seed;
            int nextOffset = seed, nextCursor = cursor[0];
            for (int i = 1; i < StreamCount; i++)
            {
                nextOffset += NextRaw(0);
                nextCursor += NextRaw(0);
                offset[i] = nextOffset; cursor[i] = nextCursor % 103;
            }
        }
        public int NextRaw(int stream)
        {
            if ((uint)stream >= StreamCount) throw new ArgumentOutOfRangeException(nameof(stream));
            if (cursor[stream] >= Cycle.Length) cursor[stream] = 0;
            return (offset[stream] + Cycle[cursor[stream]++]) % 103;
        }
        public int NextScaled(int limit)
            => ScaleRaw(NextRaw(NextRaw(0) % 2 == 0 ? 178 : 179), limit);
        public static int ScaleRaw(int raw, int limit)
        {
            if ((uint)raw > 102) throw new ArgumentOutOfRangeException(nameof(raw));
            if (limit < 1 || limit > 32767) throw new ArgumentOutOfRangeException(nameof(limit));
            return raw * (limit - 1) / 102;
        }
    }
}
