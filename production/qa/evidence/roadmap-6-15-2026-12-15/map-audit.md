# Map audit, 2026-12-15 (Aeternal/Audit Generated Maps, 1000 seeds per region)

Same numbers for all four regions (they share the default floor plan):

- Maps where a node is unreachable or a path misses the boss: 0
- Maps with no merchant: 0; with no rest: 0
- First floors with two or more enemy nodes: 1000; of those, all the same enemy: 0
- Fewest fights on any route to the boss (boss not counted): 1; most merchants in one map: 3
- Node types per map: Enemy 5.31, Elite 1.20, Event 1.60, Rest 1.17, Treasure 0.31, Boss 1.00, Shop 1.44
- Each region's two normal enemies: 2.69 and 2.62 appearances per map, 50% / 50% of first-floor fights
- Elites: Atlantis, Hephaestia, Abyss 0.61 / 0.59 each; Zeusonia's single elite 1.20
- Before the floor-balancing rule (same seeds, opening pool already 2): Enemy 4.70, Shop 1.65 per map. The old opening rule was not audited; by its code the first floor could only draw the first listed enemy.

Not judged here: whether a route with a single fight before the boss should exist.
