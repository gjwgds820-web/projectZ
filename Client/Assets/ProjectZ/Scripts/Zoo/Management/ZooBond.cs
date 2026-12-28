using System;
using System.Globalization;
using System.Text;

namespace ProjectZ.MapEdit
{
    public enum ZooBondAction { Snack, Ball }

    public sealed partial class ZooAnimal
    {
        public bool namedByPlayer;
        public long lastSnackAt, lastPlayAt;
        public const int LookAtBond = 10, ApproachBond = 30, HappyBond = 60;
        public const int NicknameLength = 12;
        public int NamingBonus => namedByPlayer ? 0 : Math.Min(5, 100 - affection);

        public long BondRemaining(ZooBondAction action, long now)
        {
            // Choose one activity per visit. A choice starts the same cooldown on
            // both buttons, including on parks with separate legacy timestamps.
            long snack = lastSnackAt <= 0 ? 0 : 30L * ZooVisits.SecondsPerMinute - (now - lastSnackAt);
            long ball = lastPlayAt <= 0 ? 0 : 20L * ZooVisits.SecondsPerMinute - (now - lastPlayAt);
            return Math.Max(0L, Math.Max(snack, ball));
        }

        public static string CleanNickname(string input)
        {
            if (string.IsNullOrWhiteSpace(input) || input.Length > 64) return null;
            string name;
            try { name = input.Trim().Normalize(NormalizationForm.FormC); }
            catch (ArgumentException) { return null; }
            if (name.Length > NicknameLength) return null;
            bool visible = false;
            foreach (char ch in name)
            {
                if (ch == '<' || ch == '>' || char.IsControl(ch) || char.IsSurrogate(ch) ||
                    char.GetUnicodeCategory(ch) is UnicodeCategory.Format or UnicodeCategory.ParagraphSeparator
                    or UnicodeCategory.LineSeparator) return null;
                if (char.IsLetterOrDigit(ch)) visible = true;
            }
            return visible ? name : null;
        }
    }

    public sealed partial class ZooStore
    {
        public const int RenameGems = 10;
        public const int BondCost = 500;

        internal bool ChooseFirstAnimal(ZooAnimal animal)
        {
            if (Data.parkOpened || !string.IsNullOrEmpty(Data.firstCareId) || string.IsNullOrEmpty(Data.firstPairHuntId) ||
                animal == null || !animal.pending || animal.huntId != Data.firstPairHuntId || !Data.animals.Contains(animal))
                return false;
            Data.firstCareId = animal.id;
            if (Save()) return true;
            Data.firstCareId = null;
            return false;
        }

        internal bool NameFirstArrival(ZooAnimal animal, string input)
        {
            if (Data.parkOpened || string.IsNullOrEmpty(Data.firstPairHuntId) || animal == null || !animal.pending ||
                animal.namedByPlayer || animal.huntId != Data.firstPairHuntId || animal == Data.OpeningZebra) return false;
            var selected = Data.animals.Find(a => a.id == Data.firstCareId);
            if (selected == null || !selected.pending || selected.huntId != animal.huntId ||
                (selected != animal && !selected.namedByPlayer)) return false;
            return SaveName(animal, input, 0);
        }

        public bool RenameAnimal(ZooAnimal animal, string input) => SaveName(animal, input, RenameGems);

        bool SaveName(ZooAnimal animal, string input, int cost)
        {
            string name = ZooAnimal.CleanNickname(input);
            if (name == null || animal == null || !Data.animals.Contains(animal) ||
                (cost > 0 && name == ZooAnimal.CleanNickname(animal.name)) || Data.diamonds < cost) return false;
            var previous = (animal.name, animal.namedByPlayer, animal.affection, Data.diamonds);
            animal.name = name;
            animal.affection += animal.NamingBonus;
            animal.namedByPlayer = true;
            Data.diamonds -= cost;
            if (Save()) return true;
            (animal.name, animal.namedByPlayer, animal.affection, Data.diamonds) = previous;
            return false;
        }

        // These actions are personal to the player. Never reset an in-progress
        // food + pet pair or the keeper's schedule when granting a bonus.
        public bool BondWith(ZooAnimal animal, ZooBondAction action)
        {
            long now = Now;
            if (Data.AnimalsAsleep || animal == null || !animal.Exhibited || !Data.animals.Contains(animal) ||
                (action != ZooBondAction.Snack && action != ZooBondAction.Ball) ||
                animal.BondRemaining(action, now) > 0) return false;
            var previous = (animal.affection, animal.lastSnackAt, animal.lastPlayAt, animal.lastMealAt, animal.needs);
            return Trade(-BondCost, () =>
            {
                if (action == ZooBondAction.Snack)
                {
                    animal.lastSnackAt = now;
                    animal.GiveMeal(now, 3);
                    animal.affection = Math.Min(100, animal.affection + 2);
                }
                else
                {
                    animal.lastPlayAt = now;
                    animal.affection = Math.Min(100, animal.affection + 1);
                }
            }, () => (animal.affection, animal.lastSnackAt, animal.lastPlayAt, animal.lastMealAt, animal.needs) = previous);
        }
    }
}
