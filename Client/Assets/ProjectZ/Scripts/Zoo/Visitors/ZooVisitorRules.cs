using System;
using System.IO;
using UnityEngine;

namespace ProjectZ.MapEdit
{
    [Serializable]
    public sealed class ZooVisitorRules
    {
        public int[] sailingSecondsByLevel;
        public float firstPartyInterval, lastPartyInterval;
        public int vipShipChance, vipMultiplier;

        static ZooVisitorRules cached;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => cached = null;

        public static ZooVisitorRules Current
        {
            get
            {
                if (cached != null) return cached;
                var file = Resources.Load<TextAsset>("Tables/ZooVisitors");
                var table = file ? JsonUtility.FromJson<ZooVisitorRules>(file.text) : null;
                // The largest manifest has ten parties. Even at level 1 the last
                // group must clear the ramp before the 30 second stop ends.
                if (table?.sailingSecondsByLevel == null || table.sailingSecondsByLevel.Length == 0 ||
                    !(table.lastPartyInterval > 0 && table.firstPartyInterval >= table.lastPartyInterval &&
                      table.firstPartyInterval <= 3) || table.vipShipChance < 0 || table.vipShipChance > 100 ||
                    table.vipMultiplier < 2)
                    throw new InvalidDataException("Invalid visitor schedule");
                int previous = int.MaxValue;
                foreach (int seconds in table.sailingSecondsByLevel)
                {
                    if (seconds <= 0 || seconds > previous) throw new InvalidDataException("Invalid sailing time");
                    previous = seconds;
                }
                return cached = table;
            }
        }

        public int SailingSeconds(int zooLevel) =>
            sailingSecondsByLevel[Mathf.Clamp(zooLevel, 1, sailingSecondsByLevel.Length) - 1];

        public float PartyInterval(int zooLevel) => Mathf.Lerp(firstPartyInterval, lastPartyInterval,
            Mathf.InverseLerp(1, sailingSecondsByLevel.Length, zooLevel));

        // Every fourth seat belongs to an adult travelling alone. Seat zero
        // belongs to a family, so it also serves as the no-event value in old saves.
        public int VipSeat(int ship, int roll)
        {
            if (roll < 0 || roll >= vipShipChance) return 0;
            return 3 + 4 * (roll % (ZooVisits.Capacity(ship) / 4));
        }
    }
}
