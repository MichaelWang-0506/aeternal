namespace Aeternal.Cards
{
    /// <summary>
    /// Types of effects that can be applied by cards
    /// </summary>
    public enum EffectType
    {
        Damage,          // Deal damage to target
        Heal,           // Heal target
        AddShield,      // Add shield to target
        ModifyAP,       // Modify Action Points
        ModifyDF,       // Modify Divine Focus
        DrawCards,      // Draw cards (magnitude = number of cards)
        RecycleCards,   // Recycle cards from discard pile to end of draw pile (magnitude = number of cards)
        Move,           // Move player (magnitude = squares, can be negative for counterclockwise)
        ApplyStatus,    // Apply a status effect
        EraseAllEffects, // Remove all status effects from target
        RaiseTerrain,   // Raise terrain on a square (magnitude = rounds it lasts; terrainPlacement = where)
        ExtendStatus,   // Multiply the remaining rounds of the target's status with statusEffectData's behavior by magnitude
        ConsumeStatus   // Remove the target's status with statusEffectData's behavior; deal magnitude damage per remaining round
    }

    /// <summary>When an effect applies. Effects with an unmet condition are skipped.</summary>
    public enum EffectCondition
    {
        Always,
        TerrainBehindEnemy,   // terrain stands on the square across the enemy from the player
        EnemyBleeding,      // the enemy has Bleeding
        EnemyStunned,       // the enemy is stunned (Blackout)
        EnemyBurning,       // the enemy has Burn
        EnemyCaged,         // the enemy is in a water cage
        OnThreatenedSquare, // the caster stands where the enemy's telegraphed attack lands
        OnSafeSquare        // the caster stands where it does not
    }

    /// <summary>Where a RaiseTerrain effect puts its terrain.</summary>
    public enum TerrainPlacement
    {
        BehindEnemy,     // the square across the enemy from the player
        PreviousSquare   // the square the player stood on when the card was played
    }

    /// <summary>
    /// Whether an effect's condition holds. One rule for CardResolver (the real fight) and
    /// CardForecast (the preview), so the two cannot drift apart.
    /// </summary>
    public static class EffectConditions
    {
        /// <param name="terrainBehindEnemy">Terrain stands across the enemy from the caster.</param>
        /// <param name="enemyHas">Whether the enemy carries a status of that behaviour.</param>
        /// <param name="threatened">The enemy's telegraphed attack lands on the caster's square.</param>
        public static bool Met(EffectCondition condition, bool terrainBehindEnemy,
                               System.Func<StatusEffectBehavior, bool> enemyHas, bool threatened)
        {
            switch (condition)
            {
                case EffectCondition.TerrainBehindEnemy: return terrainBehindEnemy;
                case EffectCondition.EnemyBleeding: return enemyHas(StatusEffectBehavior.Bleeding);
                case EffectCondition.EnemyStunned: return enemyHas(StatusEffectBehavior.Blackout);
                case EffectCondition.EnemyBurning: return enemyHas(StatusEffectBehavior.Burn);
                case EffectCondition.EnemyCaged: return enemyHas(StatusEffectBehavior.Caged);
                case EffectCondition.OnThreatenedSquare: return threatened;
                case EffectCondition.OnSafeSquare: return !threatened;
                default: return true;
            }
        }

        /// <summary>
        /// The enemy's telegraphed attack covers the square: it is alive, not stunned, and aims
        /// there. A tracking blow that would turn after the player does not count.
        /// </summary>
        public static bool Threatens(Aeternal.Enemies.EnemyController enemy, bool enemyStunned, int square) =>
            enemy != null && enemy.IsAlive && !enemyStunned && square >= 0 && enemy.GetAttackDirections().Contains(square);
    }
}
