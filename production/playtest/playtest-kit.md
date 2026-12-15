# Aeternal: Human Playtest Kit

Roadmap item 16 (P1-13 / Milestone 4: "Human playtesting has been completed").
This is the kit to run those sessions. No session has been run yet: every
result table below is empty on purpose.

## What you need

- A build made with `Aeternal > Build Release Player` (or the batch command in
  `docs/release/release-checklist.md`). Note the version shown bottom-right on
  the main menu (currently v0.1.0).
- 5 to 8 testers who have not seen the game. At least two who play deck
  builders, at least two who do not.
- Screen recording with the tester's voice, if they agree.
- One observer per tester. The observer does not explain anything.

## Before each session

1. Delete the tester machine's save folder so the game starts fresh:
   - macOS: `~/Library/Application Support/<company>/Aeternal/`
   - Windows: `%USERPROFILE%\AppData\LocalLow\<company>\Aeternal\`
2. Start the recording. Say: "Play as you would at home. Think out loud. I
   can't answer questions about the game until the end."

## During the session (45 minutes)

Do not help. Write down the time and what happened whenever the tester:

- reads a card or tooltip twice, or asks what something means
- loses health to an attack they did not expect
- tries to do something the game refuses (not enough AP, Shift sealed, stunned)
- ignores a system for more than two fights (Divine Shift, movement, shields)
- says anything about fun, boredom, confusion or fairness

Checkpoints to mark as reached / not reached, with the minute:

| Checkpoint | Reached? | Minute | Notes |
|---|---|---|---|
| Finishes the guided first fight without the observer's help | | | |
| Dodges an attack by moving on purpose (says why) | | | |
| Uses the hover preview to choose a card | | | |
| Performs the first Divine Shift in the lesson fight | | | |
| Reads a map node's hover info before choosing a route | | | |
| Beats Zeus | | | |
| Shifts decks unprompted after Zeus | | | |
| Notices and uses an enemy weakness in Atlantis | | | |
| Dies; understands the loop and buys a Chronus bonus | | | |
| Starts a second run without being asked | | | |

## After the session (10 minutes)

Ask, in this order, and write the answers down word for word:

1. What is this game about, in one sentence?
2. What was the best moment?
3. What was the most confusing moment?
4. What does Divine Shift do? When would you use it?
5. How do you avoid damage in this game?
6. Was any fight unfair? Which one, and why?
7. Was any card useless? Was any card always the right choice?
8. What does Aether do? What did you buy with it, and why?
9. Would you play again tomorrow? What would bring you back?
10. 1 to 5: how hard was it? (1 too easy, 3 right, 5 too hard)

## Collect the playtest log

The game writes one line per fight, card taken, Chronus bonus bought and run
ended to `playtest-log.jsonl` in the save folder above (see
`Assets/Scripts/Core/PlaytestLog.cs`). It never leaves the machine by itself.
Copy the file after the session and name it `tester-N.jsonl`.

Fields that answer the roadmap's balance questions (P2-02):

| Question | Where to look |
|---|---|
| Which fights kill players? | `"event":"run"` lines with `"outcome":"lost"`: `defeatedBy` |
| How long do fights last? | `"event":"fight"`: `rounds` by `enemy` |
| How much health does each fight cost? | `healthBefore` minus `healthAfter` |
| Are Shifts used? | `shifts` per fight; `divineFocusLeft` high = unused |
| Which cards are picked and played? | `"event":"card-taken"`; the `cards` list of each fight |
| Which Chronus bonuses come first? | `"event":"upgrade"` in order |
| Do players quit runs? | `"outcome":"abandoned"` |
| Does power from Chronus trivialise fights? | `chronusLevels` against `rounds` and health lost |

## What decides a change

Per the roadmap, no large number changes before these sessions. After them:

- A checkpoint missed by more than half the testers is a teaching or UI
  problem. Fix that before touching numbers.
- A fight that ends more than a third of first runs is too hard for its place.
- A card never picked by anyone, or picked by everyone, goes on the review list.
- Median answer to question 10 outside 2.5 to 3.5: adjust enemy health and
  damage per region (data in the encounter assets and `tools/content/gen_*.py`).

## Session record

| # | Date | Tester (genre experience) | Build | Furthest point | Deaths | Difficulty 1-5 | Log file |
|---|---|---|---|---|---|---|---|
| 1 | | | | | | | |
| 2 | | | | | | | |
| 3 | | | | | | | |
| 4 | | | | | | | |
| 5 | | | | | | | |
