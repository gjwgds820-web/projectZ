using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using static ProjectZ.MapEdit.ZooSceneLoader;

namespace ProjectZ.MapEdit
{
    // ZooMain owns the save, clock and input system for the whole visit.
    [DisallowMultipleComponent, RequireComponent(typeof(Camera))]
    public sealed class ZooOfficeScene : MonoBehaviour
    {
        public const string Path = "Assets/ProjectZ/Scenes/ZooOffice.unity";
        internal Camera View => GetComponent<Camera>();

        static bool transitioning;
        ZooMapView owner;
        bool leaving;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetTransition() => transitioning = false;

        internal static bool Open(ZooMapView park)
        {
            if (transitioning || !park || !park.isActiveAndEnabled || SceneManager.GetSceneByPath(Path).isLoaded)
                return false;
            var request = Load(Path);
            if (request == null) return false;
            transitioning = true;
            request.completed += _ =>
            {
                var scene = SceneManager.GetSceneByPath(Path);
                var office = Root<ZooOfficeScene>(scene);
                if (office && park && park.isActiveAndEnabled) office.Enter(park);
                else ReturnToPark(scene, park);
            };
            return true;
        }

        // Play directly from the office in the editor. Activate the park before
        // its Start methods so objects created by the park survive office exit.
        IEnumerator Start()
        {
            if (transitioning || owner || leaving) yield break;
            if (!SceneManager.GetSceneByPath(ZooTravel.Zoo).isLoaded)
            {
                var request = Load(ZooTravel.Zoo);
                if (request != null)
                {
                    SceneManager.sceneLoaded += ActivatePark;
                    yield return request;
                    SceneManager.sceneLoaded -= ActivatePark;
                }
            }
            yield return null;
            var park = Root<ZooMapView>(SceneManager.GetSceneByPath(ZooTravel.Zoo));
            if (park) Enter(park);
            else Debug.LogError("ZooOffice could not find the park in ZooMain.", this);
        }

        void ActivatePark(Scene scene, LoadSceneMode mode)
        {
            if (scene.path == ZooTravel.Zoo) SceneManager.SetActiveScene(scene);
        }

        void Enter(ZooMapView park)
        {
            owner = park;
            transitioning = false;
            try
            {
                if (SceneManager.GetActiveScene() != gameObject.scene && !SceneManager.SetActiveScene(gameObject.scene))
                    throw new InvalidOperationException("Could not activate ZooOffice.");
                owner.EnterOffice(this);
            }
            catch (Exception error)
            {
                Debug.LogException(error, this);
                Leave();
            }
        }

        internal void Leave()
        {
            if (leaving) return;
            leaving = true;
            ReturnToPark(gameObject.scene, owner);
        }

        static void ReturnToPark(Scene office, ZooMapView park)
        {
            transitioning = true;
            if (park && park.gameObject.scene.isLoaded && SceneManager.GetActiveScene() == office)
                SceneManager.SetActiveScene(park.gameObject.scene);
            var request = office.isLoaded && SceneManager.sceneCount > 1 ? SceneManager.UnloadSceneAsync(office) : null;
            void Finish(AsyncOperation _)
            {
                transitioning = false;
                if (park) park.ExitOffice();
            }
            if (request != null) request.completed += Finish;
            else Finish(null);
        }

        void OnApplicationQuit() => leaving = true;

        void OnDisable()
        {
            SceneManager.sceneLoaded -= ActivatePark;
            if (owner && !leaving) Leave();
        }
    }
}
