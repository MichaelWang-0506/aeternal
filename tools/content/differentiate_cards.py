"""Gives cards that did the same thing as another card an effect of their own.

Usage: python3 tools/content/differentiate_cards.py   (from the project root; no dependencies)
Rewrites the cost, description and effects of each card asset whose `id` is listed in CARDS,
including the copies other regions keep under another asset name. Safe to run again, and
to be run again after gen_atlantis.py or gen_levels34.py, which write the older effects.

Effect numbers follow Assets/Scripts/Cards/EffectType.cs, EffectPayload.cs and DamageType.cs.
"""
import glob
import re

# EffectType
DAMAGE, HEAL, SHIELD, AP, DF, DRAW, MOVE, STATUS, ERASE, EXTEND = 0, 1, 2, 3, 4, 5, 7, 8, 9, 11
# EffectTarget
SELF, ENEMY = 0, 1
# DamageType
PHYSICAL, TRUE, FIRE, LIGHTNING, WATER = 0, 1, 2, 3, 4
# EffectCondition
ALWAYS, TERRAIN_BEHIND, BLEEDING, STUNNED, BURNING, CAGED, THREATENED, SAFE = range(8)
# statusId, StatusEffectBehavior, behaviorValue (and, for the cage, growthPerRound)
BLEED = ('Bleeding', 1, 1)
DODGE = ('Dodge', 2, 0)
BURN = ('Burn', 6, 1)
STUN = ('Blackout', 3, 0)
CAGE = ('Caged', 4, 5, 2)
NO_STATUS = ('', 0, 0)


def eff(kind, magnitude, target=SELF, damage=PHYSICAL, rounds=0, status=NO_STATUS, when=ALWAYS):
    return dict(kind=kind, magnitude=magnitude, target=target, damage=damage, rounds=rounds, status=status, when=when)


def hit(amount, damage=PHYSICAL, when=ALWAYS):
    return eff(DAMAGE, amount, ENEMY, damage, when=when)


# id -> (AP cost, description, effects in the order they resolve)
CARDS = {
    # --- Zeus: reads the telegraph. Standing where the blow will land pays. ---
    'zeus_punch': (1, 'Deal 2 lightning damage. Draw 1 card.',
                   [hit(2, LIGHTNING), eff(DRAW, 1)]),
    'zeus_combo': (2, 'Deal 5 lightning damage, +5 if the enemy is Stunned.',
                   [hit(5, LIGHTNING), hit(5, LIGHTNING, STUNNED)]),
    'zeus_rage': (3, 'Deal 9 lightning damage, +6 on a threatened square.',
                  [hit(9, LIGHTNING), hit(6, LIGHTNING, THREATENED)]),
    'zeus_static_charge': (1, 'Gain 1 Divine Focus, +2 on a threatened square.',
                           [eff(DF, 1), eff(DF, 2, when=THREATENED)]),
    'zeus_armor': (1, 'Gain 4 shield, +5 on a threatened square.',
                   [eff(SHIELD, 4), eff(SHIELD, 5, when=THREATENED)]),
    'zeus_eye_of_the_storm': (2, 'Gain Dodge. On a threatened square: deal 6 lightning damage.',
                              [eff(STATUS, 1, SELF, rounds=1, status=DODGE), hit(6, LIGHTNING, THREATENED)]),
    'zeus_overload': (0, 'Gain 1 Action Point, +2 on a threatened square.',
                      [eff(AP, 1), eff(AP, 2, when=THREATENED)]),
    'zeus_spear': (2, 'Deal 5 lightning damage, +4 from a safe square. Move clockwise once.',
                   [hit(5, LIGHTNING), hit(4, LIGHTNING, SAFE), eff(MOVE, 1)]),
    'zeus_teleport': (1, 'Move to the other side. Gain 1 Divine Focus.',
                      [eff(MOVE, 2), eff(DF, 1)]),
    # --- Steampunk: Bleed and Stun set up the next blow. ---
    'steammist': (3, 'Gain Dodge: negate the next enemy attack. Draw 1 card.',
                  [eff(STATUS, 1, SELF, rounds=1, status=DODGE), eff(DRAW, 1)]),
    'backstab': (1, 'Deal 2 damage, +5 if Stunned. Move to the other side.',
                 [hit(2), hit(5, when=STUNNED), eff(MOVE, 2)]),
    'swordswing': (2, 'Deal 3 damage, +4 if Bleeding. Move clockwise once.',
                   [hit(3), hit(4, when=BLEEDING), eff(MOVE, 1)]),
    'rivet_shot': (1, 'Deal 4 damage that ignores shield.',
                   [hit(4, TRUE)]),
    'field_repair': (1, 'Restore 3 health. Gain 3 shield.',
                     [eff(HEAL, 3), eff(SHIELD, 3)]),
    'hemorrhage': (2, 'Bleeding enemy: deal 5 damage. Then apply 3 Bleed for 3 rounds.',
                   [hit(5, when=BLEEDING), eff(STATUS, 3, ENEMY, rounds=3, status=BLEED)]),
    'skullSmash': (2, 'Deal 5 damage. Stun the enemy for 1 round.',
                   [hit(5), eff(STATUS, 1, ENEMY, rounds=1, status=STUN)]),
    'disembowel': (2, "Deal 4 damage. Double the rounds left on the enemy's Bleed.",
                   [hit(4), eff(EXTEND, 2, ENEMY, status=BLEED)]),
    # --- Poseidon: terrain and the cage. ---
    'poseidon_water_cage': (2, 'Cage the enemy for 1 round: 5 damage at round end, +2 per round held.',
                            [eff(STATUS, 1, ENEMY, rounds=1, status=CAGE)]),
    'poseidon_maelstrom': (3, 'Cage the enemy for 2 rounds. +6 water damage with terrain behind it.',
                           [eff(STATUS, 1, ENEMY, rounds=2, status=CAGE), hit(6, WATER, TERRAIN_BEHIND)]),
    'poseidon_protection': (1, 'Gain 5 shield, +4 with terrain behind the enemy.',
                            [eff(SHIELD, 5), eff(SHIELD, 4, when=TERRAIN_BEHIND)]),
    'poseidon_tidal_surge': (2, 'Deal 6 water damage, +6 if the enemy is Caged.',
                             [hit(6, WATER), hit(6, WATER, CAGED)]),
    'poseidon_riptide': (1, 'Deal 3 water damage, +4 with terrain behind it. Move counterclockwise.',
                         [hit(3, WATER), hit(4, WATER, TERRAIN_BEHIND), eff(MOVE, -1)]),
    # --- Hephaestus: everything is better against a Burning enemy. ---
    'hephaestus_cauterize': (1, 'Clear your status effects. Restore 4 health.',
                             [eff(ERASE, 0), eff(HEAL, 4)]),
    'hephaestus_armor': (1, 'Gain 4 shield, +4 if the enemy is Burning.',
                         [eff(SHIELD, 4), eff(SHIELD, 4, when=BURNING)]),
    'hephaestus_hammer': (2, 'Deal 6 fire damage, +5 if the enemy is Burning.',
                          [hit(6, FIRE), hit(5, FIRE, BURNING)]),
    'hephaestus_stoke': (1, 'Draw 1 card, +2 if the enemy is Burning.',
                         [eff(DRAW, 1), eff(DRAW, 2, when=BURNING)]),
    'hephaestus_kindle': (1, 'Gain 1 Divine Focus, +1 if the enemy is Burning.',
                          [eff(DF, 1), eff(DF, 1, when=BURNING)]),
    'hephaestus_lava_step': (1, 'Move clockwise once. Burning enemy: deal 4 fire damage.',
                             [eff(MOVE, 1), hit(4, FIRE, BURNING)]),
    'hephaestus_ignite': (0, 'Apply 2 Burn for 3 rounds.',
                          [eff(STATUS, 2, ENEMY, rounds=3, status=BURN)]),
}


def effect_yaml(e):
    status_id, behavior, value = e['status'][:3]
    growth = e['status'][3] if len(e['status']) > 3 else 0
    return (f"  - effectType: {e['kind']}\n    magnitude: {e['magnitude']}\n    durationRounds: {e['rounds']}\n"
            f"    target: {e['target']}\n    damageType: {e['damage']}\n    statusEffectData:\n"
            f"      statusId: {status_id}\n      behavior: {behavior}\n      behaviorValue: {value}\n      growthPerRound: {growth}\n"
            f"    terrainPlacement: 0\n    condition: {e['when']}\n")


def main():
    changed = 0
    for path in sorted(glob.glob('Assets/Scriptable Objects/**/*.asset', recursive=True)):
        with open(path, newline='') as f:
            raw = f.read()
        newline = '\r\n' if '\r\n' in raw else '\n'
        text = raw.replace('\r\n', '\n')
        found = re.search(r'\n  id: (\S+)\n', text)
        if not found or found.group(1) not in CARDS or '\n  effects:' not in text:
            continue
        cost, description, effects = CARDS[found.group(1)]
        text, n = re.subn(r'\n  description: .*?\n  artwork:', lambda m: f'\n  description: "{description}"\n  artwork:', text, count=1, flags=re.S)
        assert n == 1, path
        text, n = re.subn(r'\n  costAP: \d+\n', f'\n  costAP: {cost}\n', text, count=1)
        assert n == 1, path
        text = text[:text.index('\n  effects:')] + '\n  effects:\n' + ''.join(effect_yaml(e) for e in effects)
        if text != raw.replace('\r\n', '\n'):
            with open(path, 'w', newline='') as f:
                f.write(text.replace('\n', newline))
            changed += 1
            print('updated', path)
    print(changed, 'card assets updated')


if __name__ == '__main__':
    main()
