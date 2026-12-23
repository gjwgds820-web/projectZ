using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using static ProjectZ.MapEdit.ZooSceneLoader;

namespace ProjectZ.MapEdit
{
    internal static class ZooSceneLoader
    {
        internal static AsyncOperation Load(string path)
        {
            if (!Application.CanStreamedLevelBeLoaded(path)) return null;
            try { return SceneManager.LoadSceneAsync(path, LoadSceneMode.Additive); }
            catch (Exception e) when (e is ArgumentException || e is InvalidOperationException)
            {
                Debug.LogError($"Cannot load {path}. {e.Message}");
                return null;
            }
        }

        internal static T Root<T>(Scene scene) where T : MonoBehaviour
        {
            if (scene.isLoaded)
                foreach (var go in scene.GetRootGameObjects())
                    if (go.TryGetComponent<T>(out var component) && component.isActiveAndEnabled) return component;
            return null;
        }
    }

    // Keep the live park, save writer and EventSystem together in ZooMain.
    [DisallowMultipleComponent, RequireComponent(typeof(Camera))]
    public sealed class ZooShopScene : MonoBehaviour
    {
        public const string Path = "Assets/ProjectZ/Scenes/ZooShop.unity";
        static bool opening;
        ZooMapView owner;
        bool leaving;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetTransition() => opening = false;

        internal static bool Open(ZooMapView park)
        {
            if (!park || !park.isActiveAndEnabled || opening || SceneManager.GetSceneByPath(Path).isLoaded) return false;
            var request = Load(Path);
            if (request == null) return false;
            opening = true;
            request.completed += _ =>
            {
                opening = false;
                var scene = SceneManager.GetSceneByPath(Path);
                var shop = Root<ZooShopScene>(scene);
                if (shop && park && park.isActiveAndEnabled) shop.Enter(park);
                else ReturnToPark(scene, park);
            };
            return true;
        }

        // Also allow pressing Play directly in ZooShop. Wait for the park's
        // Start to create the same wallet, save and input system used in game.
        IEnumerator Start()
        {
            if (opening || owner || leaving) yield break;
            if (!SceneManager.GetSceneByPath(ZooTravel.Zoo).isLoaded)
            {
                var request = Load(ZooTravel.Zoo);
                if (request != null) yield return request;
            }
            yield return null;
            var park = Root<ZooMapView>(SceneManager.GetSceneByPath(ZooTravel.Zoo));
            if (park) Enter(park);
            else Debug.LogError("ZooShop could not find the park in ZooMain.", this);
        }

        void Enter(ZooMapView park)
        {
            owner = park;
            try
            {
                // With Play started in ZooShop it is already the active scene.
                if (SceneManager.GetActiveScene() != gameObject.scene && !SceneManager.SetActiveScene(gameObject.scene))
                    throw new InvalidOperationException("Could not activate ZooShop.");
                park.EnterMarket(this);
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

        static void ReturnToPark(Scene shop, ZooMapView park)
        {
            if (park && park.gameObject.scene.isLoaded && SceneManager.GetActiveScene()!=park.gameObject.scene)
                SceneManager.SetActiveScene(park.gameObject.scene);
            var operation = shop.isLoaded && SceneManager.sceneCount > 1 ? SceneManager.UnloadSceneAsync(shop) : null;
            if (operation != null) operation.completed += _ => { if (park) park.ExitMarket(); };
            else if (park) park.ExitMarket();
        }

        void OnApplicationQuit() => leaving = true;
        void OnDisable()
        {
            if (owner && !leaving) Leave();
        }
    }
}
