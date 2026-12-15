using System.Collections.Generic;
using UnityEngine;
using Aeternal.Combat;
using Aeternal.Enemies;
using Aeternal.Player;
using Aeternal.Stats;
using Aeternal.Status;

namespace Aeternal.Cards
{
    /// <summary>
    /// What playing a card would do right now, worked out without changing anything: where the
    /// player ends up, what the enemy and the player lose or gain, terrain raised, and whether
    /// the enemy's telegraphed attack then lands. Follows CardResolver effect by effect; shown
    /// on the battlefield while a card in hand is hovered (FX/CardPlayPreview).
    /// <example><code>var f = CardForecast.For(card, player, enemy, BattlefieldTerrain.Current);
    /// if (f.Moves) Debug.Log($"to square {f.toSquare}, takes {f.incoming}");</code></example>
    /// </summary>
    public class CardForecast
    {
        /// <summary>The player has the AP for the card.</summary>
        public bool affordable = true;
        /// <summary>The player is not stunned.</summary>
        public bool canAct = true;
        /// <summary>The card would resolve if clicked.</summary>
        public bool Playable => affordable && canAct;

        /// <summary>Square the player stands on now and after the card (0=Up, 1=Right, 2=Down, 3=Left; -1 unknown).</summary>
        public int fromSquare = -1, toSquare = -1;
        /// <summary>Terrain cut a move short (or stopped it entirely).</summary>
        public bool moveBlocked;
        public bool Moves => toSquare != fromSquare;

        /// <summary>Health and shield the enemy loses.</summary>
        public int enemyHealthLoss, enemyShieldLoss;
        public bool enemyDies;
        /// <summary>Health the card costs the player, health it restores, shield it adds.</summary>
        public int selfHealthLoss, heal, shield;

        /// <summary>Square terrain rises on, or -1.</summary>
        public int wallSquare = -1;
        /// <summary>Rounds of water cage if the raised terrain collapses into one, else 0.</summary>
        public int cageRounds;

        /// <summary>The enemy's telegraphed attack reaches the player's final square.</summary>
        public bool attacked;
        /// <summary>It reaches it only by turning after the player (a tracking blow).</summary>
        public bool tracked;
        /// <summary>Health that attack takes after Dodge and shields (0 when it misses).</summary>
        public int incoming;
        /// <summary>The card gives the player a Dodge.</summary>
        public bool givesDodge;
        /// <summary>
        /// A scripted killing blow is readied (EncounterStoryDirector.DeathBlowArmed): it lands
        /// whatever the card does, and incoming is all the health the player has left.
        /// </summary>
        public bool inevitable;

        /// <summary>Short upper-case lines for everything else the card does to each side.</summary>
        public readonly List<string> enemyNotes = new List<string>();
        public readonly List<string> selfNotes = new List<string>();

        /// <summary>A stand-in for a HealthComponent that hits can be tried on.</summary>
        class Body
        {
            public int health, max, shield;
            public bool dodge, invulnerable, overheal, exists;
            HealthComponent weakness;   // the real body, asked what it is weak to

            public Body(GameObject go)
            {
                var hc = go != null ? go.GetComponent<HealthComponent>() : null;
                if (hc == null) return;
                exists = true;
                weakness = hc;
                health = hc.getHealth;
                max = hc.GetMaxHealth();
                shield = hc.GetTotalShield();
                invulnerable = hc.invulnerable;
                overheal = hc.statsRef != null && hc.statsRef.allowOverheal;
                var sm = go.GetComponent<StatusManager>();
                dodge = sm != null && sm.HasStatusBehavior(StatusEffectBehavior.Dodge);
            }

            /// <summary>Same order as HealthComponent.TakeDamage: Dodge, the weakness multiplier, then shields (not for True damage), then health.</summary>
            public void Hit(int amount, DamageType type, out int healthLoss, out int shieldLoss)
            {
                healthLoss = shieldLoss = 0;
                if (!exists || invulnerable) return;
                if (dodge) { dodge = false; return; }
                amount = weakness.Weakened(amount, type);
                if (type != DamageType.True)
                {
                    shieldLoss = Mathf.Min(shield, amount);
                    shield -= shieldLoss;
                }
                healthLoss = Mathf.Min(health, amount - shieldLoss);
                health -= healthLoss;
            }
        }

        /// <summary>Forecasts one card for the current state of the fight. terrain may be null.</summary>
        public static CardForecast For(CardData card, GameObject caster, GameObject enemy, BattlefieldTerrain terrain) =>
            card == null ? new CardForecast() : ForEffects(card.effects, card.costAP, caster, enemy, terrain);

        /// <summary>
        /// Forecasts a list of effects resolved in order (a card's, or a Divine Shift's) for the
        /// current state of the fight. costAP 0 for effects that cost no Action Points.
        /// </summary>
        public static CardForecast ForEffects(IEnumerable<EffectPayload> effects, int costAP, GameObject caster, GameObject enemy,
                                              BattlefieldTerrain terrain)
        {
            var f = new CardForecast();
            if (effects == null || caster == null) return f;

            var resources = caster.GetComponent<Resources.ResourceComponent>();
            f.affordable = resources == null || resources.currentAP >= costAP;
            var casterStatus = caster.GetComponent<StatusManager>();
            f.canAct = casterStatus == null || casterStatus.CanAct();

            var pos = caster.GetComponent<PlayerPositioningComponent>();
            int square = pos != null ? pos.facingIndex : -1;
            f.fromSquare = f.toSquare = square;
            int startSquare = square;

            var walls = new bool[BattlefieldTerrain.Squares];
            for (int i = 0; i < walls.Length; i++) walls[i] = terrain != null && terrain.IsBlocked(i);
            var self = new Body(caster);
            var foe = new Body(enemy);
            var enemyStatus = enemy != null ? enemy.GetComponent<StatusManager>() : null;
            // The story's rules for a fight the player is meant to lose (Combat/EncounterStoryDirector):
            // the enemy is held at 1 health, and once it readies the killing blow it is immune to
            // statuses and the player's Dodge fails.
            bool cannotDie = EncounterStoryDirector.IsScriptedDeathFight;
            f.inevitable = EncounterStoryDirector.DeathBlowArmed;

            // Statuses this card has put on the enemy so far: a later effect's condition sees them.
            var applied = new HashSet<StatusEffectBehavior>();
            var threat = enemy != null ? enemy.GetComponent<EnemyController>() : null;
            bool EnemyHas(StatusEffectBehavior behavior) =>
                applied.Contains(behavior) || (enemyStatus != null && enemyStatus.HasStatusBehavior(behavior));

            // Summed over the card, so a bonus effect reads as one total ("+3 DF", not "+1 DF, +2 DF").
            int ap = 0, df = 0, draw = 0;

            foreach (var eff in effects)
            {
                if (eff == null) continue;
                if (!EffectConditions.Met(eff.condition, square >= 0 && walls[(square + 2) % 4], EnemyHas,
                                          EffectConditions.Threatens(threat, EnemyHas(StatusEffectBehavior.Blackout), square))) continue;
                bool onSelf = eff.target == EffectTarget.Self;
                bool onEnemy = eff.target == EffectTarget.Enemy;
                var notes = onSelf ? f.selfNotes : f.enemyNotes;
                switch (eff.effectType)
                {
                    case EffectType.Damage:
                        if (onEnemy) f.HitEnemy(foe, eff.magnitude, eff.damageType);
                        else if (onSelf)
                        {
                            self.Hit(eff.magnitude, eff.damageType, out int lost, out _);
                            f.selfHealthLoss += lost;
                        }
                        break;
                    case EffectType.Heal:
                        if (onSelf && self.exists)
                        {
                            int healed = self.overheal ? eff.magnitude : Mathf.Clamp(self.max - self.health, 0, eff.magnitude);
                            self.health += healed;
                            f.heal += healed;
                        }
                        break;
                    case EffectType.AddShield:
                        if (onSelf) { self.shield += eff.magnitude; f.shield += eff.magnitude; }
                        else if (onEnemy) { foe.shield += eff.magnitude; f.enemyNotes.Add($"+{eff.magnitude} SHIELD"); }
                        break;
                    case EffectType.ModifyAP:
                        ap += eff.magnitude;
                        break;
                    case EffectType.ModifyDF:
                        df += eff.magnitude;
                        break;
                    case EffectType.DrawCards:
                        draw += Mathf.Max(0, eff.magnitude);
                        break;
                    case EffectType.RecycleCards:
                        if (eff.magnitude > 0) f.selfNotes.Add($"RECYCLE {eff.magnitude}");
                        break;
                    case EffectType.Move:
                        if (square < 0) break;
                        int landed = BattlefieldTerrain.MoveTarget(s => walls[s], square, eff.magnitude, out bool blocked);
                        f.moveBlocked |= blocked;
                        square = landed;
                        break;
                    case EffectType.ApplyStatus:
                        if (eff.statusEffectData == null || !(onSelf || onEnemy)) break;
                        if (f.inevitable)
                        {
                            if (onEnemy) notes.Add("IMMUNE");
                            else if (eff.statusEffectData.behavior == StatusEffectBehavior.Dodge) notes.Add("DODGE HAS NO EFFECT");
                            else notes.Add("+" + eff.statusEffectData.statusId.ToUpperInvariant());
                            break;
                        }
                        notes.Add("+" + eff.statusEffectData.statusId.ToUpperInvariant());
                        if (onEnemy) applied.Add(eff.statusEffectData.behavior);
                        if (onSelf && eff.statusEffectData.behavior == StatusEffectBehavior.Dodge) self.dodge = f.givesDodge = true;
                        break;
                    case EffectType.EraseAllEffects:
                        if (onSelf || onEnemy) notes.Add("CLEARS EFFECTS");
                        break;
                    case EffectType.RaiseTerrain:
                        if (terrain == null || square < 0) break;
                        int at = eff.terrainPlacement == TerrainPlacement.PreviousSquare ? startSquare : (square + 2) % 4;
                        if (at == square || walls[at] || eff.magnitude <= 0) break;
                        walls[at] = true;
                        f.wallSquare = at;
                        int standing = 0;
                        foreach (bool wall in walls) if (wall) standing++;
                        if (standing >= 2 && enemyStatus != null && eff.statusEffectData != null
                            && eff.statusEffectData.behavior == StatusEffectBehavior.Caged)
                        {
                            for (int i = 0; i < walls.Length; i++) walls[i] = false;
                            f.cageRounds = Mathf.Max(1, eff.durationRounds);
                            f.enemyNotes.Add($"CAGED {f.cageRounds}R");
                        }
                        break;
                    case EffectType.ExtendStatus:
                    case EffectType.ConsumeStatus:
                        if (eff.statusEffectData == null) break;
                        var sm = onSelf ? casterStatus : enemyStatus;
                        var status = sm != null ? sm.GetStatusByBehavior(eff.statusEffectData.behavior) : null;
                        if (status == null) break;
                        string what = eff.statusEffectData.behavior.ToString().ToUpperInvariant();
                        if (eff.effectType == EffectType.ExtendStatus)
                        {
                            notes.Add($"{what} {Mathf.Max(status.remainingRounds, status.remainingRounds * Mathf.Max(1, eff.magnitude))}R");
                            break;
                        }
                        notes.Add("ENDS " + what);
                        if (onEnemy) applied.Remove(eff.statusEffectData.behavior);
                        int burst = status.remainingRounds * Mathf.Max(0, eff.magnitude);
                        if (burst <= 0) break;
                        if (onSelf)
                        {
                            self.Hit(burst, eff.damageType, out int lost, out _);
                            f.selfHealthLoss += lost;
                        }
                        else f.HitEnemy(foe, burst, eff.damageType);
                        break;
                }
            }

            if (ap != 0) f.selfNotes.Add($"{ap:+#;-#} AP");
            if (df != 0) f.selfNotes.Add($"{df:+#;-#} DF");
            if (draw > 0) f.selfNotes.Add($"DRAW {draw}");

            f.toSquare = square;
            if (cannotDie && foe.exists && foe.health <= 0)
            {
                // Held at 1 health: the last point never comes off.
                f.enemyHealthLoss = Mathf.Max(0, f.enemyHealthLoss - (1 - foe.health));
                foe.health = 1;
            }
            f.enemyDies = foe.exists && foe.health <= 0 && (f.enemyHealthLoss > 0);

            // The enemy's telegraphed attack against where the player would then stand.
            var controller = enemy != null ? enemy.GetComponent<EnemyController>() : null;
            bool acts = controller != null && controller.IsAlive && !f.enemyDies
                        && (enemyStatus == null || enemyStatus.CanAct());
            if (f.inevitable)
            {
                f.attacked = true;
                f.incoming = self.health;
            }
            else if (acts && square >= 0)
            {
                bool struck = controller.GetAttackDirections().Contains(square);
                f.tracked = !struck && controller.Tracking && (square - controller.directionIndex + 4) % 2 == 1;
                f.attacked = struck || f.tracked;
                if (f.attacked) self.Hit(controller.baseDamage, controller.damageType, out f.incoming, out _);
            }
            return f;
        }

        void HitEnemy(Body foe, int amount, DamageType type)
        {
            foe.Hit(amount, type, out int health, out int shield);
            enemyHealthLoss += health;
            enemyShieldLoss += shield;
        }
    }
}
