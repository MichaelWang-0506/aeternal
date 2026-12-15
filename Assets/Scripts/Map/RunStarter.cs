using UnityEngine;
using UnityEngine.SceneManagement;
using Aeternal.Core;
using Aeternal.Encounters;

namespace Aeternal.Map
{
    /// <summary>
    /// Hook for a main-menu "New Game" button. Starts a fresh run on the given map and enters
    /// it (the map scene, or straight into the first fight for a region without a map).
    /// A game begun at the prologue has its first fight guided by the tutorial (TutorialBuilder).
    /// Continue resumes the saved run. Ensures a RunManager exists (creates one if the scene has none).
    /// Wire StartRun() to the button's OnClick.
    /// </summary>
    public class RunStarter : MonoBehaviour
    {
        [Tooltip("The region/map this run begins on.")]
        public MapData startingMap;

        [Tooltip("Scene to load after starting the run (the map), for regions that show one.")]
        public string mapSceneName = "MapScene";

        /// <summary>Where a new game begins.</summary>
        public enum StartPoint
        {
            Prologue,       // the starting map: the story from the beginning, its first fight a guided one
            FirstRegion,    // the starting map's nextMap, skipping the prologue and its tutorial
        }

        /// <summary>Starts the run at the prologue.</summary>
        public void StartRun() => StartRun(StartPoint.Prologue);

        public void StartRun(StartPoint start)
        {
            if (startingMap == null)
            {
                Debug.LogError("[RunStarter] No startingMap assigned.");
                return;
            }

            var map = start == StartPoint.FirstRegion && startingMap.nextMap != null ? startingMap.nextMap : startingMap;
            Begin(map, mapSceneName, tutorial: start == StartPoint.Prologue);
        }

        /// <summary>Whether there is a saved run for Continue.</summary>
        public static bool CanContinue => RunSave.Exists;

        /// <summary>
        /// Loads the saved run and resumes it: on the map, or at the start of the fight it was
        /// saved in. Returns false if it can't be loaded; the save is then kept as run.json.damaged
        /// rather than deleted.
        /// </summary>
        public bool ContinueRun()
        {
            var data = RunSave.Read();
            var run = EnsureRunManager();
            if (data == null || startingMap == null || !run.Restore(data, RunCatalog.Build(startingMap)))
            {
                Debug.LogWarning("[RunStarter] The saved run couldn't be loaded; it has been set aside.");
                if (data != null) RunSave.SetAside();
                run.ResetRun();
                return false;
            }

            if (data.inCombat && run.CurrentEncounter != null) run.LoadCombat();
            else SceneManager.LoadScene(run.mapSceneName);
            return true;
        }

        static void Begin(MapData map, string mapScene, bool tutorial)
        {
            var run = EnsureRunManager();
            run.mapSceneName = mapScene;
            run.StartRun(map);
            run.TutorialPending = tutorial;
            run.EnterRegion();
        }

        static RunManager EnsureRunManager()
        {
            var run = RunManager.Instance;
            if (run == null)
            {
                var go = new GameObject("RunManager");
                run = go.AddComponent<RunManager>();
            }
            return run;
        }
    }
}
