using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using Aeternal.Core;
using Aeternal.Encounters;
using Aeternal.Enemies;
using Aeternal.FX;
using Aeternal.Stats;
using Aeternal.Status;
using Aeternal.UI;

namespace Aeternal.Combat
{
    /// <summary>
    /// Runs an encounter's story beats in combat, from its EncounterData: the region's opening
    /// narration (MapData, first fight of a run only), the intro dialogue before the first
    /// turn, a boss's charged attack, an enemy raising walls (terrainEvery), a corrosive
    /// attack (corrosiveAttackEvery) and, for a
    /// scripted-death fight, the death itself:
    ///  - the enemy can't drop below 1 HP;
    ///  - on scriptedDeathRound, or once the enemy is down to scriptedDeathHealthFraction, it
    ///    telegraphs a blow on all four squares and its line is shown;
    ///  - it enrages: a banner, a red aura and an UNSTOPPABLE badge say it can't be stopped,
    ///    and from then on statuses put on it are shrugged off and the player's Dodge fails;
    ///  - that enemy phase kills the player whatever they did (dodge, stun, shields);
    ///  - instead of the defeat panel, the epilogue and ending title play, then the run ends.
    /// Attaches itself to combat scenes that need it; needs no scene wiring.
    /// </summary>
    public class EncounterStoryDirector : MonoBehaviour
    {
        static readonly int[] AllSquares = { 0, 1, 2, 3 };
        const float StrikeDelay = 0.4f;
        const float DeathPause = 1.5f;
        const float RageBannerSeconds = 2.6f;
        const float RageBannerLead = 1.1f;   // banner first, then the dialogue

        Color rageColor = Color.red;

        EncounterData data;
        CombatManager combat;
        EnemyController enemy;
        HealthComponent enemyHealth;
        HealthComponent playerHealth;
        TurnManager turnManager;
        StoryOverlay overlay;

        // Round 1 has already started by the time this binds.
        int round = 1;
        bool deathArmed;
        bool deathShown;
        bool ending;

        /// <summary>
        /// True from the moment a fight with a story loads until its opening narration and intro
        /// dialogue are over. The tutorial waits for it.
        /// </summary>
        public static bool IntroPlaying { get; private set; }

        // Charged attack: the enemy's normal damage, restored after the charged blow.
        int normalDamage;
        bool chargeReleased;
        // This round's attack corrodes.
        bool corrosive;
        // A banner was shown this round; the tactics already explained this fight.
        bool warned;
        readonly System.Collections.Generic.HashSet<string> announced = new System.Collections.Generic.HashSet<string>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            AttachIfNeeded();
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => AttachIfNeeded();

        static void AttachIfNeeded()
        {
            if (FindFirstObjectByType<CombatManager>() == null) return;
            if (FindFirstObjectByType<EncounterStoryDirector>() != null) return;
            var encounter = CurrentEncounter();
            if (encounter == null) return;
            bool hasStory = encounter.scriptedDeath || encounter.chargedAttackEvery > 0 || encounter.terrainEvery > 0
                            || encounter.corrosiveAttackEvery > 0 || encounter.HasTactics || HandlesVictory
                            || HasLines(encounter.introDialogue) || HasLines(OpeningNarrative());
            if (!hasStory) return;
            new GameObject("Encounter Story").AddComponent<EncounterStoryDirector>();
        }

        /// <summary>
        /// True for a region's boss whose defeat grants the god's blessing, or ends the story with
        /// a narration of its own (a region with a blessingNarrative but no deck): the director plays
        /// it and advances the run, instead of the usual victory panel.
        /// </summary>
        public static bool HandlesVictory
        {
            get
            {
                var run = RunManager.Instance;
                return run != null && run.HasActiveRun && run.IsCurrentEncounterBoss && !run.BlessingReceived
                       && (run.CurrentMap.blessingDeck != null || HasLines(run.CurrentMap.blessingNarrative));
            }
        }

        static bool HasLines(System.Collections.Generic.List<DialogueLine> lines) => lines != null && lines.Count > 0;

        /// <summary>The region's opening narration, if this is the run's first fight.</summary>
        static System.Collections.Generic.List<DialogueLine> OpeningNarrative()
        {
            var run = RunManager.Instance;
            // On a branching map, the map screen shows it before the first choice.
            if (run == null || !run.HasActiveRun || run.Map != null || run.ClearedCount > 0 || run.CurrentNodeIndex != 0) return null;
            return run.CurrentMap != null ? run.CurrentMap.openingNarrative : null;
        }

        static EncounterData CurrentEncounter()
        {
            var run = RunManager.Instance;
            return run != null && run.HasActiveRun ? run.CurrentEncounter : null;
        }

        /// <summary>
        /// True from the moment a scripted-death enemy readies its killing blow until the blow
        /// lands: the enemy shrugs off statuses, and Dodge, shields and moving do not save the
        /// player. Card forecasts read it (Cards/CardForecast).
        /// </summary>
        public static bool DeathBlowArmed { get; private set; }

        /// <summary>True while the current fight is one the player is meant to lose to the story.</summary>
        public static bool IsScriptedDeathFight
        {
            get
            {
                var encounter = CurrentEncounter();
                return encounter != null && encounter.scriptedDeath;
            }
        }

        void Awake()
        {
            overlay = StoryOverlay.Create(transform);
            IntroPlaying = true;
            // Black from the first frame, so the fight isn't glimpsed before the narration.
            if (HasLines(OpeningNarrative())) overlay.CoverScreen();
        }

        IEnumerator Start()
        {
            // Let CombatManager apply the encounter first.
            yield return null;

            data = CurrentEncounter();
            combat = FindFirstObjectByType<CombatManager>();
            if (data == null || combat == null) { IntroPlaying = false; yield break; }
            enemy = combat.enemy;
            enemyHealth = enemy != null ? enemy.GetComponent<HealthComponent>() : null;
            playerHealth = combat.playerHealth;
            turnManager = combat.turnManager;

            if (data.scriptedDeath && enemyHealth != null && turnManager != null)
            {
                enemyHealth.canDie = false;
                enemyHealth.OnHealthChanged += OnEnemyHealthChanged;
                turnManager.OnEnemyPhaseStart += OnEnemyPhaseStart;
            }
            if (turnManager != null && (data.scriptedDeath || data.chargedAttackEvery > 0 || data.terrainEvery > 0 || data.corrosiveAttackEvery > 0 || data.HasTactics))
            {
                turnManager.OnRoundStart += OnRoundStart;
                turnManager.OnRoundEnd += OnRoundEnd;
            }
            combat.OnCombatEnded += OnCombatEnded;

            var opening = OpeningNarrative();
            if (HasLines(opening))
            {
                yield return overlay.PlayNarration(opening);
                yield return overlay.FadeBackToGame();
            }
            yield return overlay.PlayDialogue(data.introDialogue);
            if (data.isBoss) yield return BossEntrance();
            IntroPlaying = false;

            // The fight may already be due (a scriptedDeathRound of 1).
            if (data.scriptedDeath && round >= data.scriptedDeathRound) ArmDeath();
        }

        /// <summary>
        /// A boss takes the field: its name and title slam in while the region's element bursts
        /// around it (lightning for Zeus, a wave for Poseidon, embers for Hephaestus) and the
        /// ground shakes. The fight starts when the card fades.
        /// </summary>
        IEnumerator BossEntrance()
        {
            var run = RunManager.Instance;
            var deck = run != null && run.HasActiveRun && run.CurrentMap != null ? run.CurrentMap.blessingDeck : null;
            Aeternal.FX.CombatFXManager.Instance?.PlayEntrance(deck != null ? deck.deckId : null);
            Color color = deck != null ? Aeternal.FX.BattlefieldStyle.Load().ThemeFor(deck.deckId).color
                                       : Aeternal.FX.BattlefieldStyle.Load().stunColor;
            yield return overlay.ShowWarning(data.displayName.ToUpperInvariant(), data.bossTitle, color, data.bossEntranceSeconds);
        }

        void OnDestroy()
        {
            DeathBlowArmed = false;
            IntroPlaying = false;
            if (enemyHealth != null) enemyHealth.OnHealthChanged -= OnEnemyHealthChanged;
            if (turnManager != null)
            {
                turnManager.OnRoundStart -= OnRoundStart;
                turnManager.OnRoundEnd -= OnRoundEnd;
                turnManager.OnEnemyPhaseStart -= OnEnemyPhaseStart;
            }
            if (combat != null) combat.OnCombatEnded -= OnCombatEnded;
        }

        void OnRoundStart()
        {
            round++;
            warned = false;
            // Runs after CombatManager has rolled this round's intent, so it can replace it.
            if (data.scriptedDeath)
            {
                if (deathArmed) TelegraphDeath();
                else if (round >= data.scriptedDeathRound) ArmDeath();
            }
            if (data.chargedAttackEvery > 0 && !deathArmed) ChargedAttackRound();
            if (data.terrainEvery > 0 && !deathArmed && round % data.terrainEvery == 0) RaiseWall();
            if (data.corrosiveAttackEvery > 0 && !deathArmed && round % data.corrosiveAttackEvery == 0) CorrosiveAttack();
            AnnounceTactics();
        }

        void Warn(string title, string text, Color color, float seconds)
        {
            warned = true;
            StartCoroutine(overlay.ShowWarning(title, text, color, seconds));
        }

        /// <summary>
        /// The first time the enemy enrages, guards or aims a tracking blow, a banner says what it
        /// means. One banner a round: it waits its turn behind a charged attack, wall or corrosion.
        /// </summary>
        void AnnounceTactics()
        {
            if (warned || deathArmed || enemy == null || !enemy.IsAlive) return;
            var style = BattlefieldStyle.Load();
            if (enemy.Enraged && announced.Add("enrage")) Warn(data.enrageName, data.enrageWarning, style.bleedColor, 2.2f);
            else if (enemy.GuardedThisRound && announced.Add("guard")) Warn(data.guardName, data.guardWarning, style.shieldBarColor, 2.2f);
            else if (enemy.Tracking && announced.Add("tracking")) Warn(data.trackingName, data.trackingWarning, style.intentColor, 2.2f);
        }

        /// <summary>
        /// This round's attack is corrosive: if it lands, the player loses corrosionAPLoss AP at
        /// the start of each of their next corrosionTurns turns. Announced by a banner and a
        /// badge on the enemy, so the player can step aside or Dodge.
        /// </summary>
        void CorrosiveAttack()
        {
            enemy.OnHitStatus = new Aeternal.Cards.StatusEffectData
            {
                statusId = data.corrosionStatusName,
                behavior = Aeternal.Cards.StatusEffectBehavior.Corrosion,
                behaviorValue = data.corrosionAPLoss,
            };
            // The round it lands in ends before the player's next turn and uses one up.
            enemy.OnHitStatusRounds = data.corrosionTurns + 1;
            corrosive = true;

            var style = BattlefieldStyle.Load();
            var hud = CharacterHUD.For(enemyHealth);
            if (hud != null) hud.SetExtraBadge(data.corrosiveBadge, style.corrosionColor);
            Warn(data.corrosiveAttackName, data.corrosiveWarning, style.corrosionColor, 2.2f);
        }

        /// <summary>
        /// The enemy raises a wall on a square next to the player, to cut off an escape. Never on
        /// the player's square, and never on the last square this round's attack leaves safe.
        /// </summary>
        void RaiseWall()
        {
            var terrain = combat != null ? combat.Terrain : null;
            var positioning = playerHealth != null ? playerHealth.GetComponent<Aeternal.Player.PlayerPositioningComponent>() : null;
            if (terrain == null || positioning == null || enemy == null || !enemy.IsAlive) return;
            int standing = positioning.facingIndex;
            var attacked = enemy.GetAttackDirections();

            int safeOpen = 0;
            for (int d = 0; d < 4; d++)
                if (d != standing && !attacked.Contains(d) && !terrain.IsBlocked(d)) safeOpen++;

            var candidates = new System.Collections.Generic.List<int>();
            foreach (int d in new[] { (standing + 1) % 4, (standing + 3) % 4 })
            {
                if (terrain.IsBlocked(d)) continue;
                bool safe = !attacked.Contains(d);
                if (safe && safeOpen <= 1) continue; // it would leave nowhere safe to go
                candidates.Add(d);
            }
            if (candidates.Count == 0) return;
            int square = candidates[Random.Range(0, candidates.Count)];
            if (!terrain.Raise(square, Mathf.Max(1, data.terrainRounds), false, standing)) return;

            var style = BattlefieldStyle.Load();
            Warn(data.terrainName, data.terrainWarning, style.TerrainColor, 1.8f);
            string[] names = { "Up", "Right", "Down", "Left" };
            ActionLog.Instance?.AddMessage($"{data.displayName} raised a {data.terrainName.ToLowerInvariant()} {names[square]}");
        }

        void OnRoundEnd()
        {
            if (corrosive)
            {
                enemy.OnHitStatus = null;
                corrosive = false;
                var hud = CharacterHUD.For(enemyHealth);
                if (hud != null) hud.SetExtraBadge(null, Color.clear);
            }
            // The charged attack is spent; back to normal blows.
            if (chargeReleased && enemy != null)
            {
                enemy.baseDamage = normalDamage;
                chargeReleased = false;
                IntentMarkers.Charged = null;
                IntentMarkers.SafeSquare = -1;
            }
        }

        /// <summary>
        /// Boss mechanic: every chargedAttackEvery rounds, a blow on every square but one, for
        /// extra damage. The round before, a warning and a CHARGING badge. The safe square is
        /// never the one the player stands on, so they must move. A stunned boss loses the blow.
        /// </summary>
        void ChargedAttackRound()
        {
            int every = data.chargedAttackEvery;
            var hud = CharacterHUD.For(enemyHealth);
            var style = BattlefieldStyle.Load();

            if (round % every == 0)
            {
                var positioning = playerHealth != null ? playerHealth.GetComponent<Aeternal.Player.PlayerPositioningComponent>() : null;
                int standing = positioning != null ? positioning.facingIndex : 0;
                // The safe square is one the player can stand on: not theirs, and free of terrain.
                var terrain = combat != null ? combat.Terrain : null;
                var open = new System.Collections.Generic.List<int>();
                for (int d = 1; d < 4; d++)
                {
                    int square = (standing + d) % 4;
                    if (terrain == null || !terrain.IsBlocked(square)) open.Add(square);
                }
                int safe = open.Count > 0 ? open[Random.Range(0, open.Count)] : (standing + Random.Range(1, 4)) % 4;
                var hit = new System.Collections.Generic.List<int>();
                for (int d = 0; d < 4; d++) if (d != safe) hit.Add(d);

                normalDamage = enemy.baseDamage;
                enemy.baseDamage = Mathf.RoundToInt(normalDamage * data.chargedAttackMultiplier);
                enemy.SetIntentAOE(hit);
                chargeReleased = true;
                IntentMarkers.Charged = data.chargedAttackName;
                IntentMarkers.SafeSquare = safe;
                if (hud != null) hud.SetExtraBadge(null, Color.clear);
                Warn(data.chargedAttackName, data.chargeRelease, style.stunColor, 2.2f);
            }
            else if ((round + 1) % every == 0)
            {
                if (hud != null) hud.SetExtraBadge("CHARGING", style.stunColor);
                Warn(string.IsNullOrEmpty(data.chargeTitle) ? "STORM GATHERING" : data.chargeTitle,
                    data.chargeWarning, style.stunColor, 2.2f);
            }
        }

        void OnCombatEnded(bool playerWon)
        {
            if (playerWon)
            {
                if (HandlesVictory && !ending) { ending = true; StartCoroutine(PlayBlessing()); }
                return;
            }
            if (data.scriptedDeath && !deathShown)
            {
                deathShown = true;
                DeathBlowArmed = false;
                StartCoroutine(PlayEnding());
            }
        }

        /// <summary>
        /// The god falls and blesses the player: its deck awakens with every Storm Shard
        /// collected, and Shifting to it is unlocked. Then on to the next region.
        /// </summary>
        const float AwakeningPause = 0.9f;

        IEnumerator PlayBlessing()
        {
            var run = RunManager.Instance;
            var map = run.CurrentMap;
            yield return new WaitForSeconds(DeathPause);

            int shards = run.StormShards.Count;
            var deck = run.ReceiveBlessing();
            // The power returns the way it was last used: the deck's own Shift flash and sound.
            if (deck != null)
            {
                Aeternal.FX.CombatFXManager.Instance?.PlayAwakening(deck.deckId);
                yield return new WaitForSeconds(AwakeningPause);
            }
            var lines = new System.Collections.Generic.List<DialogueLine>(map.blessingNarrative);
            if (deck != null)
            {
                int cards = 0;
                foreach (var entry in deck.defaultCards) cards += Mathf.Max(1, entry.count);
                lines.Add(new DialogueLine
                {
                    text = $"The {deck.deckId} deck awakens: {cards} cards, {shards} of them {map.ShardName}s you gathered. " +
                           (run.UnlockedDecks.Count > 1
                               ? $"Divine Shift can now reach the {deck.deckId} deck too."
                               : "Divine Shift is unlocked: spend Divine Focus to change decks mid-battle.")
                });
            }
            yield return overlay.PlayNarration(lines);
            yield return overlay.ShowTitle(map.blessingTitle,
                map.nextMap != null ? "Click to continue" : "The loop turns again. Click to go on");
            run.AdvanceAfterVictory();
        }

        void OnEnemyHealthChanged(int current, int max)
        {
            // Death can't be killed here; hold it at 1 so its bar never reads empty.
            if (current <= 0)
            {
                enemyHealth.SetCurrentHealth(1);
                return;
            }
            if (!deathArmed && max > 0 && current <= max * data.scriptedDeathHealthFraction) ArmDeath();
        }

        /// <summary>
        /// The enemy enrages: telegraphs the killing blow on every square, shows that it can't
        /// be stopped (banner, aura, badge, intent note), then plays its line.
        /// </summary>
        void ArmDeath()
        {
            if (deathArmed) return;
            deathArmed = true;
            DeathBlowArmed = true;
            TelegraphDeath();
            StartCoroutine(Enrage());
        }

        IEnumerator Enrage()
        {
            var style = BattlefieldStyle.Load();
            rageColor = style.rageColor;

            var styler = FindFirstObjectByType<BattlefieldStyler>();
            if (styler != null && enemy != null) styler.SetAura(enemy.GetComponentInChildren<SpriteRenderer>(), rageColor);
            var hud = CharacterHUD.For(enemyHealth);
            if (hud != null) hud.SetExtraBadge(data.rageBadge, rageColor);

            Warn(data.rageTitle, data.rageSubtitle, rageColor, RageBannerSeconds);
            yield return new WaitForSeconds(RageBannerLead);
            yield return overlay.PlayDialogue(data.scriptedDeathDialogue);
        }

        /// <summary>
        /// While enraged, the rules the banner states hold: any status put on the enemy (a stun,
        /// a bleed) is shrugged off, and the player's Dodge is stripped before it can trigger.
        /// </summary>
        void Update()
        {
            if (!deathArmed || deathShown) return;

            var enemyStatus = enemy != null ? enemy.GetComponent<StatusManager>() : null;
            if (enemyStatus != null && enemyStatus.activeStatuses.Count > 0)
            {
                enemyStatus.RemoveAllStatuses();
                CombatFXManager.Instance?.FloatAt(enemy.transform.position, "IMMUNE", rageColor);
            }

            var playerStatus = playerHealth != null ? playerHealth.GetComponent<StatusManager>() : null;
            if (playerStatus != null && playerStatus.HasStatusBehavior(Aeternal.Cards.StatusEffectBehavior.Dodge))
            {
                playerStatus.RemoveStatusByBehavior(Aeternal.Cards.StatusEffectBehavior.Dodge);
                CombatFXManager.Instance?.FloatAt(playerHealth.transform.position, "Dodge has no effect", new Color(0.75f, 0.75f, 0.75f));
            }
        }

        void LateUpdate()
        {
            // Shown on the struck squares, beside the damage.
            Aeternal.FX.IntentMarkers.Note = deathArmed && !deathShown ? data.rageIntentNote : null;
        }

        void TelegraphDeath()
        {
            if (enemy == null) return;
            // Nothing stops this blow: clear a stun or bleed so the enemy reads as untouched.
            var status = enemy.GetComponent<StatusManager>();
            if (status != null) status.RemoveAllStatuses();
            enemy.baseDamage = data.scriptedDeathDamage;
            enemy.SetIntentAOE(AllSquares);
        }

        void OnEnemyPhaseStart()
        {
            if (deathArmed) StartCoroutine(MakeSureTheBlowLands());
        }

        IEnumerator MakeSureTheBlowLands()
        {
            // Let the attack (and its lunge) play first; it usually kills on its own.
            yield return new WaitForSeconds(StrikeDelay);
            if (playerHealth != null && playerHealth.getHealth > 0) playerHealth.Kill();
        }

        /// <summary>
        /// After the scripted death: the epilogue and its title, then the next region (the time
        /// loop begins) if this one has a nextMap, otherwise the run ends (Chronus's page, then
        /// the loop starts over).
        /// </summary>
        IEnumerator PlayEnding()
        {
            var run = RunManager.Instance;
            bool inRun = run != null && run.HasActiveRun;
            bool continues = inRun && run.CurrentMap.nextMap != null;

            yield return new WaitForSeconds(DeathPause);
            yield return overlay.PlayNarration(data.epilogue);
            if (!string.IsNullOrEmpty(data.endingTitle))
                yield return overlay.ShowTitle(data.endingTitle,
                    inRun ? "Click to continue" : "Click to return to the main menu");

            if (continues) run.ContinueToNextRegion();
            else if (run != null && run.HasActiveRun) run.ReportDefeat();
            else SceneManager.LoadScene("MainMenu");
        }
    }
}
