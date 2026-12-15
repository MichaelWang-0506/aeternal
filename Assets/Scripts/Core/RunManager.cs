using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Aeternal.Cards;
using Aeternal.Encounters;

namespace Aeternal.Core
{
    /// <summary>
    /// Persistent owner of a single run's state: the mutable deck, carried-over health,
    /// map progress, and which encounter combat should load next. Survives scene loads.
    ///
    /// Flow it drives:
    ///   MainMenu -> (StartRun) -> MapScene -> (SelectEncounter + LoadCombat) -> PlayGameScene
    ///     -> victory: (ReportVictory -> reward -> AdvanceNode -> MapScene)
    ///     -> boss victory: region cleared -> the next region (MapData.nextMap) or onRegionClearedScene
    ///     -> defeat, or the last region cleared: (EndRun -> Chronus's bonus page -> a new run from LoopMap)
    /// When a run ends, its Aether is banked in ChronusProgress, which outlives runs.
    /// It also holds what a region's god grants: Storm Shards set aside for a sealed deck, and
    /// the decks awakened by blessings, which are what the player can Shift to.
    ///
    /// PlayGameScene remains playable standalone: if no run is active (HasActiveRun == false),
    /// CombatManager falls back to its scene-serialized enemy/deck for isolated testing.
    /// </summary>
    public class RunManager : MonoBehaviour
    {
        public static RunManager Instance { get; private set; }

        [Header("Combat scene name")]
        public string combatSceneName = "PlayGameScene";
        public string mapSceneName = "MapScene";
        public string mainMenuSceneName = "MainMenu";

        // ---- Run state ----
        public MapData CurrentMap { get; private set; }
        public List<CardData> RunDeck { get; private set; } = new List<CardData>();
        /// <summary>Health to start the next combat with. -1 means "full" (use the stats max).</summary>
        public int CarriedHealth { get; private set; } = -1;
        public int CurrentNodeIndex { get; private set; } = -1;
        /// <summary>How many encounters have been beaten this run. The next fightable node == this value.</summary>
        public int ClearedCount { get; private set; } = 0;
        public EncounterData CurrentEncounter { get; private set; }

        public bool HasActiveRun => CurrentMap != null;
        /// <summary>
        /// The run's first fight is still to be guided by the tutorial (a new game begun at the
        /// prologue). Taken by the tutorial when that fight loads.
        /// </summary>
        public bool TutorialPending { get; set; }

        /// <summary>
        /// Where the time loop starts over: the last region this run began from scratch (one that
        /// doesn't keep progress), so Zeusonia rather than the prologue before it. When the run
        /// ends, the next one starts here.
        /// </summary>
        public MapData LoopMap { get; private set; }
        public bool IsCurrentEncounterBoss => CurrentEncounter != null && CurrentEncounter.isBoss;

        /// <summary>
        /// Cards set aside for a god's deck that is still sealed (Storm Shards): unusable until
        /// the region's blessing, which adds them to that deck.
        /// </summary>
        public List<CardData> StormShards { get; private set; } = new List<CardData>();

        /// <summary>Decks awakened by blessings this run.</summary>
        public List<Aeternal.Decks.DeckData> UnlockedDecks { get; private set; } = new List<Aeternal.Decks.DeckData>();

        public bool BlessingReceived { get; private set; }

        /// <summary>
        /// Additional decks (beyond the primary run deck) the player can Shift to in combat:
        /// the map's own, plus any awakened by a blessing. None means Shifting is unavailable.
        /// </summary>
        public List<Aeternal.Decks.DeckData> ShiftDecks
        {
            get
            {
                var decks = new List<Aeternal.Decks.DeckData>();
                if (CurrentMap != null && CurrentMap.shiftDecks != null) decks.AddRange(CurrentMap.shiftDecks);
                decks.AddRange(UnlockedDecks);
                return decks;
            }
        }

        /// <summary>Whether this region seals a god's deck the player is collecting shards for.</summary>
        public bool CollectsStormShards =>
            CurrentMap != null && CurrentMap.blessingDeck != null && !BlessingReceived
            && CurrentMap.stormShardPool != null && CurrentMap.stormShardPool.Count > 0;

        /// <summary>
        /// Whether the region's event happens after the encounter just fought. Linear regions
        /// only; on a branching map, events are nodes the player picks.
        /// </summary>
        public bool RegionEventDue =>
            Map == null && CurrentMap != null && CurrentMap.regionEvent != null && CurrentMap.regionEvent.enabled
            && CurrentNodeIndex == CurrentMap.regionEvent.afterEncounter;

        // ---- Branching map ----

        /// <summary>This run's map of the region, or null for a region fought in order.</summary>
        public RunMap Map { get; private set; }

        /// <summary>The map node the player is at (-1: not on the map yet).</summary>
        public int CurrentMapNodeId { get; private set; } = -1;

        /// <summary>Whether the region's opening narration has been shown on the map.</summary>
        public bool OpeningShown { get; set; }

        /// <summary>The player's max health, as of the last fight (0 before any).</summary>
        public int PlayerMaxHealth { get; set; }

        public bool IsCurrentEncounterElite => CurrentEncounter != null && CurrentEncounter.isElite;

        /// <summary>The nodes the player can go to next.</summary>
        public List<RunMapNode> AvailableNodes()
        {
            var list = new List<RunMapNode>();
            if (Map == null) return list;
            var here = Map.Get(CurrentMapNodeId);
            if (here == null) list.AddRange(Map.Floor(0));
            else foreach (int id in here.next) list.Add(Map.Get(id));
            return list;
        }

        /// <summary>
        /// Move to a map node. A fight loads the combat scene; other nodes are resolved by the
        /// map screen. Returns false if the node can't be reached from here.
        /// </summary>
        public bool EnterMapNode(RunMapNode node)
        {
            if (node == null || !AvailableNodes().Contains(node)) return false;
            CurrentMapNodeId = node.id;
            node.visited = true;
            if (!node.IsFight) return true;
            CurrentNodeIndex = node.floor;
            CurrentEncounter = node.encounter;
            LoadCombat();
            return true;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void OnDestroy()
        {
            if (Instance == this) SceneManager.sceneLoaded -= OnSceneLoaded;
        }

        // Back on the map (after a fight, or entering a region) is a save point.
        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.name == mapSceneName) Save();
        }

        // ------------------------------------------------------------------
        // Run lifecycle
        // ------------------------------------------------------------------

        /// <summary>Begin a fresh run on the given map. Rebuilds the run deck from the map's starting deck.</summary>
        public void StartRun(MapData map)
        {
            CurrentMap = map;
            TutorialPending = false;
            if (map != null && !map.keepsProgress)
            {
                LoopMap = map;
                Stats = new RunStats(); // a new loop; a region that keeps progress keeps counting
            }
            CurrentNodeIndex = -1;
            ClearedCount = 0;
            CurrentEncounter = null;
            CarriedHealth = -1;
            // Each region starts the loop over: earlier blessings and shards are gone.
            StormShards.Clear();
            UnlockedDecks.Clear();
            BlessingReceived = false;
            RebuildRunDeckFromStartingDeck();

            Map = map != null && map.branchingMap ? RunMap.Generate(map, new System.Random()) : null;
            CurrentMapNodeId = -1;
            OpeningShown = false;
            Gold = ChronusProgress.Current.Total(ChronusBonusKind.StartingGold);
            Aether = 0;
        }

        /// <summary>Set a card aside for the region's sealed deck.</summary>
        public void AddStormShard(CardData card)
        {
            if (card != null) StormShards.Add(card);
        }

        /// <summary>
        /// The region's god blesses the player: its deck awakens (the blessing deck plus every
        /// Storm Shard collected) and becomes available to Shift to. Returns the awakened deck.
        /// </summary>
        public Aeternal.Decks.DeckData ReceiveBlessing()
        {
            if (CurrentMap == null || CurrentMap.blessingDeck == null || BlessingReceived) return null;
            var source = CurrentMap.blessingDeck;
            var deck = ScriptableObject.CreateInstance<Aeternal.Decks.DeckData>();
            deck.name = source.name;
            deck.deckId = source.deckId;
            deck.description = source.description;
            deck.artwork = source.artwork;
            deck.defaultCards = new List<Aeternal.Decks.CardEntry>(source.defaultCards);
            foreach (var shard in StormShards)
                deck.defaultCards.Add(new Aeternal.Decks.CardEntry { card = shard, count = 1 });
            deck.onShiftIn = source.onShiftIn;
            deck.onShiftOut = source.onShiftOut;

            StormShards.Clear();
            UnlockedDecks.Add(deck);
            BlessingReceived = true;
            return deck;
        }

        // ---- Owned decks: the run deck (starting deck) and each deck awakened by a blessing ----
        // A null DeckData below means the run deck.

        /// <summary>The decks the player owns and can grow: null (the run deck), then each awakened deck.</summary>
        public List<Aeternal.Decks.DeckData> OwnedDecks()
        {
            var decks = new List<Aeternal.Decks.DeckData> { null };
            decks.AddRange(UnlockedDecks);
            return decks;
        }

        /// <summary>Name of an owned deck: the run deck goes by its starting deck's id.</summary>
        public string OwnedDeckName(Aeternal.Decks.DeckData deck)
        {
            if (deck != null) return deck.deckId;
            return CurrentMap != null && CurrentMap.startingDeck != null ? CurrentMap.startingDeck.deckId : "Your";
        }

        /// <summary>The cards of an owned deck, one entry per copy.</summary>
        public List<CardData> CardsIn(Aeternal.Decks.DeckData deck)
        {
            if (deck == null) return new List<CardData>(RunDeck);
            var cards = new List<CardData>();
            foreach (var entry in deck.defaultCards)
                if (entry.card != null) for (int i = 0; i < Mathf.Max(1, entry.count); i++) cards.Add(entry.card);
            return cards;
        }

        /// <summary>Adds a card to an owned deck.</summary>
        public void AddCardTo(Aeternal.Decks.DeckData deck, CardData card)
        {
            if (card == null) return;
            if (deck == null) { RunDeck.Add(card); return; }
            for (int i = 0; i < deck.defaultCards.Count; i++)
            {
                if (deck.defaultCards[i].card != card) continue;
                var entry = deck.defaultCards[i];
                entry.count = Mathf.Max(1, entry.count) + 1;
                deck.defaultCards[i] = entry;
                return;
            }
            deck.defaultCards.Add(new Aeternal.Decks.CardEntry { card = card, count = 1 });
        }

        /// <summary>Removes one copy of a card from an owned deck; returns whether it was there.</summary>
        public bool RemoveCardFrom(Aeternal.Decks.DeckData deck, CardData card)
        {
            if (card == null) return false;
            if (deck == null) return RunDeck.Remove(card);
            for (int i = 0; i < deck.defaultCards.Count; i++)
            {
                if (deck.defaultCards[i].card != card) continue;
                var entry = deck.defaultCards[i];
                if (entry.count > 1) { entry.count--; deck.defaultCards[i] = entry; }
                else deck.defaultCards.RemoveAt(i);
                return true;
            }
            return false;
        }

        /// <summary>Remove one copy of a card from the run deck (e.g. at a region event).</summary>
        public void RemoveCardFromDeck(CardData card)
        {
            if (card != null) RunDeck.Remove(card);
        }

        /// <summary>Restore health between fights, up to maxHealth.</summary>
        public void HealBetweenFights(int amount, int maxHealth)
        {
            if (CarriedHealth < 0) return; // already full
            CarriedHealth = Mathf.Min(maxHealth, CarriedHealth + Mathf.Max(0, amount));
        }

        private void RebuildRunDeckFromStartingDeck()
        {
            RunDeck.Clear();
            if (CurrentMap == null || CurrentMap.startingDeck == null) return;
            foreach (var entry in CurrentMap.startingDeck.defaultCards)
            {
                if (entry.card == null) continue;
                for (int i = 0; i < Mathf.Max(1, entry.count); i++)
                    RunDeck.Add(entry.card);
            }
        }

        /// <summary>Select which encounter combat will load. Index into CurrentMap.encounters.</summary>
        public void SelectEncounter(int index)
        {
            if (CurrentMap == null || index < 0 || index >= CurrentMap.encounters.Count)
            {
                Debug.LogWarning($"[RunManager] SelectEncounter({index}) out of range.");
                return;
            }
            CurrentNodeIndex = index;
            CurrentEncounter = CurrentMap.encounters[index];
        }

        /// <summary>Convenience: select the next unfought encounter in order.</summary>
        public void SelectNextEncounter()
        {
            SelectEncounter(ClearedCount);
        }

        /// <summary>
        /// Enter the region after StartRun: the map, or, for a region without one, its first fight.
        /// </summary>
        public void EnterRegion()
        {
            if (CurrentMap != null && !CurrentMap.showMap)
            {
                SelectNextEncounter();
                LoadCombat();
            }
            else
            {
                SceneManager.LoadScene(mapSceneName);
            }
        }

        /// <summary>Load the combat scene for the currently selected encounter.</summary>
        public void LoadCombat()
        {
            if (CurrentEncounter == null)
            {
                Debug.LogWarning("[RunManager] LoadCombat with no encounter selected.");
                return;
            }
            Save(inCombat: true);
            SceneManager.LoadScene(combatSceneName);
        }

        // ------------------------------------------------------------------
        // Combat outcome reporting (called by CombatManager / CombatEndController)
        // ------------------------------------------------------------------

        /// <summary>Record a victory. Stores the player's remaining health so it carries to the next fight.</summary>
        public void ReportVictory(int remainingHealth)
        {
            CarriedHealth = Mathf.Max(1, remainingHealth);
            Stats.enemiesDefeated++;
            if (IsCurrentEncounterBoss) Stats.bossesDefeated++;
            LastAetherEarned = 0;
            if (CurrentMap != null)
            {
                LastAetherEarned = IsCurrentEncounterBoss ? CurrentMap.bossAetherReward
                    : IsCurrentEncounterElite ? CurrentMap.eliteAetherReward
                    : CurrentMap.aetherReward;
                AddAether(LastAetherEarned);
            }
        }

        /// <summary>End the run after a defeat: Chronus's bonus page, then the loop starts over.</summary>
        public void ReportDefeat() => EndRun(mainMenuSceneName, false);

        /// <summary>What has happened in the run so far (RunStats). Never null.</summary>
        public RunStats Stats { get; private set; } = new RunStats();

        /// <summary>The numbers of the run that ended last, for the run summary (null before any run ends).</summary>
        public static RunStats LastRun { get; private set; }

        private void Update()
        {
            if (HasActiveRun) Stats.seconds += Time.deltaTime;
        }

        void LogRunEnd(string outcome, RunStats stats) =>
            PlaytestLog.Write("run", ("outcome", outcome), ("region", stats.regionName ?? ""), ("defeatedBy", stats.defeatedBy ?? ""),
                ("regionsCleared", stats.regionsCleared), ("enemiesDefeated", stats.enemiesDefeated), ("bossesDefeated", stats.bossesDefeated),
                ("cardsPlayed", stats.cardsPlayed), ("shifts", stats.shifts), ("damageDealt", stats.damageDealt),
                ("damageAvoided", stats.damageAvoided), ("aetherBanked", stats.aetherBanked), ("seconds", stats.seconds),
                ("decks", stats.finalDecks ?? ""), ("deckSize", stats.deckSize), ("chronusLevels", ChronusProgress.Current.TotalLevels));

        /// <summary>The finished run's numbers with how it ended, kept in LastRun.</summary>
        private void CloseStats(bool victory, int banked)
        {
            var stats = Stats.Copy();
            stats.victory = victory;
            stats.regionName = CurrentMap != null ? CurrentMap.regionName : "";
            stats.defeatedBy = !victory && CurrentEncounter != null ? CurrentEncounter.displayName : "";
            stats.regionsTotal = 0;
            for (var map = LoopMap; map != null && stats.regionsTotal < 32; map = map.nextMap) stats.regionsTotal++;
            var names = new List<string>();
            foreach (var deck in OwnedDecks()) names.Add(OwnedDeckName(deck));
            stats.finalDecks = string.Join(", ", names);
            stats.deckSize = RunDeck.Count;
            stats.aetherBanked = banked;
            stats.firstClear = victory && ChronusProgress.Current.RecordWin();
            LastRun = stats;
            LogRunEnd(victory ? "won" : "lost", stats);
        }

        /// <summary>
        /// Shown when a run ends, before the next scene loads: it gets the Aether the run banked
        /// and a callback to call when the player is done. Set by the UI (ChronusPanel); with
        /// none set, the next scene loads at once.
        /// <example><code>RunManager.RunEndInterlude = (banked, proceed) => proceed();</code></example>
        /// </summary>
        public static System.Action<int, System.Action> RunEndInterlude;

        /// <summary>
        /// The run is over, lost or won: banks its Aether and clears it; then the interlude, and
        /// the loop starts a new run from LoopMap. fallbackScene loads only if there is no LoopMap.
        /// </summary>
        private void EndRun(string fallbackScene, bool victory)
        {
            int banked = BankAether();
            CloseStats(victory, banked);
            var loop = LoopMap;
            ResetRun();
            System.Action proceed = () =>
            {
                if (loop == null) { SceneManager.LoadScene(fallbackScene); return; }
                StartRun(loop);
                EnterRegion();
            };
            if (RunEndInterlude != null) RunEndInterlude(banked, proceed);
            else proceed();
        }

        /// <summary>The player gave the run up: its Aether is banked, with no bonus page.</summary>
        public void AbandonRun()
        {
            var stats = Stats.Copy();
            stats.regionName = CurrentMap != null ? CurrentMap.regionName : "";
            stats.aetherBanked = Aether;
            LogRunEnd("abandoned", stats);
            BankAether();
            ResetRun();
        }

        /// <summary>Moves the run's Aether to Chronus's bank; returns how much.</summary>
        private int BankAether()
        {
            int amount = Aether;
            ChronusProgress.Current.Bank(amount);
            Aether = 0;
            return amount;
        }

        /// <summary>Add a rewarded card to the run deck.</summary>
        public void AddCardToDeck(CardData card)
        {
            if (card == null) return;
            RunDeck.Add(card);
            PlaytestLog.Write("card-taken", ("card", card.DisplayName), ("region", CurrentMap != null ? CurrentMap.regionName : ""), ("deckSize", RunDeck.Count));
        }

        /// <summary>
        /// Advance past the just-cleared encounter. If it was the boss, the region is complete
        /// and we load onRegionClearedScene; otherwise we return to the map for the next node,
        /// or straight into the next fight when the region has no map.
        /// </summary>
        public void AdvanceAfterVictory()
        {
            // On a branching map, back to the map to pick the next node (unless that was the boss).
            if (Map != null && !IsCurrentEncounterBoss)
            {
                ClearedCount++;
                SceneManager.LoadScene(mapSceneName);
                return;
            }

            // Mark the just-cleared node so the next map node becomes the fightable one.
            if (CurrentNodeIndex >= ClearedCount) ClearedCount = CurrentNodeIndex + 1;

            bool wasBoss = IsCurrentEncounterBoss;
            bool wasLast = CurrentMap != null && CurrentNodeIndex >= CurrentMap.encounters.Count - 1;
            if (wasBoss || wasLast) Stats.regionsCleared++;

            if ((wasBoss || wasLast) && CurrentMap.nextMap != null)
            {
                ContinueToNextRegion();
            }
            else if (wasBoss || wasLast)
            {
                string next = (CurrentMap != null && !string.IsNullOrEmpty(CurrentMap.onRegionClearedScene))
                    ? CurrentMap.onRegionClearedScene
                    : mainMenuSceneName;
                EndRun(next, true);
            }
            else
            {
                EnterRegion();
            }
        }

        /// <summary>
        /// Start the next region (MapData.nextMap): from its own starting deck, or, if it
        /// keepsProgress, with the deck, health, gold and awakened decks the player has now.
        /// </summary>
        public void ContinueToNextRegion()
        {
            var next = CurrentMap != null ? CurrentMap.nextMap : null;
            if (next == null)
            {
                ReportDefeat();
                return;
            }

            if (next.keepsProgress)
            {
                var deck = new List<CardData>(RunDeck);
                var decks = new List<Aeternal.Decks.DeckData>(UnlockedDecks);
                int health = CarriedHealth, gold = Gold, maxHealth = PlayerMaxHealth, aether = Aether;
                StartRun(next);
                RunDeck.Clear();
                RunDeck.AddRange(deck);
                UnlockedDecks.AddRange(decks);
                CarriedHealth = health;
                Gold = gold;
                PlayerMaxHealth = maxHealth;
                Aether = aether;
            }
            else
            {
                // The loop starts over in the next region; what this one earned goes to Chronus.
                BankAether();
                StartRun(next);
            }
            EnterRegion();
        }

        // ---- Gold ----

        public int Gold { get; private set; }

        public void AddGold(int amount) => Gold += Mathf.Max(0, amount);

        /// <summary>Spends gold if there is enough; returns whether it was spent.</summary>
        public bool SpendGold(int amount)
        {
            if (amount < 0 || Gold < amount) return false;
            Gold -= amount;
            return true;
        }

        // ---- Aether ----
        // Earned in fights and sold by the merchant; banked when the run ends and spent on
        // Chronus's bonuses between loops (ChronusProgress, ChronusPanel).

        /// <summary>Aether earned this run, not yet banked.</summary>
        public int Aether { get; private set; }

        /// <summary>Aether earned by the last victory (for the reward screen).</summary>
        public int LastAetherEarned { get; private set; }

        public void AddAether(int amount) => Aether += Mathf.Max(0, amount);

        /// <summary>Buys one Aether for price gold; returns whether it was bought.</summary>
        public bool BuyAether(int price)
        {
            if (!SpendGold(price)) return false;
            Aether++;
            return true;
        }

        /// <summary>
        /// Added to the deck's damage, shield and heal Shift effects: Chronus's Shift bonus,
        /// the same for every deck.
        /// </summary>
        public int ShiftBonus(Aeternal.Decks.DeckData deck) =>
            deck == null ? 0 : ChronusProgress.Current.Total(ChronusBonusKind.ShiftEffect);

        /// <summary>The run is over (won, lost or abandoned): clears it and deletes its save.</summary>
        public void ResetRun()
        {
            RunSave.Delete();
            ResetRunState();
        }

        /// <summary>Clears the run from memory but keeps its save, for Continue.</summary>
        public void UnloadRun() => ResetRunState();

        private void ResetRunState()
        {
            CurrentMap = null;
            LoopMap = null;
            CurrentEncounter = null;
            CurrentNodeIndex = -1;
            ClearedCount = 0;
            CarriedHealth = -1;
            RunDeck.Clear();
            StormShards.Clear();
            UnlockedDecks.Clear();
            BlessingReceived = false;
            Map = null;
            CurrentMapNodeId = -1;
            OpeningShown = false;
            Gold = 0;
            Aether = 0;
            Stats = new RunStats();
        }

        // ------------------------------------------------------------------
        // Saving
        // ------------------------------------------------------------------

        /// <summary>
        /// Writes the run to disk. Saved on the map and as each fight begins (inCombat), so
        /// continuing puts the player back on the map or restarts that fight. False if there is
        /// no run or it could not be written (RunSave.LastWriteFailed).
        /// </summary>
        public bool Save(bool inCombat = false) => HasActiveRun && RunSave.Write(Capture(inCombat));

        /// <summary>The run as save data.</summary>
        public RunSaveData Capture(bool inCombat)
        {
            var data = new RunSaveData
            {
                mapName = CurrentMap != null ? CurrentMap.name : null,
                loopMapName = LoopMap != null ? LoopMap.name : null,
                mapSceneName = mapSceneName,
                inCombat = inCombat,
                blessingReceived = BlessingReceived,
                carriedHealth = CarriedHealth,
                playerMaxHealth = PlayerMaxHealth,
                gold = Gold,
                aether = Aether,
                stats = Stats.Copy(),
                clearedCount = ClearedCount,
                currentNodeIndex = CurrentNodeIndex,
                currentEncounter = RunCatalog.EncounterKey(CurrentEncounter),
                openingShown = OpeningShown,
                hasMap = Map != null,
                currentMapNodeId = CurrentMapNodeId,
            };
            foreach (var card in RunDeck) if (card != null) data.runDeck.Add(card.name);
            foreach (var card in StormShards) if (card != null) data.stormShards.Add(card.name);
            foreach (var deck in UnlockedDecks)
            {
                var saved = new SavedDeck { source = deck.name };
                foreach (var entry in deck.defaultCards)
                    if (entry.card != null) saved.cards.Add(new SavedCardEntry { card = entry.card.name, count = entry.count });
                data.unlockedDecks.Add(saved);
            }
            if (Map != null)
            {
                data.mapFloorCount = Map.FloorCount;
                foreach (var node in Map.nodes)
                {
                    var saved = new SavedNode
                    {
                        id = node.id, floor = node.floor, order = node.order, type = (int)node.type,
                        encounter = RunCatalog.EncounterKey(node.encounter), visited = node.visited,
                    };
                    saved.next.AddRange(node.next);
                    data.mapNodes.Add(saved);
                }
            }
            return data;
        }

        /// <summary>
        /// Replaces the current run with saved data. Returns false (and leaves no run) if the
        /// saved region no longer exists. Cards or encounters that no longer exist are skipped.
        /// </summary>
        public bool Restore(RunSaveData data, RunCatalog catalog)
        {
            ResetRunState();
            var map = data != null ? catalog.Map(data.mapName) : null;
            if (map == null) return false;

            CurrentMap = map;
            // A save from before loopMapName has none: the region itself, if it is a loop start.
            LoopMap = !string.IsNullOrEmpty(data.loopMapName) ? catalog.Map(data.loopMapName) : (map.keepsProgress ? null : map);
            if (!string.IsNullOrEmpty(data.mapSceneName)) mapSceneName = data.mapSceneName;
            BlessingReceived = data.blessingReceived;
            CarriedHealth = data.carriedHealth;
            PlayerMaxHealth = data.playerMaxHealth;
            Gold = data.gold;
            Aether = data.aether;
            Stats = data.stats != null ? data.stats.Copy() : new RunStats();
            ClearedCount = data.clearedCount;
            CurrentNodeIndex = data.currentNodeIndex;
            CurrentEncounter = catalog.Encounter(data.currentEncounter, map);
            OpeningShown = data.openingShown;

            foreach (var cardName in data.runDeck) { var card = catalog.Card(cardName); if (card != null) RunDeck.Add(card); }
            foreach (var cardName in data.stormShards) { var card = catalog.Card(cardName); if (card != null) StormShards.Add(card); }
            foreach (var saved in data.unlockedDecks)
            {
                var source = catalog.Deck(saved.source);
                if (source == null) continue;
                var deck = ScriptableObject.CreateInstance<Aeternal.Decks.DeckData>();
                deck.name = source.name;
                deck.deckId = source.deckId;
                deck.description = source.description;
                deck.artwork = source.artwork;
                deck.defaultCards = new List<Aeternal.Decks.CardEntry>();
                foreach (var entry in saved.cards)
                {
                    var card = catalog.Card(entry.card);
                    if (card != null) deck.defaultCards.Add(new Aeternal.Decks.CardEntry { card = card, count = entry.count });
                }
                deck.onShiftIn = source.onShiftIn;
                deck.onShiftOut = source.onShiftOut;
                UnlockedDecks.Add(deck);
            }

            if (data.hasMap)
            {
                var nodes = new List<RunMapNode>();
                foreach (var saved in data.mapNodes)
                {
                    var node = new RunMapNode
                    {
                        id = saved.id, floor = saved.floor, order = saved.order, type = (MapNodeType)saved.type,
                        encounter = catalog.Encounter(saved.encounter, map), visited = saved.visited,
                    };
                    node.next.AddRange(saved.next);
                    nodes.Add(node);
                }
                Map = RunMap.Restore(data.mapFloorCount, nodes);
                CurrentMapNodeId = data.currentMapNodeId;
            }
            return true;
        }

        /// <summary>Has the encounter at this index already been cleared?</summary>
        public bool IsEncounterCleared(int index) => index < ClearedCount;

        /// <summary>Is this the next fightable node? (Used by map nodes to gate clicks.)</summary>
        public bool IsEncounterAvailable(int index) => index == ClearedCount;
    }
}
