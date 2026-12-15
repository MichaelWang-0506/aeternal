using UnityEngine;
using System;
using System.Collections.Generic;
using System.Linq;
using Aeternal.Cards;
using Aeternal.Stats;
using Aeternal.Events;

namespace Aeternal.Enemies
{
    [RequireComponent(typeof(HealthComponent))]
    public class EnemyController : MonoBehaviour
    {
        [Header("Enemy Stats")]
        public string enemyId = "enemy_default";
        [Tooltip("Human-readable name shown in the UI (falls back to enemyId if blank).")]
        public string displayName = "";
        public int baseDamage = 8;
        public DamageType damageType = DamageType.Physical;
        
        [Header("Attack Directions")]
        public bool canAOE = false;
        [Tooltip("Single direction attack (0=Up,1=Right,2=Down,3=Left). Used if directionIndices is empty.")]
        public int directionIndex = 0; // direction of next attack (0=Up,1=Right,2=Down,3=Left)
        
        [Tooltip("Multiple directions for AOE attacks. If set, this takes precedence over directionIndex.")]
        public List<int> directionIndices = new List<int>();
        
        public int turnsBetweenAttacks = 1;
        private int turnCooldown = 0;

        [Header("Refs")]
        public HealthComponent health;

        /// <summary>The encounter's sprite tint; hit flashes return to it.</summary>
        public Color SpriteTint { get; private set; } = Color.white;

        /// <summary>
        /// A status this round's attack leaves on the player if it lands (null: none), and how
        /// many round ends it lasts. Set for a round by the encounter's director.
        /// </summary>
        public StatusEffectData OnHitStatus { get; set; }
        public int OnHitStatusRounds { get; set; }

        /// <summary>Burn every landed attack leaves on the player (0: none), and its length in round ends.</summary>
        public int BurnOnHit { get; private set; }
        public int BurnRounds { get; private set; }
        static readonly StatusEffectData BurnStatus = new StatusEffectData { statusId = "Burn", behavior = StatusEffectBehavior.Burn, behaviorValue = 1 };

        /// <summary>
        /// False: enemies only aim at the player's square (or the three around it) and never
        /// react. Scripted playtests switch tactics off so their numbers stay exact.
        /// </summary>
        public static bool TacticsEnabled = true;

        /// <summary>This round's blow turns one square after the player when it falls.</summary>
        public bool Tracking { get; private set; }
        /// <summary>Enraged for the rest of the fight: enrageDamageBonus is already in baseDamage.</summary>
        public bool Enraged { get; private set; }
        /// <summary>The enemy opened this round with a Guard.</summary>
        public bool GuardedThisRound { get; private set; }

        // The encounter's tactics; null for an enemy set up in the scene.
        Aeternal.Encounters.EncounterData tactics;
        int roundStartHealth = -1;
        int aimedFrom = -1;
        // Which way the player has stepped out of attacks this fight.
        int dodgedClockwise, dodgedCounter;

        public event Action OnIntentChanged;
        /// <summary>Fired when the enemy executes its attack. Arg is true if it hit the player.</summary>
        public event Action<bool> OnAttackExecuted;
        public bool IsAlive => health != null && health.getHealth > 0;

        /// <summary>
        /// Gets all active attack directions. Returns directionIndices if set, otherwise returns single directionIndex.
        /// </summary>
        public List<int> GetAttackDirections()
        {
            if (directionIndices != null && directionIndices.Count > 0)
            {
                return new List<int>(directionIndices);
            }
            return new List<int> { directionIndex };
        }

        /// <summary>
        /// Checks if this is an AOE attack (multiple directions)
        /// </summary>
        public bool IsAOEAttack()
        {
            return directionIndices != null && directionIndices.Count > 0;
        }

        private void Awake()
        {
            health = GetComponent<HealthComponent>();
        }

        /// <summary>
        /// Configure this enemy from an EncounterData asset at combat start. Lets one scene
        /// host any enemy in a run without per-enemy scenes.
        /// </summary>
        public void ApplyEncounter(Aeternal.Encounters.EncounterData data)
        {
            if (data == null) return;

            enemyId = string.IsNullOrEmpty(data.encounterId) ? enemyId : data.encounterId;
            displayName = data.displayName;
            baseDamage = data.baseDamage;
            damageType = data.damageType;
            canAOE = data.canAOE;
            turnsBetweenAttacks = Mathf.Max(1, data.turnsBetweenAttacks);
            BurnOnHit = data.burnOnHit;
            BurnRounds = data.burnRounds;
            tactics = data;

            if (health == null) health = GetComponent<HealthComponent>();
            if (data.stats != null && health != null)
            {
                health.Initialize(data.stats);
            }
            if (health != null)
            {
                health.weakTo = data.weakTo;
                health.weaknessMultiplier = data.weakTo == Aeternal.Cards.DamageType.None ? 1f : data.weaknessMultiplier;
            }

            if (!string.IsNullOrEmpty(data.displayName))
                gameObject.name = data.displayName;

            if (data.sprite != null)
            {
                var sr = GetComponentInChildren<SpriteRenderer>();
                if (sr != null) sr.sprite = data.sprite;
            }

            var body = GetComponentInChildren<SpriteRenderer>();
            if (body != null)
            {
                SpriteTint = data.spriteTint;
                body.color = data.spriteTint;
            }
            if (data.spriteScale > 0f && !Mathf.Approximately(data.spriteScale, 1f))
                transform.localScale *= data.spriteScale;
        }

        public void SetIntent(int direction, int turnsDelay = 1)
        {
            directionIndex = direction;
            directionIndices.Clear(); // Clear AOE when setting single direction
            Tracking = false;
            turnCooldown = turnsDelay;
            OnIntentChanged?.Invoke();
        }

        public void SetIntentAOE(List<int> directions, int turnsDelay = 1)
        {
            if (directions == null || directions.Count == 0)
            {
                Debug.LogWarning("[EnemyController] SetIntentAOE called with empty directions list. Use SetIntent for single direction.");
                return;
            }

            directionIndices = new List<int>(directions);
            Tracking = false;
            // Keep directionIndex for backward compatibility (use first direction)
            if (directions.Count > 0)
                directionIndex = directions[0];
            turnCooldown = turnsDelay;
            OnIntentChanged?.Invoke();
        }

        public void SetIntentAOE(int[] directions, int turnsDelay = 1)
        {
            SetIntentAOE(directions?.ToList(), turnsDelay);
        }

        /// <summary>
        /// Decides this round's attack from where the player stands, after reacting to the round
        /// before (Guard, Enrage). One of:
        /// 1. the player's square and both beside it (canAOE, aoeChance);
        /// 2. a sweep: the player's square and one beside it (sweepChance);
        /// 3. the player's square alone, which may be TRACKING (trackingChance).
        /// </summary>
        public void DecideNextIntent(GameObject player = null)
        {
            var playerPos = player != null ? player.GetComponent<Aeternal.Player.PlayerPositioningComponent>() : null;
            if (playerPos == null)
            {
                // Fallback: simple pattern rotate clockwise if player not found
                directionIndex = (directionIndex + 1) % 4;
                directionIndices.Clear(); // Clear AOE, use single direction
                OnIntentChanged?.Invoke();
                return;
            }

            ReactToLastRound();
            int standing = playerPos.facingIndex;
            aimedFrom = standing;
            bool smart = TacticsEnabled && tactics != null;

            if (canAOE && UnityEngine.Random.value < (tactics != null ? tactics.aoeChance : 0.5f))
            {
                SetIntentAOE(new List<int> { (standing + 3) % 4, standing, (standing + 1) % 4 });
                return;
            }
            if (smart && UnityEngine.Random.value < tactics.sweepChance)
            {
                int side = SweepSide(standing);
                // Never a sweep that leaves no open square to stand on.
                if (!IsBlocked((side + 2) % 4) || !IsBlocked((standing + 2) % 4))
                {
                    SetIntentAOE(new List<int> { standing, side });
                    return;
                }
            }
            SetIntent(standing);
            // Tracking is only fair if the far square can be leapt to.
            if (smart && UnityEngine.Random.value < tactics.trackingChance && !IsBlocked((standing + 2) % 4))
            {
                Tracking = true;
                OnIntentChanged?.Invoke();
            }
        }

        static bool IsBlocked(int square)
        {
            var terrain = Aeternal.Combat.BattlefieldTerrain.Current;
            return terrain != null && terrain.IsBlocked(square);
        }

        /// <summary>
        /// The square beside the player a sweep also covers: the open one if the other is walled
        /// off, else (readsDodges) the side the player has dodged to more often, else either.
        /// </summary>
        int SweepSide(int standing)
        {
            int clockwise = (standing + 1) % 4, counter = (standing + 3) % 4;
            bool clockwiseBlocked = IsBlocked(clockwise), counterBlocked = IsBlocked(counter);
            if (clockwiseBlocked != counterBlocked) return clockwiseBlocked ? counter : clockwise;
            if (tactics.readsDodges && dodgedClockwise != dodgedCounter) return dodgedClockwise > dodgedCounter ? clockwise : counter;
            return UnityEngine.Random.value < 0.5f ? clockwise : counter;
        }

        /// <summary>
        /// Round-start reactions. Guard: a shield for this round, if the last round cost the enemy
        /// guardTriggerFraction of its max health (never two rounds running, and not while stunned).
        /// Enrage: once at or below enrageBelowFraction, enrageDamageBonus on every blow.
        /// </summary>
        void ReactToLastRound()
        {
            bool guardedBefore = GuardedThisRound;
            GuardedThisRound = false;
            if (!TacticsEnabled || tactics == null || health == null) return;

            int now = health.getHealth, max = health.GetMaxHealth();
            int lost = roundStartHealth - now;
            roundStartHealth = now;
            var fx = Aeternal.FX.CombatFXManager.Instance;
            var style = Aeternal.FX.BattlefieldStyle.Load();

            if (!Enraged && tactics.enrageDamageBonus > 0 && now <= max * tactics.enrageBelowFraction)
            {
                Enraged = true;
                baseDamage += tactics.enrageDamageBonus;
                if (fx != null) fx.FloatAt(transform.position, tactics.enrageName, style.bleedColor);
                Aeternal.UI.ActionLog.Instance?.AddMessage($"{displayName} is enraged: +{tactics.enrageDamageBonus} damage");
            }

            var status = GetComponent<Aeternal.Status.StatusManager>();
            bool canAct = status == null || status.CanAct();
            if (tactics.guardShield > 0 && tactics.guardTriggerFraction > 0f && !guardedBefore && canAct
                && lost >= Mathf.CeilToInt(max * tactics.guardTriggerFraction))
            {
                health.AddShield(tactics.guardShield, 1, "Guard");
                GuardedThisRound = true;
                if (fx != null) fx.FloatAt(transform.position, $"{tactics.guardName} +{tactics.guardShield}", style.shieldBarColor);
                Aeternal.UI.ActionLog.Instance?.AddMessage($"{displayName} guards: {tactics.guardShield} shield this round");
            }
        }

        public void ExecuteIntent(GameObject player)
        {
            if (!IsAlive) return;

            // Check if enemy can act (not affected by Blackout)
            var statusManager = GetComponent<Aeternal.Status.StatusManager>();
            if (statusManager != null && !statusManager.CanAct())
            {
                EventBus.RaiseLog("Enemy is affected by Blackout and cannot act");
                Aeternal.UI.ActionLog.Instance?.AddMessage("Enemy is affected by Blackout and cannot act");
                return;
            }

            var pPos = player.GetComponent<Player.PlayerPositioningComponent>();
            if (pPos == null) return;

            int standing = pPos.facingIndex;
            bool hit = GetAttackDirections().Contains(standing);
            if (aimedFrom >= 0)
            {
                int moved = (standing - aimedFrom + 4) % 4;
                if (moved == 1) dodgedClockwise++;
                else if (moved == 3) dodgedCounter++;
            }
            // A tracking blow turns one square after a player who stepped just beside it.
            if (Tracking && !hit && (standing - directionIndex + 4) % 2 == 1)
            {
                SetIntent(standing);
                hit = true;
                Aeternal.UI.ActionLog.Instance?.AddMessage($"{displayName}'s blow tracked you");
            }
            Tracking = false;
            var attackDirections = GetAttackDirections();

            string[] directionNames = { "Up", "Right", "Down", "Left" };
            string directionStr = IsAOEAttack() 
                ? string.Join(", ", attackDirections.Select(d => directionNames[d]))
                : directionNames[directionIndex];

            if (hit)
            {
                var hc = player.GetComponent<HealthComponent>();
                if (hc != null)
                {
                    int healthBefore = hc.getHealth;
                    var playerStatus = player.GetComponent<Aeternal.Status.StatusManager>();
                    bool dodged = playerStatus.HasStatusBehavior(StatusEffectBehavior.Dodge);
                    var dmg = new DamageInfo(baseDamage, damageType);
                    hc.TakeDamage(dmg);
                    if (OnHitStatus != null && !dodged)
                    {
                        // A hit on someone already afflicted starts the count again, without stacking.
                        int stacks = playerStatus.HasStatusBehavior(OnHitStatus.behavior) ? 0 : 1;
                        playerStatus.AddStatus(OnHitStatus.statusId, stacks, OnHitStatusRounds, OnHitStatus);
                    }
                    if (BurnOnHit > 0 && !dodged) playerStatus.AddStatus(BurnStatus.statusId, BurnOnHit, BurnRounds, BurnStatus);
                    int healthAfter = hc.getHealth;
                    int actualDamage = healthBefore - healthAfter;

                    string msg = $"Enemy attacked {directionStr} - Hit player for {actualDamage} {damageType} damage";
                    EventBus.RaiseLog(msg);
                    Aeternal.UI.ActionLog.Instance?.AddMessage(msg);
                }
                OnAttackExecuted?.Invoke(true);
            }
            else
            {
                string msg = $"Enemy attacked {directionStr} - Missed";
                EventBus.RaiseLog(msg);
                Aeternal.UI.ActionLog.Instance?.AddMessage(msg);
                OnAttackExecuted?.Invoke(false);
            }

            // Note: Intent for next round is decided at round start in CombatManager
            // so the player can see it before their turn
        }
    }
}
