using System;
using System.Collections.Generic;
using System.IO;
using ProjectZ.MapEdit;
static class HuntingArchiveStandaloneValidation
{
    static int checks;
    static void Check(bool condition, string message)
    { if (!condition) throw new Exception(message); checks++; }

    static void CheckBlocked<T>(string path, string primary, string backup) where T : Exception
    {
        File.WriteAllText(path, primary);
        if (backup != null) File.WriteAllText(path + ".backup", backup);
        var archive = new HuntingCaptureArchive(path);
        bool readBlocked = false, writeBlocked = false;
        try { archive.Read(); }
        catch (T) { readBlocked = true; }
        try { archive.Append("retry", "HuntingGround", HuntingEndReason.Returned,
            Array.Empty<HuntingRopeCapture.CaptureRecord>(), 200); }
        catch (T) { writeBlocked = true; }
        Check(readBlocked && writeBlocked, "Read and append must both reject " + Path.GetFileName(path));
        Check(File.ReadAllText(path) == primary && !File.Exists(path + ".tmp"), "Rejected save leaves original intact");
        Check(backup == null ? !File.Exists(path + ".backup") : File.ReadAllText(path + ".backup") == backup,
            "Rejected save leaves backup intact");
    }

    static int Main()
    {
        string directory = Path.Combine(Path.GetTempPath(), "ProjectZ_ArchiveValidation_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string path = Path.Combine(directory, "captures.json");
            var archive = new HuntingCaptureArchive(path);
            var records = new List<HuntingRopeCapture.CaptureRecord> {
                new HuntingRopeCapture.CaptureRecord { animalId = "animal_fox", name = "Fox", habitat = WildlifeHabitat.Land, capacityCost = 12 }
            };
            Check(archive.Read().hunts.Count == 0 && !File.Exists(path), "Empty read creates no persistent file");
            Check(archive.Append("A", "HuntingGround", HuntingEndReason.Returned, records), "First catch saved");
            Check(archive.Read().hunts.Count == 1 && archive.Read().hunts[0].animals[0].animalId == "animal_fox", "Catch restored");
            string original = File.ReadAllText(path);
            Check(!archive.Append("A", "HuntingGround", HuntingEndReason.Returned, records) && File.ReadAllText(path) == original, "Repeated result cannot duplicate or rewrite a hunt");
            records[0].name = "Changed after save";
            Check(archive.Read().hunts[0].animals[0].name == "Fox", "Saved records are independent of mutable gameplay list");
            Check(archive.Append("B", "HuntingGround", HuntingEndReason.Deadline, records) && archive.Read().hunts.Count == 2, "Next hunt appended");
            Check(File.Exists(path + ".backup"), "Atomic replacement preserves last complete archive");
            original = File.ReadAllText(path);
            bool rejected = false;
            try { archive.Append("Bad", "HuntingGround", HuntingEndReason.Returned, new[] { new HuntingRopeCapture.CaptureRecord { animalId = "", capacityCost = -1 } }); }
            catch (InvalidDataException) { rejected = true; }
            Check(rejected && File.ReadAllText(path) == original, "Invalid catches do not damage primary archive");
            File.WriteAllText(path, "{broken");
            Check(archive.Read().hunts.Count == 1 && archive.Read().hunts[0].id == "A", "Corrupt primary falls back to valid backup");
            Check(archive.Append("C", "HuntingGround", HuntingEndReason.Returned, records) && archive.Read().hunts.Count == 2, "Save succeeds after backup recovery");
            File.WriteAllText(path, "{broken again");
            Check(archive.Read().hunts.Count == 1 && archive.Read().hunts[0].id == "A", "Recovery keeps last-good backup intact across repeated corruption");
            File.Delete(path);
            Check(archive.Read().hunts.Count == 1, "Missing primary uses backup");
            Check(archive.Append("D", "HuntingGround", HuntingEndReason.Returned, records) && archive.Read().hunts.Count == 2, "Missing primary can be restored and appended");
            Check(!File.Exists(path + ".tmp"), "Successful save leaves no temporary artifact");
            const string older = "{\"version\":1,\"hunts\":[],\"totalGameMinutes\":100}";
            const string newer = "{\"version\":2,\"hunts\":[{\"id\":\"new-format\",\"animals\":[]}],\"totalGameMinutes\":900}";
            CheckBlocked<InvalidDataException>(Path.Combine(directory, "no-backup.json"), "{broken", null);
            CheckBlocked<InvalidDataException>(Path.Combine(directory, "both-broken.json"), "{broken", "{also broken");
            CheckBlocked<NotSupportedException>(Path.Combine(directory, "newer.json"), newer, null);
            CheckBlocked<NotSupportedException>(Path.Combine(directory, "downgrade.json"), newer, older);
            CheckBlocked<NotSupportedException>(Path.Combine(directory, "changed-schema.json"),
                "{\"hunts\":{\"newShape\":true},\"version\":2}", older);
            CheckBlocked<NotSupportedException>(Path.Combine(directory, "newer-backup.json"), "{broken", newer);
            CheckBlocked<NotSupportedException>(Path.Combine(directory, "incompatible-rotation.json"), older, newer);
            string healthyPath = Path.Combine(directory, "healthy.json");
            File.WriteAllText(healthyPath, older);
            File.WriteAllText(healthyPath + ".backup", "{broken");
            var healthy = new HuntingCaptureArchive(healthyPath);
            Check(healthy.Read().totalGameMinutes == 100 && healthy.Append("ok", "HuntingGround", HuntingEndReason.Returned, records, 200)
                && File.ReadAllText(healthyPath + ".backup") == older, "Healthy primary can replace a damaged backup");
            File.WriteAllText(healthyPath, "{\"version\":1,\"hunts\":{\"invalid\":true}}");
            Check(healthy.Read().totalGameMinutes == 100, "Malformed data in a supported schema can still recover from backup");
            string calendarPath = Path.Combine(directory, "calendar.json");
            var calendarArchive = new HuntingCaptureArchive(calendarPath);
            var empty = new HuntingRopeCapture.CaptureRecord[0];
            Check(!calendarArchive.Read().totalGameMinutes.HasValue, "Old/new archive without clock preserves scene's initial hour");
            Check(calendarArchive.Append("empty-hunt", "HuntingGround", HuntingEndReason.Returned, empty, 11519.5),
                "An empty hunt still saves elapsed game time");
            var savedCalendar = new HuntingCaptureArchive(calendarPath).Read();
            Check(savedCalendar.hunts.Count == 1 && savedCalendar.hunts[0].animals.Count == 0
                && savedCalendar.totalGameMinutes == 11519.5, "Calendar survives disk reload independently of caught animals");
            var continued = new HuntingCalendar(savedCalendar.totalGameMinutes.Value);
            continued.Advance(.5);
            Check(continued.SeasonIndex == 1 && continued.DayWithinSeason == 0, "Restored calendar crosses eight-day season boundary");
            Check(calendarArchive.Append("next-season", "HuntingGround", HuntingEndReason.Returned, records, continued.TotalMinutes)
                && calendarArchive.Read().totalGameMinutes == 11520, "Later hunt saves new season without dropping prior hunt");
            original = File.ReadAllText(calendarPath);
            rejected = false;
            try { calendarArchive.Append("rewind", "HuntingGround", HuntingEndReason.Returned, empty, 100); }
            catch (InvalidDataException) { rejected = true; }
            Check(rejected && File.ReadAllText(calendarPath) == original, "Calendar rewind cannot replace a newer archive");
            foreach (double badTime in new[] { -1d, double.NaN, double.PositiveInfinity, 1e13 })
            {
                rejected = false;
                try { calendarArchive.Append("invalid-time", "HuntingGround", HuntingEndReason.Returned, empty, badTime); }
                catch (ArgumentOutOfRangeException) { rejected = true; }
                Check(rejected && File.ReadAllText(calendarPath) == original, "Invalid clock leaves saved archive intact: " + badTime);
            }
            File.WriteAllText(calendarPath, "{broken calendar");
            Check(calendarArchive.Read().totalGameMinutes == 11519.5,
                "Backup recovery restores the calendar associated with the recovered catch document");
            string legacyPath = Path.Combine(directory, "legacy-calendar.json");
            File.WriteAllText(legacyPath, "{\"version\":1,\"hunts\":[]}", new System.Text.UTF8Encoding(true));
            Check(!new HuntingCaptureArchive(legacyPath).Read().totalGameMinutes.HasValue, "Existing version-1 save remains readable");
            var legacy = new HuntingCaptureArchive(legacyPath);
            Check(legacy.Append("noon", "HuntingGround", HuntingEndReason.Returned, records, 721), "Add calendar to legacy save");
            var restored = new HuntingCalendar(legacy.Read().totalGameMinutes.Value);
            var timeline = new HuntingSessionTimeline();
            Check(restored.StartHunt(timeline, (float)restored.Hour, 22) && restored.TotalMinutes == 721
                && Math.Abs(timeline.DeadlineHour * 60 - 901) < 1e-7, "12:01 reload preserves date and 15:01 deadline");
            CheckBlocked<InvalidDataException>(Path.Combine(directory, "trailing.json"), older + "{}", null);
            string largePath = Path.Combine(directory, "large.json");
            var history = new HuntingCaptureArchive.Document { version = 1, hunts = new(), totalGameMinutes = 5000.5 };
            for (int i = 0; i < 1000; i++)
                history.hunts.Add(new HuntingCaptureArchive.Hunt { id = "trip-" + i, animals = new() {
                    new HuntingCaptureArchive.Animal { animalId = "nds_013", name = "얼룩말 " + i, capacityCost = 1 }
                } });
            string previous = Newtonsoft.Json.JsonConvert.SerializeObject(history, Newtonsoft.Json.Formatting.Indented);
            File.WriteAllText(largePath, previous);
            var large = new HuntingCaptureArchive(largePath);
            Check(large.Append("new", "HuntingGround", HuntingEndReason.Returned, records, 5001.75),
                "Append to a legacy indented archive spanning multiple IO buffers");
            var loaded = large.Read();
            Check(loaded.hunts.Count == 1001 && loaded.hunts[0].animals[0].name == "얼룩말 0"
                && loaded.hunts[999].animals[0].name == "얼룩말 999" && loaded.hunts[1000].id == "new"
                && loaded.totalGameMinutes == 5001.75, "Streaming preserves Unicode, history, order and calendar");
            Check(File.ReadAllText(largePath + ".backup") == previous && !File.Exists(largePath + ".tmp"),
                "Streaming keeps the original backup intact");
            Console.WriteLine("PASS: " + checks + " production archive assertions with real temporary files.");
            Console.WriteLine("Scope: persistence service only, not Unity session integration or NDS save-file format.");
            return 0;
        }
        catch (Exception error) { Console.WriteLine("FAIL: " + error); return 1; }
        finally
        {
            string absolute = Path.GetFullPath(directory);
            string temporaryRoot = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (absolute.StartsWith(temporaryRoot, StringComparison.OrdinalIgnoreCase) && Path.GetFileName(absolute).StartsWith("ProjectZ_ArchiveValidation_"))
                Directory.Delete(absolute, true);
        }
    }
}
