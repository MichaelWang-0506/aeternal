"""Generates Level 3 (Hephaestia) and Level 4 (the Abyss) for Aeternal, the same way as
gen_atlantis.py and with its helpers: recoloured copies of the art, and the regions'
ScriptableObjects as Unity YAML with GUIDs derived from their paths. Runs gen_atlantis.py
first (Atlantis points on to Hephaestia), so run this one to regenerate Levels 2 to 4.
Needs Pillow. Run: python3 tools/content/gen_levels34.py <project root>
"""
import os, runpy, sys

A = runpy.run_path(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'gen_atlantis.py'))
(guid, folder, recolor, sprite_id, asset, ref, sprite_ref, q, lines, effect, deck_entries, stats, write) = (
    A[n] for n in ('guid', 'folder', 'recolor', 'sprite_id', 'asset', 'ref', 'sprite_ref', 'q', 'lines',
                   'effect', 'deck_entries', 'stats', 'write'))
DAMAGE, SHIELD, AP, DF, DRAW, MOVE, STATUS, EXTEND, CONSUME = (
    A[n] for n in ('DAMAGE', 'SHIELD', 'AP', 'DF', 'DRAW', 'MOVE', 'STATUS', 'EXTEND', 'CONSUME'))
SELF, ENEMY, PHYSICAL, FIRE, BURN = A['SELF'], A['ENEMY'], A['PHYSICAL'], A['FIRE'], A['BURN']
RARITY = A['RARITY']
C = 'Assets/Images/Characters/'

g_eyes, g_skin, g_cloth = A['g_eyes'], A['g_skin'], A['g_cloth']
b_bandana, b_skin, b_cloth, below_beard = A['b_bandana'], A['b_skin'], A['b_cloth'], A['below_beard']
z_gold, z_skin, z_robe, z_bolt = A['z_gold'], A['z_skin'], A['z_robe'], A['z_bolt']

# Enemy art drawn for the game (2026-12-05). The recolours below made the first versions; these
# files are now kept as they are, and only their guid is read. New art: tools/content/fit_sprite.py.
PAINTED = {'fire_slime', 'fire_knight', 'fire_sorcerer', 'forge_guardian', 'hephaestus',
           'shade', 'wraith', 'reapers_herald', 'banshee'}
_recolor = recolor

def recolor(src, dst, rules):
    name = os.path.splitext(os.path.basename(dst))[0]
    if name in PAINTED and os.path.exists(A['p'](dst)) and os.path.exists(A['p'](dst + '.meta')):
        return A['guid'](dst)
    return _recolor(src, dst, rules)

def goblin(dst, eyes, skin, cloth):
    return (recolor(C + 'goblin.png', dst, [(g_eyes, eyes), (g_skin, skin), (g_cloth, cloth)]), sprite_id(C + 'goblin.png'))

def bandit(dst, bandana, skin, cloth):
    return (recolor(C + 'bandit.png', dst, [(b_bandana, bandana), (b_skin, skin), (b_cloth, cloth)]), sprite_id(C + 'bandit.png'))

# Entrance card titles of the bosses (EncounterData.bossTitle).
BOSS_TITLES = {'Hephaestus': '  bossTitle: Smith of the Gods\n', 'Thanatos': '  bossTitle: Death Itself\n'}


def encounter(root, name, eid, hp, dmg, dtype, aoe, sprite, intro, boss=False, elite=False, scale=1.0, extra=''):
    """extra: further EncounterData fields as YAML lines (terrain, charged attack, corrosion, burn)."""
    g = stats.__globals__['asset'](root + f'Enemies/{name} Stats.asset', 'PlayerStats', f'{name} Stats',
        f'  maxHealth: {hp}\n  allowOverheal: 0\n  maxAP: 3\n  maxDF: 2\n  baseDefense: 0\n')
    body = (f'  encounterId: {eid}\n  displayName: {q(name)}\n  isBoss: {int(boss)}\n{BOSS_TITLES.get(name, "")}  isElite: {int(elite)}\n'
            f'  stormy: 0\n  stats: {ref(g)}\n  baseDamage: {dmg}\n  damageType: {dtype}\n  canAOE: {int(aoe)}\n'
            f'  turnsBetweenAttacks: 1\n  sprite: {sprite_ref(sprite)}\n'
            f'  spriteTint: {{r: 1, g: 1, b: 1, a: 1}}\n  spriteScale: {scale}\n' + extra +
            '  introDialogue:' + lines(intro) + '\n')
    return asset(root + f'Enemies/{name} Encounter.asset', 'EncounterData', f'{name} Encounter', body)

def walls(every, name, warning, rounds=2):
    return f'  terrainEvery: {every}\n  terrainRounds: {rounds}\n  terrainName: {name}\n  terrainWarning: {q(warning)}\n'

def charged(every, mult, name, title, warning, release):
    return (f'  chargedAttackEvery: {every}\n  chargedAttackMultiplier: {mult}\n  chargedAttackName: {name}\n'
            f'  chargeTitle: {title}\n  chargeWarning: {q(warning)}\n  chargeRelease: {q(release)}\n')

def burn(stacks, rounds=2):
    return f'  burnOnHit: {stacks}\n  burnRounds: {rounds}\n'

def chill(every, turns=2, loss=1):
    return (f'  corrosiveAttackEvery: {every}\n  corrosionTurns: {turns}\n  corrosionAPLoss: {loss}\n'
            '  corrosionStatusName: Chilled\n  corrosiveAttackName: GRAVE CHILL\n'
            f'  corrosiveWarning: {q(f"If this blow lands, the cold of the grave takes {loss} AP from you for {turns} turns. Step aside or Dodge.")}\n'
            '  corrosiveBadge: GRAVE CHILL\n')

REWARDS, ZEUS_REWARDS, POSEIDON = A['REWARDS'], A['ZEUS_REWARDS'], A['POSEIDON']
tactics = A['tactics']
p, background = A['p'], A['background']
STARTING_DECK = '{fileID: 11400000, guid: 21085a2bfd26475c801f12e228e9cb98, type: 2}'

def pool(deck_id, guids):
    return f'  - deckId: {deck_id}\n    cards:' + ''.join(f'\n    - {ref(g)}' for g in guids) + '\n'

# ============================================================================
# Level 3: Hephaestia (World Building: fire slimes, fire knights and sorcerers; lava, small
# volcanoes; fire attacks. GDD: "fire focuses on continuous damage".)
# ============================================================================
H = 'Assets/Scriptable Objects/Hephaestia/'
HI = 'Assets/Images/Hephaestia/'
for sub in ('Enemies', 'Hephaestus Cards'):
    folder('Assets/Scriptable Objects/Hephaestia/' + sub)
for sub in ('Characters', 'Cards'):
    folder('Assets/Images/Hephaestia/' + sub)

# Fire Slime: molten orange skin, white-hot eyes, charred rags.
slime_art = goblin(HI + 'Characters/fire_slime.png',
    lambda d, s, v, x, y: (52, 0.45, 1.0),
    lambda d, s, v, x, y: (18, min(1, s * 1.15), min(1, v * 1.2)),
    lambda d, s, v, x, y: (15, s * 0.35, v * 0.55))
# Fire Sorcerer: ashen skin, ember eyes, crimson robes.
sorcerer_art = goblin(HI + 'Characters/fire_sorcerer.png',
    lambda d, s, v, x, y: (30, 1.0, 1.0),
    lambda d, s, v, x, y: (20, s * 0.22, v * 0.9),
    lambda d, s, v, x, y: (355, min(1, s * 1.2), min(1, v * 1.3)))
# Fire Knight: soot-dark skin, ember-orange bandana, dark red armour.
knight_art = bandit(HI + 'Characters/fire_knight.png',
    lambda d, s, v, x, y: (25, 0.9, min(1, v * 1.6)),
    lambda d, s, v, x, y: (15, s * 0.6, v * 0.75),
    lambda d, s, v, x, y: (5, 0.7, min(1, v * 1.5 + 0.02), below_beard(y)))
# Forge Guardian: bronze skin, gold bandana, iron-grey armour.
guardian_art = bandit(HI + 'Characters/forge_guardian.png',
    lambda d, s, v, x, y: (44, 0.8, min(1, v * 2.0)),
    lambda d, s, v, x, y: (28, min(1, s * 0.9), v * 0.9),
    lambda d, s, v, x, y: (220, 0.15, min(1, v * 2.0 + 0.05), below_beard(y)))
# Hephaestus: bronze skin, dark red robe and beard, a molten-orange weapon; gold kept.
hephaestus_art = (recolor(C + 'zeus.png', HI + 'Characters/hephaestus.png', [
    (z_gold, lambda d, s, v, x, y: (d, s, v)),
    (z_bolt, lambda d, s, v, x, y: (22, 0.95, min(1, v * 1.05))),
    (z_skin, lambda d, s, v, x, y: (22, s * 0.85, v * 0.8)),
    (z_robe, lambda d, s, v, x, y: (5, 0.65 if y > 560 else 0.4, v * 0.75)),
]), sprite_id(C + 'zeus.png'))

# Card art: cool hues turned to flame (the frames go ember-red too, marking the deck).
flame_test = lambda d, s, v, x, y: s > 0.12
def flameward(d, s, v, x, y):
    if d <= 75 or d >= 330:                       # golds and browns lean to red
        off = ((d + 30) % 360) - 30
        return (off * 0.4, min(1, s * 1.15), v)
    return (8 + (d - 75) * 0.1, min(1, s * 1.1), v)   # greens and blues become flame
HEPH_ART = {}
for name, src in [('Fireball', 'Thunder/ThunderStrike.png'), ('Ignite', 'Thunder/punch.png'),
                  ('Lava Step', 'Thunder/teleport.png'), ('Forge Hammer', 'Thunder/thunderspear.png'),
                  ('Molten Armor', 'Thunder/thunderarmor.png'), ('Bellows', 'Steampunk/steammist.png'),
                  ('Stoke', 'Steampunk/BackflipKick.png'), ('Kindle', 'Thunder/thundersrage.png'),
                  ('Eruption', 'Steampunk/Disembowel.png'), ('Wildfire', 'Steampunk/Recycle.png'),
                  ('Cinder Step', 'Steampunk/Rotate.png'), ('Flame Wall', 'Steampunk/SkullSmash.png'),
                  ('Cauterize', 'Steampunk/Sacrifice.png'), ('Backdraft', 'Steampunk/Slash.png'),
                  ('Inferno', 'Thunder/Extraction.png')]:
    file = name.lower().replace(' ', '_') + '.png'
    HEPH_ART[name] = (recolor('Assets/Images/' + src, HI + 'Cards/' + file, [(flame_test, flameward)]),
                      sprite_id('Assets/Images/' + src))

# ---- Hephaestus's cards. Burn: 1 fire damage per stack at each round end; stacks add up and
# the longest count is kept.
BURN_STATUS = ('Burn', BURN, 1, 0)
BURN_ROUNDS = 3
HEPH = {}
HEPH_RARITY = {'Molten Armor': 'Uncommon', 'Bellows': 'Uncommon', 'Kindle': 'Uncommon', 'Eruption': 'Rare', 'Wildfire': 'Rare',
               'Flame Wall': 'Uncommon', 'Cauterize': 'Uncommon', 'Backdraft': 'Uncommon', 'Inferno': 'Rare'}
def heph(name, card_id, cost, desc, effects):
    body = (f'  id: {card_id}\n  title: \n  description: {q(desc)}\n  artwork: {sprite_ref(HEPH_ART[name])}\n'
            f'  costAP: {cost}\n  rarity: {RARITY[HEPH_RARITY.get(name, "Common")]}\n  effects:' + ''.join(effects) + '\n')
    HEPH[name] = asset(H + f'Hephaestus Cards/{name}.asset', 'CardData', name, body)

def burning(stacks):
    return effect(STATUS, stacks, BURN_ROUNDS, status=BURN_STATUS)

heph('Fireball', 'hephaestus_fireball', 1, 'Deal 3 fire damage. Apply 2 Burn (1 damage each at round end, 3 rounds).',
     [effect(DAMAGE, 3, dmg=FIRE), burning(2)])
heph('Ignite', 'hephaestus_ignite', 1, 'Apply 3 Burn for 3 rounds.', [burning(3)])
heph('Lava Step', 'hephaestus_lava_step', 1, 'Move clockwise once. Apply 2 Burn for 3 rounds.',
     [effect(MOVE, 1, target=SELF), burning(2)])
heph('Forge Hammer', 'hephaestus_hammer', 2, 'Deal 9 fire damage.', [effect(DAMAGE, 9, dmg=FIRE)])
heph('Molten Armor', 'hephaestus_armor', 1, 'Gain 6 shield.', [effect(SHIELD, 6, target=SELF)])
heph('Bellows', 'hephaestus_bellows', 1, "Double the rounds left on the enemy's Burn.", [effect(EXTEND, 2, status=BURN_STATUS)])
heph('Stoke', 'hephaestus_stoke', 1, 'Draw 2 cards.', [effect(DRAW, 2, target=SELF)])
heph('Kindle', 'hephaestus_kindle', 1, 'Gain 1 Divine Focus.', [effect(DF, 1, target=SELF)])
heph('Eruption', 'hephaestus_eruption', 2, 'Put out the Burn: deal 5 fire damage for each round it had left.',
     [effect(CONSUME, 5, dmg=FIRE, status=BURN_STATUS)])
heph('Wildfire', 'hephaestus_wildfire', 3, 'Deal 6 fire damage. Apply 6 Burn for 3 rounds.',
     [effect(DAMAGE, 6, dmg=FIRE), burning(6)])

# Second batch (2026-11-14).
heph('Cinder Step', 'hephaestus_cinder_step', 1, 'Move counterclockwise once. Apply 2 Burn for 3 rounds.',
     [effect(MOVE, -1, target=SELF), burning(2)])
heph('Flame Wall', 'hephaestus_flame_wall', 1, 'Gain 4 shield. Apply 2 Burn for 3 rounds.',
     [effect(SHIELD, 4, target=SELF), burning(2)])
heph('Cauterize', 'hephaestus_cauterize', 1, 'Restore 4 health.', [effect(A['HEAL'], 4, target=SELF)])
heph('Backdraft', 'hephaestus_backdraft', 2, 'Deal 5 fire damage. Draw 1 card.',
     [effect(DAMAGE, 5, dmg=FIRE), effect(DRAW, 1, target=SELF)])
heph('Inferno', 'hephaestus_inferno', 3, "Apply 4 Burn for 3 rounds, then double the rounds left on the enemy's Burn.",
     [burning(4), effect(EXTEND, 2, status=BURN_STATUS)])

heph_core = asset(H + 'Hephaestus Core Deck.asset', 'DeckData', 'Hephaestus Core Deck',
    '  deckId: Hephaestus\n'
    f'  description: {q("Core of Hephaestus" + chr(39) + "s blessing; the Forge Embers gathered in Hephaestia are added when it awakens.")}\n'
    '  artwork: {fileID: 0}\n'
    '  defaultCards:' + deck_entries([(HEPH['Fireball'], 2), (HEPH['Ignite'], 1), (HEPH['Lava Step'], 1),
                                       (HEPH['Forge Hammer'], 1), (HEPH['Stoke'], 1)]) +
    '\n  onShiftIn:' + burning(3) + '\n  onShiftOut: []\n')

MAGMA = walls(2, 'MAGMA VENT', "Magma bursts from the ground beside you. You can't step there.")
slime = encounter(H, 'Fire Slime', 'fire_slime', 40, 4, FIRE, True, slime_art, [
    ('', 'A lump of living magma drags itself out of the lava and spits.')],
    extra=burn(1) + tactics(sweep=0.4, tracking=0.3, guard_at=0.3, guard=8))
knight = encounter(H, 'Fire Knight', 'fire_knight', 46, 6, FIRE, False, knight_art, [
    ('Fire Knight', 'The forge has no use for a king. Only for fuel.'),
    ('The Ruler', 'Then it will choke on me.')],
    extra=burn(2) + tactics(sweep=0.4, tracking=0.3, guard_at=0.3, guard=9))
sorcerer = encounter(H, 'Fire Sorcerer', 'fire_sorcerer', 64, 6, FIRE, True, sorcerer_art, [
    ('Fire Sorcerer', 'The mountain speaks through me. Listen: it is opening beneath your feet.')],
    elite=True, scale=1.15, extra=burn(2) + MAGMA + tactics(sweep=0.5, tracking=0.35, guard_at=0.3, guard=12))
guardian = encounter(H, 'Forge Guardian', 'forge_guardian', 72, 7, FIRE, False, guardian_art, [
    ('Forge Guardian', 'None pass to the anvil. The smith is at his work.'),
    ('The Ruler', 'He can finish it after he kneels.')], elite=True, scale=1.15,
    extra=burn(2) + tactics(sweep=0.5, tracking=0.35, guard_at=0.3, guard=14))
hephaestus = encounter(H, 'Hephaestus', 'hephaestus', 130, 6, FIRE, True, hephaestus_art, [
    ('', 'In the heart of the volcano, a forge as large as a city. The smith of the gods does not look up from his anvil.'),
    ('Hephaestus', 'Zeus. Poseidon. Now you come to my fire with their toys in your hands.'),
    ('The Ruler', 'I came for a third.'),
    ('Hephaestus', 'Everything I make is tested in the flame. So will you be.')],
    boss=True, extra=burn(2) + MAGMA + charged(3, 2, 'ERUPTION', 'THE MOUNTAIN WAKES',
        'The ground shakes. Next round the volcano erupts over every square but one!',
        'Only one square is safe from the eruption. Move!')
        + tactics(sweep=0.5, reads=True, tracking=0.35, guard_at=0.25, guard=16, enrage_at=0.35, enrage=2))

hephaestia = asset(H + 'Hephaestia.asset', 'MapData', 'Hephaestia',
    '  regionName: Hephaestia\n  mapMusic: 12\n  battleMusic: 5\n  bossMusic: 16\n  shardName: Forge Ember\n'
    '  backgroundTint: {r: 0.5, g: 0.2, b: 0.13, a: 1}\n  ambience: 0\n'
    f'  battleBackground: {background("hephaestia")}\n'
    '  terrainColor: {r: 1, g: 0.45, b: 0.12, a: 1}\n  terrainLook: 1\n  terrainTipColor: {r: 1, g: 0.85, b: 0.35, a: 1}\n'
    f'  startingDeck: {STARTING_DECK}\n  shiftDecks: []\n'
    f'  encounters:\n  - {ref(slime)}\n  - {ref(knight)}\n  - {ref(sorcerer)}\n  - {ref(hephaestus)}\n'
    '  cardRewardPool:' + ''.join(f'\n  - {ref(g)}' for g in REWARDS) + '\n'
    '  onRegionClearedScene: MainMenu\n  showMap: 1\n'
    f"  nextMap: {ref(guid('Assets/Scriptable Objects/Abyss/The Abyss.asset'))}\n  keepsProgress: 1\n"
    '  openingNarrative:' + lines([
        ('', 'The sea gave the ruler back on a black shore. Ahead, the sky burned: Hephaestia, where his foundries once armed the world.'),
        ('', "Poseidon's tide answers him now, beside Zeus's thunder. Shift between his decks (Z) to meet each fight."),
        ('', 'Everything here burns. A blow that lands sets you alight: Burn eats health at the end of each round until it dies down.'),
        ('', 'Hephaestus works at the heart of the volcano. Gather the Forge Embers on the way; his blessing will wake them.'),
    ]) + '\n'
    f'  blessingDeck: {ref(heph_core)}\n'
    '  stormShardPool:' + ''.join(f'\n  - {ref(HEPH[n])}' for n in
                                  ['Molten Armor', 'Bellows', 'Kindle', 'Eruption', 'Wildfire', 'Forge Hammer',
                                   'Cinder Step', 'Flame Wall', 'Cauterize', 'Backdraft', 'Inferno']) + '\n'
    '  blessingNarrative:' + lines([
        ('Hephaestus', 'Hm. You did not crack. Good metal is rare.'),
        ('Hephaestus', 'Take my fire. It is slow, and patient, and it finishes what it starts.'),
        ('', 'The Forge Embers the ruler had gathered flare up, and the flame answers him.'),
    ]) + '\n'
    '  blessingTitle: Blessing of Hephaestus\n'
    '  regionEvent:\n    enabled: 1\n    afterEncounter: 1\n    title: Cooling Forge\n'
    f'    text: {q("An abandoned forge still glows. Embers drift above the coals, and the quenching trough is full of clear water.")}\n'
    '    healAmount: 9\n    shardChoices: 3\n'
    '  branchingMap: 1\n'
    f'  normalEncounters:\n  - {ref(slime)}\n  - {ref(knight)}\n'
    f'  eliteEncounters:\n  - {ref(sorcerer)}\n  - {ref(guardian)}\n'
    f'  bossEncounter: {ref(hephaestus)}\n'
    '  restHeal: 12\n'
    '  goldReward: {x: 18, y: 26}\n  eliteGoldReward: {x: 38, y: 48}\n'
    '  deckChoiceRewards: 1\n'
    '  deckRewardPools:\n' + pool('Zeus', ZEUS_REWARDS) + pool('Poseidon', POSEIDON.values()) +
    '  sealedChoices: 2\n  replacePrice: 60\n')

# ============================================================================
# Level 4: the Abyss (Level Design Document: "a hollow abyss, dark and filled with stars and
# swirls, the void Thanatos stays in"; World Building: with the rulers beaten, the ritual
# summons Thanatos for the rematch. GDD: Chronus keeps the loop turning after he falls.)
# ============================================================================
B = 'Assets/Scriptable Objects/Abyss/'
BI = 'Assets/Images/Abyss/'
folder('Assets/Scriptable Objects/Abyss/Enemies')
folder('Assets/Images/Abyss/Characters')

# Shade: a man-shaped shadow in dusk violet.
shade_art = bandit(BI + 'Characters/shade.png',
    lambda d, s, v, x, y: (270, 0.5, v * 0.9),
    lambda d, s, v, x, y: (265, 0.3, v * 0.55),
    lambda d, s, v, x, y: (260, 0.45, min(1, v * 1.3 + 0.02), below_beard(y)))
# Reaper's Herald: bone-pale skin, white hood, black shroud.
herald_art = bandit(BI + 'Characters/reapers_herald.png',
    lambda d, s, v, x, y: (0, 0.0, min(1, v * 2.2)),
    lambda d, s, v, x, y: (210, 0.1, min(1, v * 1.1)),
    lambda d, s, v, x, y: (250, 0.12, v * 0.8, below_beard(y)))
# Wraith: pale ghost skin, cold cyan eyes, grey-blue rags.
wraith_art = goblin(BI + 'Characters/wraith.png',
    lambda d, s, v, x, y: (180, 0.6, 1.0),
    lambda d, s, v, x, y: (200, s * 0.15, min(1, v * 1.25)),
    lambda d, s, v, x, y: (250, 0.3, v * 0.9))
# Banshee: violet skin, red eyes, white shroud.
banshee_art = goblin(BI + 'Characters/banshee.png',
    lambda d, s, v, x, y: (0, 0.9, 1.0),
    lambda d, s, v, x, y: (280, s * 0.4, min(1, v * 1.15)),
    lambda d, s, v, x, y: (240, 0.05, min(1, v * 1.7)))
# Thanatos is himself: the prologue's sprite, not a copy.
thanatos_art = ('cf25d3c229b753147b22eab40f855bd9', sprite_id(C + 'thanatos.png'))

BONE = walls(2, 'BONE WALL', "Bones rise from the dark beside you. You can't step there.")
shade = encounter(B, 'Shade', 'shade', 56, 7, PHYSICAL, False, shade_art, [
    ('', 'A shadow with the shape of a man steps out of the dark. It wears the face of someone the ruler once had killed.')],
    extra=chill(3) + tactics(sweep=0.5, reads=True, tracking=0.4, guard_at=0.3, guard=10, enrage_at=0.35, enrage=2))
wraith = encounter(B, 'Wraith', 'wraith', 52, 6, PHYSICAL, True, wraith_art, [
    ('Wraith', 'King. King. We kept a place for you.')],
    extra=tactics(sweep=0.5, reads=True, tracking=0.4, guard_at=0.3, guard=10, enrage_at=0.35, enrage=2))
herald = encounter(B, "Reaper's Herald", 'reapers_herald', 84, 8, PHYSICAL, False, herald_art, [
    ("Reaper's Herald", 'My lord has not forgotten your name. He asked me to carry it back to him.'),
    ('The Ruler', 'I will bring it myself.')], elite=True, scale=1.15,
    extra=BONE + chill(3) + tactics(sweep=0.5, reads=True, tracking=0.4, guard_at=0.3, guard=14, enrage_at=0.35, enrage=2))
banshee = encounter(B, 'Banshee', 'banshee', 76, 8, PHYSICAL, True, banshee_art, [
    ('', 'The scream comes first. Then the thing that is screaming.')], elite=True, scale=1.15,
    extra=chill(2) + tactics(sweep=0.5, reads=True, tracking=0.4, guard_at=0.3, guard=14, enrage_at=0.35, enrage=2))
thanatos = encounter(B, 'Thanatos', 'thanatos_rematch', 170, 7, PHYSICAL, True, thanatos_art, [
    ('', 'At the bottom of the Abyss there is no ground, only stars. Death is waiting, as he was the first time.'),
    ('Thanatos', 'Three gods kneel, and still you walk toward me. You learned nothing from dying.'),
    ('The Ruler', 'I learned how. I do not intend to do it again.'),
    ('Thanatos', 'Then come, little king. Show me what Chronus thinks is worth all this.')],
    boss=True, extra=BONE + chill(4) + charged(3, 2, 'BRINGER OF DEATH', "DEATH'S REACH",
        'Thanatos raises his scythe. Next round it sweeps every square but one!',
        'Only one square is beyond the scythe. Move!')
        + tactics(sweep=0.6, reads=True, tracking=0.4, guard_at=0.2, guard=18, enrage_at=0.35, enrage=3))

abyss = asset(B + 'The Abyss.asset', 'MapData', 'The Abyss',
    '  regionName: The Abyss\n  mapMusic: 13\n  battleMusic: 6\n  bossMusic: 17\n  shardName: Storm Shard\n'
    '  backgroundTint: {r: 0.17, g: 0.12, b: 0.28, a: 1}\n  ambience: 0\n'
    f'  battleBackground: {background("abyss")}\n'
    '  terrainColor: {r: 0.86, g: 0.84, b: 0.78, a: 1}\n  terrainLook: 2\n  terrainTipColor: {r: 0.6, g: 0.55, b: 0.75, a: 1}\n'
    f'  startingDeck: {STARTING_DECK}\n  shiftDecks: []\n'
    f'  encounters:\n  - {ref(shade)}\n  - {ref(wraith)}\n  - {ref(herald)}\n  - {ref(thanatos)}\n'
    '  cardRewardPool:' + ''.join(f'\n  - {ref(g)}' for g in REWARDS) + '\n'
    '  onRegionClearedScene: MainMenu\n  showMap: 1\n  nextMap: {fileID: 0}\n  keepsProgress: 1\n'
    '  openingNarrative:' + lines([
        ('', 'Three gods had knelt. With their blessings the ruler spoke the old rite, and the world fell away beneath him.'),
        ('', 'The Abyss: no sky, no ground, only cold stars turning. Somewhere below, Thanatos keeps his court.'),
        ('', "Thunder, tide and flame are all his now. Hephaestus's fire burns on after the blow; Shift (Z) to the deck the fight asks for."),
        ('', 'The dead here strike with the chill of the grave: a blow that lands takes Action Points from your next turns.'),
    ]) + '\n'
    '  blessingDeck: {fileID: 0}\n  stormShardPool: []\n'
    '  blessingNarrative:' + lines([
        ('Thanatos', 'So. A mortal has laid Death low. I did not think the day would come.'),
        ('Thanatos', 'Listen, little king. I did not hold you in this loop. My brother did. Did you never ask why Chronus was so generous?'),
        ('', 'Somewhere above the stars, a clock began to wind itself back. The ruler heard laughter in its ticking.'),
        ('Chronus', 'Well played. Again.'),
    ]) + '\n'
    '  blessingTitle: Death Defeated\n'
    '  regionEvent:\n    enabled: 1\n    afterEncounter: 1\n    title: The River Styx\n'
    f'    text: {q("A black river crosses the dark without a sound. A ferryman waits at the bank and holds out his hand, in no hurry.")}\n'
    '    healAmount: 10\n    shardChoices: 3\n'
    '  branchingMap: 1\n'
    f'  normalEncounters:\n  - {ref(wraith)}\n  - {ref(shade)}\n'
    f'  eliteEncounters:\n  - {ref(herald)}\n  - {ref(banshee)}\n'
    f'  bossEncounter: {ref(thanatos)}\n'
    '  restHeal: 12\n'
    '  goldReward: {x: 20, y: 28}\n  eliteGoldReward: {x: 40, y: 50}\n'
    '  deckChoiceRewards: 1\n'
    '  deckRewardPools:\n' + pool('Zeus', ZEUS_REWARDS) + pool('Poseidon', POSEIDON.values()) + pool('Hephaestus', HEPH.values()) +
    '  sealedChoices: 2\n  replacePrice: 60\n')

print('Hephaestia map guid', hephaestia)
print('Abyss map guid', abyss)
