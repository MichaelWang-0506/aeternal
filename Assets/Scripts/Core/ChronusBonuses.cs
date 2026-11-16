using System;
using System.Collections.Generic;
using UnityEngine;

namespace Aeternal.Core
{
    /// <summary>What a Chronus bonus adds to. The numbers are saved in the asset: don't reorder.</summary>
    public enum ChronusBonusKind
    {
        /// <summary>The player's max health in every fight.</summary>
        MaxHealth = 0,
        /// <summary>Gold at the start of each run.</summary>
        StartingGold = 1,
        /// <summary>Max Divine Focus in every fight.</summary>
        DivineFocus = 2,
        /// <summary>Every deck's damage, shield and heal Shift effects.</summary>
        ShiftEffect = 3,
    }

    /// <summary>One line of Chronus's bonus chart: what it adds per level and what each level costs.</summary>
    [Serializable]
    public class ChronusBonus
    {
        [Tooltip("Key the player's level is saved under. Never change it once players have saves.")]
        public string id;
        public string title;
        [TextArea] public string description;
        public ChronusBonusKind kind;
        [Tooltip("Added per level.")]
        public int amountPerLevel = 1;
        [Tooltip("Aether cost of each level, in order. Its length is the top level.")]
        public List<int> costs = new List<int> { 2, 3, 4 };

        /// <summary>The highest level this bonus can reach.</summary>
        public int MaxLevel => costs != null ? costs.Count : 0;
    }

    /// <summary>
    /// Chronus's bonus chart (GDD §5, "the roguelike portion"): the bonuses bought with Aether
    /// between loops. One asset, at Resources/ChronusBonuses.
    /// <example><code>var table = ChronusBonuses.Load(); // null if the asset is missing</code></example>
    /// </summary>
    [CreateAssetMenu(menuName = "Aeternal/Chronus Bonuses")]
    public class ChronusBonuses : ScriptableObject
    {
        public const string ResourcePath = "ChronusBonuses";

        public List<ChronusBonus> bonuses = new List<ChronusBonus>();

        /// <summary>The chart asset, or null if there is none.</summary>
        public static ChronusBonuses Load() => UnityEngine.Resources.Load<ChronusBonuses>(ResourcePath);
    }
}
