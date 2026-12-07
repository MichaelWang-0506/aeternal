# Enemy tactics

Built 2026-11-19. Why: enemies only ever aimed at the square the player stood on, so one
movement card avoided all damage, and nothing answered a big damage turn.

Every attack is still shown before the player's turn. Tactics change which squares are
safe and how many steps safety costs; they never hide information.

## 1. Rules

Each round, after reacting to the round before, the enemy picks one attack
(`EnemyController.DecideNextIntent`):

| Attack | Squares | Safe by moving | Field |
|---|---|---|---|
| Pincer (existed before) | the player's and both beside it | the far square: 2 steps | `canAOE`, `aoeChance` |
| Sweep | the player's and one beside it | one step, in one direction only | `sweepChance` |
| Single | the player's | one step either way | (the rest) |
| Tracking single | the player's; turns one square after the player when it falls | the far square: 2 steps | `trackingChance` |

- **Sweep side.** If terrain blocks one neighbour, the sweep covers the open one. Otherwise an
  enemy with `readsDodges` covers the side the player has stepped to more often this fight;
  the rest pick at random.
- **Tracking** is only rolled when the far square is free of terrain. Dodge and shields work
  against it as against any blow. On the field: `TRACKS` beside the damage badge, the two
  squares it can turn to outlined amber and tagged `FOLLOWS`; badge on the enemy: `TRACKING`.
- **Guard.** If the last round cost the enemy at least `guardTriggerFraction` of its max
  health, it opens the next round with `guardShield` shield, which lasts that round. Never two
  rounds running, never while stunned. The enemy still attacks.
- **Enrage.** Once at or below `enrageBelowFraction` of its max health, the enemy adds
  `enrageDamageBonus` to every blow for the rest of the fight. A charged attack multiplies the
  enraged damage.
- The first time each of Tracking, Guard and Enrage happens in a fight, a banner explains it
  (one banner a round; charged attacks, walls and corrosion go first).

Charged attacks, the scripted death and walls are unchanged and take priority on their rounds.

## 2. Values

All in each enemy's `EncounterData`, written by `tools/content/gen_atlantis.py` and
`gen_levels34.py` (`tactics(...)`). Zeusonia, the prologue and Zeus have none.

| Region | Enemy | Sweep | Reads | Tracking | Guard (at / shield) | Enrage (at / bonus) |
|---|---|---|---|---|---|---|
| Atlantis | Reef Lurker, Drowned Sailor | 35% | | | | |
| Atlantis | Drowned Captain, Tidecaller | 50% | | | | |
| Atlantis | Poseidon | 50% | yes | 30% | 25% / 12 | 35% / +2 |
| Hephaestia | Fire Slime, Fire Knight | 40% | | 30% | 30% / 8, 9 | |
| Hephaestia | Fire Sorcerer, Forge Guardian | 50% | | 35% | 30% / 12, 14 | |
| Hephaestia | Hephaestus | 50% | yes | 35% | 25% / 16 | 35% / +2 |
| The Abyss | Shade, Wraith | 50% | yes | 40% | 30% / 10 | 35% / +2 |
| The Abyss | Reaper's Herald, Banshee | 50% | yes | 40% | 30% / 14 | 35% / +2 |
| The Abyss | Thanatos | 60% | yes | 40% | 20% / 18 | 35% / +3 |

Rationale: a Guard is about a fifth of the enemy's health, roughly one extra round for a deck
that was killing normal enemies in 3 to 4 rounds. Sweep and Tracking chances rise by region so
Atlantis teaches the sweep before Hephaestia adds the rest.

Enemies with `canAOE` roll the pincer first (50%), so their sweep and tracking chances apply to
the other half of their rounds.

## 3. Code

- `Encounters/EncounterData.cs`: the Tactics fields and banner texts.
- `Enemies/EnemyController.cs`: `DecideNextIntent`, `SweepSide`, `ReactToLastRound`, the
  tracking turn in `ExecuteIntent`. `EnemyController.TacticsEnabled` (static) switches it all
  off; the scripted playtest does so outside its Tactics check.
- `Combat/EncounterStoryDirector.cs`: `AnnounceTactics` (banners).
- `FX/IntentMarkers.cs`: the attack drawn on the battlefield (beam, chevrons, target mark, `TRACKS` /
  `FOLLOWS` tags). The corner intent text is hidden since 2026-12-06.
- `UI/CharacterHUD.cs`: TRACKING and ENRAGED badges.
- `Debug/PlaytestDriver.cs`: `Tactics` check. `Debug/PlaytestBot.cs`: the bot treats both
  squares beside a tracking blow as unsafe.
