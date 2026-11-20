#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.UI;
using Aeternal.Cards;
using Aeternal.Core;
using Aeternal.Combat;
using Aeternal.Stats;
using Aeternal.UI;

namespace Aeternal.DevTools
{
    /// <summary>
    /// The playtest bot: with "--playtest-bot &lt;loops&gt;" beside "--playtest &lt;folder&gt;", the driver
    /// plays whole runs by the rules instead of the scripted checks. It steps off attacked
    /// squares, plays its best cards, Shifts, Guards with leftover AP, takes rewards, and goes
    /// on through Chronus's page into the next loop. Every fight's result goes into report.md,
    /// as a rough measure of balance (a simple player, not a good one).
    /// </summary>
    public partial class PlaytestDriver
    {
        const int BotMaxRounds = 40;

        int botLoops;
        readonly List<BotFight> botFights = new List<BotFight>();
        readonly List<string> botOutcomes = new List<string>();

        class BotFight
        {
            public int loop, rounds, healthBefore, healthAfter, maxHealth;
            public string region, kind, enemy;
            public bool won;
        }

        IEnumerator BotPlay()
        {
            yield return Until(() => FindFirstObjectByType<MainMenuController>() != null, 15f, "main menu loads");
            yield return Wait(1.5f);
            Check(Click("New Game"), "click New Game");
            yield return Wait(0.6f);
            Check(Click("Skip Prologue"), "click Skip Prologue");
            autoAdvance = true;

            for (int loop = 1; loop <= botLoops; loop++)
            {
                yield return Quietly(() => MapView() != null && !MapView().Busy && RunManager.Instance.HasActiveRun, 90f);
                if (MapView() == null) { Fail($"loop {loop}: the map never opened"); yield break; }
                string outcome = null;
                while (outcome == null)
                {
                    yield return Quietly(() => FindFirstObjectByType<ChronusPanel>() != null || (MapView() != null && !MapView().Busy), 150f);
                    if (FindFirstObjectByType<ChronusPanel>() != null) { outcome = "cleared all four regions"; break; }
                    if (MapView() == null) { Fail($"loop {loop}: lost the map"); yield break; }

                    var run = RunManager.Instance;
                    string region = run.CurrentMap.regionName;
                    var node = BotPick(run);
                    if (node == null) { Fail($"loop {loop}: no node to take in {region}"); yield break; }
                    Call(MapView(), "Choose", node);

                    if (node.IsFight)
                    {
                        var fight = new BotFight { loop = loop, region = region, kind = node.type.ToString() };
                        yield return BotFightRoutine(node.type == MapNodeType.Boss, fight);
                        botFights.Add(fight);
                        Note($"Loop {loop}, {region}, {fight.kind} {fight.enemy}: {(fight.won ? "won" : "LOST")} in {fight.rounds} rounds, HP {fight.healthBefore} -> {fight.healthAfter}/{fight.maxHealth}");
                        if (!fight.won)
                        {
                            yield return Wait(2.5f);
                            if (loop == 1) yield return Shot("bot-defeat");
                            Click("Continue");
                            yield return Quietly(() => FindFirstObjectByType<ChronusPanel>() != null, 30f);
                            outcome = $"died to {fight.enemy} in {region}";
                            break;
                        }
                        if (node.type == MapNodeType.Boss)
                            yield return Quietly(() => FindFirstObjectByType<ChronusPanel>() != null
                                || (MapView() != null && RunManager.Instance.HasActiveRun && RunManager.Instance.CurrentMap.regionName != region), 150f);
                        else
                            yield return BotReward();
                    }
                    else if (node.type == MapNodeType.Shop) yield return BotShop();
                    else if (node.type == MapNodeType.Event) yield return BotEvent();
                    else yield return Wait(1.5f);

                    // Rest, treasure and events may end on a Continue button.
                    for (int i = 0; i < 20 && MapView() != null && MapView().Busy && FindFirstObjectByType<ChronusPanel>() == null; i++)
                    {
                        Click("Continue");
                        yield return Wait(0.5f);
                    }
                }

                if (FindFirstObjectByType<ChronusPanel>() == null) { Fail($"loop {loop}: Chronus's page never opened ({outcome})"); yield break; }
                var chronus = ChronusProgress.Current;
                int banked = chronus.Aether;
                // Spend on the cheapest level each time, health first on a tie.
                while (true)
                {
                    var next = chronus.Bonuses.Where(b => chronus.NextCost(b) >= 0 && chronus.NextCost(b) <= chronus.Aether)
                        .OrderBy(b => chronus.NextCost(b)).ThenBy(b => b.kind == ChronusBonusKind.MaxHealth ? 0 : 1).FirstOrDefault();
                    if (next == null || !chronus.TryUpgrade(next)) break;
                }
                string levels = string.Join(", ", chronus.Bonuses.Select(b => $"{b.title} {chronus.Level(b)}"));
                botOutcomes.Add($"Loop {loop}: {outcome}. Aether banked {banked}; bonuses after spending: {levels}.");
                Note(botOutcomes.Last());
                yield return Wait(0.5f);
                if (loop < botLoops) Check(Click("Begin the Next Loop"), $"loop {loop}: begin the next loop");
            }
        }

        /// <summary>Waits for a condition without recording a check; gives up after timeout seconds.</summary>
        static IEnumerator Quietly(Func<bool> condition, float timeout)
        {
            float end = Time.realtimeSinceStartup + timeout;
            while (Time.realtimeSinceStartup < end)
            {
                bool ok;
                try { ok = condition(); } catch { ok = false; }
                if (ok) yield break;
                yield return null;
            }
        }

        /// <summary>A cautious route: rest when hurt, elites only when healthy, the merchant with gold to spend.</summary>
        static RunMapNode BotPick(RunManager run)
        {
            var options = run.AvailableNodes();
            int max = 20 + ChronusProgress.Current.Total(ChronusBonusKind.MaxHealth); // the hero's base health is 20
            int health = run.CarriedHealth > 0 ? run.CarriedHealth : max;
            bool hurt = health * 2 < max, healthy = health * 4 >= max * 3;
            var order = new List<MapNodeType>();
            if (hurt) order.Add(MapNodeType.Rest);
            order.AddRange(new[] { MapNodeType.Treasure, MapNodeType.Event });
            if (healthy) order.Add(MapNodeType.Elite);
            order.AddRange(new[] { MapNodeType.Enemy, MapNodeType.Shop, MapNodeType.Rest, MapNodeType.Elite, MapNodeType.Boss });
            foreach (var type in order)
            {
                var hit = options.FirstOrDefault(n => n != null && n.type == type);
                if (hit != null) return hit;
            }
            return null;
        }

        IEnumerator BotFightRoutine(bool boss, BotFight fight)
        {
            CombatManager combat = null;
            yield return Quietly(() => (combat = FindFirstObjectByType<CombatManager>()) != null
                                       && combat.deckManager != null && combat.deckManager.hand.Count > 0, 30f);
            if (combat == null) { Fail("bot: the fight never started"); yield break; }
            yield return Wait(boss ? 9f : 4f); // intro dialogue, auto-advanced
            fight.enemy = combat.enemy.name;
            fight.healthBefore = combat.playerHealth.getHealth;
            fight.maxHealth = combat.playerHealth.GetMaxHealth();
            var turns = combat.turnManager;

            while (!combat.IsGameOver && fight.rounds < BotMaxRounds)
            {
                yield return Quietly(() => combat.IsGameOver || turns.currentState == TurnState.PlayerPhase, 20f);
                if (combat.IsGameOver) break;
                yield return Wait(0.5f); // the hand is dealt, banners start
                fight.rounds++;
                yield return BotTurn(combat, fight.rounds);
                if (combat.IsGameOver) break;
                FindFirstObjectByType<EndTurnButton>().GetComponent<Button>().onClick.Invoke();
                yield return Quietly(() => combat.IsGameOver || turns.currentState != TurnState.PlayerPhase, 5f);
            }
            if (!combat.IsGameOver) Fail($"bot: the fight against {fight.enemy} was not over after {BotMaxRounds} rounds");
            fight.healthAfter = combat.PlayerRemainingHealth;
            fight.won = combat.IsGameOver && combat.PlayerRemainingHealth > 0;
        }

        /// <summary>
        /// One turn: Shift every third round if it can, then keep playing the best card that doesn't
        /// walk into the attack (a step out of it first), then Guard with what AP is left if the
        /// blow will still land.
        /// </summary>
        IEnumerator BotTurn(CombatManager combat, int round)
        {
            var pos = combat.playerHealth.GetComponent<Aeternal.Player.PlayerPositioningComponent>();
            var resources = combat.playerResources;
            var enemy = combat.enemy;

            if (combat.CanShift && round % 3 == 2 && resources.currentDF >= combat.shiftCost)
            {
                combat.ShiftNext();
                yield return Wait(0.9f);
            }

            for (int plays = 0; plays < 14 && !combat.IsGameOver; plays++)
            {
                var attacked = BotThreat(enemy);
                int here = pos.facingIndex;
                bool danger = attacked.Contains(here);
                var hand = HandCards().Where(c => c.card.costAP <= resources.currentAP).ToList();

                int Landing(CardData card)
                {
                    int steps = card.effects.Where(e => e.effectType == EffectType.Move).Select(e => e.magnitude).FirstOrDefault();
                    if (steps == 0) return here;
                    return combat.Terrain != null ? combat.Terrain.MoveTarget(here, steps, out _) : ((here + steps) % 4 + 4) % 4;
                }

                CardUI pick = null;
                if (danger)
                    pick = hand.Where(c => Landing(c.card) != here && !attacked.Contains(Landing(c.card)))
                               .OrderBy(c => c.card.costAP).FirstOrDefault();
                if (pick == null)
                    pick = hand.Where(c => Landing(c.card) == here || danger || !attacked.Contains(Landing(c.card)))
                               .Select(c => (card: c, score: BotScore(c.card, combat, danger)))
                               .Where(x => x.score > 0f).OrderByDescending(x => x.score).Select(x => x.card).FirstOrDefault();
                if (pick == null) break;

                int ap = resources.currentAP, held = combat.deckManager.hand.Count;
                pick.OnClickPlayCard();
                yield return Wait(0.45f);
                if (resources.currentAP == ap && combat.deckManager.hand.Count == held) break; // it wasn't played
            }

            for (int guards = 0; guards < 6 && !combat.IsGameOver && combat.CanGuard
                                 && BotThreat(enemy).Contains(pos.facingIndex); guards++)
            {
                combat.Guard();
                yield return Wait(0.15f);
            }
        }

        /// <summary>The squares this round's blow can land on: a tracking one also reaches both beside it.</summary>
        static List<int> BotThreat(Aeternal.Enemies.EnemyController enemy)
        {
            var squares = enemy.GetAttackDirections();
            if (enemy.Tracking) { int at = squares[0]; squares.Add((at + 1) % 4); squares.Add((at + 3) % 4); }
            return squares;
        }

        /// <summary>How much a card is worth playing now, per AP. 0: don't.</summary>
        static float BotScore(CardData card, CombatManager combat, bool danger)
        {
            float score = 0f;
            int health = combat.playerHealth.getHealth;
            foreach (var e in card.effects)
            {
                bool self = e.target == EffectTarget.Self;
                switch (e.effectType)
                {
                    case EffectType.Damage:
                        if (self) { if (health <= e.magnitude + 6) return 0f; score -= e.magnitude * 0.5f; }
                        else score += e.magnitude;
                        break;
                    case EffectType.ApplyStatus:
                        if (self) score += danger ? 6f : 0f;
                        else score += Mathf.Max(1, e.magnitude) * 2f;
                        break;
                    case EffectType.AddShield: score += danger ? e.magnitude : 0f; break;
                    case EffectType.Heal: score += Mathf.Min(e.magnitude, combat.playerHealth.GetMaxHealth() - health); break;
                    case EffectType.ModifyAP: score += e.magnitude * 3f; break;
                    case EffectType.ModifyDF: score += combat.playerResources.currentDF < combat.playerResources.maxDF ? 2f : 0f; break;
                    case EffectType.DrawCards: score += e.magnitude * 2f; break;
                    case EffectType.RecycleCards: score += 1f; break;
                    case EffectType.RaiseTerrain: score += 2f; break;
                    case EffectType.ExtendStatus:
                    case EffectType.ConsumeStatus:
                        var status = combat.enemy.GetComponent<Aeternal.Status.StatusManager>();
                        var active = e.statusEffectData != null ? status.GetStatusByBehavior(e.statusEffectData.behavior) : null;
                        score += active != null ? active.remainingRounds * 3f : 0f;
                        break;
                }
            }
            return score / Mathf.Max(1, card.costAP);
        }

        IEnumerator BotReward()
        {
            RewardScreen reward = null;
            yield return Quietly(() => (reward = FindFirstObjectByType<RewardScreen>()) != null, 20f);
            if (reward == null) { Fail("bot: no reward screen after a won fight"); yield break; }
            yield return Wait(2.5f);
            for (int stage = 0; stage < 4 && reward != null; stage++)
            {
                var button = reward.GetComponentsInChildren<Button>()
                    .FirstOrDefault(b => b.interactable && Label(b) != "Skip" && Label(b) != "Back");
                if (button == null) { Click("Skip"); break; }
                button.onClick.Invoke();
                yield return Wait(1.4f);
                reward = FindFirstObjectByType<RewardScreen>();
            }
        }

        /// <summary>At the merchant the bot only turns spare gold into Aether, for Chronus's bonuses.</summary>
        IEnumerator BotShop()
        {
            ShopPanel shop = null;
            yield return Quietly(() => (shop = FindFirstObjectByType<ShopPanel>()) != null, 10f);
            if (shop == null) yield break;
            yield return Wait(0.8f);
            var run = RunManager.Instance;
            for (int i = 0; i < run.CurrentMap.shopAetherStock && run.Gold >= run.CurrentMap.aetherPrice; i++)
            {
                Call(shop, "BuyAether");
                yield return Wait(0.3f);
            }
            Click("Leave");
        }

        /// <summary>Takes the event's first choice (the rest), and the first card if it asks for one.</summary>
        IEnumerator BotEvent()
        {
            RegionEventPanel panel = null;
            yield return Quietly(() => (panel = FindFirstObjectByType<RegionEventPanel>()) != null, 10f);
            if (panel == null) yield break;
            yield return Wait(0.8f);
            var choice = panel.GetComponentsInChildren<Button>().FirstOrDefault(b => b.interactable);
            if (choice == null) yield break;
            choice.onClick.Invoke();
            yield return Wait(1.2f);
            var grid = FindFirstObjectByType<CardGridPanel>();
            if (grid != null)
            {
                var pick = grid.GetComponentsInChildren<Button>().FirstOrDefault(b => b.interactable && Label(b) != "Cancel" && Label(b) != "Close");
                if (pick != null) pick.onClick.Invoke(); else Click("Cancel");
                yield return Wait(1f);
            }
        }

        string BotReport()
        {
            var text = new StringBuilder();
            text.AppendLine("## Bot runs");
            foreach (var line in botOutcomes) text.AppendLine($"- {line}");
            text.AppendLine();
            text.AppendLine("## Bot fights by enemy");
            text.AppendLine("| Region | Enemy | Fights | Won | Avg rounds | Avg health lost |");
            text.AppendLine("|---|---|---|---|---|---|");
            foreach (var group in botFights.GroupBy(f => (f.region, f.enemy)))
                text.AppendLine($"| {group.Key.region} | {group.Key.enemy} | {group.Count()} | {group.Count(f => f.won)} | " +
                                $"{group.Average(f => f.rounds):0.0} | {group.Average(f => f.healthBefore - f.healthAfter):0.0} |");
            text.AppendLine();
            text.AppendLine("## Bot fights in order");
            text.AppendLine("| Loop | Region | Node | Enemy | Result | Rounds | Health |");
            text.AppendLine("|---|---|---|---|---|---|---|");
            foreach (var f in botFights)
                text.AppendLine($"| {f.loop} | {f.region} | {f.kind} | {f.enemy} | {(f.won ? "won" : "lost")} | {f.rounds} | {f.healthBefore} -> {f.healthAfter} / {f.maxHealth} |");
            text.AppendLine();
            return text.ToString();
        }
    }
}
#endif
