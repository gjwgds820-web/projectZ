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
            bool treat = action == ZooBondAction.Snack;
            long last = treat ? lastSnackAt : lastPlayAt;
            return last <= 0 ? 0 : Math.Max(0L, (treat ? 30L : 20L) * 60 - (now - last));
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

        public bool RenameAnimal(ZooAnimal animal, string input)
        {
            string name = ZooAnimal.CleanNickname(input);
            if (name == null || animal == null || !Data.animals.Contains(animal) ||
                name == ZooAnimal.CleanNickname(animal.name) || Data.diamonds < RenameGems) return false;
            var previous = (animal.name, animal.namedByPlayer, animal.affection, Data.diamonds);
            animal.name = name;
            animal.affection += animal.NamingBonus;
            animal.namedByPlayer = true;
            Data.diamonds -= RenameGems;
            if (Save()) return true;
            (animal.name, animal.namedByPlayer, animal.affection, Data.diamonds) = previous;
            return false;
        }

        // These actions are personal to the player. Never reset an in-progress
        // food + pet pair or the keeper's schedule when granting a bonus.
        public bool BondWith(ZooAnimal animal, ZooBondAction action)
        {
            long now = Now;
            if (animal == null || !animal.Exhibited || !Data.animals.Contains(animal) ||
                (action != ZooBondAction.Snack && action != ZooBondAction.Ball) ||
                animal.BondRemaining(action, now) > 0) return false;
            var previous = (animal.affection, animal.lastSnackAt, animal.lastPlayAt, animal.lastMealAt, Data.settledAt);
            Data.Settle(now);
            if (action == ZooBondAction.Snack)
            {
                animal.lastSnackAt = animal.lastMealAt = now;
                animal.affection = Math.Min(100, animal.affection + 2);
            }
            else
            {
                animal.lastPlayAt = now;
                animal.affection = Math.Min(100, animal.affection + 1);
            }
            if (Save()) return true;
            (animal.affection, animal.lastSnackAt, animal.lastPlayAt, animal.lastMealAt, Data.settledAt) = previous;
            return false;
        }
    }
}
