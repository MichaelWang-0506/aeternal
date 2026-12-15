using System;

namespace Aeternal.Core
{
    /// <summary>
    /// What happened in one run (one loop, from the first region to a defeat or the last boss):
    /// counted as the run goes, saved with it, and shown on the run summary when it ends.
    /// </summary>
    [Serializable]
    public class RunStats
    {
        /// <summary>Seconds played (time in the pause menu is not counted).</summary>
        public float seconds;
        public int enemiesDefeated;
        public int bossesDefeated;
        public int regionsCleared;
        public int cardsPlayed;
        public int shifts;
        public int damageDealt;
        /// <summary>Damage of enemy attacks that missed or were dodged.</summary>
        public int damageAvoided;

        // Filled in when the run ends.
        public bool victory;
        /// <summary>The first time the last boss fell on this profile.</summary>
        public bool firstClear;
        public int regionsTotal;
        /// <summary>Region the run ended in.</summary>
        public string regionName;
        /// <summary>The enemy that ended the run (defeats only).</summary>
        public string defeatedBy;
        /// <summary>The decks held at the end, e.g. "Steampunk, Zeus".</summary>
        public string finalDecks;
        public int deckSize;
        public int aetherBanked;

        /// <summary>The run's length as m:ss (or h:mm:ss past an hour).</summary>
        public string Duration
        {
            get
            {
                int total = (int)seconds;
                return total >= 3600 ? $"{total / 3600}:{total / 60 % 60:00}:{total % 60:00}" : $"{total / 60}:{total % 60:00}";
            }
        }

        /// <summary>A copy, so a finished run's numbers stay as they were.</summary>
        public RunStats Copy() => (RunStats)MemberwiseClone();
    }
}
