using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Aeternal.Cards;
using Aeternal.Combat;
using Aeternal.Decks;
using Aeternal.Enemies;
using Aeternal.FX;
using Aeternal.Player;

namespace Aeternal.UI
{
    /// <summary>
    /// The guided first fight of the prologue: teaches moving out of an attack by having the
    /// player do it, in place of the old slides (TutorialManager).
    ///   1. Escape: the enemy aims at the player's square and the hand holds the guide card
    ///      (hits and steps one square clockwise). Only that card can be played; hovering it
    ///      shows where it lands (FX/CardPlayPreview). It resolves at once.
    ///   2. End turn: the player ends the turn from the safe square (movement cards are held
    ///      back so the lesson stands); the enemy strikes the empty square.
    ///   3. A line from Chronus, then a free turn with a movement card dealt in. A hint comes
    ///      only if the player hesitates on a threatened square; the outcome is named.
    /// The whole battlefield stays visible; a prompt sits to its left with Skip Tutorial under
    /// it. Skipping, the enemy's death or the end of the fight removes the guide and every lock.
    /// Created by TutorialBuilder; needs no scene wiring.
    /// <example><code>var guide = GuidedFight.Attach();   // in a loaded combat scene
    /// if (guide.CurrentStage == GuidedFight.Stage.Escape) ...</code></example>
    /// </summary>
    public class GuidedFight : MonoBehaviour
    {
        public enum Stage { Intro, Escape, EndTurn, Watch, Free, Outcome, Done }

        [Header("Prompts")]
        [TextArea] public string escapeText = "The {enemy} is about to strike your square.\n\nCan you hurt it <b>and</b> get out of the way?";
        [TextArea] public string escapeHoverHint = "Hover <b>{card}</b> to see where it takes you.";
        [TextArea] public string escapeClickHint = "Green means safe. Click <b>{card}</b> to play it.";
        [TextArea] public string wrongCardNudge = "Not that one. <b>{card}</b> hits and moves you.";
        [TextArea] public string endTurnEarlyNudge = "Not yet: you are still on the red square.";
        [TextArea] public string endTurnText = "You hit it and stepped clear.\n\nCards cost <b>Action Points</b>, the gears at the bottom left. They refill every turn.\n\nPress <b>End Turn</b> and watch the {enemy} strike.";
        [TextArea] public string stayNudge = "Stay here. Let it strike the empty square.";
        public string lineSpeaker = "Chronus";
        [TextArea] public string lineText = "You have already seen what comes next.";
        [TextArea] public string freeText = "Your turn.\n\nRead the red square, then choose your cards.";
        [TextArea] public string freeHint = "A movement card takes you off the red square.\n\n<b>Guard (X)</b> softens a blow you can't avoid.";
        [TextArea] public string noMoveHint = "No movement card this turn.\n\n<b>Guard (X)</b> softens the blow: {cost} AP for {shield} shield.";
        [TextArea] public string escapedText = "Clean escape.\n\nRead the strike, step away, hit back: that is every fight. Finish the {enemy}.";
        [TextArea] public string caughtText = "It caught you.\n\nBefore you end a turn, check that you are off the red squares. Finish the {enemy}.";

        [Header("Timing (seconds)")]
        public float strikeSeconds = 1.6f;
        public float lineSeconds = 3f;
        public float hesitationSeconds = 12f;
        public float outcomeSeconds = 7f;
        public float nudgeSeconds = 2.5f;

        [Header("Look (1920x1080 canvas)")]
        public Vector2 promptPosition = new Vector2(36f, 120f);
        public Vector2 promptSize = new Vector2(560f, 330f);
        public Color promptColor = new Color(0.04f, 0.04f, 0.07f, 0.92f);
        public Color highlightColor = new Color(1f, 0.78f, 0.2f, 1f);
        public Color nudgeColor = new Color(1f, 0.55f, 0.35f, 1f);
        public float pulseSpeed = 1.4f;
        const int CanvasOrder = 90;
        const string MarkerName = "Guide Marker";

        /// <summary>Where the lesson is.</summary>
        public Stage CurrentStage { get; private set; } = Stage.Intro;
        /// <summary>The card the escape step asks for (null if the deck has none).</summary>
        public CardData GuideCard { get; private set; }
        /// <summary>The prompt's current text, as shown.</summary>
        public string PromptText => body != null ? body.text : "";

        CombatManager combat;
        DeckManager deck;
        TurnManager turns;
        EnemyController enemy;
        PlayerPositioningComponent position;
        EndTurnButton endTurn;

        int round;
        float stageStarted;
        float nudgeUntil;
        string nudge;
        bool hinted;
        bool playedThisTurn;
        Func<CardUI, bool> cardGate;
        Func<bool> endTurnGate;
        Func<bool> guardGate;

        GameObject canvas;
        TMP_Text heading;
        TMP_Text body;
        GameObject marker;

        /// <summary>Adds the guide to the fight in the loaded scene.</summary>
        public static GuidedFight Attach() => new GameObject("Guided Fight").AddComponent<GuidedFight>();

        static bool Moves(CardData card) => card.effects.Any(e => e != null && e.effectType == EffectType.Move && e.magnitude != 0);
        static bool IsGuideCard(CardData card) =>
            card.effects.Any(e => e != null && e.effectType == EffectType.Move && e.magnitude == 1)
            && card.effects.Any(e => e != null && e.effectType == EffectType.Damage && e.target == EffectTarget.Enemy);

        void Awake()
        {
            combat = FindFirstObjectByType<CombatManager>();
            deck = combat.deckManager;
            turns = combat.turnManager;
            enemy = combat.enemy;
            position = combat.playerHealth.GetComponent<PlayerPositioningComponent>();
            endTurn = FindFirstObjectByType<EndTurnButton>();

            // Subscribed before CombatManager.Start subscribes, so these run before the round's
            // hand is drawn and before the enemy acts.
            turns.OnRoundStart += OnRoundStart;
            turns.OnEnemyPhaseStart += OnEnemyPhase;
            deck.OnCardRemovedFromHand += OnCardLeftHand;
            combat.OnCombatEnded += OnCombatEnded;

            cardGate = HoldCard;
            endTurnGate = HoldEndTurn;
            guardGate = () => CurrentStage < Stage.Free;
            CardUI.PlayInterceptor = cardGate;
            EndTurnButton.EndTurnInterceptor = endTurnGate;
            CombatManager.GuardLock = guardGate;
            BuildPrompt();
            canvas.SetActive(false);
        }

        void OnDestroy()
        {
            turns.OnRoundStart -= OnRoundStart;
            turns.OnEnemyPhaseStart -= OnEnemyPhase;
            deck.OnCardRemovedFromHand -= OnCardLeftHand;
            combat.OnCombatEnded -= OnCombatEnded;
            if (CardUI.PlayInterceptor == cardGate) CardUI.PlayInterceptor = null;
            if (EndTurnButton.EndTurnInterceptor == endTurnGate) EndTurnButton.EndTurnInterceptor = null;
            if (CombatManager.GuardLock == guardGate) CombatManager.GuardLock = null;
            if (marker != null) Destroy(marker);
        }

        // ------------------------------------------------------------------ the lesson

        /// <summary>Deals the card each lesson needs: puts it on top of the draw pile before the hand is drawn.</summary>
        void OnRoundStart()
        {
            round++;
            playedThisTurn = false;
            if (CurrentStage == Stage.Done) return;
            if (round == 1) Promote(IsGuideCard);
            else if (!deck.hand.Any(Moves)) Promote(Moves);
        }

        void Promote(Func<CardData, bool> wanted)
        {
            if (deck.hand.Any(wanted)) return;
            int at = deck.drawPile.FindIndex(c => wanted(c));
            if (at <= 0) return;
            var card = deck.drawPile[at];
            deck.drawPile.RemoveAt(at);
            deck.drawPile.Insert(0, card);
        }

        void Update()
        {
            if (CurrentStage == Stage.Done) return;
            if (combat.IsGameOver || !enemy.IsAlive) { Finish(); return; }

            switch (CurrentStage)
            {
                case Stage.Intro:
                    if (!EncounterStoryDirector.IntroPlaying && turns.currentState == TurnState.PlayerPhase && deck.hand.Count > 0) BeginEscape();
                    break;
                case Stage.Escape:
                    string hint = CardPlayPreview.Current != null && CardPlayPreview.Current.Moves ? escapeClickHint : escapeHoverHint;
                    Say(null, Fill(escapeText) + "\n\n" + Fill(hint));
                    Mark(CardFor(GuideCard));
                    break;
                case Stage.EndTurn:
                    Say(null, Fill(endTurnText));
                    Mark(endTurn.transform as RectTransform);
                    break;
                case Stage.Free:
                    if (!hinted && !playedThisTurn && Time.time - stageStarted > hesitationSeconds && Threatened())
                    {
                        hinted = true;
                        Say(null, Fill(freeHint));
                    }
                    break;
            }
            Pulse();
        }

        void BeginEscape()
        {
            GuideCard = deck.hand.FirstOrDefault(IsGuideCard);
            if (GuideCard == null)
            {
                // A deck without the guide card: nothing to script, go straight to the free turn.
                BeginFree();
                return;
            }
            // The lesson needs the blow on the player's square and the next square clear.
            if (!Threatened() || enemy.GetAttackDirections().Count != 1) enemy.SetIntent(position.facingIndex);
            canvas.SetActive(true);
            Enter(Stage.Escape);
        }

        void BeginFree()
        {
            canvas.SetActive(true);
            Mark(null);
            hinted = false;
            bool canMove = deck.hand.Any(c => Moves(c) && c.costAP <= combat.playerResources.currentAP);
            Say(null, Fill(canMove || !Threatened() ? freeText : noMoveHint));
            hinted = !canMove;
            Enter(Stage.Free);
        }

        void OnCardLeftHand(CardData card)
        {
            playedThisTurn = true;
            if (CurrentStage == Stage.Escape && card == GuideCard) Enter(Stage.EndTurn);
        }

        /// <summary>Before the enemy acts: the turn's outcome is read from where the player stands now.</summary>
        void OnEnemyPhase()
        {
            if (CurrentStage == Stage.EndTurn)
            {
                Enter(Stage.Watch);
                StartCoroutine(AfterTheMiss());
            }
            else if (CurrentStage == Stage.Free)
            {
                bool caught = Threatened();
                Enter(Stage.Outcome);
                StartCoroutine(Outcome(caught));
            }
        }

        IEnumerator AfterTheMiss()
        {
            Mark(null);
            canvas.SetActive(false);
            yield return new WaitForSeconds(strikeSeconds);
            canvas.SetActive(true);
            Say(lineSpeaker, lineText);
            float shown = Time.time;
            yield return new WaitUntil(() => round >= 2 && turns.currentState == TurnState.PlayerPhase && Time.time - shown >= lineSeconds);
            if (CurrentStage == Stage.Watch) BeginFree();
        }

        IEnumerator Outcome(bool caught)
        {
            canvas.SetActive(false);
            yield return new WaitForSeconds(strikeSeconds);
            canvas.SetActive(true);
            Say(null, Fill(caught ? caughtText : escapedText));
            yield return new WaitForSeconds(outcomeSeconds);
            Finish();
        }

        void OnCombatEnded(bool playerWon) => Finish();

        /// <summary>Ends the guide (also the Skip Tutorial button): the prompt goes and every lock is released.</summary>
        public void Finish()
        {
            if (CurrentStage == Stage.Done) return;
            CurrentStage = Stage.Done;
            Destroy(gameObject);
        }

        void Enter(Stage stage)
        {
            CurrentStage = stage;
            stageStarted = Time.time;
            nudgeUntil = 0f;
        }

        /// <summary>The enemy's telegraphed attack covers the player's square.</summary>
        bool Threatened() => enemy.GetAttackDirections().Contains(position.facingIndex);

        // ------------------------------------------------------------------ locks

        /// <summary>True holds the card back. Escape: only the guide card. End turn: no movement.</summary>
        bool HoldCard(CardUI card)
        {
            if (CurrentStage == Stage.Intro || CurrentStage == Stage.Watch) return true;
            if (CurrentStage == Stage.Escape && card.card != GuideCard) return Nudge(wrongCardNudge);
            if (CurrentStage == Stage.EndTurn && Moves(card.card)) return Nudge(stayNudge);
            return false;
        }

        bool HoldEndTurn()
        {
            if (CurrentStage == Stage.Intro) return true;
            return CurrentStage == Stage.Escape && Nudge(endTurnEarlyNudge);
        }

        bool Nudge(string text)
        {
            nudge = Fill(text);
            nudgeUntil = Time.time + nudgeSeconds;
            return true;
        }

        // ------------------------------------------------------------------ prompt

        string Fill(string text) => text
            .Replace("{enemy}", enemy.name)
            .Replace("{card}", GuideCard != null ? Title(GuideCard) : "a movement card")
            .Replace("{cost}", combat.guardAPCost.ToString())
            .Replace("{shield}", combat.guardShield.ToString());

        static string Title(CardData card) => string.IsNullOrEmpty(card.title) ? card.name : card.title;

        void Say(string speaker, string text)
        {
            heading.gameObject.SetActive(!string.IsNullOrEmpty(speaker));
            heading.text = speaker ?? "";
            if (Time.time < nudgeUntil) text += $"\n\n<color=#{ColorUtility.ToHtmlStringRGB(nudgeColor)}>{nudge}</color>";
            if (body.text != text) body.text = text;
        }

        CardUI CardFor(CardData card)
        {
            if (card == null) return null;
            foreach (var ui in FindObjectsByType<CardUI>(FindObjectsSortMode.None))
                if (!ui.displayOnly && ui.card == card && ui.gameObject.activeInHierarchy) return ui;
            return null;
        }

        void Mark(Component target) => Mark(target != null ? target.transform as RectTransform : null);

        /// <summary>Moves the pulsing frame onto a UI element (hand cards are rebuilt each round), or hides it.</summary>
        void Mark(RectTransform target)
        {
            if (target == null)
            {
                if (marker != null) marker.SetActive(false);
                return;
            }
            if (marker == null || marker.transform.parent != target)
            {
                if (marker != null) Destroy(marker);
                marker = new GameObject(MarkerName, typeof(RectTransform), typeof(Image), typeof(LayoutElement));
                var rect = (RectTransform)marker.transform;
                rect.SetParent(target, false);
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = new Vector2(-10f, -10f);
                rect.offsetMax = new Vector2(10f, 10f);
                marker.GetComponent<LayoutElement>().ignoreLayout = true;
                var image = marker.GetComponent<Image>();
                image.sprite = ProceduralSprites.Frame();
                image.type = Image.Type.Sliced;
                image.fillCenter = false;
                image.raycastTarget = false;
            }
            marker.SetActive(true);
        }

        void Pulse()
        {
            if (marker == null || !marker.activeSelf) return;
            var color = highlightColor;
            color.a = Mathf.Lerp(0.35f, 1f, 0.5f + 0.5f * Mathf.Sin(Time.time * pulseSpeed * Mathf.PI * 2f));
            marker.GetComponent<Image>().color = color;
        }

        void BuildPrompt()
        {
            canvas = new GameObject("Prompt Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvas.transform.SetParent(transform, false);
            var c = canvas.GetComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = CanvasOrder;
            var scaler = canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            // Left of the battlefield, clear of the squares and the hand.
            var box = new GameObject("Prompt", typeof(RectTransform), typeof(Image));
            var boxRect = (RectTransform)box.transform;
            boxRect.SetParent(canvas.transform, false);
            boxRect.anchorMin = boxRect.anchorMax = new Vector2(0f, 0.5f);
            boxRect.pivot = new Vector2(0f, 0.5f);
            boxRect.anchoredPosition = promptPosition;
            boxRect.sizeDelta = promptSize;
            box.GetComponent<Image>().color = promptColor;
            UISkin.Frame(box);

            heading = Text(box.transform, 34f, FontStyles.Bold, highlightColor);
            Place(heading.rectTransform, new Vector2(24f, -18f), new Vector2(promptSize.x - 48f, 44f));
            body = Text(box.transform, 30f, FontStyles.Normal, Color.white);
            body.enableAutoSizing = true;
            body.fontSizeMin = 20f;
            body.fontSizeMax = 30f;
            Place(body.rectTransform, new Vector2(24f, -64f), new Vector2(promptSize.x - 48f, promptSize.y - 88f));

            var skip = new GameObject("Skip Tutorial", typeof(RectTransform), typeof(Image), typeof(Button));
            var skipRect = (RectTransform)skip.transform;
            skipRect.SetParent(canvas.transform, false);
            skipRect.anchorMin = skipRect.anchorMax = new Vector2(0f, 0.5f);
            skipRect.pivot = new Vector2(0f, 1f);
            skipRect.anchoredPosition = promptPosition + new Vector2(0f, -promptSize.y * 0.5f - 10f);
            skipRect.sizeDelta = new Vector2(240f, 52f);
            skip.GetComponent<Image>().color = new Color(0.15f, 0.15f, 0.2f, 0.92f);
            UISkin.Frame(skip);
            skip.GetComponent<Button>().onClick.AddListener(Finish);
            skip.AddComponent<HoverScale>();
            var label = Text(skip.transform, 26f, FontStyles.Normal, Color.white);
            label.text = "Skip Tutorial";
            label.alignment = TextAlignmentOptions.Center;
            label.rectTransform.anchorMin = Vector2.zero;
            label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.offsetMin = label.rectTransform.offsetMax = Vector2.zero;
        }

        static TMP_Text Text(Transform parent, float size, FontStyles style, Color color)
        {
            var go = new GameObject("Text", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var text = go.AddComponent<TextMeshProUGUI>();
            text.fontSize = size;
            text.fontStyle = style;
            text.color = color;
            text.alignment = TextAlignmentOptions.TopLeft;
            text.raycastTarget = false;
            return text;
        }

        static void Place(RectTransform rect, Vector2 topLeft, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = topLeft;
            rect.sizeDelta = size;
        }
    }
}
