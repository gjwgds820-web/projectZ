using System;
using System.Collections.Generic;
using System.IO;
using ProjectZ.MapEdit;
static class HuntingArchiveStandaloneValidation
{
    static int checks;
    static void Check(bool condition, string message)
    { if (!condition) throw new Exception(message); checks++; }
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
            string corrupt = Path.Combine(directory, "no-backup.json");
            File.WriteAllText(corrupt, "{broken");
            rejected = false;
            try { new HuntingCaptureArchive(corrupt).Append("E", "HuntingGround", HuntingEndReason.Returned, records); }
            catch (InvalidDataException) { rejected = true; }
            Check(rejected && File.ReadAllText(corrupt) == "{broken", "Unrecoverable archive stays intact instead of silently discarding previous catches");
            File.WriteAllText(corrupt, "{\"version\":2,\"hunts\":[]}");
            rejected = false;
            try { new HuntingCaptureArchive(corrupt).Read(); } catch (InvalidDataException) { rejected = true; }
            Check(rejected, "Unsupported archive version rejected");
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
            File.WriteAllText(legacyPath, "{\"version\":1,\"hunts\":[]}");
            Check(!new HuntingCaptureArchive(legacyPath).Read().totalGameMinutes.HasValue, "Existing version-1 save remains readable");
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
