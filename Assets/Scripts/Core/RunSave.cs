using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Aeternal.Cards;
using Aeternal.Decks;
using Aeternal.Encounters;

namespace Aeternal.Core
{
    /// <summary>
    /// A run as written to disk. Maps, decks and cards are stored by asset name, encounters by
    /// encounterId (two encounter assets may share a name: both Thanatos fights do), and all are
    /// looked up again through a <see cref="RunCatalog"/> when the run is loaded.
    /// </summary>
    [Serializable]
    public class RunSaveData
    {
        public const int CurrentVersion = 1;

        public int version = CurrentVersion;
        public string mapName;
        /// <summary>Where the next run starts when this one ends (RunManager.LoopMap).</summary>
        public string loopMapName;
        public string mapSceneName;
        /// <summary>Saved as a fight began: continuing restarts that fight.</summary>
        public bool inCombat;

        public List<string> runDeck = new List<string>();
        public List<string> stormShards = new List<string>();
        public List<SavedDeck> unlockedDecks = new List<SavedDeck>();
        public bool blessingReceived;

        public int carriedHealth = -1;
        public int playerMaxHealth;
        public int gold;
        public int aether;
        /// <summary>The run's counters so far (absent in saves from before run summaries).</summary>
        public RunStats stats = new RunStats();

        public int clearedCount;
        public int currentNodeIndex = -1;
        public string currentEncounter;
        public bool openingShown;

        public bool hasMap;
        public int mapFloorCount;
        public List<SavedNode> mapNodes = new List<SavedNode>();
        public int currentMapNodeId = -1;
    }

    /// <summary>A deck awakened by a blessing: its source deck and the cards it holds now.</summary>
    [Serializable]
    public class SavedDeck
    {
        public string source;
        public List<SavedCardEntry> cards = new List<SavedCardEntry>();
    }

    [Serializable]
    public class SavedCardEntry
    {
        public string card;
        public int count;
    }

    [Serializable]
    public class SavedNode
    {
        public int id;
        public int floor;
        public int order;
        public int type;
        public string encounter;
        public List<int> next = new List<int>();
        public bool visited;
    }

    /// <summary>
    /// Every asset a run can refer to, found by walking the region chain from the first map
    /// (MapData.nextMap): its maps, decks and cards keyed by asset name, its encounters by
    /// encounterId.
    /// </summary>
    public class RunCatalog
    {
        readonly Dictionary<string, MapData> maps = new Dictionary<string, MapData>();
        readonly Dictionary<string, DeckData> decks = new Dictionary<string, DeckData>();
        readonly Dictionary<string, CardData> cards = new Dictionary<string, CardData>();
        readonly Dictionary<string, EncounterData> encounters = new Dictionary<string, EncounterData>();
        // Saves written before encounters were keyed by id hold asset names, which can repeat across regions.
        readonly Dictionary<string, List<KeyValuePair<MapData, EncounterData>>> encountersByName =
            new Dictionary<string, List<KeyValuePair<MapData, EncounterData>>>();

        /// <summary>Catalog of every region reachable from firstMap.</summary>
        public static RunCatalog Build(MapData firstMap)
        {
            var catalog = new RunCatalog();
            for (var map = firstMap; map != null && !catalog.maps.ContainsKey(map.name); map = map.nextMap)
                catalog.AddMap(map);
            return catalog;
        }

        public MapData Map(string assetName) => Find(maps, assetName);
        public DeckData Deck(string assetName) => Find(decks, assetName);
        public CardData Card(string assetName) => Find(cards, assetName);

        /// <summary>What a save stores for an encounter: its encounterId, or its asset name if it has none.</summary>
        public static string EncounterKey(EncounterData encounter) =>
            encounter == null ? null : string.IsNullOrEmpty(encounter.encounterId) ? encounter.name : encounter.encounterId;

        /// <summary>
        /// The encounter a save refers to. key is an encounterId; an older save holds an asset
        /// name instead, and when several regions have an encounter of that name the one in
        /// region (the saved run's region) is meant.
        /// </summary>
        public EncounterData Encounter(string key, MapData region)
        {
            if (string.IsNullOrEmpty(key)) return null;
            if (encounters.TryGetValue(key, out var byId)) return byId;
            if (encountersByName.TryGetValue(key, out var named))
            {
                foreach (var pair in named) if (pair.Key == region) return pair.Value;
                return named[0].Value;
            }
            Debug.LogWarning($"[RunCatalog] Saved EncounterData '{key}' no longer exists; skipped.");
            return null;
        }

        void AddMap(MapData map)
        {
            maps[map.name] = map;
            AddDeck(map.startingDeck);
            AddDeck(map.blessingDeck);
            if (map.shiftDecks != null) foreach (var deck in map.shiftDecks) AddDeck(deck);
            AddCards(map.cardRewardPool);
            AddCards(map.stormShardPool);
            if (map.deckRewardPools != null) foreach (var pool in map.deckRewardPools) if (pool != null) AddCards(pool.cards);
            AddEncounters(map, map.encounters);
            AddEncounters(map, map.normalEncounters);
            AddEncounters(map, map.eliteEncounters);
            AddEncounter(map, map.bossEncounter);
        }

        void AddDeck(DeckData deck)
        {
            if (deck == null) return;
            Add(decks, deck);
            if (deck.defaultCards == null) return;
            foreach (var entry in deck.defaultCards) AddCard(entry.card);
        }

        void AddCards(List<CardData> list)
        {
            if (list != null) foreach (var card in list) AddCard(card);
        }

        void AddCard(CardData card)
        {
            if (card != null) Add(cards, card);
        }

        void AddEncounters(MapData map, List<EncounterData> list)
        {
            if (list != null) foreach (var encounter in list) AddEncounter(map, encounter);
        }

        void AddEncounter(MapData map, EncounterData encounter)
        {
            if (encounter == null) return;
            string key = EncounterKey(encounter);
            if (string.IsNullOrEmpty(encounter.encounterId))
                Debug.LogWarning($"[RunCatalog] Encounter '{encounter.name}' has no encounterId; saves fall back to its asset name.");
            if (encounters.TryGetValue(key, out var existing))
            {
                if (existing != encounter)
                    Debug.LogError($"[RunCatalog] Encounters '{existing.name}' and '{encounter.name}' share the id '{key}'; a save can only restore the first.");
            }
            else encounters[key] = encounter;

            if (!encountersByName.TryGetValue(encounter.name, out var named))
                encountersByName[encounter.name] = named = new List<KeyValuePair<MapData, EncounterData>>();
            foreach (var pair in named) if (pair.Key == map && pair.Value == encounter) return;
            named.Add(new KeyValuePair<MapData, EncounterData>(map, encounter));
        }

        static void Add<T>(Dictionary<string, T> table, T asset) where T : UnityEngine.Object
        {
            if (table.TryGetValue(asset.name, out var existing))
            {
                if (existing != asset)
                    Debug.LogWarning($"[RunCatalog] Two {typeof(T).Name} assets are named '{asset.name}'; saves can only tell one apart.");
                return;
            }
            table[asset.name] = asset;
        }

        static T Find<T>(Dictionary<string, T> table, string assetName) where T : class
        {
            if (string.IsNullOrEmpty(assetName)) return null;
            if (table.TryGetValue(assetName, out var asset)) return asset;
            Debug.LogWarning($"[RunCatalog] Saved {typeof(T).Name} '{assetName}' no longer exists; skipped.");
            return null;
        }
    }

    /// <summary>
    /// The save file: one run, as JSON in Application.persistentDataPath, kept through
    /// <see cref="SaveFile"/> (a backup of the save before it; an unreadable save is set aside).
    /// </summary>
    public static class RunSave
    {
        const string FileName = "run.json";

        static string FilePath => Path.Combine(Application.persistentDataPath, FileName);

        /// <summary>Whether there is a saved run to continue.</summary>
        public static bool Exists => SaveFile.Exists(FilePath);

        /// <summary>The latest attempt to save the run failed: what is on disk is older than the run.</summary>
        public static bool LastWriteFailed { get; private set; }

        /// <summary>Saves the run. False if it could not be written (the previous save stays).</summary>
        public static bool Write(RunSaveData data)
        {
            LastWriteFailed = !SaveFile.Write(FilePath, JsonUtility.ToJson(data, true), IsValid);
            return !LastWriteFailed;
        }

        /// <summary>The saved run (or the one before it, if the latest can't be read), or null if there is none.</summary>
        public static RunSaveData Read()
        {
            string text = SaveFile.Read(FilePath, IsValid);
            return text != null ? JsonUtility.FromJson<RunSaveData>(text) : null;
        }

        /// <summary>The run is over: removes its save and backup.</summary>
        public static void Delete()
        {
            SaveFile.Delete(FilePath);
            LastWriteFailed = false;
        }

        /// <summary>Keeps a save that read as JSON but can't be resumed (its region is gone) as .damaged.</summary>
        public static void SetAside() => SaveFile.SetAside(FilePath);

        static bool IsValid(string text)
        {
            try
            {
                var data = JsonUtility.FromJson<RunSaveData>(text);
                return data != null && data.version == RunSaveData.CurrentVersion && !string.IsNullOrEmpty(data.mapName);
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}
