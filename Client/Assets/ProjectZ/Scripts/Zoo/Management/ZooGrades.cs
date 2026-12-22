using System;
using System.IO;
using UnityEngine;

namespace ProjectZ.MapEdit
{
    // Missing on legacy saves. Never assign a new roll while loading an old animal.
    public enum ZooRarity { Legacy, Common, Uncommon, Rare, Epic, Legendary }

    public static class ZooGrades
    {
        public static bool Valid(ZooRarity value) => value >= ZooRarity.Common && value <= ZooRarity.Legendary;

        [Serializable] sealed class Table { public Grade[] grades = null; }
        [Serializable] sealed class Grade
        {
            public string name = null, tint = null;
            public int chance = 0, sizePercent = 0, capturePercent = 0, adoptionPercent = 0, feedPoints = 0;
            [NonSerialized] public Color color;
        }

        static Grade[] cached;
        static Grade[] Load()
        {
            var text = Resources.Load<TextAsset>("Tables/ZooGrades");
            var rows = text ? JsonUtility.FromJson<Table>(text.text)?.grades : null;
            if (rows == null || rows.Length != (int)ZooRarity.Legendary)
                throw new InvalidDataException("Missing animal grades");
            int total = 0;
            for (int i = 0; i < rows.Length; i++)
            {
                var row = rows[i];
                if (row == null || row.name != ((ZooRarity)(i + 1)).ToString() ||
                    row.chance < 1 || row.chance > 100 || row.sizePercent < 100 || row.sizePercent > 125 ||
                    row.capturePercent < 100 || row.capturePercent > 300 ||
                    row.adoptionPercent < 100 || row.adoptionPercent > 10000 ||
                    row.feedPoints < 0 || row.feedPoints > 100 || !ColorUtility.TryParseHtmlString(row.tint, out row.color))
                    throw new InvalidDataException($"Invalid animal grade at index {i}");
                total += row.chance;
                if (i == 0) continue;
                var previous = rows[i - 1];
                if (row.sizePercent <= previous.sizePercent || row.capturePercent <= previous.capturePercent ||
                    row.adoptionPercent <= previous.adoptionPercent || row.feedPoints <= previous.feedPoints)
                    throw new InvalidDataException($"Animal grade benefits must increase at {row.name}");
            }
            if (total != 100) throw new InvalidDataException("Animal grade odds must add up to 100");
            return rows;
        }

        static Grade Get(ZooRarity grade)
        {
            if (grade == ZooRarity.Legacy) grade = ZooRarity.Common;
            if (!Valid(grade)) throw new ArgumentOutOfRangeException(nameof(grade));
            return (cached ??= Load())[(int)grade - 1];
        }

        public static ZooRarity At(int roll)
        {
            if ((uint)roll >= 100) throw new ArgumentOutOfRangeException(nameof(roll));
            var rows = cached ??= Load();
            for (int i = 0; i < rows.Length; i++)
                if ((roll -= rows[i].chance) < 0) return (ZooRarity)(i + 1);
            throw new InvalidDataException("Invalid animal grade odds");
        }

        public static float SizeMultiplier(ZooRarity grade) => Get(grade).sizePercent / 100f;
        public static float CaptureMultiplier(ZooRarity grade) => Get(grade).capturePercent / 100f;
        public static Color ColorFor(ZooRarity grade) => Get(grade).color;
        public static int FeedPoints(ZooRarity grade) => Get(grade).feedPoints;
        public static int AdoptionPrice(int baseGold, ZooRarity grade) =>
            checked((int)(((long)baseGold * Get(grade).adoptionPercent + 50) / 100));

        public static string Label(ZooRarity value, bool ko) => value switch
        {
            ZooRarity.Legendary => ko ? "레전더리" : "Legendary",
            ZooRarity.Epic => ko ? "에픽" : "Epic",
            ZooRarity.Rare => ko ? "희귀" : "Rare",
            ZooRarity.Uncommon => ko ? "고급" : "Uncommon",
            ZooRarity.Common => ko ? "일반" : "Common",
            _ => "—"
        };
    }
}
