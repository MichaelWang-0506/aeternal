using System.Collections.Generic;
using UnityEngine;
using Aeternal.Stats;
using Aeternal.Cards;

namespace Aeternal.Encounters
{
    /// <summary>One line of story dialogue or narration. A blank speaker is narration.</summary>
    [System.Serializable]
    public class DialogueLine
    {
        public string speaker;
        [TextArea(2, 4)] public string text;
    }

    /// <summary>
    /// Data-driven description of a single combat encounter (one enemy).
    /// Applied to the scene's EnemyController + HealthComponent at combat start, so
    /// a single PlayGameScene can host many different enemies without per-enemy scenes.
    /// Create via: Assets > Create > Aeternal > Encounter.
    /// </summary>
    [CreateAssetMenu(menuName = "Aeternal/Encounter")]
    public class EncounterData : ScriptableObject
    {
        [Header("Identity")]
        public string encounterId = "enemy_default";
        public string displayName = "Enemy";
        [Tooltip("Marks this as a region boss (affects run flow: clearing it completes the region).")]
        public bool isBoss = false;
        [Tooltip("Under a boss's name on its entrance card, e.g. 'King of the Gods'.")]
        public string bossTitle = "";
        [Tooltip("Seconds the entrance card of a boss stays up.")]
        public float bossEntranceSeconds = 2.4f;
        [Tooltip("Marks a tougher-than-normal enemy; shown as ELITE on its HUD.")]
        public bool isElite = false;

        [Header("Stats")]
        [Tooltip("PlayerStats ScriptableObject supplying this enemy's max health / defense (e.g. Goblin.asset, Thanatos.asset).")]
        public PlayerStats stats;

        [Header("Attack")]
        public int baseDamage = 8;
        public DamageType damageType = DamageType.Physical;
        [Tooltip("Attacks of this type hit the enemy harder (None: no weakness). Shown as a WEAK badge on its HUD.")]
        public DamageType weakTo = DamageType.None;
        [Tooltip("Multiplier on attacks of the weakTo type, e.g. 1.5 for half as much again.")]
        public float weaknessMultiplier = 1.5f;
        [Tooltip("Whether this enemy may telegraph AOE (multi-square) attacks.")]
        public bool canAOE = false;
        public int turnsBetweenAttacks = 1;

        [Header("Presentation (optional)")]
        [Tooltip("Sprite to swap onto the enemy's SpriteRenderer, if assigned.")]
        public Sprite sprite;
        [Tooltip("Multiplied into the sprite, so one piece of art can serve several enemies (white = as drawn).")]
        public Color spriteTint = Color.white;
        [Tooltip("Sprite size relative to the scene's enemy; elites and bosses read as bigger threats.")]
        public float spriteScale = 1f;

        [Tooltip("Fight under a storm: dark clouds roll across the backdrop and lightning flashes.")]
        public bool stormy = false;

        [Header("Terrain (GDD: special enemies create terrain that blocks certain areas)")]
        [Tooltip("Every Nth round the enemy raises a wall on a square next to the player (0 = never). " +
                 "Walls never go on the player's square, nor on the last square an attack leaves safe.")]
        public int terrainEvery = 0;
        [Tooltip("Rounds a wall stands before it crumbles.")]
        public int terrainRounds = 2;
        public string terrainName = "CORAL WALL";
        [Tooltip("Banner when a wall rises.")]
        public string terrainWarning = "A wall of coral bursts from the sea floor. You can't step there.";

        [Header("Charged attack (boss mechanic)")]
        [Tooltip("Every Nth round the enemy unleashes a charged attack (0 = never). It is announced " +
                 "the round before, then hits every square but one safe square, for extra damage.")]
        public int chargedAttackEvery = 0;
        [Tooltip("Damage of the charged attack, as a multiple of baseDamage.")]
        public float chargedAttackMultiplier = 2f;
        public string chargedAttackName = "THUNDERBOLT";
        [Tooltip("Title of the banner the round before the charged attack.")]
        public string chargeTitle = "STORM GATHERING";
        [Tooltip("Banner the round before the charged attack.")]
        public string chargeWarning = "The storm gathers. Next round: find the safe square!";
        [Tooltip("Banner when the charged attack is telegraphed.")]
        public string chargeRelease = "Only one square is safe.";

        [Header("Corrosive attack (drowned corpses)")]
        [Tooltip("Every Nth round the enemy's attack is corrosive (0 = never): if it lands, the player is " +
                 "corroded. Dodging it or leaving the square avoids it; a shield does not.")]
        public int corrosiveAttackEvery = 0;
        [Tooltip("Turns the player stays corroded. A new hit starts the count again; it never stacks.")]
        public int corrosionTurns = 2;
        [Tooltip("AP lost at the start of each corroded turn.")]
        public int corrosionAPLoss = 1;
        [Tooltip("What the status is called on the player (popup and badge).")]
        public string corrosionStatusName = "Corroded";
        public string corrosiveAttackName = "CORROSIVE STRIKE";
        [Tooltip("Banner when the corrosive attack is telegraphed.")]
        public string corrosiveWarning = "If this blow lands, you lose 1 AP for 2 turns. Step aside or Dodge.";
        [Tooltip("Badge on the enemy's HUD for that round.")]
        public string corrosiveBadge = "CORROSIVE";

        [Header("Burning attacks (fire enemies)")]
        [Tooltip("Burn every landed attack leaves on the player (0 = none): that much fire damage at each " +
                 "round end while it lasts. More hits add up. Dodging or leaving the square avoids it.")]
        public int burnOnHit = 0;
        [Tooltip("Round ends the Burn lasts, counting the round it lands in.")]
        public int burnRounds = 2;

        [Header("Tactics (how the enemy aims and reacts)")]
        [Tooltip("With Can AOE: chance each round of striking the player's square and both squares beside it.")]
        [Range(0f, 1f)] public float aoeChance = 0.5f;
        [Tooltip("Chance of a sweep: the player's square and one beside it, so only one direction is a single step to safety.")]
        [Range(0f, 1f)] public float sweepChance = 0f;
        [Tooltip("A sweep covers the side the player has dodged to most often this fight.")]
        public bool readsDodges = false;
        [Tooltip("Chance a single-square attack is TRACKING: when it falls, it turns one square after the player.")]
        [Range(0f, 1f)] public float trackingChance = 0f;
        public string trackingName = "TRACKING STRIKE";
        [TextArea(1, 3)]
        public string trackingWarning = "This blow follows you one square. Leap to the far side, Dodge or shield.";
        [Tooltip("Having lost at least this share of its max health in one round, the enemy opens the next with a Guard. 0: never.")]
        [Range(0f, 1f)] public float guardTriggerFraction = 0f;
        [Tooltip("Shield a Guard gives, for that round. Never two rounds in a row.")]
        public int guardShield = 0;
        public string guardName = "GUARD";
        [TextArea(1, 3)]
        public string guardWarning = "Your onslaught made it brace. It shields itself for this round.";
        [Tooltip("At or below this share of its max health the enemy enrages for the rest of the fight. 0: never.")]
        [Range(0f, 1f)] public float enrageBelowFraction = 0f;
        [Tooltip("Damage an enraged enemy adds to every blow.")]
        public int enrageDamageBonus = 0;
        public string enrageName = "ENRAGED";
        [TextArea(1, 3)]
        public string enrageWarning = "Wounded and furious. Its blows hit harder until it falls.";

        /// <summary>True if this enemy has a tactic the player must be told about when it first shows.</summary>
        public bool HasTactics => trackingChance > 0f || guardShield > 0 || enrageDamageBonus > 0;

        [Header("Story (optional)")]
        [Tooltip("Shown before the first turn.")]
        public List<DialogueLine> introDialogue = new List<DialogueLine>();

        [Header("Divine Shift lesson (the fight that introduces Shifting)")]
        [Tooltip("Shown beside the field on the player's turn until they Shift once (empty = no lesson).")]
        [TextArea] public string shiftLesson = "";
        [Tooltip("Shown for a few seconds after that first Shift.")]
        [TextArea] public string shiftLessonDone = "";

        [Header("Scripted death (story fight the player cannot win)")]
        [Tooltip("The enemy cannot drop below 1 HP, and kills the player with an unavoidable attack " +
                 "once triggered. Run by ScriptedDeathDirector; replaces the defeat panel with the epilogue.")]
        public bool scriptedDeath = false;
        [Tooltip("Round on which the killing blow is telegraphed (1 = first round).")]
        public int scriptedDeathRound = 3;
        [Tooltip("...or earlier, once the enemy's health falls to this fraction of its max.")]
        [Range(0f, 1f)] public float scriptedDeathHealthFraction = 0.5f;
        [Tooltip("Damage shown on the killing blow's intent. The blow kills regardless.")]
        public int scriptedDeathDamage = 999;
        [Tooltip("Banner shown when the killing blow is telegraphed (the enemy enrages).")]
        public string rageTitle = "DEATH'S REACH";
        public string rageSubtitle = "Unstoppable: immune to Stun. Ignores Dodge.";
        [Tooltip("Badge on the enemy's HUD while enraged.")]
        public string rageBadge = "UNSTOPPABLE";
        [Tooltip("Added under the enemy's intent while enraged.")]
        public string rageIntentNote = "UNDODGEABLE  ·  UNSTOPPABLE";
        [Tooltip("Shown when the killing blow is telegraphed.")]
        public List<DialogueLine> scriptedDeathDialogue = new List<DialogueLine>();
        [Tooltip("Narration after the player falls.")]
        public List<DialogueLine> epilogue = new List<DialogueLine>();
        [Tooltip("Title card after the epilogue, before returning to the main menu.")]
        public string endingTitle = "To be continued";
    }
}
