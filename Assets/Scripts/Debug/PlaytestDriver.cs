#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;
using Aeternal.Cards;
using Aeternal.Core;
using Aeternal.Encounters;
using Aeternal.Combat;
using Aeternal.FX;
using Aeternal.Map;
using Aeternal.Stats;
using Aeternal.UI;

namespace Aeternal.DevTools
{
    /// <summary>
    /// Automated smoke playthrough with screenshots. Does nothing unless the player is launched
    /// with "--playtest &lt;absolute output folder&gt;". It clicks through a new run in Zeusonia (main
    /// menu, map, fights, reward, event, merchant, pause menu, save and Continue, and Chronus's
    /// bonus page when the run ends),
    /// saves a numbered screenshot at each screen, and writes report.md with the checks it ran
    /// and every error the game logged. Compiled only in the Editor and development builds.
    /// </summary>
    public partial class PlaytestDriver : MonoBehaviour
    {
        // Seconds of real time before the run is abandoned.
        float TimeLimit => botLoops > 0 ? 3000f : 900f;
        const int FirstFightTurns = 8;

        string outDir;
        int shotIndex;
        bool autoAdvance;
        // The first region of the chain (the prologue), for building a save catalog.
        MapData firstMap;
        float nextAdvance;
        readonly StringBuilder log = new StringBuilder();
        readonly List<string> checks = new List<string>();
        readonly List<string> errors = new List<string>();
        int failures;
        bool finished;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var dir = Arg("--playtest");
            if (string.IsNullOrEmpty(dir)) return;
            Application.runInBackground = true; // keep playing when the window isn't focused
            var go = new GameObject(nameof(PlaytestDriver));
            DontDestroyOnLoad(go);
            var driver = go.AddComponent<PlaytestDriver>();
            driver.outDir = dir;
            int.TryParse(Arg("--playtest-bot"), out driver.botLoops);
        }

        static string Arg(string key)
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == key) return args[i + 1];
            return null;
        }

        void Awake() => Application.logMessageReceived += OnLog;
        void OnDestroy() => Application.logMessageReceived -= OnLog;

        void OnLog(string message, string stackTrace, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
            string first = stackTrace?.Split('\n').FirstOrDefault(l => l.Trim().Length > 0) ?? "";
            errors.Add($"[{SceneManager.GetActiveScene().name}] {type}: {message} ({first.Trim()})");
        }

        void Update()
        {
            // Story text waits for a click; press "continue" every 1.5 s while allowed.
            if (autoAdvance && Time.unscaledTime >= nextAdvance)
            {
                StoryOverlay.PlaytestAdvance = true;
                nextAdvance = Time.unscaledTime + 1.5f;
            }
            if (!finished && Time.realtimeSinceStartup > TimeLimit)
            {
                Fail($"time limit of {TimeLimit:0} s reached; run abandoned");
                Finish();
            }
        }

        IEnumerator Start()
        {
            Directory.CreateDirectory(outDir);
            Screen.SetResolution(1280, 720, FullScreenMode.Windowed);
            Note($"Playtest started {DateTime.Now:yyyy-MM-dd HH:mm}, {Screen.width}x{Screen.height}");
            yield return botLoops > 0 ? BotPlay() : Play();
            Finish();
        }

        // ------------------------------------------------------------------
        // The run
        // ------------------------------------------------------------------

        IEnumerator Play()
        {
            yield return Until(() => FindFirstObjectByType<MainMenuController>() != null, 15f, "main menu loads");
            yield return Wait(1.5f);
            yield return Shot("main-menu");
            Check(!RunStarter.CanContinue, "fresh profile: Continue has no save to load");
            firstMap = FindFirstObjectByType<RunStarter>().startingMap;
            string logLine = PlaytestLog.Line("fight", new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc), ("enemy", "Zeus \"the\" King"), ("won", true), ("cards", new[] { "Slash", "Rotate" }));
            Check(logLine.StartsWith("{\"event\":\"fight\",\"utc\":\"2026-01-02T03:04:05Z\"") && logLine.Contains("\"enemy\":\"Zeus \\\"the\\\" King\"")
                  && logLine.EndsWith("\"won\":true,\"cards\":[\"Slash\",\"Rotate\"]}"), $"a playtest log line is one JSON object ({logLine})");
            long logBefore = File.Exists(PlaytestLog.FilePath) ? new FileInfo(PlaytestLog.FilePath).Length : 0;
            logSizeAtStart = logBefore;
            SaveRecovery();
            // Exact numbers are checked below: enemies aim plainly except in the Tactics check.
            Aeternal.Enemies.EnemyController.TacticsEnabled = false;
            // Bonuses outlive runs: start each playtest from the same three, one level each, so the
            // run can show them at work (starting gold, max health, Divine Focus).
            var chronusAtStart = ChronusProgress.Current;
            chronusAtStart.Reset();
            chronusAtStart.Bank(8);
            foreach (var kind in new[] { ChronusBonusKind.MaxHealth, ChronusBonusKind.StartingGold, ChronusBonusKind.DivineFocus })
                Check(chronusAtStart.TryUpgrade(chronusAtStart.Bonuses.FirstOrDefault(b => b.kind == kind)), $"a first level of Chronus's {kind} bonus is bought");

            Check(Click("New Game"), "click New Game");
            yield return Wait(0.6f);
            yield return Shot("new-game-choices");
            yield return Tutorial();
            Check(Click("Skip Prologue"), "click Skip Prologue");

            autoAdvance = true;
            yield return Until(() => MapView() != null, 20f, "region map loads");
            yield return Wait(2.5f);
            yield return Shot("opening-narration");
            yield return Until(() => MapView() != null && !MapView().Busy, 60f, "opening narration finishes");
            var run = RunManager.Instance;
            Check(run != null && run.HasActiveRun, "a run is active");
            if (run == null) yield break;
            Note($"Region {run.CurrentMap.regionName}: HP {run.CarriedHealth}, gold {run.Gold}, Aether {run.Aether}, deck {run.RunDeck.Count}");
            yield return Wait(0.5f);
            yield return Shot("map-start");

            Check(!FindObjectsByType<Button>(FindObjectsSortMode.None).Any(b => Label(b).StartsWith("Shift")),
                  "the map has no Shift page button (Aether is spent on Chronus's page)");
            Check(run.Gold > 0 && run.Gold == ChronusProgress.Current.Total(ChronusBonusKind.StartingGold),
                  $"the run starts with Chronus's gold bonus ({run.Gold})");

            // The generated map: sound, a varied first floor, route information on its nodes.
            Check(run.Map.IsSound(), "every node of the generated map is reachable and leads to the boss");
            var openers = run.Map.Floor(0).Where(n => n.type == MapNodeType.Enemy).Select(n => n.encounter).ToList();
            Check(openers.Count < 2 || openers.Distinct().Count() > 1,
                  $"the first floor offers different enemies ({string.Join(", ", openers.Select(e => e.displayName))})");
            var firstNode = run.Map.Floor(0).First();
            string nodeInfo = MapView().NodeInfo(firstNode);
            Check(nodeInfo.Contains(firstNode.encounter.displayName) && nodeInfo.Contains("Health") && nodeInfo.Contains("Reward"),
                  "a fight node's route information names the enemy, its health and the reward");
            var hover = FindObjectsByType<HoverInfo>(FindObjectsSortMode.None).FirstOrDefault(h => h.name == $"Node {firstNode.id}");
            Check(hover != null, "map nodes show their route information on hover");
            if (hover != null)
            {
                hover.onEnter();
                yield return Wait(0.4f);
                yield return Shot("map-node-info");
                hover.onExit();
            }
            Check(run.CurrentMap.SealedShiftHint == "Defeat Zeus to reclaim thunder",
                  $"Zeusonia says what unseals Divine Shift ('{run.CurrentMap.SealedShiftHint}')");

            // A renamed game finds its old saves: files are copied where the new folder has none.
            string oldFolder = Path.Combine(Application.temporaryCachePath, "migrate-old"), newFolder = Path.Combine(Application.temporaryCachePath, "migrate-new");
            foreach (string folder in new[] { oldFolder, newFolder })
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
                Directory.CreateDirectory(folder);
            }
            File.WriteAllText(Path.Combine(oldFolder, "run.json"), "old run");
            File.WriteAllText(Path.Combine(oldFolder, "run.json.bak"), "old run backup");
            File.WriteAllText(Path.Combine(oldFolder, "chronus.json"), "old chronus");
            File.WriteAllText(Path.Combine(newFolder, "chronus.json"), "new chronus");
            int migrated = SaveMigration.Migrate(oldFolder, newFolder);
            Check(migrated == 2 && File.ReadAllText(Path.Combine(newFolder, "run.json")) == "old run" && File.Exists(Path.Combine(newFolder, "run.json.bak")),
                  $"save migration carries the run and its backup over ({migrated} files)");
            Check(File.ReadAllText(Path.Combine(newFolder, "chronus.json")) == "new chronus" && File.Exists(Path.Combine(oldFolder, "run.json")),
                  "save migration never replaces a save the new folder has, and leaves the old folder alone");
            Check(SaveMigration.Migrate(oldFolder, newFolder) == 0, "a second migration copies nothing");
            Directory.Delete(oldFolder, true);
            Directory.Delete(newFolder, true);
            Check(run.CurrentMap.battleMusic == Aeternal.Audio.MusicTrack.BattleZeusonia && Aeternal.Audio.GameAudio.Wanted == Aeternal.Audio.MusicTrack.Map,
                  $"Zeusonia has its own battle theme, and its map plays the road theme ({Aeternal.Audio.GameAudio.Wanted})");
            var tracks = ((Aeternal.Audio.MusicTrack[])Enum.GetValues(typeof(Aeternal.Audio.MusicTrack))).Where(t => t != Aeternal.Audio.MusicTrack.None).ToList();
            var rendered = tracks.Select(t => Aeternal.Audio.ChipSynth.RenderMusic(t)).ToList();
            // Two tracks are the same if their first second of samples matches.
            string Print(float[] samples) => string.Join(",", samples.Skip(2000).Take(Aeternal.Audio.ChipSynth.SampleRate).Where((_, i) => i % 400 == 0).Select(v => v.ToString("0.000")));
            Check(rendered.All(r => r.Length > Aeternal.Audio.ChipSynth.SampleRate * 8 && r.Any(v => Mathf.Abs(v) > 0.05f))
                  && rendered.Select(Print).Distinct().Count() == tracks.Count, $"all {tracks.Count} music tracks render, and no two are the same");

            // Settings: shake and flash levels cycle and scale the effects.
            int shake = GameSettings.ShakeLevel;
            GameSettings.CycleShake();
            Check(GameSettings.ShakeLevel != shake, "the screen shake setting changes when cycled");
            GameSettings.CycleShake();
            GameSettings.CycleShake();
            Check(GameSettings.ShakeLevel == shake, "the screen shake setting returns after three steps (Full, Low, Off)");
            bool reduced = GameSettings.ReducedFlashing;
            GameSettings.ToggleFlashing();
            Check(GameSettings.ReducedFlashing != reduced && (GameSettings.FlashScale < 1f) == GameSettings.ReducedFlashing,
                  "reduced flashing switches on and off and dims the flashes");
            GameSettings.ToggleFlashing();

            yield return ClimbRegion(true);
            yield return Shot("map-before-boss");

            yield return SaveAndContinue();

            // Level 2: beat Zeus, take his blessing, on to Atlantis.
            yield return BossFight("Zeus");
            yield return Until(() => MapView() != null && RunManager.Instance != null && RunManager.Instance.HasActiveRun
                                     && RunManager.Instance.CurrentMap.regionName == "Atlantis", 90f, "after Zeus's blessing, Atlantis loads");
            run = RunManager.Instance;
            if (run == null || !run.HasActiveRun || run.CurrentMap.regionName != "Atlantis") yield break;
            yield return Wait(2.5f);
            yield return Shot("atlantis-narration");
            yield return Until(() => MapView() != null && !MapView().Busy, 60f, "Atlantis opening narration finishes");
            Check(run.UnlockedDecks.Any(d => d.deckId == "Zeus"), "the Zeus deck is awakened in Atlantis");
            Check(run.CurrentMap.battleMusic == Aeternal.Audio.MusicTrack.BattleAtlantis && Aeternal.Audio.GameAudio.Wanted == Aeternal.Audio.MusicTrack.MapAtlantis,
                  $"Atlantis has its own battle and map themes ({run.CurrentMap.battleMusic}, playing {Aeternal.Audio.GameAudio.Wanted})");
            Check(run.RunDeck.Count > 0, $"the deck carries over into Atlantis ({run.RunDeck.Count} cards)");
            Note($"Region {run.CurrentMap.regionName}: {State(run)}, Zeus deck {run.CardsIn(run.UnlockedDecks.First()).Count} cards");
            yield return Wait(0.5f);
            yield return Shot("atlantis-map");

            Call(MapView(), "ShowDeck");
            yield return Wait(0.8f);
            var deckView = FindFirstObjectByType<CardGridPanel>();
            var titles = deckView != null ? deckView.GetComponentsInChildren<TMP_Text>().Select(t => t.text).ToList() : new List<string>();
            Check(titles.Any(t => t.StartsWith("Zeus deck")) && titles.Any(t => t.StartsWith("Steampunk deck")),
                  "View Deck shows the starting deck and the awakened Zeus deck");
            yield return Shot("atlantis-view-deck");
            Click("Close");
            yield return Wait(0.5f);

            yield return ClimbRegion(false, "poseidon");
            yield return Shot("atlantis-before-boss");

            // Level 3: beat Poseidon, take his blessing, on to Hephaestia.
            yield return BossFight("Poseidon");
            yield return ArriveIn("Hephaestia", "Poseidon");
            run = RunManager.Instance;
            if (run == null || !run.HasActiveRun || run.CurrentMap.regionName != "Hephaestia") yield break;
            Check(run.UnlockedDecks.Any(d => d.deckId == "Zeus") && run.UnlockedDecks.Any(d => d.deckId == "Poseidon"),
                  "the Zeus and Poseidon decks are awakened in Hephaestia");
            Check(run.CollectsStormShards && run.CurrentMap.ShardName == "Forge Ember", "Hephaestia's sealed cards are Forge Embers");
            yield return ClimbRegion(false, "fire");
            yield return Shot("hephaestia-before-boss");

            // Level 4: beat Hephaestus, take his blessing, down into the Abyss.
            yield return BossFight("Hephaestus");
            yield return ArriveIn("The Abyss", "Hephaestus");
            run = RunManager.Instance;
            if (run == null || !run.HasActiveRun || run.CurrentMap.regionName != "The Abyss") yield break;
            Check(new[] { "Zeus", "Poseidon", "Hephaestus" }.All(id => run.UnlockedDecks.Any(d => d.deckId == id)),
                  $"all three god decks are awakened in the Abyss ({string.Join(", ", run.UnlockedDecks.Select(d => $"{d.deckId} {run.CardsIn(d).Count}"))})");
            Check(!run.CollectsStormShards, "the Abyss has no sealed deck to collect for");
            yield return ClimbRegion(false, "abyss");
            yield return Shot("abyss-before-boss");
            ThanatosSave(run);
            int carried = RunManager.Instance != null ? RunManager.Instance.Aether : 0;
            yield return BossFight("Thanatos");
            yield return ChronusPage(carried);
            yield return Until(() => MapView() != null && RunManager.Instance != null && RunManager.Instance.HasActiveRun
                                     && RunManager.Instance.CurrentMap.regionName == "Zeusonia", 60f,
                               "after Chronus's page, the loop starts a new run on the Zeusonia map");
            run = RunManager.Instance;
            if (run == null || !run.HasActiveRun) yield break;
            yield return Until(() => MapView() != null && !MapView().Busy, 60f, "the new loop's opening narration finishes");
            Check(run.Gold == ChronusProgress.Current.Total(ChronusBonusKind.StartingGold) && run.Aether == 0
                  && run.UnlockedDecks.Count == 0 && run.CarriedHealth < 0,
                  $"the new loop starts fresh: {State(run)}, no god decks");
            yield return Shot("next-loop-map");

            // Defeat ends a run too: die in the new loop's first fight.
            var first = Prefer(run.AvailableNodes());
            Call(MapView(), "Choose", first);
            CombatManager fight = null;
            yield return Until(() => (fight = FindFirstObjectByType<CombatManager>()) != null
                                     && fight.deckManager != null && fight.deckManager.hand.Count > 0, 30f, "the new loop's first fight starts");
            if (fight == null) yield break;
            yield return Wait(4f);
            int banked = ChronusProgress.Current.Aether;
            string killer = fight.enemy.displayName;
            fight.playerHealth.Kill();
            yield return Wait(2.5f);
            yield return Shot("defeat");
            Check(Click("Continue"), "the defeat panel offers Continue");
            RunSummaryPanel lostPage = null;
            yield return Until(() => (lostPage = FindFirstObjectByType<RunSummaryPanel>()) != null, 20f, "after a defeat, the run summary opens");
            if (lostPage != null)
            {
                yield return Wait(0.8f);
                var lost = RunManager.LastRun;
                Check(lostPage.Title == RunSummaryPanel.DefeatTitle && lost != null && !lost.victory && !lost.firstClear, $"the lost run is headed '{lostPage.Title}'");
                Check(lostPage.Rows.Any(r => r.Key == "Defeated By" && r.Value == killer), $"the summary names what ended the run ({lost?.defeatedBy})");
                Check(lost != null && lost.regionsCleared == 0 && lost.enemiesDefeated == 0, "a new loop's summary starts from zero, not from the last run");
                yield return Shot("run-summary-defeat");
                Check(Click(RunSummaryPanel.ContinueLabel), "the defeat summary goes on to Chronus");
            }
            yield return Until(() => FindFirstObjectByType<ChronusPanel>() != null, 20f, "after the defeat summary, Chronus's bonus page opens");
            Check(!RunManager.Instance.HasActiveRun && ChronusProgress.Current.Aether == banked,
                  "the lost run is over and banked no Aether (none was earned)");
            yield return Wait(0.8f);
            yield return Shot("chronus-page-after-defeat");
            Check(Click("Begin the Next Loop"), "click Begin the Next Loop after the defeat");
            yield return Until(() => MapView() != null && RunManager.Instance.HasActiveRun
                                     && RunManager.Instance.CurrentMap.regionName == "Zeusonia", 60f,
                               "after a defeat, the loop starts again on the Zeusonia map");
            yield return Until(() => MapView() != null && !MapView().Busy, 60f, "the loop's opening narration finishes again");
            RunManager.Instance.ResetRun(); // leave no save behind for the next playtest
        }

        /// <summary>After a god's blessing: the next region's map loads and its narration plays out.</summary>
        IEnumerator ArriveIn(string region, string god)
        {
            yield return Until(() => MapView() != null && RunManager.Instance != null && RunManager.Instance.HasActiveRun
                                     && RunManager.Instance.CurrentMap.regionName == region, 90f, $"after {god}'s blessing, {region} loads");
            var run = RunManager.Instance;
            if (run == null || !run.HasActiveRun || run.CurrentMap.regionName != region) yield break;
            string slug = region.ToLowerInvariant().Replace(' ', '-');
            yield return Wait(2.5f);
            yield return Shot($"{slug}-narration");
            yield return Until(() => MapView() != null && !MapView().Busy, 60f, $"{region}'s opening narration finishes");
            Check(run.RunDeck.Count > 0 && run.CarriedHealth > 0, $"deck and health carry over into {region}");
            Note($"Region {run.CurrentMap.regionName}: {State(run)}, decks {string.Join(", ", run.UnlockedDecks.Select(d => $"{d.deckId} {run.CardsIn(d).Count}"))}");
            yield return Wait(0.5f);
            yield return Shot($"{slug}-map");
        }

        /// <summary>
        /// The run has ended: Chronus's page opens by itself with the run's Aether banked. Buys
        /// what it can, checks the level and the Aether, and leaves with Continue.
        /// </summary>
        long logSizeAtStart;

        IEnumerator ChronusPage(int carriedBeforeBoss)
        {
            RunSummaryPanel summary = null;
            yield return Until(() => (summary = FindFirstObjectByType<RunSummaryPanel>()) != null, 120f,
                               "after the last region is cleared, the run summary opens by itself");
            if (summary != null)
            {
                yield return Wait(0.8f);
                var won = RunManager.LastRun;
                string log = File.Exists(PlaytestLog.FilePath) ? File.ReadAllText(PlaytestLog.FilePath) : "";
                log = log.Length > logSizeAtStart ? log.Substring((int)logSizeAtStart) : "";
                Check(log.Contains("\"event\":\"fight\"") && log.Contains("\"enemy\":\"Zeus\"") && log.Contains("\"event\":\"run\",") && log.Contains("\"outcome\":\"won\""),
                      $"the playtest log recorded the fights and the won run ({log.Split('\n').Length - 1} lines)");
                Check(summary.Title == RunSummaryPanel.VictoryTitle, $"the won run is headed '{summary.Title}'");
                Check(won != null && won.victory && won.firstClear, "the win is recorded as the profile's first");
                Check(won != null && won.regionsCleared == 4 && won.regionsTotal == 4, $"the summary counts four regions cleared of four ({won?.regionsCleared} / {won?.regionsTotal})");
                Check(won != null && won.bossesDefeated == 4 && won.enemiesDefeated > 4, $"the summary counts the enemies ({won?.enemiesDefeated}) and bosses ({won?.bossesDefeated})");
                Check(won != null && won.cardsPlayed > 0 && won.shifts > 0 && won.damageDealt > 0 && won.seconds > 60f,
                      $"the summary counts cards ({won?.cardsPlayed}), Shifts ({won?.shifts}), damage ({won?.damageDealt}) and time ({won?.Duration})");
                Check(summary.Rows.Any(r => r.Key == "Final Decks" && r.Value.Contains("Zeus")), "the summary lists the final decks");
                yield return Shot("run-summary-victory");
                Check(Click(RunSummaryPanel.ContinueLabel), "the summary goes on to Chronus");
            }
            yield return Until(() => FindFirstObjectByType<ChronusPanel>() != null, 20f,
                               "after the summary, Chronus's bonus page opens");
            if (FindFirstObjectByType<ChronusPanel>() == null) yield break;
            yield return Wait(0.8f);
            var chronus = ChronusProgress.Current;
            var run = RunManager.Instance;
            Check(run != null && !run.HasActiveRun, "the run is over while Chronus's page is open");
            Check(chronus.Aether > carriedBeforeBoss, $"the run's Aether is banked ({chronus.Aether}, {carriedBeforeBoss} before the boss)");
            Check(chronus.Bonuses.Count == 4, $"Chronus offers the four bonuses of the chart ({chronus.Bonuses.Count})");
            yield return Shot("chronus-page");

            int levelsBefore = chronus.Bonuses.Sum(b => chronus.Level(b));
            int bought = 0;
            while (bought < 12)
            {
                int aether = chronus.Aether;
                var bonus = chronus.Bonuses.FirstOrDefault(b => chronus.NextCost(b) >= 0 && chronus.NextCost(b) <= aether);
                if (bonus == null) break;
                int level = chronus.Level(bonus), cost = chronus.NextCost(bonus);
                var row = FindFirstObjectByType<ChronusPanel>().transform.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == bonus.id);
                var button = row != null ? row.GetComponentInChildren<Button>() : null;
                if (button == null || !button.interactable) { Fail($"{bonus.title}: no Upgrade button to press"); break; }
                button.onClick.Invoke();
                yield return Wait(0.3f);
                Check(chronus.Level(bonus) == level + 1 && chronus.Aether == aether - cost,
                      $"upgrading {bonus.title}: level {level} -> {chronus.Level(bonus)}, -{cost} Aether");
                bought++;
            }
            Check(bought > 0, $"bought {bought} bonus level(s); {chronus.Aether} Aether kept for the next loop");
            Check(!FindObjectsByType<Button>(FindObjectsSortMode.None).Any(b => b.interactable && Label(b).StartsWith("Upgrade")),
                  "no Upgrade button stays pressable without the Aether for it");
            yield return Shot("chronus-page-bought");

            var saved = ChronusSave.Read();
            Check(saved != null && saved.aether == chronus.Aether && saved.levels.Sum(l => l.level) == levelsBefore + bought,
                  "Chronus's bonuses and the unspent Aether are saved");
            Check(Click("Begin the Next Loop"), "click Begin the Next Loop on Chronus's page");
        }

        /// <summary>
        /// Climbs the region's map to the boss floor, preferring the merchant, then elites. In
        /// Level 1 the first fight runs the long checks; in Atlantis the first fight tests
        /// Poseidon's cards and the elite or boss tests the coral walls.
        /// </summary>
        IEnumerator ClimbRegion(bool level1, string firstFightTest = null)
        {
            bool firstFight = true, sawShop = false, sawEvent = false, sawCorrosion = false;
            for (int step = 0; step < 8; step++)
            {
                var run = RunManager.Instance;
                var view = MapView();
                if (view == null) { Fail("map screen missing between nodes"); yield break; }
                var options = run.AvailableNodes();
                // In Atlantis the event comes first: it checks offering a card from the Zeus deck.
                var node = Prefer(options, eventFirst: !level1);
                if (node == null || node.type == MapNodeType.Boss)
                {
                    Note("Reached the boss floor.");
                    break;
                }
                Note($"Floor {node.floor + 1}: options {string.Join(", ", options.Select(o => o.type))}; taking {node.type}");
                // The map is random: make sure one Atlantis fight is against a corroding enemy.
                if (!level1 && !sawCorrosion && node.IsFight)
                {
                    var map = run.CurrentMap;
                    var corroding = (node.type == MapNodeType.Elite ? map.eliteEncounters : map.normalEncounters)
                        .FirstOrDefault(e => e.corrosiveAttackEvery > 0);
                    if (node.type != MapNodeType.Boss && node.encounter.corrosiveAttackEvery == 0 && corroding != null)
                        node.encounter = corroding;
                    sawCorrosion = node.encounter.corrosiveAttackEvery > 0;
                }
                Call(view, "Choose", node);

                if (node.IsFight)
                {
                    yield return Fight(level1 && firstFight, node.type, firstFight ? firstFightTest : null);
                    if (failures > 0 && RunManager.Instance == null) yield break;
                    firstFight = false;
                }
                else if (node.type == MapNodeType.Shop)
                {
                    yield return Shop();
                    sawShop = true;
                }
                else if (node.type == MapNodeType.Event)
                {
                    yield return RegionEvent();
                    sawEvent = true;
                }
                else
                {
                    yield return Wait(1.5f);
                    yield return Shot(node.type.ToString().ToLowerInvariant());
                }
                yield return Until(() => MapView() != null && !MapView().Busy, 30f, $"back on the map after {node.type}");
                yield return Wait(0.5f);
            }
            Check(sawShop, "the merchant was reached before the boss");
            if (!sawEvent) Note("No event node was taken on this map.");
        }

        /// <summary>
        /// The region's boss: the fight, a charged attack and coral walls if it has them, then
        /// the kill and the blessing narration (auto-advanced).
        /// </summary>
        IEnumerator BossFight(string boss)
        {
            var run = RunManager.Instance;
            var node = run != null ? run.AvailableNodes().FirstOrDefault(n => n.type == MapNodeType.Boss) : null;
            Check(node != null, $"the {boss} node is reachable");
            if (node == null) yield break;
            Call(MapView(), "Choose", node);
            CombatManager combat = null;
            yield return Until(() => (combat = FindFirstObjectByType<CombatManager>()) != null
                                     && combat.deckManager != null && combat.deckManager.hand.Count > 0, 30f, $"{boss} fight starts");
            if (combat == null) yield break;
            yield return Wait(9f); // intro dialogue, auto-advanced
            Check(combat.enemy != null && combat.enemy.name == boss, $"the boss is {boss} (got {combat.enemy?.name})");
            Check(!string.IsNullOrEmpty(run.CurrentEncounter.bossTitle), $"{boss} has an entrance title ('{run.CurrentEncounter.bossTitle}')");
            Check(Aeternal.Audio.GameAudio.Wanted == run.CurrentMap.bossMusic && run.CurrentMap.bossMusic != run.CurrentMap.battleMusic,
                  $"{boss}'s fight plays the region's boss theme ({Aeternal.Audio.GameAudio.Wanted})");
            yield return Shot($"fight-{boss.ToLowerInvariant()}");

            var encounter = run.CurrentEncounter;
            if (encounter != null && encounter.chargedAttackEvery > 0)
                yield return PlayUntilCharged(combat, encounter);

            combat.enemy.GetComponent<HealthComponent>().Kill();
            yield return Wait(3f);
            yield return Shot($"blessing-{boss.ToLowerInvariant()}");
        }

        /// <summary>
        /// Ends turns until the boss telegraphs its charged attack (every square but one): checks
        /// that the safe square is open ground and that coral, if any, never covers the player.
        /// </summary>
        IEnumerator PlayUntilCharged(CombatManager combat, EncounterData encounter)
        {
            var pos = combat.playerHealth.GetComponent<Aeternal.Player.PlayerPositioningComponent>();
            bool sawCharge = false, sawWall = false;
            for (int turn = 0; turn < encounter.chargedAttackEvery + 1 && !combat.IsGameOver; turn++)
            {
                // The charged blow is the one hitting harder than the boss's usual attacks.
                if (combat.enemy.baseDamage > encounter.baseDamage)
                {
                    sawCharge = true;
                    int safe = Enumerable.Range(0, 4).First(d => !combat.enemy.GetAttackDirections().Contains(d));
                    Check(!combat.Terrain.IsBlocked(safe) && safe != pos.facingIndex,
                          $"{encounter.chargedAttackName}: the safe square is open and not the one you stand on");
                    yield return Wait(2.4f); // let the banner show
                    yield return Shot($"{encounter.chargedAttackName.ToLowerInvariant().Replace(' ', '-')}");
                    break;
                }
                if (combat.Terrain.Count > 0 && !sawWall)
                {
                    sawWall = true;
                    Check(!combat.Terrain.IsBlocked(pos.facingIndex), "a coral wall never stands on the player's square");
                }
                combat.playerHealth.Heal(99);
                yield return EndTurn(combat);
            }
            Check(sawCharge, $"{encounter.displayName} telegraphs {encounter.chargedAttackName} by round {encounter.chargedAttackEvery}");
            if (encounter.terrainEvery > 0) Check(sawWall || combat.Terrain.Count > 0, $"{encounter.displayName} raises coral walls");
        }

        IEnumerator EndTurn(CombatManager combat)
        {
            var endTurn = FindFirstObjectByType<EndTurnButton>();
            var button = endTurn != null ? endTurn.GetComponent<Button>() : null;
            if (button == null) { Fail("End Turn button not found"); yield break; }
            button.onClick.Invoke();
            yield return Wait(3.5f);
        }

        /// <summary>
        /// Poseidon's cards on the battlefield, resolved straight through the card resolver: terrain
        /// behind the enemy, a stun that needs it, a blocked leap, two terrains collapsing into a
        /// water cage, the cage doubled and broken. The deck is still sealed in Atlantis, so this is
        /// the only place they are played.
        /// </summary>
        IEnumerator PoseidonCards(CombatManager combat)
        {
            var run = RunManager.Instance;
            var cards = run.CurrentMap.blessingDeck.defaultCards.Select(e => e.card)
                .Concat(run.CurrentMap.stormShardPool).Where(c => c != null).Distinct().ToList();
            CardData Get(string name) => cards.FirstOrDefault(c => c.name == name);
            var enemy = combat.enemy;
            var enemyHealth = enemy.GetComponent<HealthComponent>();
            var enemyStatus = enemy.GetComponent<Aeternal.Status.StatusManager>();
            var pos = combat.playerHealth.GetComponent<Aeternal.Player.PlayerPositioningComponent>();
            var terrain = combat.Terrain;
            enemyHealth.SetCurrentHealth(enemyHealth.GetMaxHealth());

            void Play(string name)
            {
                var card = Get(name);
                if (card == null) { Fail($"Poseidon card {name} not found"); return; }
                var ctx = new CardContext { caster = combat.playerHealth.gameObject, enemy = enemy.gameObject, startSquare = pos.facingIndex };
                foreach (var effect in card.effects) combat.cardResolver.ResolveEffect(effect, ctx, combat.deckManager);
            }

            int behind = (pos.facingIndex + 2) % 4;
            int hp = enemyHealth.getHealth;
            var wave = Get("Hidden Wave");
            if (wave != null)
            {
                // Hovering it shows a faint wall where the terrain would rise.
                Aeternal.FX.CardPlayPreview.Show(this, wave);
                yield return Wait(0.4f);
                var seen = Aeternal.FX.CardPlayPreview.Current;
                Check(seen != null && seen.wallSquare == behind && seen.enemyHealthLoss == 5,
                      $"Hidden Wave's preview: terrain on square {seen?.wallSquare} (behind the enemy: {behind}), {seen?.enemyHealthLoss} damage");
                yield return Shot("card-preview-wall");
                Aeternal.FX.CardPlayPreview.Hide(this);
            }
            Play("Hidden Wave");
            Check(terrain.IsBlocked(behind) && enemyHealth.getHealth == hp - 5, "Hidden Wave: 5 damage and terrain behind the enemy");
            yield return Wait(0.6f);
            yield return Shot("poseidon-terrain");

            Play("Wave Push");
            Check(enemyStatus.HasStatusBehavior(StatusEffectBehavior.Blackout), "Wave Push stuns the enemy when terrain stands behind it");
            enemyStatus.RemoveAllStatuses();

            int at = pos.facingIndex;
            Play("Trident Strike");
            Check(pos.facingIndex == at, "terrain on the far side blocks Trident Strike's leap");

            Play("Ocean Block");
            Check(pos.facingIndex == (at + 1) % 4, "Ocean Block moves you clockwise");
            Check(terrain.Count == 0 && enemyStatus.HasStatusBehavior(StatusEffectBehavior.Caged),
                  "two terrains collapse into a water cage around the enemy");

            Play("Suffocation");
            var cage = enemyStatus.GetStatusByBehavior(StatusEffectBehavior.Caged);
            Check(cage != null && cage.remainingRounds == 2, $"Suffocation doubles the cage (rounds: {cage?.remainingRounds})");
            yield return Wait(0.6f);
            yield return Shot("water-cage");

            enemyHealth.SetCurrentHealth(enemyHealth.GetMaxHealth());
            hp = enemyHealth.getHealth;
            Play("Breakout");
            Check(!enemyStatus.HasStatusBehavior(StatusEffectBehavior.Caged) && enemyHealth.getHealth == hp - 12,
                  $"Breakout ends the cage for 6 damage per round left ({hp - enemyHealth.getHealth})");

            // A cage left to run: 5 damage at the first round end.
            enemyHealth.SetCurrentHealth(enemyHealth.GetMaxHealth());
            Play("Water Cage");
            hp = enemyHealth.getHealth;
            combat.playerHealth.Heal(99);
            yield return EndTurn(combat);
            Check(enemyHealth.getHealth <= hp - 5, $"the water cage deals 5 damage at round end ({hp - enemyHealth.getHealth})");
            enemyStatus.RemoveAllStatuses();
            terrain.ClearAll();
        }

        static RegionMapView MapView() => FindFirstObjectByType<RegionMapView>();

        /// <summary>
        /// New Game at the prologue: its first fight is the guided one (UI/GuidedFight). Waits out the
        /// story intro, then plays the lesson: other cards and End Turn are held, the guide card
        /// previews a safe landing and resolves at once, the enemy misses, Chronus speaks, the
        /// second turn is free; skips there and checks the fight is handed back; then the prologue's
        /// Thanatos (DeathsReach) and back to the New Game choices.
        /// </summary>
        IEnumerator Tutorial()
        {
            Check(Click("Prologue"), "click Prologue");
            autoAdvance = true;
            GuidedFight guide = null;
            yield return Until(() => (guide = FindFirstObjectByType<GuidedFight>()) != null
                && FindFirstObjectByType<GuardButton>() != null, 30f, "the prologue's first fight loads with the guided fight");
            var run = RunManager.Instance;
            Check(SceneManager.GetActiveScene().name == run.combatSceneName && run.HasActiveRun && run.ClearedCount == 0,
                  $"the guide runs in the prologue's own first fight ({SceneManager.GetActiveScene().name}, {run.CurrentEncounter?.displayName})");
            yield return Until(() => guide.CurrentStage == GuidedFight.Stage.Escape, 90f, "after the fight's story intro, the escape step shows");
            yield return Wait(1f);
            var combat = FindFirstObjectByType<CombatManager>();
            var hand = combat.deckManager.hand;
            var pos = combat.playerHealth.GetComponent<Aeternal.Player.PlayerPositioningComponent>();
            int from = pos.facingIndex, health = combat.playerHealth.getHealth;
            bool Moves(CardData c) => c.effects.Any(e => e != null && e.effectType == EffectType.Move);
            Check(guide.GuideCard != null && hand.Contains(guide.GuideCard), $"guided fight: the opening hand holds the guide card ({guide.GuideCard?.name})");
            var aim = combat.enemy.GetAttackDirections();
            Check(aim.Count == 1 && aim[0] == from, $"guided fight: the enemy aims at the player's square alone (square {from}; aimed at {string.Join(",", aim)})");
            yield return Shot("tutorial-first-step");
            var guard = FindFirstObjectByType<GuardButton>();
            Check(guard != null && !guard.GetComponent<Button>().interactable, "guided fight: the Guard button is greyed out during the escape step");
            Check(!combat.CanGuard && !combat.Guard(), "guided fight: Guard can't be used during the escape step (button or X)");

            int inHand = hand.Count;
            HandCards().First(c => c.card != guide.GuideCard).OnClickPlayCard();
            Click("End Turn");
            yield return Wait(0.5f);
            Check(hand.Count == inHand && combat.turnManager.currentState == TurnState.PlayerPhase && guide.CurrentStage == GuidedFight.Stage.Escape,
                  "guided fight: any other card and End Turn are held back until the escape is made");
            yield return Shot("tutorial-held-back");

            var guideUI = HandCards().First(c => c.card == guide.GuideCard);
            guideUI.OnPointerEnter(null);
            yield return Wait(0.6f);
            var seen = CardPlayPreview.Current;
            Check(seen != null && seen.Moves && !seen.attacked && seen.enemyHealthLoss > 0 && guide.PromptText.Contains("Green means safe"),
                  $"guided fight: hovering the guide card previews a safe landing and the hit (to square {seen?.toSquare}, attacked {seen?.attacked}, -{seen?.enemyHealthLoss})");
            yield return Shot("tutorial-preview");
            guideUI.OnClickPlayCard();
            yield return Until(() => guide.CurrentStage == GuidedFight.Stage.EndTurn && hand.Count == inHand - 1 && pos.facingIndex != from, 5f,
                               "guided fight: the guide card resolves at once (no Next click) and the player has moved");
            if (guideUI != null) guideUI.OnPointerExit(null);
            yield return Wait(0.8f);
            yield return Shot("tutorial-end-turn-step");
            var mover = HandCards().FirstOrDefault(c => Moves(c.card) && c.card.costAP <= combat.playerResources.currentAP);
            if (mover != null)
            {
                int before = hand.Count;
                mover.OnClickPlayCard();
                yield return Wait(0.4f);
                Check(hand.Count == before, $"guided fight: movement cards ({mover.card.name}) are held on the safe square");
            }

            Check(Click("End Turn"), "guided fight: End Turn");
            yield return Until(() => guide.PromptText.Contains("already seen"), 10f, "guided fight: after the enemy's strike, Chronus's line shows");
            Check(combat.playerHealth.getHealth == health, $"guided fight: the enemy's blow misses ({combat.playerHealth.getHealth} of {health} HP)");
            yield return Shot("tutorial-chronus-line");
            yield return Until(() => guide.CurrentStage == GuidedFight.Stage.Free, 15f, "guided fight: the second turn is the player's own");
            yield return Wait(0.5f);
            Check(hand.Any(Moves) && combat.CanGuard, "guided fight: the second turn has a movement card in hand and Guard unlocked");
            yield return Shot("tutorial-free-turn");

            Check(Click("Skip Tutorial"), "click Skip Tutorial");
            yield return Wait(0.5f);
            Check(FindFirstObjectByType<GuidedFight>() == null && CardUI.PlayInterceptor == null && EndTurnButton.EndTurnInterceptor == null
                  && combat.CanGuard && !combat.IsGameOver,
                  "skipping the tutorial hands the fight back: no prompt, cards, End Turn and Guard unlocked, the fight goes on");
            yield return Shot("tutorial-skipped");
            yield return ShiftLessonCheck(run);
            yield return DeathsReach(run);

            run.ResetRun();
            SceneManager.LoadScene("MainMenu");
            yield return Until(() => FindFirstObjectByType<MainMenuController>() != null, 15f, "back to the main menu");
            yield return Wait(1f);
            Check(Click("New Game"), "click New Game again");
            yield return Wait(0.6f);
        }

        /// <summary>
        /// The prologue's second fight teaches Divine Shift: a prompt on the player's turn until
        /// they Shift, and the Shift itself hurts the enemy as its forecast said.
        /// </summary>
        IEnumerator ShiftLessonCheck(RunManager run)
        {
            run.SelectEncounter(1);
            run.LoadCombat();
            yield return Wait(1f);
            CombatManager combat = null;
            yield return Until(() => (combat = FindFirstObjectByType<CombatManager>()) != null && combat.enemy != null
                                     && combat.deckManager != null && combat.deckManager.hand.Count > 0, 30f, "the prologue's second fight starts");
            if (combat == null) yield break;
            Check(!string.IsNullOrEmpty(run.CurrentEncounter.shiftLesson), $"the prologue's second fight ({run.CurrentEncounter.displayName}) carries the Divine Shift lesson");
            ShiftLesson lesson = null;
            yield return Until(() => { Click("Skip Tutorial"); return (lesson = FindFirstObjectByType<ShiftLesson>()) != null && lesson.PromptText.Length > 0; },
                               40f, "the Divine Shift lesson shows on the player's turn");
            if (lesson == null) yield break;
            yield return Wait(0.5f);
            yield return Shot("shift-lesson");
            var foe = combat.enemy.GetComponent<HealthComponent>();
            int before = foe.getHealth, expected = combat.ShiftForecast().enemyHealthLoss;
            combat.ShiftNext();
            yield return Wait(1.2f);
            Check(lesson.Learned, "after the first Shift the lesson is learned");
            Check(expected > 0 && before - foe.getHealth == expected, $"the lesson's Shift hurts the enemy as forecast ({before} to {foe.getHealth}, forecast {expected})");
            Check(run.Stats.shifts > 0, $"the run counts the Shift ({run.Stats.shifts})");
            yield return Shot("shift-lesson-done");
        }

        /// <summary>
        /// The prologue's Thanatos (the fight the story has the player lose): it is saved under its
        /// own id, and once Death's Reach is readied a card's forecast promises no way out: Dodge
        /// has no effect, a shield does not save the player, statuses do not stick and the enemy
        /// cannot be killed.
        /// </summary>
        IEnumerator DeathsReach(RunManager run)
        {
            run.SelectEncounter(run.CurrentMap.encounters.Count - 1);
            run.LoadCombat();
            yield return Wait(1f);
            CombatManager combat = null;
            yield return Until(() => (combat = FindFirstObjectByType<CombatManager>()) != null && combat.enemy != null
                                     && combat.deckManager != null && combat.deckManager.hand.Count > 0, 30f, "the prologue's Thanatos fight starts");
            if (combat == null) yield break;
            yield return Wait(9f); // intro dialogue, auto-advanced
            Click("Skip Tutorial"); // the run has cleared nothing, so the guided slides attach here too
            yield return Wait(0.5f);
            var encounter = run.CurrentEncounter;
            Check(encounter.scriptedDeath && run.Capture(true).currentEncounter == "thanatos",
                  $"the prologue's Thanatos is saved by its id (saved as '{run.Capture(true).currentEncounter}')");
            Check(!EncounterStoryDirector.DeathBlowArmed, "before Thanatos enrages, his killing blow is not flagged as readied");

            var enemyHealth = combat.enemy.GetComponent<HealthComponent>();
            enemyHealth.SetCurrentHealth(Mathf.Max(2, Mathf.FloorToInt(enemyHealth.GetMaxHealth() * encounter.scriptedDeathHealthFraction) - 1));
            yield return Until(() => EncounterStoryDirector.DeathBlowArmed, 10f, "Thanatos readies Death's Reach once he is hurt enough");
            yield return Wait(8f); // the banner and his line
            enemyHealth.SetCurrentHealth(2);

            var player = combat.playerHealth.gameObject;
            int health = combat.playerHealth.getHealth;
            var cards = UnityEngine.Resources.FindObjectsOfTypeAll<CardData>();
            CardForecast For(CardData card) => CardForecast.For(card, player, combat.enemy.gameObject, BattlefieldTerrain.Current);
            bool Status(CardData c, EffectTarget on, bool dodge) => c.effects.Any(e => e != null && e.effectType == EffectType.ApplyStatus
                && e.target == on && e.statusEffectData != null && (e.statusEffectData.behavior == StatusEffectBehavior.Dodge) == dodge);

            var dodgeCard = cards.FirstOrDefault(c => Status(c, EffectTarget.Self, true));
            Check(dodgeCard != null, "a Dodge card exists to forecast against Death's Reach");
            if (dodgeCard != null)
            {
                var f = For(dodgeCard);
                Check(f.inevitable && f.attacked && f.incoming == health && !f.givesDodge && f.selfNotes.Contains("DODGE HAS NO EFFECT"),
                      $"Death's Reach: {dodgeCard.name} forecasts no escape (inevitable {f.inevitable}, incoming {f.incoming} of {health} HP, notes: {string.Join(", ", f.selfNotes)})");
            }
            var shieldCard = cards.FirstOrDefault(c => c.effects.Any(e => e != null && e.effectType == EffectType.AddShield && e.target == EffectTarget.Self));
            if (shieldCard != null)
            {
                var f = For(shieldCard);
                Check(f.inevitable && f.incoming == health, $"Death's Reach: a shield ({shieldCard.name}) does not lower the forecast blow ({f.incoming} of {health} HP)");
            }
            var stunCard = cards.FirstOrDefault(c => Status(c, EffectTarget.Enemy, false));
            if (stunCard != null)
            {
                var f = For(stunCard);
                Check(f.enemyNotes.Contains("IMMUNE") && !f.enemyNotes.Any(n => n.StartsWith("+")),
                      $"Death's Reach: a status card ({stunCard.name}) forecasts IMMUNE ({string.Join(", ", f.enemyNotes)})");
            }
            var heavy = cards.OrderByDescending(c => c.effects.Where(e => e != null && e.effectType == EffectType.Damage && e.target == EffectTarget.Enemy).Sum(e => e.magnitude)).First();
            var blow = For(heavy);
            Check(!blow.enemyDies && blow.enemyHealthLoss == 1, $"Death's Reach: {heavy.name} on Thanatos at 2 HP forecasts -1 and no KILL (-{blow.enemyHealthLoss}, kill {blow.enemyDies})");

            var shown = HandCards().Where(c => c.card.costAP <= combat.playerResources.currentAP)
                .OrderByDescending(c => Status(c.card, EffectTarget.Self, true))
                .ThenByDescending(c => c.card.effects.Any(e => e != null && e.effectType == EffectType.Move)).FirstOrDefault();
            if (shown != null)
            {
                shown.OnPointerEnter(null);
                yield return Wait(0.5f);
                Check(CardPlayPreview.Current != null && CardPlayPreview.Current.inevitable, $"Death's Reach: hovering {shown.card.name} shows the blow as inevitable");
                yield return Shot("deaths-reach-preview");
                shown.OnPointerExit(null);
            }
        }

        /// <summary>
        /// SaveFile on a scratch file in the report folder: the save before the latest is kept as
        /// a backup and read when the save is damaged or missing, a damaged save is set aside and
        /// never replaces a good backup, and a write that fails says so and changes nothing.
        /// </summary>
        void SaveRecovery()
        {
            string path = Path.Combine(outDir, "save-recovery-test.json");
            bool Valid(string text) => text.StartsWith("{");
            SaveFile.Delete(path);
            Check(!SaveFile.Exists(path) && SaveFile.Read(path, Valid) == null, "save recovery: no file reads as no save");
            Check(SaveFile.Write(path, "{first}", Valid) && SaveFile.Write(path, "{second}", Valid)
                  && SaveFile.Read(path, Valid) == "{second}" && File.ReadAllText(path + SaveFile.BackupSuffix) == "{first}",
                  "save recovery: the latest save is read and the one before it is kept as a backup");

            File.WriteAllText(path, "garbage");
            Check(SaveFile.Read(path, Valid) == "{first}" && !File.Exists(path) && File.ReadAllText(path + SaveFile.DamagedSuffix) == "garbage",
                  "save recovery: a damaged save falls back to the backup and is kept as .damaged");
            File.WriteAllText(path, "garbage again");
            Check(SaveFile.Write(path, "{third}", Valid) && File.ReadAllText(path + SaveFile.BackupSuffix) == "{first}",
                  "save recovery: writing over a damaged save leaves the good backup alone");
            File.Delete(path);
            Check(SaveFile.Exists(path) && SaveFile.Read(path, Valid) == "{first}", "save recovery: a missing save (an interrupted write) reads the backup");

            SaveFile.Write(path, "{fourth}", Valid);
            string blocked = Path.Combine(outDir, "no-such-folder", "save.json");
            UnityEngine.Debug.unityLogger.logEnabled = false; // the failure is logged as an error on purpose
            bool wrote = SaveFile.Write(blocked, "{lost}", Valid);
            UnityEngine.Debug.unityLogger.logEnabled = true;
            Check(!wrote && !SaveFile.Exists(blocked) && SaveFile.Read(path, Valid) == "{fourth}", "save recovery: a write that fails reports failure and changes nothing");

            SaveFile.Delete(path);
            Check(!SaveFile.Exists(path) && File.Exists(path + SaveFile.DamagedSuffix), "save recovery: deleting removes the save and its backup, not the .damaged file");
            File.Delete(path + SaveFile.DamagedSuffix);
        }

        /// <summary>
        /// In the Abyss: the boss node is saved as the rematch's id and restores as the winnable
        /// Thanatos, and an old save that holds the shared asset name resolves by region.
        /// </summary>
        void ThanatosSave(RunManager run)
        {
            Check(!EncounterStoryDirector.DeathBlowArmed, "outside the prologue's last fight no killing blow is flagged as readied");
            var catalog = RunCatalog.Build(firstMap);
            var boss = run.Map.nodes.First(n => n.type == MapNodeType.Boss);
            string saved = run.Capture(false).mapNodes.First(n => n.id == boss.id).encounter;
            var restored = catalog.Encounter(saved, run.CurrentMap);
            Check(saved == "thanatos_rematch" && restored == boss.encounter && restored != null && !restored.scriptedDeath,
                  $"an Abyss save stores the boss as '{saved}' and restores the winnable Thanatos (scripted death: {restored?.scriptedDeath})");
            var byName = catalog.Encounter(boss.encounter.name, run.CurrentMap);
            var prologue = catalog.Encounter(boss.encounter.name, firstMap);
            Check(byName == boss.encounter && prologue != null && prologue != byName && prologue.scriptedDeath,
                  $"an older save holding the name '{boss.encounter.name}' resolves by region: the rematch in the Abyss, the scripted death in the prologue");
        }

        static RunMapNode Prefer(List<RunMapNode> options, bool eventFirst = false)
        {
            // Elite before Event: the elite fight is the one with its own look to check.
            MapNodeType[] order = eventFirst
                ? new[] { MapNodeType.Shop, MapNodeType.Event, MapNodeType.Elite, MapNodeType.Enemy,
                          MapNodeType.Treasure, MapNodeType.Rest, MapNodeType.Boss }
                : new[] { MapNodeType.Shop, MapNodeType.Elite, MapNodeType.Event, MapNodeType.Enemy,
                          MapNodeType.Treasure, MapNodeType.Rest, MapNodeType.Boss };
            foreach (var type in order)
            {
                var hit = options.FirstOrDefault(n => n != null && n.type == type);
                if (hit != null) return hit;
            }
            return null;
        }

        IEnumerator Fight(bool first, MapNodeType type, string test = null)
        {
            CombatManager combat = null;
            yield return Until(() => (combat = FindFirstObjectByType<CombatManager>()) != null
                                     && combat.deckManager != null && combat.deckManager.hand.Count > 0, 30f,
                               $"{type} fight starts with a hand");
            if (combat == null) yield break;
            yield return Wait(4f); // intro dialogue, auto-advanced
            var dm = combat.deckManager;
            Note($"Fight vs {combat.enemy?.name}: hand {dm.hand.Count}, draw {dm.drawPile.Count}, discard {dm.discardPile.Count}");
            yield return Shot($"fight-{type.ToString().ToLowerInvariant()}");

            if (first)
            {
                var chronus = ChronusProgress.Current;
                int moreHealth = chronus.Total(ChronusBonusKind.MaxHealth), moreFocus = chronus.Total(ChronusBonusKind.DivineFocus);
                var health = combat.playerHealth;
                Check(moreHealth > 0 && health.GetMaxHealth() == health.statsRef.maxHealth + moreHealth && health.getHealth == health.GetMaxHealth(),
                      $"Chronus's Vitality raises max health: {health.getHealth}/{health.GetMaxHealth()} (+{moreHealth})");
                var focus = combat.playerResources;
                Check(moreFocus > 0 && focus.statsRef != null && focus.maxDF == focus.statsRef.maxDF + moreFocus,
                      $"Chronus's Focus raises max Divine Focus: {focus.maxDF} (+{moreFocus})");

                Call(FindFirstObjectByType<DeckDisplay>(), "ShowContents");
                yield return Wait(0.8f);
                var grid = FindFirstObjectByType<CardGridPanel>();
                Check(grid != null, "clicking the draw pile opens its contents");
                yield return Shot("draw-pile-contents");
                Click("Close");
                yield return Wait(0.5f);

                var pause = FindFirstObjectByType<PauseMenu>();
                Check(pause != null, "pause menu exists in the fight");
                if (pause != null)
                {
                    Call(pause, "SetPaused", true);
                    yield return Wait(0.6f);
                    Check(PauseMenu.IsPaused && Time.timeScale == 0f, "Esc pauses the game");
                    yield return Shot("pause-in-fight");
                    Click("Controls");
                    yield return Wait(0.4f);
                    yield return Shot("pause-controls");
                    Click("Back");
                    Check(Click("Settings"), "the pause menu has a Settings page");
                    yield return Wait(0.4f);
                    yield return Shot("pause-settings");
                    bool muted = GameSettings.Muted;
                    Check(Click("Sound:"), "the pause settings have the mute switch");
                    Check(GameSettings.Muted != muted && (AudioListener.volume == 0f) == GameSettings.Muted, "mute silences the game and back");
                    Click("Sound:");
                    Check(GameSettings.Muted == muted, "the mute switch returns");
                    Check(Click("Game Speed:") && GameSettings.SpeedScale > 1f && Time.timeScale == 0f,
                          $"the pause settings change the game speed ({GameSettings.SpeedLabel}) without unpausing");
                    Click("Back");
                    Click("Resume");
                    yield return null;
                    Check(!PauseMenu.IsPaused && Time.timeScale == GameSettings.SpeedScale, $"Resume hands back the chosen speed ({Time.timeScale}x)");
                    while (GameSettings.SpeedLevel != 0) GameSettings.CycleSpeed();
                    yield return Wait(0.4f);
                    Check(!PauseMenu.IsPaused && Time.timeScale == 1f, "Resume unpauses");

                    // Resolution: one step up and back, where the display has room for it.
                    var sizes = GameSettings.Resolutions();
                    var before = GameSettings.Resolution;
                    Check(sizes.Count > 0 && sizes.TrueForAll(s => s.x <= Screen.currentResolution.width),
                          $"the offered resolutions fit the display ({string.Join(", ", sizes.Select(s => $"{s.x}x{s.y}"))})");
                    GameSettings.StepResolution(1);
                    if (GameSettings.Resolution != before)
                    {
                        for (int i = 0; i < 5; i++) yield return null;
                        Check(Screen.width == GameSettings.Resolution.x && Screen.height == GameSettings.Resolution.y,
                              $"stepping the resolution resizes the game ({Screen.width}x{Screen.height})");
                        GameSettings.StepResolution(-1);
                        for (int i = 0; i < 5; i++) yield return null;
                        Check(Screen.width == before.x && GameSettings.Resolution == before, $"stepping back restores it ({Screen.width}x{Screen.height})");
                    }
                }

                yield return CardPreview(combat);

                int apBefore = combat.playerResources.currentAP;
                bool guarded = combat.Guard();
                Check(guarded && combat.playerResources.currentAP == apBefore - 1, "Guard spends 1 AP");
                yield return Wait(0.8f);
                yield return Shot("after-guard");
                yield return HitEffects(combat);

                // End Turn closes the player's phase at once: a card clicked after it does nothing.
                var late = HandCards().FirstOrDefault(c => c.card.costAP > 0 && c.card.costAP <= combat.playerResources.currentAP);
                Check(late != null, "a playable card is in hand when the turn ends");
                if (late != null)
                {
                    FindFirstObjectByType<EndTurnButton>().GetComponent<Button>().onClick.Invoke();
                    int apLeft = combat.playerResources.currentAP, inHand = dm.hand.Count;
                    late.OnClickPlayCard();
                    Check(combat.playerResources.currentAP == apLeft && dm.hand.Count == inHand,
                          $"a card clicked after End Turn is not played (AP {combat.playerResources.currentAP}, hand {dm.hand.Count})");
                    yield return null;
                    Check(HandCards().All(c => c.transform.Find("Locked") != null && c.transform.Find("Locked").gameObject.activeSelf),
                          "the hand is grayed out after End Turn");
                    yield return Shot("hand-locked");
                    yield return Wait(3.5f);
                    Check(HandCards().All(c => c.transform.Find("Locked") == null || !c.transform.Find("Locked").gameObject.activeSelf),
                          "the hand is unlocked again on the next turn");
                }

                yield return PlayUntilReshuffle(combat);
            }

            if (test == "fire" && combat != null && !combat.IsGameOver)
            {
                // Two Shifts on from the starting deck: Zeus, then Poseidon, now awakened.
                combat.ShiftNext();
                yield return Wait(1f);
                combat.ShiftNext();
                yield return Wait(1f);
                Check(combat.ActiveDeckName.Contains("Poseidon"), $"Poseidon's deck can be Shifted to in Hephaestia (active: {combat.ActiveDeckName})");
                yield return Shot("hephaestia-poseidon-deck");
                yield return HephaestusCards(combat);
                yield return Burning(combat, RunManager.Instance.CurrentEncounter);
                yield return NewCards(combat); // last: its shields outlast the round
            }
            if (test == "abyss" && combat != null && !combat.IsGameOver)
            {
                for (int i = 0; i < 3; i++) { combat.ShiftNext(); yield return Wait(1f); }
                Check(combat.ActiveDeckName.Contains("Hephaestus"), $"Hephaestus's deck can be Shifted to in the Abyss (active: {combat.ActiveDeckName})");
                yield return Shot("abyss-hephaestus-deck");
                yield return Tactics(combat, RunManager.Instance.CurrentEncounter);
            }

            if (test == "poseidon" && combat != null && !combat.IsGameOver)
            {
                Check(combat.CanShift, "Shift is available in Atlantis (the Zeus deck)");
                var resources = combat.playerResources;
                int df = resources.currentDF;
                var soaked = combat.enemy.GetComponent<HealthComponent>();
                Check(soaked.IsWeakTo(DamageType.Lightning), $"Atlantis's first enemy ({combat.enemy.name}) is weak to Lightning");
                int soakedBefore = soaked.getHealth, shiftHit = combat.ShiftForecast().enemyHealthLoss;
                var shiftIn = combat.NextShiftEffects().FirstOrDefault(e => e.effectType == EffectType.Damage);
                combat.ShiftNext();
                yield return Wait(1f);
                Check(soakedBefore - soaked.getHealth == shiftHit && (shiftIn == null || shiftHit > shiftIn.magnitude || soakedBefore <= shiftIn.magnitude),
                      $"the Zeus Shift hits the weak enemy harder, as forecast ({soakedBefore} to {soaked.getHealth}, forecast {shiftHit}, base {shiftIn?.magnitude})");
                Check(combat.ActiveDeckName.Contains("Zeus") || resources.currentDF < df, $"Shifting to the Zeus deck works (active: {combat.ActiveDeckName})");
                yield return Shot("atlantis-shifted");
                yield return PoseidonCards(combat);
            }

            var current = RunManager.Instance != null ? RunManager.Instance.CurrentEncounter : null;
            if (current != null && current.terrainEvery > 0 && combat != null && !combat.IsGameOver)
                yield return CoralWalls(combat, current);
            if (current != null && current.corrosiveAttackEvery > 0 && combat != null && !combat.IsGameOver)
                yield return Corrosion(combat, current);

            if (combat == null || combat.IsGameOver)
            {
                if (combat != null && combat.PlayerRemainingHealth <= 0) Fail("the player died in the fight");
            }
            else
            {
                combat.enemy.GetComponent<HealthComponent>().Kill();
            }

            RewardScreen reward = null;
            yield return Until(() => (reward = FindFirstObjectByType<RewardScreen>()) != null, 15f, "reward screen appears");
            if (reward == null) yield break;
            yield return Wait(2.5f); // gold, then the cards are dealt
            var run = RunManager.Instance;
            int cardsBefore = OwnedCards(run);
            bool deckChoice = run.CurrentMap.deckChoiceRewards;
            int picks = 0;
            // Each step of the reward: a deck to grow, a card for it, a sealed card. Take the first offer.
            for (int stage = 0; stage < 4 && reward != null; stage++)
            {
                if (first || type == MapNodeType.Elite || stage == 0 && !deckChoice)
                    yield return Shot($"reward-{type.ToString().ToLowerInvariant()}{(deckChoice ? "-" + (stage + 1) : "")}");
                var button = reward.GetComponentsInChildren<Button>()
                    .FirstOrDefault(b => b.interactable && Label(b) != "Skip" && Label(b) != "Back");
                if (stage == 0) Check(button != null, "the reward offers a card to pick");
                if (button == null) { Click("Skip"); break; }
                bool isDeck = button.name.StartsWith("<b>"); // deck buttons are named by their label
                Note($"Reward step {stage + 1}: {Label(button).Replace('\n', ' ')}");
                button.onClick.Invoke();
                if (!isDeck) picks++;
                yield return Wait(1.4f);
                reward = FindFirstObjectByType<RewardScreen>();
            }
            yield return Until(() => MapView() != null, 20f, "map returns after the reward");
            run = RunManager.Instance;
            if (picks > 0)
                Check(OwnedCards(run) == cardsBefore + picks,
                      $"each picked reward is added to its deck ({picks} picked: {cardsBefore} -> {OwnedCards(run)} cards)");
            Note($"After the fight: gold {run.Gold}, Aether {run.Aether}, deck {run.RunDeck.Count}, shards {run.StormShards.Count}, HP {run.CarriedHealth}");
        }

        /// <summary>
        /// A lightning strike on the enemy, captured mid-flash (the first fight's deck has no
        /// Thunder cards yet), and the hit-stop it triggers handing the game speed back.
        /// </summary>
        IEnumerator HitEffects(CombatManager combat)
        {
            var fx = CombatFXManager.Instance != null ? CombatFXManager.Instance.GetComponent<ImpactFX>() : null;
            var enemySprite = combat.enemy != null ? combat.enemy.GetComponentInChildren<SpriteRenderer>() : null;
            Check(fx != null && enemySprite != null, "hit effects are ready in the fight");
            if (fx == null || enemySprite == null) yield break;
            fx.Hit(enemySprite, combat.playerHealth.transform.position, Aeternal.Cards.DamageType.Lightning, 6);
            yield return Wait(0.03f);
            yield return Shot("hit-lightning");
            yield return Wait(0.6f);
            Check(Time.timeScale == 1f, "the big-hit freeze hands the game speed back");
        }

        /// <summary>
        /// Plays every card it can each turn and ends the turn, until the draw pile runs out and
        /// the discard pile is shuffled back in. Heals the player each turn so the test survives.
        /// </summary>
        IEnumerator PlayUntilReshuffle(CombatManager combat)
        {
            var dm = combat.deckManager;
            int reshuffled = -1;
            Action<int> onReshuffle = n => reshuffled = n;
            dm.OnDiscardReshuffled += onReshuffle;
            bool emptyWithDiscard = false;
            bool tookShot = false, tookHitShot = false, tookDrawShot = false;
            bool drew = false;
            Action<Aeternal.Cards.CardData> onDrawn = _ => drew = true;
            dm.OnCardAddedToHand += onDrawn;

            for (int turn = 1; turn <= FirstFightTurns && !combat.IsGameOver; turn++)
            {
                foreach (var ui in HandCards())
                {
                    if (combat.IsGameOver) break;
                    if (ui == null || ui.card == null) continue;
                    if (ui.card.costAP > combat.playerResources.currentAP) continue;
                    bool attacks = ui.card.effects.Any(e => e.effectType == Aeternal.Cards.EffectType.Damage);
                    ui.OnClickPlayCard();
                    if (attacks && !tookHitShot)
                    {
                        tookHitShot = true;
                        yield return Wait(0.06f);
                        yield return Shot("hit-physical");
                    }
                    yield return Wait(0.9f);
                    if (dm.drawPile.Count == 0 && dm.discardPile.Count > 0) emptyWithDiscard = true;
                    if (reshuffled > 0 && !tookShot)
                    {
                        tookShot = true;
                        yield return Shot("after-reshuffle");
                    }
                }
                Note($"Turn {turn}: draw {dm.drawPile.Count}, discard {dm.discardPile.Count}, hand {dm.hand.Count}, enemy HP {combat.enemy?.GetComponent<HealthComponent>()?.getHealth}");
                if (reshuffled > 0) break;
                if (combat.IsGameOver) break;

                combat.playerHealth.Heal(99);
                combat.enemy?.GetComponent<HealthComponent>()?.Heal(99); // keep the fight going until the pile runs out
                var endTurn = FindFirstObjectByType<EndTurnButton>();
                var button = endTurn != null ? endTurn.GetComponent<Button>() : null;
                if (button == null) { Fail("End Turn button not found"); break; }
                drew = false;
                int kept = dm.hand.Count;
                button.onClick.Invoke();
                if (!tookDrawShot)
                {
                    // Catch the new round's cards in flight from the draw pile.
                    yield return Until(() => drew, 6f, "a new round deals cards into the hand");
                    tookDrawShot = true;
                    yield return Wait(0.15f);
                    // Being dealt: still hidden on the pile, or tilted on the way in. Kept cards are neither.
                    int dealing = HandCards().Count(c => c.transform.localScale.x <= 0f
                                                          || Mathf.Abs(Mathf.DeltaAngle(0f, c.transform.localEulerAngles.z)) > 0.5f);
                    int drawn = dm.hand.Count - kept;
                    Check(dealing == drawn, $"only the newly drawn cards are dealt from the pile ({dealing} animating, {drawn} drawn, {kept} kept)");
                    yield return Shot("cards-drawing");
                }
                yield return Wait(4f);
                if (dm.drawPile.Count == 0 && dm.discardPile.Count > 0) emptyWithDiscard = true;
                if (reshuffled > 0 && !tookShot)
                {
                    tookShot = true;
                    yield return Shot("after-reshuffle");
                }
            }
            dm.OnDiscardReshuffled -= onReshuffle;
            dm.OnCardAddedToHand -= onDrawn;

            if (reshuffled > 0)
                Pass($"the discard pile was shuffled back in when the draw pile ran out ({reshuffled} cards)");
            else if (combat.IsGameOver)
                Note("The first fight ended before the draw pile ran out; the reshuffle was not seen.");
            else
                Fail($"the draw pile never ran out in {FirstFightTurns} turns; reshuffle not seen");
            Check(!emptyWithDiscard, "the draw pile is never empty while the discard pile has cards");
        }

        /// <summary>Cards the player owns: every owned deck plus the sealed ones.</summary>
        static int OwnedCards(RunManager run) =>
            run.OwnedDecks().Sum(d => run.CardsIn(d).Count) + run.StormShards.Count;

        /// <summary>
        /// A coral-raising enemy: ends turns until a wall stands, then checks it is never under the
        /// player and that it blocks a move onto it.
        /// </summary>
        IEnumerator CoralWalls(CombatManager combat, EncounterData encounter)
        {
            var pos = combat.playerHealth.GetComponent<Aeternal.Player.PlayerPositioningComponent>();
            var terrain = combat.Terrain;
            for (int turn = 0; turn < encounter.terrainEvery + 1 && terrain.Count == 0 && !combat.IsGameOver; turn++)
            {
                combat.playerHealth.Heal(99);
                combat.enemy.GetComponent<HealthComponent>().Heal(99);
                yield return EndTurn(combat);
            }
            Check(terrain.Count > 0, $"{encounter.displayName} raises a coral wall by round {encounter.terrainEvery}");
            if (terrain.Count == 0) yield break;
            yield return Wait(1.6f);
            yield return Shot("coral-wall");
            Check(!terrain.IsBlocked(pos.facingIndex), "the coral wall is not on the player's square");
            int wall = Enumerable.Range(0, 4).First(terrain.IsBlocked);
            int steps = wall == (pos.facingIndex + 1) % 4 ? 1 : wall == (pos.facingIndex + 3) % 4 ? -1 : 2;
            int from = pos.facingIndex;
            combat.cardResolver.ResolveEffect(new EffectPayload { effectType = EffectType.Move, magnitude = steps, target = EffectTarget.Self },
                new CardContext { caster = combat.playerHealth.gameObject, enemy = combat.enemy.gameObject }, combat.deckManager);
            Check(pos.facingIndex == from, "you can't move onto a coral wall");
        }

        /// <summary>
        /// Hephaestus's cards, resolved straight through the card resolver (the deck is sealed in
        /// Hephaestia): Burn applied and stacked, put out for damage, its rounds doubled, its
        /// damage at round end, and Divine Focus regained.
        /// </summary>
        IEnumerator HephaestusCards(CombatManager combat)
        {
            var run = RunManager.Instance;
            var cards = run.CurrentMap.blessingDeck.defaultCards.Select(e => e.card)
                .Concat(run.CurrentMap.stormShardPool).Where(c => c != null).Distinct().ToList();
            var enemy = combat.enemy;
            var enemyHealth = enemy.GetComponent<HealthComponent>();
            var enemyStatus = enemy.GetComponent<Aeternal.Status.StatusManager>();
            var pos = combat.playerHealth.GetComponent<Aeternal.Player.PlayerPositioningComponent>();
            Aeternal.Status.StatusManager.StatusInstance Burn() => enemyStatus.GetStatusByBehavior(StatusEffectBehavior.Burn);

            void Play(string cardName)
            {
                var card = cards.FirstOrDefault(c => c.name == cardName);
                if (card == null) { Fail($"Hephaestus card {cardName} not found"); return; }
                var ctx = new CardContext { caster = combat.playerHealth.gameObject, enemy = enemy.gameObject, startSquare = pos.facingIndex };
                foreach (var effect in card.effects) combat.cardResolver.ResolveEffect(effect, ctx, combat.deckManager);
            }

            enemyStatus.RemoveAllStatuses();
            enemyHealth.SetCurrentHealth(enemyHealth.GetMaxHealth());
            int hp = enemyHealth.getHealth;
            Play("Fireball");
            Check(enemyHealth.getHealth == hp - 3 && Burn() != null && Burn().stacks == 2 && Burn().remainingRounds == 3,
                  $"Fireball: 3 damage and 2 Burn for 3 rounds (Burn {Burn()?.stacks}, {Burn()?.remainingRounds} rounds)");
            Play("Ignite");
            Check(Burn() != null && Burn().stacks == 4, $"Ignite adds 2 Burn to the 2 ({Burn()?.stacks})");
            yield return Wait(0.6f);
            yield return Shot("burn-on-enemy");

            enemyHealth.SetCurrentHealth(enemyHealth.GetMaxHealth());
            hp = enemyHealth.getHealth;
            Play("Eruption");
            Check(Burn() == null && enemyHealth.getHealth == hp - 15, $"Eruption puts the Burn out for 5 damage per round left ({hp - enemyHealth.getHealth})");

            Play("Ignite");
            Play("Bellows");
            Check(Burn() != null && Burn().remainingRounds == 6, $"Bellows doubles the rounds of Burn ({Burn()?.remainingRounds})");

            // Cards that are better against a Burning enemy (2 Burn on it now).
            enemyHealth.SetCurrentHealth(enemyHealth.GetMaxHealth());
            hp = enemyHealth.getHealth;
            int at = pos.facingIndex;
            Play("Lava Step");
            Check(pos.facingIndex == (at + 1) % 4 && enemyHealth.getHealth == hp - 4, $"Lava Step moves you clockwise and burns a Burning enemy for 4 ({hp - enemyHealth.getHealth})");
            Play("Forge Hammer");
            Check(enemyHealth.getHealth == hp - 15, $"Forge Hammer: 6 damage and 5 more to a Burning enemy ({hp - enemyHealth.getHealth})");
            var focus = combat.playerResources;
            focus.TryConsumeDF(2);
            int df = focus.currentDF;
            Play("Kindle");
            Check(focus.currentDF == df + 2, $"Kindle restores 2 Divine Focus against a Burning enemy ({df} -> {focus.currentDF})");
            int handBefore = combat.deckManager.hand.Count;
            Play("Stoke");
            Check(combat.deckManager.hand.Count == handBefore + 3, $"Stoke draws 3 against a Burning enemy ({combat.deckManager.hand.Count - handBefore})");

            enemyHealth.SetCurrentHealth(enemyHealth.GetMaxHealth());
            hp = enemyHealth.getHealth;
            combat.playerHealth.Heal(99);
            yield return EndTurn(combat);
            Check(enemyHealth.getHealth == hp - 2, $"2 Burn deals 2 fire damage at round end ({hp - enemyHealth.getHealth})");
            enemyStatus.RemoveAllStatuses();

            // The same cards against an enemy that is not Burning.
            enemyHealth.SetCurrentHealth(enemyHealth.GetMaxHealth());
            hp = enemyHealth.getHealth;
            Play("Lava Step");
            Play("Forge Hammer");
            Check(enemyHealth.getHealth == hp - 6, $"without Burn, Lava Step deals nothing and Forge Hammer 6 ({hp - enemyHealth.getHealth})");
            if (focus.currentDF >= focus.maxDF) focus.TryConsumeDF(1);
            df = focus.currentDF;
            Play("Kindle");
            Check(focus.currentDF == df + 1, $"Kindle restores 1 Divine Focus ({df} -> {focus.currentDF})");
        }

        /// <summary>
        /// The second batch of cards, five per deck, played once each through the card resolver in
        /// Hephaestia (the one region whose pools hold all twenty), with the effect of one or two
        /// per deck checked by its numbers.
        /// </summary>
        IEnumerator NewCards(CombatManager combat)
        {
            var map = RunManager.Instance.CurrentMap;
            var cards = map.cardRewardPool.Concat(map.stormShardPool).Concat(map.deckRewardPools.SelectMany(pool => pool.cards))
                .Where(c => c != null).Distinct().ToList();
            var enemy = combat.enemy;
            var enemyHealth = enemy.GetComponent<HealthComponent>();
            var enemyStatus = enemy.GetComponent<Aeternal.Status.StatusManager>();
            var player = combat.playerHealth;
            var pos = player.GetComponent<Aeternal.Player.PlayerPositioningComponent>();
            var focus = combat.playerResources;

            void Play(string cardName)
            {
                var card = cards.FirstOrDefault(c => c.DisplayName == cardName);
                if (card == null) { Fail($"new card {cardName} is in none of Hephaestia's pools"); return; }
                var ctx = new CardContext { caster = player.gameObject, enemy = enemy.gameObject, startSquare = pos.facingIndex };
                foreach (var effect in card.effects) combat.cardResolver.ResolveEffect(effect, ctx, combat.deckManager);
            }
            void Fresh()
            {
                enemyStatus.RemoveAllStatuses();
                combat.Terrain.ClearAll();
                enemyHealth.SetCurrentHealth(enemyHealth.GetMaxHealth());
                player.Heal(99);
            }

            // Steampunk
            Fresh();
            int hp = enemyHealth.getHealth;
            Play("Rivet Shot");
            Check(enemyHealth.getHealth == hp - 4, "Rivet Shot: 4 damage");
            int at;
            // Where the player stands against the telegraphed attack decides several Zeus cards.
            bool Stand(bool threatened)
            {
                var aimed = enemy.GetAttackDirections();
                for (int square = 0; square < 4; square++)
                {
                    if (aimed.Contains(square) != threatened) continue;
                    pos.SetFacingIndex(square);
                    return true;
                }
                return false;
            }
            player.SetCurrentHealth(player.GetMaxHealth() - 6);
            int shieldBefore = player.GetTotalShield();
            Play("Field Repair");
            Check(player.getHealth == player.GetMaxHealth() - 3 && player.GetTotalShield() == shieldBefore + 3, "Field Repair restores 3 health and gives 3 shield");
            int held = combat.deckManager.hand.Count;
            Play("Pressure Valve");
            Check(combat.deckManager.hand.Count == held + 1, "Pressure Valve draws a card");
            Play("Hemorrhage");
            var bleed = enemyStatus.GetStatusByBehavior(StatusEffectBehavior.Bleeding);
            Check(bleed != null && bleed.stacks == 3 && bleed.remainingRounds == 3 && enemyHealth.getHealth == hp - 4,
                  $"Hemorrhage: 3 Bleed for 3 rounds, no damage to an enemy that was not Bleeding ({bleed?.stacks}, {bleed?.remainingRounds})");
            Play("Hemorrhage");
            Check(enemyHealth.getHealth == hp - 9, $"Hemorrhage deals 5 to an enemy already Bleeding ({hp - enemyHealth.getHealth})");
            // Starter cards, which Hephaestia's pools do not hold.
            void PlayById(string id)
            {
                var card = UnityEngine.Resources.FindObjectsOfTypeAll<CardData>().FirstOrDefault(c => c.id == id);
                if (card == null) { Fail($"card {id} is not loaded"); return; }
                var ctx = new CardContext { caster = player.gameObject, enemy = enemy.gameObject, startSquare = pos.facingIndex };
                foreach (var effect in card.effects) combat.cardResolver.ResolveEffect(effect, ctx, combat.deckManager);
            }
            int bleedRounds = bleed.remainingRounds;
            hp = enemyHealth.getHealth;
            PlayById("disembowel");
            Check(enemyHealth.getHealth == hp - 4 && bleed.remainingRounds == bleedRounds * 2,
                  $"Disembowel: 4 damage and the Bleed lasts twice as long ({hp - enemyHealth.getHealth}, {bleedRounds} -> {bleed.remainingRounds} rounds)");
            hp = enemyHealth.getHealth;
            PlayById("skullSmash");
            Check(enemyHealth.getHealth == hp - 5 && enemyStatus.HasStatusBehavior(StatusEffectBehavior.Blackout),
                  $"Skull Smash: 5 damage and a Stun ({hp - enemyHealth.getHealth})");

            // Zeus
            Fresh();
            hp = enemyHealth.getHealth;
            Play("Chain Lightning");
            Check(enemyHealth.getHealth == hp - 8, "Chain Lightning: 4 damage twice");
            at = pos.facingIndex;
            Play("Storm Step");
            Check(pos.facingIndex == (at + 3) % 4 && enemyHealth.getHealth == hp - 11, "Storm Step: a step counterclockwise and 3 damage");
            focus.TryConsumeDF(focus.currentDF);
            focus.TryConsumeAP(focus.currentAP);
            hp = enemyHealth.getHealth;
            if (Stand(false))
            {
                Play("Static Charge");
                Play("Overload");
                Play("Eye of the Storm");
                Check(focus.currentDF == 1 && focus.currentAP == 1 && enemyHealth.getHealth == hp,
                      $"on a safe square: Static Charge +1 Divine Focus, Overload +1 AP, Eye of the Storm no damage (DF {focus.currentDF}, AP {focus.currentAP})");
            }
            Check(player.GetComponent<Aeternal.Status.StatusManager>().HasStatusBehavior(StatusEffectBehavior.Dodge), "Eye of the Storm gives Dodge");
            focus.TryConsumeDF(focus.currentDF);
            focus.TryConsumeAP(focus.currentAP);
            Check(Stand(true), "the enemy's attack threatens a square");
            var storm = cards.FirstOrDefault(c => c.DisplayName == "Eye of the Storm");
            var stormForecast = CardForecast.For(storm, player.gameObject, enemy.gameObject, combat.Terrain);
            Play("Static Charge");
            Play("Overload");
            Play("Eye of the Storm");
            Check(focus.currentDF == 3 && focus.currentAP == 3 && enemyHealth.getHealth == hp - 6,
                  $"on a threatened square: Static Charge +3 Divine Focus, Overload +3 AP, Eye of the Storm 6 damage (DF {focus.currentDF}, AP {focus.currentAP}, {hp - enemyHealth.getHealth})");
            Check(stormForecast.enemyHealthLoss == 6 && stormForecast.givesDodge, $"the forecast of Eye of the Storm on a threatened square shows the 6 damage ({stormForecast.enemyHealthLoss})");
            player.GetComponent<Aeternal.Status.StatusManager>().RemoveAllStatuses();

            // Poseidon
            Fresh();
            hp = enemyHealth.getHealth;
            Play("Tidal Surge");
            Play("Riptide");
            Check(enemyHealth.getHealth == hp - 9, "Tidal Surge and Riptide, no cage and no terrain: 6 and 3 damage");
            Play("Coral Bloom");
            Check(combat.Terrain.IsBlocked((pos.facingIndex + 2) % 4), "Coral Bloom raises terrain behind the enemy");
            combat.Terrain.ClearAll();
            player.SetCurrentHealth(player.GetMaxHealth() - 6);
            Play("Healing Spring");
            Check(player.getHealth == player.GetMaxHealth() - 1, "Healing Spring restores 5 health");
            hp = enemyHealth.getHealth;
            Play("Maelstrom");
            var cage = enemyStatus.GetStatusByBehavior(StatusEffectBehavior.Caged);
            Check(cage != null && cage.remainingRounds == 2 && enemyHealth.getHealth == hp,
                  $"Maelstrom cages the enemy for 2 rounds, no damage without terrain ({cage?.remainingRounds}, {hp - enemyHealth.getHealth})");
            Play("Coral Bloom");
            Play("Maelstrom");
            Check(enemyHealth.getHealth == hp - 6, $"Maelstrom with terrain behind the enemy deals 6 ({hp - enemyHealth.getHealth})");
            combat.Terrain.ClearAll();

            // Hephaestus
            Fresh();
            hp = enemyHealth.getHealth;
            Play("Backdraft");
            Check(enemyHealth.getHealth == hp - 5, "Backdraft: 5 damage");
            Play("Cinder Step");
            Play("Flame Wall");
            var burn = enemyStatus.GetStatusByBehavior(StatusEffectBehavior.Burn);
            Check(burn != null && burn.stacks == 4, $"Cinder Step and Flame Wall: 2 Burn each ({burn?.stacks})");
            Play("Inferno");
            Check(burn != null && burn.stacks == 8 && burn.remainingRounds == 6, $"Inferno: 4 more Burn, rounds doubled ({burn?.stacks}, {burn?.remainingRounds})");
            player.SetCurrentHealth(player.GetMaxHealth() - 6);
            Play("Cauterize");
            Check(player.getHealth == player.GetMaxHealth() - 2, "Cauterize restores 4 health");
            // Last, as its shield would soak up the damage checked above.
            at = pos.facingIndex;
            Play("Sidestep");
            Check(pos.facingIndex == (at + 3) % 4, "Sidestep moves you counterclockwise");
            yield return Wait(0.6f);
            yield return Shot("new-cards");
            Fresh();
        }

        /// <summary>
        /// A fire enemy: takes its blows standing still and checks they leave Burn on the player,
        /// which bites at the end of the round.
        /// </summary>
        IEnumerator Burning(CombatManager combat, EncounterData encounter)
        {
            var status = combat.playerHealth.GetComponent<Aeternal.Status.StatusManager>();
            var enemyStatus = combat.enemy.GetComponent<Aeternal.Status.StatusManager>();
            var health = combat.playerHealth;
            Check(encounter.burnOnHit > 0, $"{encounter.displayName}'s attacks burn (+{encounter.burnOnHit})");
            // Shield left by the card checks before this soaks up part of the blow.
            int shield = 0;
            for (int turn = 0; turn < 2 && !combat.IsGameOver; turn++)
            {
                // The first turn only brings a fresh round, aimed at where the player now stands.
                shield = health.GetTotalShield();
                status.RemoveAllStatuses();
                enemyStatus.RemoveAllStatuses();
                health.Heal(99);
                combat.enemy.GetComponent<HealthComponent>().Heal(99);
                yield return EndTurn(combat);
            }
            var burn = status.GetStatusByBehavior(StatusEffectBehavior.Burn);
            int lost = health.GetMaxHealth() - health.getHealth;
            Check(burn != null && burn.stacks == encounter.burnOnHit && lost == Mathf.Max(0, encounter.baseDamage - shield) + encounter.burnOnHit,
                  $"a landed blow burns: {encounter.baseDamage} damage, then {encounter.burnOnHit} Burn at round end (lost {lost} behind {shield} shield, Burn {burn?.stacks})");
            yield return Shot("burning");
            status.RemoveAllStatuses();
        }

        /// <summary>
        /// Enemy tactics, each forced in turn on the current enemy: a tracking blow follows one
        /// step but not a leap, a sweep covers the player's square and one beside it, a heavy
        /// round is answered with a Guard (never twice running), and a wounded enemy enrages.
        /// </summary>
        IEnumerator Tactics(CombatManager combat, EncounterData encounter)
        {
            var enemy = combat.enemy;
            var enemyHealth = enemy.GetComponent<HealthComponent>();
            var enemyStatus = enemy.GetComponent<Aeternal.Status.StatusManager>();
            var status = combat.playerHealth.GetComponent<Aeternal.Status.StatusManager>();
            var pos = combat.playerHealth.GetComponent<Aeternal.Player.PlayerPositioningComponent>();
            Check(encounter.sweepChance > 0f && encounter.HasTactics, $"{encounter.displayName} has tactics in its data");

            var kept = (encounter.aoeChance, encounter.sweepChance, encounter.readsDodges, encounter.trackingChance,
                        encounter.guardTriggerFraction, encounter.guardShield, encounter.enrageBelowFraction, encounter.enrageDamageBonus);
            void Only(float sweep = 0f, float tracking = 0f, float guardAt = 0f, int guard = 0, float enrageAt = 0f, int enrage = 0)
            {
                encounter.aoeChance = 0f;
                encounter.sweepChance = sweep;
                encounter.trackingChance = tracking;
                encounter.guardTriggerFraction = guardAt;
                encounter.guardShield = guard;
                encounter.enrageBelowFraction = enrageAt;
                encounter.enrageDamageBonus = enrage;
            }
            bool landed = false;
            void OnAttack(bool hit) => landed = hit;
            enemy.OnAttackExecuted += OnAttack;
            IEnumerator Turn()
            {
                // Nothing may spoil the blow or end the fight: no stun, no Dodge, full health.
                status.RemoveAllStatuses();
                enemyStatus.RemoveAllStatuses();
                combat.playerHealth.Heal(99);
                landed = false;
                yield return EndTurn(combat);
            }
            Aeternal.Enemies.EnemyController.TacticsEnabled = true;

            Only(tracking: 1f);
            status.RemoveAllStatuses();
            enemyStatus.RemoveAllStatuses();
            combat.playerHealth.Heal(99);
            FindFirstObjectByType<EndTurnButton>().GetComponent<Button>().onClick.Invoke();
            yield return Until(() => enemy.Tracking, 8f, "the next round's blow is tracking");
            yield return Wait(0.9f);
            yield return Shot("tactics-tracking-banner");
            yield return Wait(2.6f);
            Check(enemy.Tracking && enemy.GetAttackDirections().Count == 1, "a tracking blow is telegraphed on the player's square");
            yield return Shot("tactics-tracking");
            pos.RotateClockwise();
            yield return Turn();
            Check(landed, "a tracking blow follows a single step and lands");
            Check(enemy.Tracking, "the next blow tracks too");
            pos.SetFacingIndex((pos.facingIndex + 2) % 4);
            Only(sweep: 1f);
            yield return Turn();
            Check(!landed, "a tracking blow does not reach the far square");

            var swept = enemy.GetAttackDirections();
            int here = pos.facingIndex;
            Check(swept.Count == 2 && swept.Contains(here) && (swept.Contains((here + 1) % 4) || swept.Contains((here + 3) % 4)) && !enemy.Tracking,
                  $"a sweep covers the player's square and one beside it ({string.Join(",", swept)}; player on {here})");
            yield return Shot("tactics-sweep");

            int max = enemyHealth.GetMaxHealth();
            const int Guard = 9, Rage = 3;
            Only(guardAt: 0.25f, guard: Guard);
            enemyHealth.Heal(999);
            yield return Turn(); // a quiet round first: the Guard answers the round after it
            Check(enemyHealth.GetTotalShield() == 0 && !enemy.GuardedThisRound, "no Guard after a quiet round");
            enemyHealth.TakeDamage(new DamageInfo(Mathf.CeilToInt(max * 0.3f)));
            yield return Turn();
            Check(enemy.GuardedThisRound && enemyHealth.GetTotalShield() == Guard, $"a round that cost it 30% of its health is answered with a Guard ({enemyHealth.GetTotalShield()} shield)");
            yield return Wait(1.2f);
            yield return Shot("tactics-guard");
            enemyHealth.TakeDamage(new DamageInfo(Mathf.CeilToInt(max * 0.3f) + Guard));
            yield return Turn();
            Check(!enemy.GuardedThisRound && enemyHealth.GetTotalShield() == 0, "the Guard lasts one round and is not repeated the round after");

            Only(enrageAt: 0.5f, enrage: Rage);
            int usual = enemy.baseDamage;
            enemyHealth.SetCurrentHealth(Mathf.FloorToInt(max * 0.4f));
            yield return Turn();
            Check(enemy.Enraged && enemy.baseDamage == usual + Rage, $"below half health it enrages: {usual} damage becomes {enemy.baseDamage}");
            yield return Wait(1.2f);
            yield return Shot("tactics-enraged");

            enemy.OnAttackExecuted -= OnAttack;
            Aeternal.Enemies.EnemyController.TacticsEnabled = false;
            (encounter.aoeChance, encounter.sweepChance, encounter.readsDodges, encounter.trackingChance,
             encounter.guardTriggerFraction, encounter.guardShield, encounter.enrageBelowFraction, encounter.enrageDamageBonus) = kept;
            status.RemoveAllStatuses();
            combat.playerHealth.Heal(99);
        }

        /// <summary>
        /// A corroding enemy: ends turns until its attack is corrosive, takes the hit, then checks
        /// the AP lost on each corroded turn and that it wears off.
        /// </summary>
        IEnumerator Corrosion(CombatManager combat, EncounterData encounter)
        {
            var enemy = combat.enemy;
            var enemyHealth = enemy.GetComponent<HealthComponent>();
            var status = combat.playerHealth.GetComponent<Aeternal.Status.StatusManager>();
            var ap = combat.playerResources;
            IEnumerator Turn()
            {
                combat.playerHealth.Heal(99);
                enemyHealth.Heal(99);
                // Nothing may spoil the blow: no stun on the enemy, no Dodge on the player.
                enemy.GetComponent<Aeternal.Status.StatusManager>().RemoveAllStatuses();
                status.RemoveStatusByBehavior(StatusEffectBehavior.Dodge);
                yield return EndTurn(combat);
            }

            // Start from the top of a corrosive round, standing where the blow was aimed.
            if (enemy.OnHitStatus != null) yield return Turn();
            for (int turn = 0; turn < encounter.corrosiveAttackEvery + 1 && enemy.OnHitStatus == null && !combat.IsGameOver; turn++)
                yield return Turn();
            Check(enemy.OnHitStatus != null, $"{encounter.displayName}'s attack is corrosive every {encounter.corrosiveAttackEvery} rounds");
            if (enemy.OnHitStatus == null) yield break;
            yield return Shot("corrosive-strike");

            for (int turn = 1; turn <= encounter.corrosionTurns; turn++)
            {
                // Only the first blow is under test: one that corrodes often would start the count again.
                if (turn > 1) enemy.OnHitStatus = null;
                yield return Turn();
                Check(status.HasStatusBehavior(StatusEffectBehavior.Corrosion) && ap.currentAP == ap.maxAP - encounter.corrosionAPLoss,
                      $"corroded turn {turn} of {encounter.corrosionTurns}: AP {ap.currentAP}/{ap.maxAP}");
                if (turn == 1) yield return Shot("corroded");
            }
            enemy.OnHitStatus = null;
            yield return Turn();
            Check(!status.HasStatusBehavior(StatusEffectBehavior.Corrosion) && ap.currentAP == ap.maxAP,
                  $"Corrosion wears off after {encounter.corrosionTurns} turns: AP {ap.currentAP}/{ap.maxAP}");
        }

        /// <summary>
        /// Hovering a card in hand draws its outcome on the battlefield; the forecast must match
        /// what the resolver then does. Effects are resolved directly and undone, so the hand,
        /// AP and the enemy's health are as before.
        /// </summary>
        IEnumerator CardPreview(CombatManager combat)
        {
            var player = combat.playerHealth.gameObject;
            var enemyHealth = combat.enemy.GetComponent<HealthComponent>();
            var pos = player.GetComponent<Aeternal.Player.PlayerPositioningComponent>();
            int ap = combat.playerResources.currentAP;
            var hand = HandCards().Where(c => c.card.costAP <= ap).ToList();
            bool Moves(CardUI c) => c.card.effects.Any(e => e.effectType == EffectType.Move);
            bool Hits(CardUI c) => c.card.effects.Any(e => e.effectType == EffectType.Damage && e.target == EffectTarget.Enemy);
            var picks = new[] { (hand.FirstOrDefault(Moves), "move"), (hand.FirstOrDefault(c => Hits(c) && !Moves(c)), "damage") };
            foreach (var (ui, what) in picks)
            {
                if (ui == null) { Note($"No affordable {what} card in hand: its preview was not checked."); continue; }
                ui.OnPointerEnter(null);
                yield return Wait(0.5f);
                var f = Aeternal.FX.CardPlayPreview.Current;
                Check(f != null && f.Playable, $"hovering {ui.card.DisplayName} previews it on the battlefield");
                yield return Shot($"card-preview-{what}");
                if (f == null) { ui.OnPointerExit(null); continue; }

                int square = pos.facingIndex, hp = enemyHealth.getHealth;
                var ctx = new CardContext { caster = player, enemy = combat.enemy.gameObject, startSquare = square };
                foreach (var effect in ui.card.effects.Where(e => e.effectType == EffectType.Move || e.effectType == EffectType.Damage))
                    combat.cardResolver.ResolveEffect(effect, ctx, combat.deckManager);
                Check(pos.facingIndex == f.toSquare && hp - enemyHealth.getHealth == f.enemyHealthLoss,
                      $"{ui.card.DisplayName} did what its preview said: square {square} -> {pos.facingIndex} (forecast {f.toSquare}), " +
                      $"enemy -{hp - enemyHealth.getHealth} (forecast -{f.enemyHealthLoss})");
                pos.SetFacingIndex(square);
                enemyHealth.SetCurrentHealth(hp);

                if (what == "damage" && f.enemyHealthLoss > 0)
                {
                    enemyHealth.SetCurrentHealth(1);
                    yield return Wait(0.3f);
                    var kill = Aeternal.FX.CardPlayPreview.Current;
                    Check(kill != null && kill.enemyDies, $"{ui.card.DisplayName}'s preview marks a killing blow");
                    yield return Shot("card-preview-kill");
                    enemyHealth.SetCurrentHealth(hp);
                }
                ui.OnPointerExit(null);
                yield return Wait(0.2f);
                Check(Aeternal.FX.CardPlayPreview.Current == null, "the preview goes when the mouse leaves the card");
            }
        }

        static List<CardUI> HandCards() =>
            FindObjectsByType<CardUI>(FindObjectsSortMode.None)
                .Where(c => !c.displayOnly && c.gameObject.activeInHierarchy && c.resolver != null)
                .Where(c => { var hand = c.GetComponentInParent<CardHandDisplay>(); return hand != null && !hand.isDiscardPileDisplay; })
                .ToList();

        IEnumerator Shop()
        {
            ShopPanel shop = null;
            yield return Until(() => (shop = FindFirstObjectByType<ShopPanel>()) != null, 10f, "merchant opens");
            Check(Aeternal.Audio.GameAudio.Wanted == Aeternal.Audio.MusicTrack.Merchant, $"the merchant has a theme of its own ({Aeternal.Audio.GameAudio.Wanted})");
            if (shop == null) yield break;
            yield return Wait(0.8f);
            yield return Shot("merchant");
            var run = RunManager.Instance;
            int gold = run.Gold, aether = run.Aether, price = run.CurrentMap.aetherPrice;
            Call(shop, "BuyAether");
            yield return Wait(0.5f);
            if (gold >= price)
                Check(run.Gold == gold - price && run.Aether == aether + 1, $"buying Aether: -{price} gold, +1 Aether");
            else
                Check(run.Gold == gold && run.Aether == aether, "buying Aether without enough gold does nothing");
            yield return Shot("merchant-after-buy");

            if (run.CurrentMap.deckChoiceRewards)
            {
                int replacePrice = run.CurrentMap.replacePrice, owned = OwnedCards(run);
                if (run.Gold < replacePrice) Note($"Replace not tried: {run.Gold} gold, needs {replacePrice}");
                else
                {
                    gold = run.Gold;
                    Call(shop, "OpenReplace");
                    yield return Wait(0.8f);
                    var grid = FindFirstObjectByType<CardGridPanel>();
                    var pick = grid != null ? grid.GetComponentsInChildren<Button>()
                        .FirstOrDefault(b => b.interactable && !Label(b).Contains("no swap") && Label(b) != "Cancel") : null;
                    Check(pick != null, "Replace lists the cards of your decks");
                    if (pick != null)
                    {
                        Note($"Replacing: {Label(pick).Replace('\n', ' ')}");
                        pick.onClick.Invoke();
                        yield return Wait(0.8f);
                        yield return Shot("merchant-replace-offers");
                        grid = FindFirstObjectByType<CardGridPanel>();
                        var offer = grid != null ? grid.GetComponentsInChildren<Button>().FirstOrDefault(b => b.interactable && Label(b) != "Cancel") : null;
                        Check(offer != null, "Replace offers same-rarity cards");
                        if (offer != null) offer.onClick.Invoke();
                        yield return Wait(0.6f);
                        Check(run.Gold == gold - replacePrice && OwnedCards(run) == owned,
                              $"Replace swaps one card for {replacePrice} gold (gold {gold} -> {run.Gold}, cards {owned} -> {OwnedCards(run)})");
                    }
                }
            }
            Check(Click("Leave"), "leave the merchant");
        }

        IEnumerator RegionEvent()
        {
            RegionEventPanel panel = null;
            yield return Until(() => (panel = FindFirstObjectByType<RegionEventPanel>()) != null, 10f, "event opens");
            if (panel == null) yield break;
            yield return Wait(1.2f);
            yield return Shot("event");
            var run = RunManager.Instance;
            var zeus = run.UnlockedDecks.FirstOrDefault();
            if (zeus != null)
            {
                // With a god deck awakened: offer one of its cards, to check the event reaches every deck.
                int zeusBefore = run.CardsIn(zeus).Count, startBefore = run.RunDeck.Count;
                Check(Click("Offer a card"), "the event offers to remove a card");
                yield return Wait(1f);
                var offerGrid = FindFirstObjectByType<CardGridPanel>();
                var onlyZeus = run.CardsIn(zeus).Where(c => !run.RunDeck.Contains(c)).Select(c => c.DisplayName.ToUpperInvariant()).ToList();
                // A card face's first text is its cost, so look for the name in any of its texts.
                var zeusCard = offerGrid != null ? offerGrid.GetComponentsInChildren<Button>()
                    .FirstOrDefault(b => b.interactable && b.GetComponentsInChildren<TMP_Text>()
                        .Any(t => onlyZeus.Contains(Regex.Replace(t.text, "<.*?>", "").Trim().ToUpperInvariant()))) : null;
                Check(zeusCard != null, "the event lists the Zeus deck's cards");
                yield return Shot("event-offer-any-deck");
                // Picking closes the grid and destroys the button, so remember the pick in a plain bool.
                bool pickedZeus = zeusCard != null;
                if (pickedZeus) zeusCard.onClick.Invoke();
                else
                {
                    // Back to the event's choices, and take one, so the event ends either way.
                    Click("Cancel");
                    yield return Wait(0.6f);
                    var fallback = panel != null ? panel.GetComponentsInChildren<Button>().FirstOrDefault(b => b.interactable) : null;
                    if (fallback != null) fallback.onClick.Invoke();
                }
                yield return Wait(1f);
                if (pickedZeus)
                    Check(run.CardsIn(zeus).Count == zeusBefore - 1 && run.RunDeck.Count == startBefore,
                          $"offering a Zeus card removes it from the Zeus deck ({zeusBefore} -> {run.CardsIn(zeus).Count}), not the starting deck");
                yield return Shot("event-result");
                if (MapView() != null && MapView().Busy) Click("Continue");
                yield break;
            }
            var choice = panel.GetComponentsInChildren<Button>().FirstOrDefault(b => b.interactable);
            Check(choice != null, "the event has a choice");
            if (choice == null) yield break;
            Note($"Event choice: {Label(choice).Replace('\n', ' ')}");
            choice.onClick.Invoke();
            yield return Wait(1.2f);
            var grid = FindFirstObjectByType<CardGridPanel>();
            if (grid != null)
            {
                yield return Shot("event-pick-card");
                var pick = grid.GetComponentsInChildren<Button>().FirstOrDefault(b => b.interactable && Label(b) != "Cancel" && Label(b) != "Close");
                if (pick != null) pick.onClick.Invoke(); else Click("Cancel");
                yield return Wait(1f);
            }
            yield return Shot("event-result");
            // Events may finish with a "Continue" button.
            if (MapView() != null && MapView().Busy) Click("Continue");
        }

        IEnumerator SaveAndContinue()
        {
            var run = RunManager.Instance;
            string before = State(run);
            var pause = FindFirstObjectByType<PauseMenu>();
            if (pause == null) { Fail("pause menu missing on the map"); yield break; }
            Call(pause, "SetPaused", true);
            yield return Wait(0.6f);
            yield return Shot("pause-on-map");
            Call(pause, "ToMainMenu");
            yield return Until(() => FindFirstObjectByType<MainMenuController>() != null, 15f, "main menu after Main Menu");
            yield return Wait(1.2f);
            Check(RunStarter.CanContinue, "a save exists after leaving to the main menu");
            yield return Shot("main-menu-with-save");
            // A new game would replace this run: the choices say so, and backing out keeps it.
            Check(Click("New Game"), "click New Game with a saved run");
            yield return Wait(0.6f);
            Check(FindObjectsByType<TMP_Text>(FindObjectsSortMode.None).Any(t => t.text.Contains("A new game replaces it")),
                  "with a saved run, the New Game choices warn that it will be replaced");
            yield return Shot("new-game-replace-warning");
            Check(Click("Back") && RunStarter.CanContinue, "backing out of New Game keeps the saved run");
            yield return Wait(0.6f);
            Check(Click("Continue"), "click Continue");
            yield return Until(() => MapView() != null && RunManager.Instance != null && RunManager.Instance.HasActiveRun, 20f, "Continue loads the map");
            yield return Wait(1.5f);
            string after = State(RunManager.Instance);
            Check(before == after, $"Continue restores the run (before: {before}; after: {after})");
            yield return Shot("continued-map");
        }

        static string State(RunManager run) => run == null ? "no run" :
            $"{run.CurrentMap?.regionName} node {run.CurrentMapNodeId}, HP {run.CarriedHealth}, gold {run.Gold}, Aether {run.Aether}, deck {run.RunDeck.Count}, shards {run.StormShards.Count}";

        // ------------------------------------------------------------------
        // Helpers
        // ------------------------------------------------------------------

        IEnumerator Shot(string what)
        {
            yield return null;
            shotIndex++;
            string file = $"{shotIndex:00}-{what}.png";
            ScreenCapture.CaptureScreenshot(Path.Combine(outDir, file));
            for (int i = 0; i < 3; i++) yield return null;
            Note($"Screenshot {file}");
        }

        static IEnumerator Wait(float seconds)
        {
            yield return new WaitForSecondsRealtime(seconds);
        }

        IEnumerator Until(Func<bool> condition, float timeout, string what)
        {
            float end = Time.realtimeSinceStartup + timeout;
            while (Time.realtimeSinceStartup < end)
            {
                bool ok;
                try { ok = condition(); } catch { ok = false; }
                if (ok) { Pass(what); yield break; }
                yield return null;
            }
            Fail($"{what} (timed out after {timeout:0} s)");
        }

        /// <summary>Clicks the first active, interactable button whose label starts with text.</summary>
        static bool Click(string text)
        {
            var button = FindObjectsByType<Button>(FindObjectsSortMode.None)
                .FirstOrDefault(b => b.isActiveAndEnabled && b.interactable && Label(b).StartsWith(text));
            if (button == null) return false;
            button.onClick.Invoke();
            return true;
        }

        static string Label(Button button)
        {
            var text = button.GetComponentInChildren<TMP_Text>();
            return text == null ? "" : Regex.Replace(text.text, "<.*?>", "").Trim();
        }

        void Call(object target, string method, params object[] args)
        {
            if (target == null) { Fail($"{method}: target not found"); return; }
            var info = target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (info == null) { Fail($"{target.GetType().Name}.{method} not found"); return; }
            info.Invoke(target, args);
        }

        void Check(bool ok, string what)
        {
            if (ok) Pass(what); else Fail(what);
        }

        void Pass(string what) => checks.Add($"- PASS: {what}");

        void Fail(string what)
        {
            failures++;
            checks.Add($"- **FAIL**: {what}");
            Debug.LogWarning($"[Playtest] FAIL: {what}");
        }

        void Note(string text)
        {
            log.AppendLine($"- {Time.realtimeSinceStartup:0.0}s {text}");
            Debug.Log($"[Playtest] {text}");
        }

        void Finish()
        {
            if (finished) return;
            finished = true;
            var report = new StringBuilder();
            report.AppendLine("# Playtest report");
            report.AppendLine();
            report.AppendLine($"{checks.Count(c => c.Contains("PASS"))} passed, {failures} failed, {errors.Count} errors logged.");
            report.AppendLine();
            if (botLoops > 0) report.Append(BotReport());
            report.AppendLine("## Checks");
            foreach (var c in checks) report.AppendLine(c);
            report.AppendLine();
            report.AppendLine("## Errors logged by the game");
            if (errors.Count == 0) report.AppendLine("- none");
            foreach (var e in errors.Distinct().Take(40)) report.AppendLine($"- {e}");
            report.AppendLine();
            report.AppendLine("## Log");
            report.Append(log);
            File.WriteAllText(Path.Combine(outDir, "report.md"), report.ToString());
            StartCoroutine(QuitSoon());
        }

        static IEnumerator QuitSoon()
        {
            yield return new WaitForSecondsRealtime(0.5f);
            Application.Quit();
        }
    }
}
#endif
