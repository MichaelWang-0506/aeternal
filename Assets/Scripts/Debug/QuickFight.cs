#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using Aeternal.Combat;
using Aeternal.Core;
using Aeternal.Map;
using Aeternal.Stats;
using Aeternal.UI;

namespace Aeternal.DevTools
{
    /// <summary>
    /// Shortcuts for looking at one screen without playing up to it. Static, so the editor's MCP
    /// bridge can call them in play mode (unity_invoke): from the main menu, QuickFight.Start(2, 0)
    /// opens Atlantis's first fight with the decks a player would have by then. Editor and
    /// development builds only.
    /// </summary>
    public static class QuickFight
    {
        static GameObject advancer;

        /// <summary>
        /// Starts a run and loads a fight. region: 0 prologue, 1 the first region, 2 the next, ...
        /// (each earlier region's blessing is received on the way). encounter: index into the
        /// region's encounters; -1 for the last one (the boss).
        /// </summary>
        public static string Start(int region, int encounter)
        {
            var starter = Object.FindFirstObjectByType<RunStarter>();
            if (starter == null) return "No RunStarter here: call this from the main menu in play mode.";
            Application.runInBackground = true; // the editor is usually not the focused window
            starter.StartRun(region <= 0 ? RunStarter.StartPoint.Prologue : RunStarter.StartPoint.FirstRegion);
            var run = RunManager.Instance;
            run.TutorialPending = false;
            for (int i = 1; i < region; i++)
            {
                run.ReceiveBlessing();
                run.ContinueToNextRegion();
            }
            int count = run.CurrentMap.encounters.Count;
            run.SelectEncounter(encounter < 0 ? count - 1 : Mathf.Min(encounter, count - 1));
            run.LoadCombat();
            Advance(true);
            return $"{run.CurrentMap.regionName}: {run.CurrentEncounter.displayName}";
        }

        /// <summary>Starts a run and opens the map of a region (1 the first region, 2 the next, ...).</summary>
        public static string Map(int region)
        {
            var starter = Object.FindFirstObjectByType<RunStarter>();
            if (starter == null) return "No RunStarter here: call this from the main menu in play mode.";
            Application.runInBackground = true;
            starter.StartRun(RunStarter.StartPoint.FirstRegion);
            var run = RunManager.Instance;
            run.TutorialPending = false;
            for (int i = 1; i < region; i++)
            {
                run.ReceiveBlessing();
                run.ContinueToNextRegion();
            }
            Advance(true);
            UnityEngine.SceneManagement.SceneManager.LoadScene(run.mapSceneName);
            return $"{run.CurrentMap.regionName}: map";
        }

        /// <summary>Points at a map node as the mouse would (its route information opens), or away with -1.</summary>
        public static string HoverNode(int id)
        {
            foreach (var info in Object.FindObjectsByType<HoverInfo>(FindObjectsSortMode.None))
            {
                if (id < 0) { info.onExit?.Invoke(); continue; }
                if (info.name != $"Node {id}") continue;
                info.onEnter?.Invoke();
                return info.name;
            }
            return id < 0 ? "Hover cleared" : $"No node {id} (cleared nodes have no information).";
        }

        /// <summary>Keeps story lines advancing on their own (as the scripted playtest does), or stops.</summary>
        public static void Advance(bool on)
        {
            if (advancer != null) Object.Destroy(advancer);
            if (!on) return;
            advancer = new GameObject("QuickFight Advancer", typeof(Ticker));
            Object.DontDestroyOnLoad(advancer);
        }

        class Ticker : MonoBehaviour
        {
            float next;
            void Update()
            {
                if (Time.unscaledTime < next) return;
                next = Time.unscaledTime + 0.4f;
                StoryOverlay.PlaytestAdvance = true;
            }
        }

        /// <summary>Clicks the first active button whose label contains the text.</summary>
        public static string Click(string label)
        {
            foreach (var button in Object.FindObjectsByType<Button>(FindObjectsSortMode.None))
            {
                var text = button.GetComponentInChildren<TMPro.TMP_Text>();
                if (text == null || !button.interactable || text.text.IndexOf(label, System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                button.onClick.Invoke();
                return "clicked " + text.text;
            }
            return "no button: " + label;
        }

        /// <summary>Divine Shift: "next" shifts, "hover" / "unhover" opens or closes the forecast panel.</summary>
        public static string Shift(string what)
        {
            var combat = Object.FindFirstObjectByType<CombatManager>();
            var hud = Object.FindObjectsByType<ShiftHUD>(FindObjectsSortMode.None).FirstOrDefault();
            if (combat == null || hud == null) return "not in a fight";
            if (what == "next") combat.ShiftNext();
            else hud.SetHover(what == "hover");
            return $"{combat.ActiveDeckName} | {hud.InfoText} | {hud.DetailText}";
        }

        /// <summary>Sets a number in the fight: "df", "ap", "hp", "enemyhp".</summary>
        public static string Set(string what, int value)
        {
            var combat = Object.FindFirstObjectByType<CombatManager>();
            if (combat == null) return "not in a fight";
            switch (what)
            {
                case "df": combat.playerResources.ModifyDF(value - combat.playerResources.currentDF); break;
                case "ap": combat.playerResources.ModifyAP(value - combat.playerResources.currentAP); break;
                case "hp": combat.playerHealth.SetCurrentHealth(value); break;
                case "enemyhp": combat.enemy.GetComponent<HealthComponent>().SetCurrentHealth(value); break;
                default: return "unknown: " + what;
            }
            return what + " = " + value;
        }

        /// <summary>Hovers (or stops hovering) the n-th card in hand.</summary>
        public static string HoverCard(int index, bool on)
        {
            var cards = Object.FindObjectsByType<CardUI>(FindObjectsSortMode.None).Where(c => !c.displayOnly)
                .OrderBy(c => c.transform.position.x).ToList();
            if (index < 0 || index >= cards.Count) return "no such card";
            if (on) cards[index].OnPointerEnter(null); else cards[index].OnPointerExit(null);
            return cards[index].card.name;
        }

        /// <summary>Clicks the n-th card in hand, as the player would.</summary>
        public static string PlayCard(int index)
        {
            var cards = Object.FindObjectsByType<CardUI>(FindObjectsSortMode.None).Where(c => !c.displayOnly)
                .OrderBy(c => c.transform.position.x).ToList();
            if (index < 0 || index >= cards.Count) return "no such card";
            string name = cards[index].card.name;
            cards[index].OnClickPlayCard();
            return name;
        }

#if UNITY_EDITOR
        /// <summary>Replaces the hand with the named cards (comma-separated asset names). Editor only.</summary>
        public static string Hand(string names)
        {
            var combat = Object.FindFirstObjectByType<CombatManager>();
            if (combat == null) return "not in a fight";
            var deck = combat.deckManager;
            deck.hand.Clear();
            foreach (string name in names.Split(','))
            {
                string wanted = name.Trim();
                var card = UnityEditor.AssetDatabase.FindAssets("t:CardData " + wanted)
                    .Select(g => UnityEditor.AssetDatabase.LoadAssetAtPath<Aeternal.Cards.CardData>(UnityEditor.AssetDatabase.GUIDToAssetPath(g)))
                    .FirstOrDefault(c => c != null && c.name == wanted);
                if (card != null) deck.hand.Add(card);
            }
            combat.handDisplay.RefreshHand();
            return string.Join(", ", deck.hand.Select(c => c.name));
        }
#endif

        /// <summary>Ends the player's turn.</summary>
        public static void EndTurn() => Object.FindFirstObjectByType<CombatManager>().turnManager.EndPlayerPhase();
    }
}
#endif
