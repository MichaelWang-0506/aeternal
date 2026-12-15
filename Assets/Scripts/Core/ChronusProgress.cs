using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Aeternal.Core
{
    /// <summary>Chronus progress as written to disk: banked Aether and each bonus's level.</summary>
    [Serializable]
    public class ChronusSaveData
    {
        public const int CurrentVersion = 1;

        public int version = CurrentVersion;
        public int aether;
        /// <summary>Runs that ended with the last boss beaten.</summary>
        public int runsWon;
        public List<SavedChronusLevel> levels = new List<SavedChronusLevel>();
    }

    /// <summary>A Chronus bonus's level, by bonus id.</summary>
    [Serializable]
    public class SavedChronusLevel
    {
        public string id;
        public int level;
    }

    /// <summary>
    /// What the player keeps between loops: Aether banked when a run ends, and the level of
    /// each Chronus bonus bought with it. Outlives runs; New Game and Continue don't touch it.
    /// The game uses <see cref="Current"/>; tests can build one from a bonus list and no file.
    /// <example><code>
    /// var chronus = ChronusProgress.Current;
    /// chronus.Bank(3);
    /// if (chronus.TryUpgrade(chronus.Bonuses[0])) { /* level rose, Aether spent, saved */ }
    /// int extraHealth = chronus.Total(ChronusBonusKind.MaxHealth);
    /// </code></example>
    /// </summary>
    public class ChronusProgress
    {
        readonly List<ChronusBonus> bonuses = new List<ChronusBonus>();
        readonly Dictionary<string, int> levels = new Dictionary<string, int>();
        readonly Action<ChronusSaveData> save;

        /// <summary>
        /// Progress over the given chart, starting from saved data (null: nothing banked or
        /// bought). save is called after every change (null: nothing is written).
        /// </summary>
        public ChronusProgress(IEnumerable<ChronusBonus> chart, ChronusSaveData data = null, Action<ChronusSaveData> save = null)
        {
            if (chart != null)
                foreach (var bonus in chart)
                    if (bonus != null && !string.IsNullOrEmpty(bonus.id)) bonuses.Add(bonus);
            if (data != null)
            {
                Aether = Mathf.Max(0, data.aether);
                RunsWon = Mathf.Max(0, data.runsWon);
                foreach (var saved in data.levels)
                    if (saved != null && !string.IsNullOrEmpty(saved.id)) levels[saved.id] = saved.level;
            }
            this.save = save;
        }

        /// <summary>The bonuses on the chart, in order.</summary>
        public IReadOnlyList<ChronusBonus> Bonuses => bonuses;

        /// <summary>Aether banked from ended runs and not yet spent.</summary>
        public int Aether { get; private set; }

        /// <summary>Levels bought across all bonuses: 0 on a fresh profile.</summary>
        public int TotalLevels
        {
            get
            {
                int total = 0;
                foreach (var bonus in bonuses) total += Level(bonus);
                return total;
            }
        }

        /// <summary>Runs won on this profile.</summary>
        public int RunsWon { get; private set; }

        /// <summary>Counts a won run; true if it is the profile's first.</summary>
        public bool RecordWin()
        {
            RunsWon++;
            Save();
            return RunsWon == 1;
        }

        /// <summary>Adds a run's Aether to the bank.</summary>
        public void Bank(int amount)
        {
            if (amount <= 0) return;
            Aether += amount;
            Save();
        }

        /// <summary>The bonus's level (0: not bought), never above its top level.</summary>
        public int Level(ChronusBonus bonus)
        {
            if (bonus == null || string.IsNullOrEmpty(bonus.id)) return 0;
            return levels.TryGetValue(bonus.id, out int level) ? Mathf.Clamp(level, 0, bonus.MaxLevel) : 0;
        }

        /// <summary>Aether cost of the bonus's next level, or -1 at the top level.</summary>
        public int NextCost(ChronusBonus bonus)
        {
            int level = Level(bonus);
            return bonus != null && level < bonus.MaxLevel ? bonus.costs[level] : -1;
        }

        /// <summary>Spends Aether to raise the bonus one level; returns whether it did.</summary>
        public bool TryUpgrade(ChronusBonus bonus)
        {
            int cost = NextCost(bonus);
            if (cost < 0 || Aether < cost) return false;
            Aether -= cost;
            levels[bonus.id] = Level(bonus) + 1;
            Save();
            PlaytestLog.Write("upgrade", ("bonus", bonus.id), ("level", Level(bonus)), ("cost", cost), ("aetherLeft", Aether));
            return true;
        }

        /// <summary>Everything the player's bonuses of this kind add together.</summary>
        public int Total(ChronusBonusKind kind)
        {
            int total = 0;
            foreach (var bonus in bonuses)
                if (bonus.kind == kind) total += Level(bonus) * bonus.amountPerLevel;
            return total;
        }

        /// <summary>Forgets all banked Aether and every level.</summary>
        public void Reset()
        {
            Aether = 0;
            RunsWon = 0;
            levels.Clear();
            Save();
        }

        /// <summary>The progress as save data.</summary>
        public ChronusSaveData Capture()
        {
            var data = new ChronusSaveData { aether = Aether, runsWon = RunsWon };
            foreach (var pair in levels) data.levels.Add(new SavedChronusLevel { id = pair.Key, level = pair.Value });
            return data;
        }

        void Save() => save?.Invoke(Capture());

        // ------------------------------------------------------------------
        // The player's own progress, kept on disk
        // ------------------------------------------------------------------

        static ChronusProgress current;

        /// <summary>The player's progress, loaded from disk on first use.</summary>
        public static ChronusProgress Current
        {
            get
            {
                if (current == null)
                {
                    var table = ChronusBonuses.Load();
                    if (table == null) Debug.LogWarning("[ChronusProgress] Resources/ChronusBonuses is missing; there are no Chronus bonuses.");
                    current = new ChronusProgress(table != null ? table.bonuses : null, ChronusSave.Read(), data => ChronusSave.Write(data));
                }
                return current;
            }
        }

        // With domain reload off, statics outlive Play mode: read the file again next time.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() => current = null;
    }

    /// <summary>
    /// The Chronus file: JSON in Application.persistentDataPath, beside the run save but never
    /// deleted with it. Kept through <see cref="SaveFile"/>: a backup of the save before it, and
    /// an unreadable file set aside instead of lost.
    /// </summary>
    public static class ChronusSave
    {
        const string FileName = "chronus.json";

        static string FilePath => Path.Combine(Application.persistentDataPath, FileName);

        /// <summary>Saves the progress. False if it could not be written (the previous file stays).</summary>
        public static bool Write(ChronusSaveData data) => SaveFile.Write(FilePath, JsonUtility.ToJson(data, true), IsValid);

        /// <summary>The saved progress (or the save before it, if the latest can't be read), or null if there is none.</summary>
        public static ChronusSaveData Read()
        {
            string text = SaveFile.Read(FilePath, IsValid);
            return text != null ? JsonUtility.FromJson<ChronusSaveData>(text) : null;
        }

        static bool IsValid(string text)
        {
            try
            {
                var data = JsonUtility.FromJson<ChronusSaveData>(text);
                return data != null && data.version == ChronusSaveData.CurrentVersion;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}
