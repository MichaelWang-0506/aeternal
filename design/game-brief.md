# Game Brief: Aeternal

<!-- Rewritten 2026-11-04 from the team's GDD, Final Project Documentation and Mechanics
     Progress Check 2 (Desktop/aeternal/Development Documents/, outside the repo), merged with
     the earlier draft (README.md, docs/dev-handoff.md, docs/level1-zeusonia.md).
     This brief is authoritative where it and the GDD differ: see "Amendments to the GDD".
     Lines marked ⚠ are inferred, not confirmed. -->

**One-sentence pitch:** A Greek-myth roguelike deck-builder where a fallen tyrant, trapped in Chronus's time loop for mocking Death, retakes his shattered empire region by region, dodging telegraphed attacks around the enemy and Shifting between the element decks of the gods he defeats.

## Core loop
- Read the enemy's intent (which of the four squares around it is hit, and for how much) → spend Action Points on movement cards to step aside, attack cards to strike, or Guard (1 AP for a small shield) → end turn.
- Win a fight → gold, Aether, and 1 of 3 cards (or a sealed Storm Shard for the region god's deck).
- Climb the region's branching map (fights, elites, events, rest, treasure, merchant) to its god.
- Beat the god → its blessing awakens that god's deck → Shift between decks in battle (Z, costs Divine Focus).
- The run ends (0 HP, or the last region cleared) → its Aether is banked → Chronus's bonus page opens by itself: spend Aether on bonuses that last through every loop, then the loop starts a new run on the first region's map (Zeusonia).

## Player goal & fail state — what "working" looks like
- Goal: clear a region by beating its god (Level 1: Zeus, 60 HP, a Thunderbolt every 3 rounds) while building the deck you will Shift into next. Three gods (Zeus, Poseidon, Hephaestus), then the rematch with Thanatos in the Abyss; beating him ends the run and the loop turns again.
- Fail: health carries over between fights; 0 HP ends the run, and the loop starts again.

## MVP — what must exist to be the game
- Positional combat around a central enemy: intents, AP, Guard, Bleed / Stun / Dodge — built
- Divine Shift between element decks with Divine Focus, Shift-in / Shift-out effects — built
- Chronus's bonuses: Aether from fights and the merchant, spent on Chronus's page when a run ends — built 2026-11-10, untested by players (replaces the per-deck Shift upgrades and the map's Shift page of 2026-11-04)
- Prologue "The Fall" with the scripted Thanatos death + tutorial — built
- Level 1 Zeusonia: branching map, Storm Shards, Zeus boss + blessing, merchant guaranteed before the boss — built, partly tested
- Gold, merchant Hermus (cards, shard, Aether, card removal), 1-of-3 rewards — built, partly tested
- Save / Continue, pause menu (save, settings, controls, give up) — built, partly tested

## Out of scope — not building this (for now)
- Elemental reactions between decks (Final Doc's Genshin-style idea) until a second god deck exists
- Terrain-blocking enemies (GDD §5) until Level 2
- Multiplayer, platforms other than PC (GDD §10)

## Build order
1. Playtest and commit the current batch (merchant, Shift upgrades, Guard, save, pause menu)
2. Automated tests: rewards, merchant gold and Aether, map connectivity and the guaranteed merchant, Shift bonus, save round-trip (`/test-setup` first)
3. Shift page, GDD remainder: reorder the Shift sequence (drag), deck-pair bonuses (e.g. Zeus → original deck: extra damage or stun for a few rounds)
4. Divine Focus recharge rules (GDD §9: does not refill each round, only under certain conditions)
5. Level 2: the next god's region, deck and blessing; then terrain-blocking enemies (Atlantis built 2026-11-05 on `feat/level-2-atlantis`, untested by players: docs/level2-atlantis.md). Levels 3 and 4 built 2026-11-14, untested by players.
6. Chronus's bonus chart (GDD §5, "the roguelike portion"): bonuses between attempts, unlocked with currency from enemies (first chart built 2026-11-10: Assets/Resources/ChronusBonuses.asset; the values are a starter set, not yet the GDD's chart)
7. Art without printed card text; 8-bit music and sound (placeholder chiptune music and effects generated in code since 2026-11-04: Assets/Scripts/Audio; swap in real tracks)

## Amendments to the GDD (decided since it was written)
- Shop: GDD "open the shop anytime" → merchant Hermus is a map node. Every path converges on one merchant on the floor right before each boss; the rest stop moves to the elite floor below it.
- Regions: GDD "3 enemies & 1 boss, an event after every two" → a 5-floor branching map with an event floor midway (docs/level1-zeusonia.md).
- Shift upgrade "materials" → **Aether**: 1 per fight, 2 per elite, 3 per boss, 30 gold at the merchant; each Shift level adds +2 to the deck's damage, shield and heal Shift effects (costs 2 / 3 / 4). Kept per deck, so a sealed god deck can be upgraded in advance. **Superseded 2026-11-10:** Aether is no longer spent on the map. It is banked when the run ends and spent on Chronus's page: Vitality (+4 max health, 5 levels), Fortune (+15 starting gold, 4 levels), Focus (+1 Divine Focus, 2 levels), Momentum (+2 to every deck's Shift effects, 4 levels); costs rise from 2 to 8 Aether a level (lengthened 2026-11-14: the first chart was used up in two loops). Unspent Aether is kept; giving a run up banks its Aether without opening the page.
- GDD §9 "use an action point to create a shield" → **Guard**: 1 AP for 2 shield until the end of the round (X).
- Level 2 is **Atlantis** (Poseidon), after Zeus: coral walls block squares (GDD §5), drowned corpses corrode (a hit by their every-3rd-round corrosive attack costs 1 AP per turn for 2 turns), Poseidon's sealed deck builds terrain and a water cage; collected as Tide Pearls (docs/level2-atlantis.md).
- Rewards (decided 2026-11-05, both levels): pick one of your decks and take 1 of 3 from its pool, plus 1 of 2 sealed god-deck cards (skippable); treasure gives a normal card. The merchant removes a card from a chosen deck or replaces it with 1 of 3 of the same rarity. Cards have a rarity (Common / Uncommon / Rare).
- Level 3 is **Hephaestia** (Hephaestus): fire enemies whose blows leave Burn (damage at each round end), magma vents, an Eruption boss attack; Hephaestus's sealed deck stacks Burn and cashes it in; collected as Forge Embers (docs/level3-hephaestia.md). The team's card document has no Hephaestus list: this one is new (2026-11-14).
- Level 4 is **the Abyss**: shades and wraiths with Grave Chill (Corrosion renamed), then Thanatos, 170 HP, who can be beaten this time. No deck to collect. His fall plays the ending, then Chronus's page and the next loop (docs/level4-abyss.md). Enemies and numbers are new (2026-11-14).
- Growth stays flat, not exponential (pillar 2): no stat multipliers; growth comes from options, AP and Shift effects (Final Doc).

---
**Design pillars (GDD §4):** progressive growth in utility and interactions; tight, non-exponential balance; strategy over RNG; thematic decks with matching playstyles; a fall from the peak and a climb back, with redemption.

**Who it's for / what they feel:** ⚠ Slay the Spire and Inscryption players (the Final Doc's inspirations) who like positional puzzles: an arrogant ruler humbled, then the tension of reading an attack and stepping out of the way just in time.

**Art & audio direction:** 2D pixel art with one atmospheric colour per region (grey steampunk, yellow thunder, red fire); 8-bit music, AI-generated, and public-domain sound effects (GDD §7, §8, §10).

**Reference game:** Slay the Spire: its branching map, 1-of-3 card rewards and merchant. Aeternal adds positioning around the enemy and Divine Shift between god decks.
