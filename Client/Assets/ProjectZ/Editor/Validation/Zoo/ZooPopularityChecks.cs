using System;
using UnityEditor;
using UnityEngine;

namespace ProjectZ.MapEdit.Editor
{
    public static class ZooPopularityChecks
    {
        static void Require(bool condition, string failure)
        {
            if (!condition) throw new InvalidOperationException("Visitor interest: " + failure);
        }

        [MenuItem("Tools/Project Z/Map/Validate Visitor Interest")]
        public static void Run()
        {
            var park = new ZooState();
            var young = new ZooAnimal { appeal = 10, habitatId = "meadow" };
            var cared = new ZooAnimal { appeal = 10, affection = 100, habitatId = "meadow" };
            var rare = new ZooAnimal { appeal = 20, habitatId = "woods" };
            var epic = new ZooAnimal { appeal = 30, affection = 100 };
            park.animals.AddRange(new[] { young, cared, rare, epic });
            Require(ZooPopularity.Score(young) == 20 && ZooPopularity.Score(cared) == 60 &&
                    ZooPopularity.Score(rare) == 40 && ZooPopularity.Score(epic) == 0,
                "catalogue appeal, individual affection and storage");
            Require(ZooPopularity.Score(park, "meadow") == 60 && ZooPopularity.Score(park, "empty") == 0,
                "herd attraction is not multiplied by count");
            epic.habitatId = "woods";
            Require(ZooPopularity.Score(park, "woods") == 100, "new exhibit resident");
            cared.habitatId = "";
            Require(ZooPopularity.Score(park, "meadow") == 20 && ZooPopularity.Score(cared) == 0,
                "removed animals stop attracting visitors");

            int previousPhotos = 0, previousCheers = 0;
            float previousTime = 0;
            for (int score = 20; score <= 100; score += 20)
            {
                int photos = 0, cheers = 0;
                for (int roll = 0; roll < 100; roll++)
                {
                    var reaction = ZooPopularity.Reaction(score, roll);
                    if (reaction == ZooReaction.Photo) photos++;
                    if (reaction == ZooReaction.Cheer) cheers++;
                }
                float time = ZooPopularity.WatchSeconds(score);
                Require(photos > previousPhotos && cheers > previousCheers && photos + cheers < 100 &&
                        time > previousTime && time < 5, "reaction mix and bounded dwell time at " + score);
                previousPhotos = photos;
                previousCheers = cheers;
                previousTime = time;
            }
            Require(ZooPopularity.Reaction(0, 0) == ZooReaction.Watch &&
                    ZooPopularity.Reaction(100, 100) == ZooReaction.Watch, "invalid reactions");
            Debug.Log("ZL_INTEREST PASS | per-resident popularity, placement, dwell time and 500 reaction rolls");
        }
    }
}
