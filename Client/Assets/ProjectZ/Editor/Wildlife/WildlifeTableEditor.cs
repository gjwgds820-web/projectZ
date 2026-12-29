using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectZ.MapEdit.Editor
{
    [InitializeOnLoad]
    public static class WildlifeTableEditor
    {
        public const string JsonAssetPath = "Assets/ProjectZ/Data/Tables/Wildlife.json";
        public const string CatalogPath = "Assets/ProjectZ/Data/WildlifeCatalog.asset";
        public static string ProjectRoot => Path.GetFullPath(Path.Combine(Application.dataPath, "../.."));
        public static string JsonSourcePath => Path.Combine(ProjectRoot, "DataTable/Json/Wildlife.xlsx.json");
        public static string ExcelSourcePath => Path.Combine(ProjectRoot, "DataTable/Excel/Wildlife.xlsx");

        static WildlifeTableEditor() { EditorApplication.playModeStateChanged += BeforePlay; }
        static void BeforePlay(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.ExitingEditMode) return;
            var spawners = UnityEngine.Object.FindObjectsByType<HuntingWildlifeSpawner>(FindObjectsSortMode.None);
            if (spawners.Length == 0) return;
            try
            {
                var table = SyncJson();
                foreach (var spawner in spawners)
                {
                    if (spawner.catalog == null) throw new InvalidOperationException("Wildlife Catalog is not assigned.");
                    spawner.catalog.Validate(table);
                    if (spawner.tableJson == null || AssetDatabase.GetAssetPath(spawner.tableJson) != JsonAssetPath)
                        throw new InvalidOperationException("Assign the imported Wildlife.json to the spawner.");
                }
            }
            catch (Exception error)
            {
                Debug.LogError("[Wildlife][Table] Play 취소: " + error.Message);
                EditorApplication.isPlaying = false;
            }
        }
        public static WildlifeTable SyncJson()
        {
            bool hasWorkbook = File.Exists(ExcelSourcePath);
            if (!hasWorkbook && !File.Exists(JsonSourcePath))
                throw new FileNotFoundException("Wildlife.xlsx와 변환한 JSON을 찾을 수 없습니다.", ExcelSourcePath);
            string json = hasWorkbook
                ? JsonUtility.ToJson(WildlifeWorkbookReader.Read(ExcelSourcePath), true) + "\n"
                : File.ReadAllText(JsonSourcePath);
            var table = WildlifeTable.Parse(json);
            WorkbookJson<WildlifeTable.Document>.Publish(json, JsonAssetPath, hasWorkbook ? JsonSourcePath : null);
            return table;
        }
        [MenuItem("Tools/Project Z/Tables/Import Wildlife XLSX")]
        public static void Import()
        {
            var table = SyncJson();
            Debug.Log("[Wildlife][Table] JSON 검수/반영 완료: 동물 " + table.Animals.Count +
                ", 생성 그룹 " + table.Groups.Count + ", 확률 항목 " + table.Entries.Count);
        }

        [MenuItem("Tools/Project Z/Wildlife/Use Random Table Spawning")]
        public static void Install()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Stop Play mode first.");
            if (SceneManager.GetActiveScene().name != "HuntingGround") throw new InvalidOperationException("Open HuntingGround.");
            var table = SyncJson();
            AssetDatabase.Refresh();
            var catalog = AssetDatabase.LoadAssetAtPath<WildlifeCatalog>(CatalogPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<WildlifeCatalog>();
                AssetDatabase.CreateAsset(catalog, CatalogPath);
            }
            foreach (var animal in table.Animals.Values)
            {
                var binding = catalog.Find(animal.PrefabKey);
                if (binding == null)
                {
                    binding = new WildlifeCatalog.Binding { key = animal.PrefabKey };
                    catalog.bindings.Add(binding);
                }
                string path = AssetDatabase.FindAssets(animal.PrefabKey + " t:Prefab")
                    .Select(AssetDatabase.GUIDToAssetPath)
                    .FirstOrDefault(p => p.Contains("Quirky Series/") && p.EndsWith("/Prefabs/" + animal.PrefabKey + ".prefab"));
                if (path == null) throw new InvalidOperationException("Prefab not found: " + animal.PrefabKey);
                binding.prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                var animator = binding.prefab.GetComponentInChildren<Animator>();
                binding.controller = HuntingWildlifeSetup.CreateController(animal.PrefabKey,
                    animator.runtimeAnimatorController.animationClips, animal.Habitat == WildlifeHabitat.Sea);
            }
            catalog.Validate(table);
            EditorUtility.SetDirty(catalog);
            var area = UnityEngine.Object.FindFirstObjectByType<HuntingWildlifeArea>();
            if (area == null) throw new InvalidOperationException("Hunting wildlife area is missing.");
            Undo.RecordObject(area.gameObject, "Enable table-driven wildlife");
            area.gameObject.name = "Wildlife_Random";
            var spawner = area.GetComponent<HuntingWildlifeSpawner>();
            if (spawner == null) spawner = Undo.AddComponent<HuntingWildlifeSpawner>(area.gameObject);
            Undo.RecordObject(spawner, "Assign wildlife tables");
            spawner.area = area; spawner.catalog = catalog;
            spawner.tableJson = AssetDatabase.LoadAssetAtPath<TextAsset>(JsonAssetPath);
            spawner.fixedSeed = 0; spawner.logSpawnDetails = true;
            // Remove only the previous hand-placed wildlife. Terrain, trees and camera are untouched.
            foreach (var animal in area.GetComponentsInChildren<HuntingWildlifeAgent>(true))
                Undo.DestroyObjectImmediate(animal.gameObject);
            foreach (string name in new[] { "Land_7", "Sea_3" })
            {
                var oldGroup = area.transform.Find(name);
                if (oldGroup != null && oldGroup.childCount == 0) Undo.DestroyObjectImmediate(oldGroup.gameObject);
            }
            EditorUtility.SetDirty(spawner);
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(area.gameObject.scene);
            EditorSceneManager.SaveScene(area.gameObject.scene);
            Selection.activeGameObject = area.gameObject;
            Debug.Log("[Wildlife][Table] 설치 완료. Play마다 새 Seed로 육상/바다 개체를 추첨합니다.");
        }
    }
    public sealed class WildlifeTableBuildCheck : IPreprocessBuildWithReport
    {
        public int callbackOrder => 0;
        public void OnPreprocessBuild(BuildReport report)
        {
            // Editor source files need not ship with the player. The checked TextAsset is packaged.
            var table = WildlifeTableEditor.SyncJson();
            var catalog = AssetDatabase.LoadAssetAtPath<WildlifeCatalog>(WildlifeTableEditor.CatalogPath);
            if (catalog == null) throw new BuildFailedException("Wildlife Catalog is missing.");
            catalog.Validate(table);
        }
    }

    static class WorkbookJson<T>
    {
        // Compare the imported fields, so formatting alone never triggers a reimport.
        static string CanonicalJson(string json) => JsonUtility.ToJson(JsonUtility.FromJson<T>(json));

        internal static void Publish(string json, string assetPath, string convertedPath)
        {
            string canonical = CanonicalJson(json);
            if (convertedPath != null) WriteIfChanged(convertedPath, json, canonical);
            var target = Path.Combine(Application.dataPath, assetPath.Substring("Assets/".Length));
            if (WriteIfChanged(target, json, canonical))
                AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
        }

        static bool WriteIfChanged(string path, string json, string canonical)
        {
            if (File.Exists(path))
            {
                try { if (CanonicalJson(File.ReadAllText(path)) == canonical) return false; }
                catch (ArgumentException) { /* Replace malformed generated data with the validated source. */ }
            }
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, json, new System.Text.UTF8Encoding(false));
            return true;
        }
    }

    sealed class WildlifeWorkbookReader
    {
        static readonly XNamespace Sheet = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        static readonly XNamespace DocumentLinks = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        static readonly XNamespace PackageLinks = "http://schemas.openxmlformats.org/package/2006/relationships";
        static readonly Uri WorkbookPart = new Uri("https://workbook.local/xl/workbook.xml");

        readonly string filename;
        readonly ZipArchive archive;
        readonly XElement sheets;
        readonly Dictionary<string, string> targets;
        readonly string[] strings = Array.Empty<string>();

        internal static WildlifeTable.Document Read(string path) => Read(path, book => new WildlifeTable.Document
        {
            Animal = book.Rows<WildlifeTable.AnimalRow>("Animal"),
            SpawnGroup = book.Rows<WildlifeTable.GroupRow>("SpawnGroup"),
            SpawnEntry = book.Rows<WildlifeTable.EntryRow>("SpawnEntry")
        });

        internal static TResult Read<TResult>(string path, Func<WildlifeWorkbookReader, TResult> read)
        {
            using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
            return read(new WildlifeWorkbookReader(archive, Path.GetFileName(path)));
        }

        WildlifeWorkbookReader(ZipArchive archive, string filename)
        {
            this.archive = archive;
            this.filename = filename;
            sheets = ReadPart("xl/workbook.xml").Root.Element(Sheet + "sheets");
            if (sheets == null) throw new InvalidDataException($"{filename}의 시트 목록을 읽을 수 없습니다.");
            targets = ReadPart("xl/_rels/workbook.xml.rels").Root.Elements(PackageLinks + "Relationship")
                .ToDictionary(link => (string)link.Attribute("Id"), link => (string)link.Attribute("Target"));
            var sharedPart = archive.GetEntry("xl/sharedStrings.xml");
            if (sharedPart != null)
            {
                using var sharedStream = sharedPart.Open();
                strings = XDocument.Load(sharedStream).Root.Elements(Sheet + "si").Select(ReadText).ToArray();
            }

        }

        internal T[] Rows<T>(string name, bool requireAllColumns = false, bool requireAllValues = false) where T : new()
        {
            var node = sheets.Elements(Sheet + "sheet").SingleOrDefault(s => (string)s.Attribute("name") == name);
            var id = (string)node?.Attribute(DocumentLinks + "id");
            if (id == null || !targets.TryGetValue(id, out var target))
                throw new InvalidDataException($"{filename}에 {name} 시트가 없습니다.");
            var part = new Uri(WorkbookPart, target);
            if (part.Host != WorkbookPart.Host)
                throw new InvalidDataException($"{name} 시트가 외부 파일을 참조합니다.");
            var sheet = ReadPart(part.AbsolutePath.TrimStart('/'));
            var rows = sheet.Root.Element(Sheet + "sheetData")?.Elements(Sheet + "row").ToArray();
            if (rows == null || rows.Length == 0 || (string)rows[0].Attribute("r") != "1")
                throw new InvalidDataException($"{name} 시트의 첫 행에 열 이름이 필요합니다.");

            var fields = typeof(T).GetFields().ToDictionary(field => field.Name);
            var columns = rows[0].Elements(Sheet + "c")
                .Select(cell => (column: Column(cell), label: ReadCell(cell, name, strings)?.Trim()))
                .Where(header => !string.IsNullOrEmpty(header.label)).ToArray();
            if (columns.Select(header => header.label).Distinct().Count() != columns.Length)
                throw new InvalidDataException($"{name} 시트에 중복 열 이름이 있습니다.");
            if (requireAllColumns)
                foreach (var missing in fields.Keys.Except(columns.Select(header => header.label)))
                    throw new InvalidDataException($"{name} 시트에 {missing} 열이 없습니다.");
            var mapped = columns.Where(header => fields.ContainsKey(header.label))
                .ToDictionary(header => header.column, header => fields[header.label]);

            var result = new List<T>();
            foreach (var row in rows.Skip(1))
            {
                var item = new T();
                int populated = 0;
                foreach (var cell in row.Elements(Sheet + "c"))
                {
                    if (!mapped.TryGetValue(Column(cell), out var field)) continue;
                    var value = ReadCell(cell, name, strings);
                    if (string.IsNullOrWhiteSpace(value)) continue;
                    if (field.FieldType == typeof(int))
                    {
                        if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number))
                            throw new InvalidDataException($"{name}!{(string)cell.Attribute("r")}에 정수를 입력해 주세요.");
                        field.SetValue(item, number);
                    }
                    else field.SetValue(item, value);
                    populated++;
                }
                if (populated == 0) continue;
                if (requireAllValues && populated != mapped.Count)
                    throw new InvalidDataException($"{name} 시트 {(string)row.Attribute("r")}행에 빈칸이 있습니다. 미출현은 0으로 입력해 주세요.");
                result.Add(item);
            }
            return result.ToArray();
        }

        static string ReadCell(XElement cell, string sheet, string[] strings)
        {
            var type = (string)cell.Attribute("t");
            if (cell.Element(Sheet + "f") != null || type == "e")
                throw new InvalidDataException($"{sheet}!{(string)cell.Attribute("r")}에 수식 또는 오류가 있습니다. 게임 데이터는 값으로 입력해 주세요.");
            if (type == "inlineStr") return ReadText(cell);
            var value = cell.Element(Sheet + "v")?.Value;
            if (type != "s") return value;
            if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var index)
                && index < strings.Length)
                return strings[index];
            throw new InvalidDataException($"{sheet}!{(string)cell.Attribute("r")}의 문자열을 읽을 수 없습니다.");
        }

        static string ReadText(XElement value) => string.Concat(value.Descendants(Sheet + "t").Select(text => text.Value));
        static string Column(XElement cell) => new string(((string)cell.Attribute("r") ?? "").TakeWhile(char.IsLetter).ToArray());

        XDocument ReadPart(string path)
        {
            var part = archive.GetEntry(path) ?? throw new InvalidDataException($"{filename} 내부에 {path}가 없습니다.");
            using var stream = part.Open();
            return XDocument.Load(stream);
        }
    }
}
