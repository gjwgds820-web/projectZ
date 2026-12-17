using System;
using System.Collections.Generic;

namespace ProjectZ.MapEdit
{
    // Regular hunt entry path 0x0211DD18..0x0211DFF4. Tutorial/released-pet branches are separate.
    public static class NdsNativePopulation
    {
        public sealed class Choice<T>
        {
            public T Value;
            public int SpeciesId, Ticket, RawRoll, BaseSlot, Attempt;
            public bool IsAdditional;
            public uint DuplicateRoll;
        }
        public static List<Choice<T>> Build<T>(NdsEncounterRow row, NdsHuntingRandom random,
            Func<int, T> createIndividual, Func<int, byte> pressure)
        {
            if (row == null || random == null || createIndividual == null) throw new ArgumentNullException();
            var pool = row.BuildPool(pressure);
            if (pool.TicketCount < 1) throw new InvalidOperationException("Native encounter pool has no tickets.");
            var result = new List<Choice<T>>(row.BasePopulation * 2 - 1);
            // Native literal at 0x0212B84C has -1 followed by 23 zeros. Extra slots are not filled.
            var usedTickets = new int[row.BasePopulation * 2]; usedTickets[0] = -1;
            int limit = row.BasePopulation, attempt = 0, baseSlot = 0;
            while (result.Count < limit)
            {
                int raw = random.NextRaw(180), ticket = raw % pool.TicketCount, species = pool.SpeciesAtTicket(ticket);
                bool used = false;
                for (int i = 0; i < result.Count && attempt < 100; i++) if (usedTickets[i] == ticket) { used = true; break; }
                attempt++;
                if (used) continue;
                bool accepted = species != NdsEncounterRules.DuplicateExcludedSpecies || random.NextRaw(178) % 10 == 7;
                if (accepted)
                {
                    usedTickets[result.Count] = ticket;
                    result.Add(new Choice<T> { Value = createIndividual(species), SpeciesId = species, Ticket = ticket,
                        RawRoll = raw, BaseSlot = ++baseSlot, Attempt = attempt });
                }
                uint duplicate = (uint)random.NextRaw(178);
                var extra = NdsEncounterRules.ApplyDuplicateBranch(duplicate, result.Count, limit, species);
                if (!extra.CreatesDuplicate) continue;
                result.Add(new Choice<T> { Value = createIndividual(species), SpeciesId = species, Ticket = ticket,
                    RawRoll = raw, BaseSlot = baseSlot, Attempt = attempt, IsAdditional = true, DuplicateRoll = duplicate });
                limit = extra.PopulationLimit;
            }
            return result;
        }
    }
}
