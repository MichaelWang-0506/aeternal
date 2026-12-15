using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using Aeternal.Combat;
using Aeternal.Stats;

namespace Aeternal.Core
{
    /// <summary>
    /// Counts what happens in a fight into the run's RunStats: damage dealt to the enemy and the
    /// damage of enemy attacks that missed or were dodged. Adds itself to every fight of a run;
    /// needs no scene wiring. (Cards played and Divine Shifts are counted where they succeed:
    /// CardUI and CombatManager.ShiftToDeck.) When the fight ends it writes the fight's line to
    /// the playtest log: who, how long, what it cost and which cards were played.
    /// </summary>
    public class RunStatsTracker : MonoBehaviour
    {
        CombatManager combat;
        HealthComponent enemyHealth;
        static RunStatsTracker current;
        readonly System.Collections.Generic.List<string> cards = new System.Collections.Generic.List<string>();
        int rounds, healthAtStart, shiftsAtStart, dealtAtStart, avoidedAtStart;

        /// <summary>A card was played: counted in the run, and listed in this fight's log line.</summary>
        public static void NoteCardPlayed(Aeternal.Cards.CardData card)
        {
            if (Stats != null) Stats.cardsPlayed++;
            if (current != null && card != null) current.cards.Add(card.DisplayName);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            Attach();
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => Attach();

        static void Attach()
        {
            var run = RunManager.Instance;
            var combat = FindFirstObjectByType<CombatManager>();
            if (run == null || !run.HasActiveRun || combat == null || combat.GetComponent<RunStatsTracker>() != null) return;
            combat.gameObject.AddComponent<RunStatsTracker>().combat = combat;
        }

        IEnumerator Start()
        {
            yield return null; // CombatManager applies the encounter to the enemy first
            enemyHealth = combat.enemy.GetComponent<HealthComponent>();
            enemyHealth.OnDamageTaken += OnEnemyDamaged;
            combat.enemy.OnAttackExecuted += OnEnemyAttacked;
            combat.playerHealth.OnDodged += OnDodged;
            combat.turnManager.OnRoundStart += OnRoundStart;
            combat.OnCombatEnded += OnCombatEnded;
            current = this;
            rounds = 1; // the first round has begun by now
            healthAtStart = combat.playerHealth.getHealth;
            shiftsAtStart = Stats.shifts;
            dealtAtStart = Stats.damageDealt;
            avoidedAtStart = Stats.damageAvoided;
        }

        void OnRoundStart() => rounds++;

        void OnCombatEnded(bool won)
        {
            var run = RunManager.Instance;
            var encounter = run.CurrentEncounter;
            PlaytestLog.Write("fight",
                ("region", run.CurrentMap != null ? run.CurrentMap.regionName : ""),
                ("enemy", encounter != null ? encounter.displayName : combat.enemy.name),
                ("kind", encounter == null ? "" : encounter.isBoss ? "boss" : encounter.isElite ? "elite" : "normal"),
                ("won", won),
                ("rounds", rounds),
                ("healthBefore", healthAtStart),
                ("healthAfter", combat.playerHealth.getHealth),
                ("maxHealth", combat.playerHealth.GetMaxHealth()),
                ("damageDealt", Stats.damageDealt - dealtAtStart),
                ("damageAvoided", Stats.damageAvoided - avoidedAtStart),
                ("shifts", Stats.shifts - shiftsAtStart),
                ("divineFocusLeft", combat.playerResources.currentDF),
                ("chronusLevels", ChronusProgress.Current.TotalLevels),
                ("cards", cards));
        }

        void OnDestroy()
        {
            if (current == this) current = null;
            if (enemyHealth == null) return;
            combat.turnManager.OnRoundStart -= OnRoundStart;
            combat.OnCombatEnded -= OnCombatEnded;
            enemyHealth.OnDamageTaken -= OnEnemyDamaged;
            combat.enemy.OnAttackExecuted -= OnEnemyAttacked;
            combat.playerHealth.OnDodged -= OnDodged;
        }

        static RunStats Stats => RunManager.Instance != null ? RunManager.Instance.Stats : null;

        void OnEnemyDamaged(DamageInfo info)
        {
            if (Stats != null) Stats.damageDealt += info.amount;
        }

        void OnEnemyAttacked(bool hit)
        {
            if (!hit && Stats != null) Stats.damageAvoided += combat.enemy.baseDamage;
        }

        void OnDodged()
        {
            if (Stats != null) Stats.damageAvoided += combat.enemy.baseDamage;
        }
    }
}
