using System;
using System.IO;
using UnityEngine;

namespace ProjectZ.MapEdit
{
    [Serializable]
    public sealed class ZooVisitorRules
    {
        public int[] sailingSecondsByShip;
        public int[] shoulderPassengers, eveningPassengers;
        public float firstPartyInterval, lastPartyInterval;
        public int lastPartyLevel;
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
                if (table?.sailingSecondsByShip?.Length != 3 || table.lastPartyLevel < 2 ||
                    !(table.lastPartyInterval > 0 && table.firstPartyInterval >= table.lastPartyInterval &&
                      table.firstPartyInterval <= 3) || table.vipShipChance < 0 || table.vipShipChance > 100 ||
                    table.vipMultiplier < 2)
                    throw new InvalidDataException("Invalid visitor schedule");
                if (table.shoulderPassengers?.Length != 3 || table.eveningPassengers?.Length != 3)
                    throw new InvalidDataException("Missing time-of-day passenger counts");
                for (int i = 0; i < 3; i++)
                {
                    int normal = table.shoulderPassengers[i], late = table.eveningPassengers[i];
                    if (late < 2 || late > normal || normal > ZooVisits.Capacity(i+1) ||
                        normal % 4 == 1 || late % 4 == 1)
                        throw new InvalidDataException("Invalid passenger count or split family");
                }
                int previous = int.MaxValue;
                foreach (int seconds in table.sailingSecondsByShip)
                {
                    if (seconds <= 0 || seconds > previous) throw new InvalidDataException("Invalid sailing time");
                    previous = seconds;
                }
                return cached = table;
            }
        }

        public int SailingSeconds(int ship) => sailingSecondsByShip[ship - 1];

        public float PartyInterval(int zooLevel) => Mathf.Lerp(firstPartyInterval, lastPartyInterval,
            Mathf.InverseLerp(1, lastPartyLevel, zooLevel));

        public int Passengers(int ship, int minuteOfDay)
        {
            if (!ZooVisits.IsOpen(minuteOfDay) || ship < 1 || ship > 3) return 0;
            if (minuteOfDay >= 18 * 60) return eveningPassengers[ship - 1];
            if (minuteOfDay >= 11 * 60 && minuteOfDay < 16 * 60) return ZooVisits.Capacity(ship);
            return shoulderPassengers[ship - 1];
        }

        // Every fourth seat belongs to an adult travelling alone. Seat zero
        // belongs to a family, so it also serves as the no-event value in old saves.
        public int VipSeat(int ship, int roll) => VipSeatForPassengers(ZooVisits.Capacity(ship), roll);

        public int VipSeatForPassengers(int passengers, int roll)
        {
            if (passengers < 4 || roll < 0 || roll >= vipShipChance) return 0;
            return 3 + 4 * (roll % (passengers / 4));
        }
    }
}
