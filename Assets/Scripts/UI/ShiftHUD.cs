using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;
using Aeternal.Cards;
using Aeternal.Combat;
using Aeternal.Core;
using Aeternal.FX;

namespace Aeternal.UI
{
    /// <summary>
    /// The Divine Shift block of the combat HUD. Always on screen: the active deck and the deck
    /// the next Shift enters, the button (same action as the Z key), the cost, and what entering
    /// that deck does; or, when Shifting is impossible, why. Hovering the button opens the full
    /// forecast (cost against the Divine Focus held, shift-in and shift-out effects with Chronus's
    /// bonus included and their result on the enemy right now, the hand being replaced) and draws
    /// the same forecast on the battlefield (FX/CardPlayPreview). All numbers come from
    /// CombatManager.NextShiftEffects / ShiftForecast, which is what a Shift resolves.
    /// <example><code>hud.InfoText   // "Costs 1 Divine Focus · replaces your hand\nEnter Zeus: Deal 3 Lightning damage"</code></example>
    /// </summary>
    public class ShiftHUD : MonoBehaviour
    {
        public CombatManager combat;
        public TMP_Text deckLabel;
        public Button shiftButton;
        [Tooltip("Optional: the object holding the label and the button.")]
        public GameObject root;

        [Header("Look")]
        public Color mutedColor = new Color(0.72f, 0.7f, 0.66f, 1f);
        public Color blockedColor = new Color(1f, 0.55f, 0.35f, 1f);
        public Color headingColor = new Color(1f, 0.78f, 0.2f, 1f);
        public Color panelColor = new Color(0.04f, 0.04f, 0.07f, 0.96f);
        [Tooltip("Info lines, relative to the Shift button.")]
        public Vector2 infoOffset = new Vector2(0f, -60f);
        public Vector2 infoSize = new Vector2(460f, 62f);
        [Tooltip("Bottom-left corner of the hover panel on the 1920x1080 canvas (just above the console).")]
        public Vector2 detailPosition = new Vector2(27f, 420f);
        public float detailWidth = 470f;
        [Tooltip("Seconds a refused Shift's reason stays highlighted.")]
        public float refusedSeconds = 1.6f;
        const int DetailOrder = 95;

        /// <summary>The always-visible info lines, as shown.</summary>
        public string InfoText => info != null ? info.text : "";
        /// <summary>The hover panel's text, as shown (empty while closed).</summary>
        public string DetailText => detail != null && detail.activeSelf ? detailText.text : "";
        /// <summary>Opens or closes the hover panel (the pointer does the same).</summary>
        public void SetHover(bool on)
        {
            hovering = on;
            if (on && combat.NextSlot != null)
            {
                previewCard.effects = combat.NextShiftEffects();
                CardPlayPreview.Show(this, previewCard);
            }
            else CardPlayPreview.Hide(this);
        }

        TMP_Text buttonLabel, info, detailText;
        GameObject detailCanvas, detail;
        CardData previewCard;
        bool hovering;
        float refusedUntil;
        readonly StringBuilder text = new StringBuilder();

        void Start()
        {
            if (combat == null) combat = FindFirstObjectByType<CombatManager>();
            shiftButton.onClick.AddListener(() => combat.ShiftNext());
            combat.OnShiftRefused += OnRefused;
            buttonLabel = shiftButton.GetComponentInChildren<TMP_Text>(true);
            buttonLabel.enableAutoSizing = true;
            buttonLabel.fontSizeMin = 14f;
            buttonLabel.fontSizeMax = 28f;

            var trigger = shiftButton.gameObject.AddComponent<EventTrigger>();
            Listen(trigger, EventTriggerType.PointerEnter, () => SetHover(true));
            Listen(trigger, EventTriggerType.PointerExit, () => SetHover(false));

            previewCard = ScriptableObject.CreateInstance<CardData>();
            previewCard.costAP = 0;
            BuildInfo();
            BuildDetail();
        }

        void OnDestroy()
        {
            if (combat != null) combat.OnShiftRefused -= OnRefused;
            CardPlayPreview.Hide(this);
            if (previewCard != null) Destroy(previewCard);
            if (detailCanvas != null) Destroy(detailCanvas);
        }

        static void Listen(EventTrigger trigger, EventTriggerType type, System.Action action)
        {
            var entry = new EventTrigger.Entry { eventID = type };
            entry.callback.AddListener(_ => action());
            trigger.triggers.Add(entry);
        }

        void OnRefused(string reason) => refusedUntil = Time.time + refusedSeconds;

        void Update()
        {
            if (info == null) return;
            // The battlefield styler re-parents the controls; the info lines follow the button.
            var button = (RectTransform)shiftButton.transform;
            if (info.transform.parent != button.parent) info.transform.SetParent(button.parent, false);
            info.rectTransform.anchorMin = info.rectTransform.anchorMax = button.anchorMin;
            info.rectTransform.anchoredPosition = button.anchoredPosition + infoOffset;

            var style = BattlefieldStyle.Load();
            var active = combat.ActiveSlot;
            var next = combat.NextSlot;
            string activeName = active != null ? active.name : "";
            if (root != null && !root.activeSelf) root.SetActive(true);
            shiftButton.gameObject.SetActive(next != null);

            if (next == null)
            {
                Set(deckLabel, $"<color=#{Hex(style.ThemeFor(activeName).color)}>{activeName.ToUpperInvariant()}</color>");
                Set(info, $"<color=#{Hex(blockedColor)}>Divine Shift is sealed</color>\n{SealedReason()}");
                detail.SetActive(false);
                return;
            }

            string blocked = combat.ShiftBlockedReason;
            Color nextColor = style.ThemeFor(next.name).color;
            Set(deckLabel, $"<color=#{Hex(style.ThemeFor(activeName).color)}>{activeName.ToUpperInvariant()}</color>" +
                           $"  <color=#{Hex(mutedColor)}>></color>  <color=#{Hex(nextColor)}>{next.name.ToUpperInvariant()}</color>");
            Set(buttonLabel, $"SHIFT TO {next.name.ToUpperInvariant()} ({combat.shiftKey})");
            shiftButton.interactable = blocked == null;

            bool flash = Time.time < refusedUntil;
            string first = blocked != null
                ? $"<color=#{Hex(flash ? Color.white : blockedColor)}>{(flash ? "<b>" : "")}{blocked}{(flash ? "</b>" : "")}</color>"
                : $"Costs {combat.shiftCost} Divine Focus · replaces your hand";
            Set(info, first + $"\n<color=#{Hex(nextColor)}>Enter {next.name}:</color> {Summary(next.onShiftIn, next.shiftBonus)}");

            detail.SetActive(hovering);
            if (hovering)
            {
                previewCard.effects = combat.NextShiftEffects(); // the next deck changes with every Shift
                Set(detailText, Detail(active, next, blocked, style));
            }
        }

        /// <summary>Why there is nothing to Shift to: the region's god deck is still sealed.</summary>
        static string SealedReason()
        {
            var run = RunManager.Instance;
            string hint = run != null && run.HasActiveRun && run.CurrentMap != null ? run.CurrentMap.SealedShiftHint : null;
            return hint ?? "No other deck awakened yet";
        }

        string Detail(CombatManager.DeckSlot active, CombatManager.DeckSlot next, string blocked, BattlefieldStyle style)
        {
            string muted = Hex(mutedColor), head = Hex(headingColor);
            int df = combat.playerResources.currentDF;
            text.Clear();
            text.Append($"<size=70%><color=#{muted}>ACTIVE DECK</color></size>\n<b><color=#{Hex(style.ThemeFor(active.name).color)}>{active.name.ToUpperInvariant()}</color></b>\n");
            text.Append($"<size=70%><color=#{muted}>NEXT DECK</color></size>\n<b><color=#{Hex(style.ThemeFor(next.name).color)}>{next.name.ToUpperInvariant()}</color></b>\n\n");
            text.Append($"Cost: {combat.shiftCost} Divine Focus <color=#{muted}>(you have {df})</color>\n\n");

            if (active.onShiftOut != null && active.onShiftOut.Count > 0)
            {
                text.Append($"<color=#{head}>On Shift Out</color> <color=#{muted}>({active.name})</color>\n");
                foreach (var e in active.onShiftOut) text.Append("  ").Append(Describe(CombatManager.WithShiftBonus(e, active.shiftBonus))).Append('\n');
            }
            text.Append($"<color=#{head}>On Shift In</color> <color=#{muted}>({next.name})</color>\n");
            if (next.onShiftIn == null || next.onShiftIn.Count == 0) text.Append("  No effect\n");
            else foreach (var e in next.onShiftIn) text.Append("  ").Append(Describe(CombatManager.WithShiftBonus(e, next.shiftBonus))).Append('\n');

            string result = Result(combat.ShiftForecast());
            if (result.Length > 0) text.Append($"  <color=#{muted}>Now:</color> {result}\n");
            if (next.shiftBonus > 0 || active.shiftBonus > 0)
                text.Append($"<color=#{muted}>Includes Chronus's bonus: +{Mathf.Max(next.shiftBonus, active.shiftBonus)} to Shift damage, shield and heal.</color>\n");

            text.Append($"\nYour hand is replaced by {combat.deckManager.handSize} cards from the {next.name} deck.\n\n");
            text.Append(blocked != null
                ? $"<color=#{Hex(blockedColor)}>Can't Shift: {blocked}</color>"
                : $"<b>[{combat.shiftKey}] SHIFT TO {next.name.ToUpperInvariant()}</b>");
            return text.ToString();
        }

        /// <summary>What the forecast says would happen right now, in words.</summary>
        string Result(CardForecast f)
        {
            var parts = new List<string>();
            string foe = combat.enemy != null ? combat.enemy.name : "the enemy";
            if (f.enemyDies) parts.Add($"defeats {foe}");
            else
            {
                if (f.enemyHealthLoss > 0) parts.Add($"{foe} loses {f.enemyHealthLoss} HP");
                if (f.enemyShieldLoss > 0) parts.Add($"{foe}'s shield absorbs {f.enemyShieldLoss}");
            }
            foreach (string note in f.enemyNotes) parts.Add($"{foe}: {note}");
            if (f.shield > 0) parts.Add($"you gain {f.shield} shield");
            if (f.heal > 0) parts.Add($"you heal {f.heal} HP");
            if (f.selfHealthLoss > 0) parts.Add($"you lose {f.selfHealthLoss} HP");
            foreach (string note in f.selfNotes) parts.Add($"you: {note}");
            return string.Join(", ", parts);
        }

        static string Summary(List<EffectPayload> effects, int bonus)
        {
            if (effects == null || effects.Count == 0) return "no effect";
            var parts = new List<string>();
            foreach (var e in effects) parts.Add(Describe(CombatManager.WithShiftBonus(e, bonus)));
            return string.Join(", ", parts);
        }

        /// <summary>One effect in the player's words, e.g. "Deal 3 Lightning damage", "Gain 3 shield".</summary>
        public static string Describe(EffectPayload e)
        {
            if (e == null) return "";
            bool self = e.target == EffectTarget.Self;
            switch (e.effectType)
            {
                case EffectType.Damage:
                    string kind = e.damageType == DamageType.Physical || e.damageType == DamageType.None ? "" : e.damageType + " ";
                    return self ? $"Take {e.magnitude} {kind}damage" : $"Deal {e.magnitude} {kind}damage";
                case EffectType.AddShield: return self ? $"Gain {e.magnitude} shield" : $"Enemy gains {e.magnitude} shield";
                case EffectType.Heal: return $"Heal {e.magnitude} HP";
                case EffectType.ModifyAP: return $"{e.magnitude:+#;-#} Action Points";
                case EffectType.ModifyDF: return $"{e.magnitude:+#;-#} Divine Focus";
                case EffectType.DrawCards: return $"Draw {e.magnitude}";
                case EffectType.RecycleCards: return $"Recycle {e.magnitude} used cards";
                case EffectType.Move: return $"Move {Mathf.Abs(e.magnitude)} {(e.magnitude >= 0 ? "clockwise" : "counterclockwise")}";
                case EffectType.ApplyStatus:
                    string status = e.statusEffectData != null ? e.statusEffectData.statusId : "a status";
                    string rounds = e.durationRounds > 0 ? $" for {e.durationRounds} rounds" : "";
                    return self ? $"Gain {status}{rounds}" : $"Apply {status}{rounds}";
                case EffectType.EraseAllEffects: return self ? "Clear your status effects" : "Clear the enemy's status effects";
                default: return e.effectType.ToString();
            }
        }

        static void Set(TMP_Text label, string value)
        {
            if (label.text != value) label.text = value;
        }

        static string Hex(Color c) => ColorUtility.ToHtmlStringRGB(c);

        void BuildInfo()
        {
            var go = new GameObject("Shift Info", typeof(RectTransform));
            go.transform.SetParent(shiftButton.transform.parent, false);
            info = go.AddComponent<TextMeshProUGUI>();
            info.font = deckLabel.font;
            info.alignment = TextAlignmentOptions.Center;
            info.enableAutoSizing = true;
            info.fontSizeMin = 14f;
            info.fontSizeMax = 22f;
            info.color = Color.white;
            info.raycastTarget = false;
            info.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            info.rectTransform.sizeDelta = infoSize;
        }

        void BuildDetail()
        {
            detailCanvas = new GameObject("Shift Detail Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            var canvas = detailCanvas.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = DetailOrder;
            var scaler = detailCanvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            detail = new GameObject("Shift Detail", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            var rect = (RectTransform)detail.transform;
            rect.SetParent(detailCanvas.transform, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.zero;
            rect.anchoredPosition = detailPosition;
            rect.sizeDelta = new Vector2(detailWidth, 0f);
            var image = detail.GetComponent<Image>();
            image.color = panelColor;
            image.raycastTarget = false;
            var layout = detail.GetComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(22, 22, 18, 18);
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            detail.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            UISkin.Frame(detail);

            var go = new GameObject("Text", typeof(RectTransform));
            go.transform.SetParent(detail.transform, false);
            detailText = go.AddComponent<TextMeshProUGUI>();
            detailText.font = deckLabel.font;
            detailText.fontSize = 24f;
            detailText.color = Color.white;
            detailText.alignment = TextAlignmentOptions.TopLeft;
            detailText.raycastTarget = false;
            detail.SetActive(false);
        }
    }
}
