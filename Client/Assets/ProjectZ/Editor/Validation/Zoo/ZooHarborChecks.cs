using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectZ.MapEdit.Editor
{
    // Isolated batch play-mode check. Run without -quit. Add -projectZOperationsShots for stills.
    [InitializeOnLoad]
    public static class ZooHarborChecks
    {
        const string Key = "ProjectZ.Checks.Harbor";
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        static ZooHarborChecks()
        {
            if (Application.isBatchMode && SessionState.GetBool(Key, false))
                EditorApplication.update += Observe;
        }

        static void Check(bool ok, string what)
        {
            if (!ok) throw new InvalidOperationException("Harbor: " + what);
        }

        public static void Run()
        {
            Check(Application.isBatchMode, "batch mode required");
            SessionState.SetString("ProjectZ.ParkSample.Folder",
                Path.Combine(Application.temporaryCachePath, "ZooPreview", Guid.NewGuid().ToString("N")));
            SessionState.SetBool(Key, true);
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(ZooMainChecks.ScenePath);
            EditorApplication.EnterPlaymode();
        }

        static void Observe()
        {
            if (!EditorApplication.isPlaying || Time.frameCount < 10) return;
            EditorApplication.update -= Observe;
            SessionState.EraseBool(Key);
            try { Verify(); EditorApplication.Exit(0); }
            catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
        }

        internal static void Verify()
        {
            var park = Object.FindFirstObjectByType<ZooMapView>();
            T Get<T>(string name) => (T)typeof(ZooMapView).GetField(name, Private).GetValue(park);
            var guests = Get<ZooVisitors>("guests");
            var harbor = guests.Harbor;
            var camera = park.GetComponent<Camera>();
            var pier = harbor.transform;
            var passenger = pier.Find("Gangway");
            var cargo = pier.Find("Cargo gangway");
            Check(passenger && cargo && !pier.Find("Pier").GetComponent<MeshRenderer>().enabled,
                "single replacement deck and independent gangways");
            var catalog = Get<ZooHerd>("herd").Catalog;
            var keys = HuntingSpeciesTable.Load().Profiles.Values.Select(p => p.VisualPrefabKey).Distinct().ToArray();
            Check(keys.Length == catalog.SpeciesCount && keys.Contains("Goldfish"), "complete cargo catalogue");
            foreach (string key in keys)
            {
                var sample = guests.AnimalCarrier(new ZooAnimal { prefabKey = key, rarity = ZooRarity.Legendary });
                sample.Sample(2.9f);
                CheckCargo(sample, key);
                sample.Root.gameObject.SetActive(false);
                Object.Destroy(sample.Root.gameObject);
            }
            var offer = catalog.Starter();
            offer.rarity = ZooRarity.Uncommon;
            var expedition = guests.AnimalCarrier(offer);
            var ship = expedition.Root;
            expedition.Sample(2.9f);
            var greeting = expedition.Hero.Find("Greeting");
            Check(greeting, "hero's waving hand");
            var raised = greeting.localRotation;
            expedition.Sample(6f);
            Check(Quaternion.Angle(raised, greeting.localRotation) > 60, "hero greets before resting");
            expedition.Sample(2.9f);
            Check(cargo.gameObject.activeSelf && cargo.localPosition.x > 0 && passenger.localPosition.x < 0 &&
                Vector3.Distance(cargo.TransformPoint(Vector3.back), ship.TransformPoint(0, .88f, 1.1f)) < .01f,
                "animal deck joint");
            for (int level = 1; level <= 3; level++)
            {
                harbor.RestoreVisit(new ZooVisits { port = level });
                for (int trip = 1; trip <= 2; trip++)
                {
                    for (int i = -60; i <= 60; i++)
                    {
                        double time = trip * harbor.VisitSeconds + (i > 0 ? harbor.dockSeconds : 0) +
                            i * harbor.sailingSeconds / 60d;
                        harbor.SampleTraffic(time);
                        Check(harbor.CurrentLevel == level && cargo.gameObject.activeSelf &&
                            passenger.gameObject.activeSelf == harbor.Docked, "independent berths");
                        if (i == 60) continue;
                        var hull = harbor.fleet[level-1].hull.GetComponentInChildren<MeshRenderer>().bounds;
                        var max = pier.InverseTransformPoint(hull.max);
                        var min = pier.InverseTransformPoint(hull.min);
                        Check(max.x < 0 && min.x > -16.8f && max.z < passenger.localPosition.z - .94f,
                            $"ship {level} trip {trip} sample {i} intrudes on cargo lane or stone quay {min} {max}");
                    }
                }
                harbor.SampleTraffic(harbor.VisitSeconds);
                Check(passenger.gameObject.activeSelf && Vector3.Distance(passenger.TransformPoint(Vector3.back),
                    harbor.Landing) < .01f, "passenger deck joint");
                Check(harbor.ToGate[1] == passenger.position && harbor.ExitQueue.x < harbor.TicketPoint.x,
                    "ingress and waiting line");
                if (Environment.GetCommandLineArgs().Contains("-projectZOperationsShots"))
                {
                    camera.transform.position = pier.TransformPoint(0, 0, -45.5f) - camera.transform.forward * 110;
                    camera.orthographicSize = 19.6f;
                    Capture(camera, "Berths" + level);
                }
            }
            if (Environment.GetCommandLineArgs().Contains("-projectZOperationsShots"))
            {
                camera.transform.position = ship.position + Vector3.up*1.60f - camera.transform.forward * 42;
                camera.orthographicSize = 2.42f;
                Capture(camera, "ExpeditionHero");
            }
            expedition.Sample(6f, true, .5f);
            Check(!cargo.gameObject.activeSelf && passenger.gameObject.activeSelf && expedition.Animal.gameObject.activeSelf,
                "declined animal travels home with the hero");
            Debug.Log($"ZL_HARBOR PASS | three levels, separate fairways, simultaneous ramps, one waving hero and {keys.Length} cargo fits");
        }

        static void CheckCargo(ZooAnimalCarrier carrier, string key)
        {
            Bounds Extents(Transform root)
            {
                var bodies = root.GetComponentsInChildren<Renderer>().Where(r => r.enabled).ToArray();
                var bounds = bodies[0].bounds;
                foreach (var body in bodies) bounds.Encapsulate(body.bounds);
                return bounds;
            }
            var ship = carrier.Root;
            Check(carrier.Docked && ship.Cast<Transform>().Count(p => p.name == "Expedition hero") == 1, key + " captain");
            var hero = Extents(carrier.Hero);
            var body = Extents(carrier.Animal);
            var outer = ship.InverseTransformPoint(body.max);
            Check(hero.max.x < body.min.x && outer.x < 2 && outer.z < 1.06f &&
                ship.InverseTransformPoint(hero.max).z < 1.06f, key + " overlaps hero, rail or gangway");
            Check((bool)ship.Find("Transport pool") == (key == "Goldfish"), key + " transport pool");
        }

        static void Capture(Camera camera, string name)
        {
            var prior = (camera.targetTexture, RenderTexture.active);
            var rt = RenderTexture.GetTemporary(3200, 1800, 24);
            var image = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            try
            {
                camera.targetTexture = rt;
                camera.Render();
                RenderTexture.active = rt;
                image.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                image.Apply();
                string dir = Path.GetFullPath("Builds/References/ZooOperations");
                Directory.CreateDirectory(dir);
                File.WriteAllBytes(Path.Combine(dir, name + ".png"), image.EncodeToPNG());
            }
            finally
            {
                (camera.targetTexture, RenderTexture.active) = prior;
                RenderTexture.ReleaseTemporary(rt);
                Object.Destroy(image);
            }
        }
    }
}
