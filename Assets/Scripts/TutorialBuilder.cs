using UnityEngine;
using UnityEngine.SceneManagement;
using Aeternal.Combat;
using Aeternal.Core;
using Aeternal.UI;

/// <summary>
/// Puts the tutorial into the prologue: when the first fight of a game begun at the prologue
/// loads, attaches the guided fight (UI/GuidedFight) to it; a fight whose encounter has a
/// shiftLesson gets the Divine Shift lesson (UI/ShiftLesson). Needs no scene wiring.
/// </summary>
public static class TutorialBuilder
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        AttachIfNeeded();
    }

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => AttachIfNeeded();

    static void AttachIfNeeded()
    {
        var run = RunManager.Instance;
        if (run == null || !run.HasActiveRun) return;
        if (Object.FindFirstObjectByType<CombatManager>() == null) return;
        // The fight that introduces Divine Shift carries its own short lesson.
        var encounter = run.CurrentEncounter;
        if (encounter != null && !string.IsNullOrEmpty(encounter.shiftLesson) && Object.FindFirstObjectByType<ShiftLesson>() == null)
            ShiftLesson.Attach(encounter.shiftLesson, encounter.shiftLessonDone);
        if (!run.TutorialPending) return;
        run.TutorialPending = false;
        // Only the run's very first fight is guided.
        if (run.ClearedCount > 0 || Object.FindFirstObjectByType<GuidedFight>() != null) return;
        GuidedFight.Attach();
    }
}
