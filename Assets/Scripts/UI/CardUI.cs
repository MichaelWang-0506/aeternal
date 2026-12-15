using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Aeternal.Cards;
using Aeternal.Resources;
using Aeternal.Decks;
using Aeternal.Combat;

namespace Aeternal.UI
{
    public class CardUI : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        /// <summary>
        /// Optional hook run when a card is clicked, before it is played. Returning true
        /// consumes the click and the card is not played. Null outside the tutorial, which
        /// uses it to hold the play until the player presses Next.
        /// </summary>
        public static System.Func<CardUI, bool> PlayInterceptor;

        [Header("Card Data")]
        public CardData card;
        public Image cardImage;

        [Header("Live Text (generated from card data so display always matches the real effect)")]
        public TMPro.TMP_Text nameText;
        public TMPro.TMP_Text costText;
        public TMPro.TMP_Text descriptionText;
        public DeckManager deckManager;
        public CardResolver resolver;
        public ResourceComponent playerResources;
        public GameObject player;
        public GameObject enemy;

        [Header("Game State")]
        [Tooltip("CombatManager to check game state. If null, will try to find it.")]
        public CombatManager combatManager;

        /// <summary>
        /// Set for cards shown outside combat (rewards, merchant, deck view): they never play,
        /// and their clickability is left to whoever shows them.
        /// </summary>
        [HideInInspector] public bool displayOnly;

        private Button button;
        private CanvasGroup canvasGroup;
        // Gray cover shown while it isn't the player's phase.
        private GameObject lockCover;

        /// <summary>Scale in briefly when shown. Off in the hand, which flies its cards in.</summary>
        [System.NonSerialized] public bool popIn = true;

        private void Awake()
        {
            button = GetComponent<Button>();
            if (button != null)
                button.onClick.AddListener(OnClickPlayCard);

            // Get or add CanvasGroup for disabling interaction
            canvasGroup = GetComponent<CanvasGroup>();
            if (canvasGroup == null)
            {
                canvasGroup = gameObject.AddComponent<CanvasGroup>();
            }
            StyleFace();
        }

        static readonly Color TitleColor = new Color(1f, 0.76f, 0.2f, 1f);
        static readonly Color InkColor = new Color(0.96f, 0.84f, 0.62f, 1f);

        /// <summary>
        /// The artwork is a whole printed card, and its printed title and cost differ in
        /// lettering from card to card. Plates in the game's pixel font cover both (the
        /// description strip already covers the printed rules text), so every card reads the
        /// same and always shows the card data. Safe to run twice (hover previews copy a card).
        /// Positions are in the prefab's 220 x 308 card units, sized to cover the printed title
        /// and cost circle on every card in Assets/Images.
        /// </summary>
        void StyleFace()
        {
            if (nameText != null)
            {
                var strip = nameText.transform.parent as RectTransform;
                if (strip != null && strip != transform)
                {
                    strip.gameObject.SetActive(true);
                    // Tall enough for printed titles that wrap to a second line (Skull Smash).
                    PlaceTopLeft(strip, new Vector2(50f, -10f), new Vector2(164f, 58f));
                }
                Letter(nameText, TitleColor, TMPro.FontStyles.Bold | TMPro.FontStyles.UpperCase, 12f, 26f);
            }
            if (costText != null)
            {
                var badge = costText.transform.parent as RectTransform;
                if (badge != null && badge != transform) PlaceTopLeft(badge, new Vector2(5f, -7f), new Vector2(46f, 46f));
                Letter(costText, InkColor, TMPro.FontStyles.Bold, 14f, 26f);
            }
            if (descriptionText != null) Letter(descriptionText, InkColor, TMPro.FontStyles.Normal, 12f, 22f);
        }

        static void PlaceTopLeft(RectTransform rect, Vector2 position, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }

        static void Letter(TMPro.TMP_Text text, Color color, TMPro.FontStyles style, float min, float max)
        {
            text.color = color;
            text.fontStyle = style;
            text.enableAutoSizing = true;
            text.fontSizeMin = min;
            text.fontSizeMax = max;
            text.alignment = TMPro.TextAlignmentOptions.Center;
        }

        private void Start()
        {
            // Find combat manager if not assigned
            if (combatManager == null)
            {
                combatManager = FindFirstObjectByType<CombatManager>();
            }

            UpdateInteractability();
            if (popIn) StartCoroutine(PopIn());
        }

        // Small scale-in when the card is dealt so drawing is visible.
        private System.Collections.IEnumerator PopIn()
        {
            var target = transform.localScale;
            float t = 0f;
            transform.localScale = target * 0.7f;
            while (t < 1f)
            {
                t += Time.deltaTime / 0.14f;
                float k = Mathf.Clamp01(t);
                float eased = 1f - (1f - k) * (1f - k);
                transform.localScale = target * Mathf.LerpUnclamped(0.7f, 1f, eased);
                yield return null;
            }
            transform.localScale = target;
        }

        private void Update()
        {
            // Update interactability based on game state
            UpdateInteractability();
        }

        private void UpdateInteractability()
        {
            if (displayOnly) return;
            bool canInteract = true;

            // Check if game is over
            if (combatManager != null && combatManager.IsGameOver)
            {
                canInteract = false;
            }

            // Update button and canvas group
            if (button != null)
            {
                button.interactable = canInteract;
            }

            if (canvasGroup != null)
            {
                canvasGroup.interactable = canInteract;
                canvasGroup.alpha = canInteract ? 1f : 0.5f; // Dim when disabled
            }

            // From End Turn until the next turn starts, the hand is locked and grayed out.
            bool locked = combatManager != null && !combatManager.IsGameOver
                          && combatManager.turnManager.currentState != TurnState.PlayerPhase;
            if (button != null && locked) button.interactable = false;
            if (locked && lockCover == null) lockCover = MakeLockCover();
            if (lockCover != null && lockCover.activeSelf != locked) lockCover.SetActive(locked);
        }

        private GameObject MakeLockCover()
        {
            var cover = new GameObject("Locked", typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)cover.transform;
            rect.SetParent(transform, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var image = cover.GetComponent<Image>();
            image.color = new Color(0.3f, 0.3f, 0.3f, 0.75f);
            image.raycastTarget = false;
            return cover;
        }

        // Hovering shows an enlarged copy so the card text is readable.
        // A card in hand also shows, on the battlefield, what playing it would do.
        public void OnPointerEnter(PointerEventData eventData)
        {
            CardHoverPreview.Show(this);
            if (!displayOnly) Aeternal.FX.CardPlayPreview.Show(this, card);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            CardHoverPreview.Hide(this);
            Aeternal.FX.CardPlayPreview.Hide(this);
        }

        private void OnDisable()
        {
            CardHoverPreview.Hide(this);
            Aeternal.FX.CardPlayPreview.Hide(this);
        }

        public void Setup(CardData data, Sprite sprite)
        {
            card = data;
            if (cardImage != null)
                cardImage.sprite = sprite;

            // Text comes from the card DATA, never the artwork, so what the player reads is
            // always exactly what the card does.
            if (data != null)
            {
                if (nameText != null) nameText.text = data.DisplayName;
                if (costText != null) costText.text = $"{data.costAP} AP";
                if (descriptionText != null) descriptionText.text = data.description;
                ShowFooter(data);
            }
        }

        const string FooterName = "Type And Rarity";
        static readonly Color FooterColor = new Color(0.16f, 0.09f, 0.05f, 0.96f);
        static readonly Color[] RarityColors =
        {
            new Color(0.82f, 0.8f, 0.76f, 1f),   // Common
            new Color(0.45f, 0.75f, 1f, 1f),     // Uncommon
            new Color(1f, 0.8f, 0.25f, 1f),      // Rare
        };

        /// <summary>
        /// What kind of card this is, from what it does: up to two of ATTACK, MOVE, DEFEND,
        /// STATUS, TERRAIN, else SKILL. Shown on the card's footer next to its rarity.
        /// </summary>
        public static string TypeOf(CardData data)
        {
            bool attack = false, move = false, defend = false, status = false, terrain = false;
            foreach (var e in data.effects)
            {
                if (e == null) continue;
                bool onEnemy = e.target == EffectTarget.Enemy;
                switch (e.effectType)
                {
                    case EffectType.Damage: attack |= onEnemy; break;
                    case EffectType.ConsumeStatus: attack |= onEnemy && e.magnitude > 0; break;
                    case EffectType.Move: move |= e.magnitude != 0; break;
                    case EffectType.AddShield:
                    case EffectType.Heal: defend |= !onEnemy; break;
                    case EffectType.ApplyStatus:
                    case EffectType.ExtendStatus: if (onEnemy) status = true; else defend = true; break;
                    case EffectType.RaiseTerrain: terrain = true; break;
                }
            }
            var kinds = new System.Collections.Generic.List<string>();
            if (attack) kinds.Add("ATTACK");
            if (move) kinds.Add("MOVE");
            if (defend) kinds.Add("DEFEND");
            if (status) kinds.Add("STATUS");
            if (terrain) kinds.Add("TERRAIN");
            if (kinds.Count == 0) kinds.Add("SKILL");
            return kinds.Count > 2 ? kinds[0] + " / " + kinds[1] : string.Join(" / ", kinds);
        }

        /// <summary>
        /// A strip along the card's bottom edge: its type on the left, its rarity (word and
        /// colour) on the right. Built once; a copied card (hover preview) reuses the strip.
        /// </summary>
        void ShowFooter(CardData data)
        {
            if (descriptionText == null) return;
            var footer = transform.Find(FooterName) as RectTransform;
            if (footer == null)
            {
                footer = new GameObject(FooterName, typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
                footer.SetParent(transform, false);
                PlaceTopLeft(footer, new Vector2(10f, -276f), new Vector2(200f, 26f));
                var plate = footer.GetComponent<Image>();
                plate.color = FooterColor;
                plate.raycastTarget = false;
                FooterText(footer, "Type", TMPro.TextAlignmentOptions.Left);
                FooterText(footer, "Rarity", TMPro.TextAlignmentOptions.Right);
            }
            Color rarity = RarityColors[Mathf.Clamp((int)data.rarity, 0, RarityColors.Length - 1)];
            var type = footer.Find("Type").GetComponent<TMPro.TMP_Text>();
            type.text = TypeOf(data);
            var label = footer.Find("Rarity").GetComponent<TMPro.TMP_Text>();
            label.text = data.rarity.ToString().ToUpperInvariant();
            label.color = rarity;
        }

        void FooterText(RectTransform footer, string name, TMPro.TextAlignmentOptions alignment)
        {
            var text = new GameObject(name, typeof(RectTransform)).AddComponent<TMPro.TextMeshProUGUI>();
            text.transform.SetParent(footer, false);
            text.font = descriptionText.font;
            text.color = InkColor;
            text.fontStyle = TMPro.FontStyles.Bold;
            text.enableAutoSizing = true;
            text.fontSizeMin = 12f;
            text.fontSizeMax = 19f;
            text.alignment = alignment;
            text.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
            text.raycastTarget = false;
            // The type takes the left of the strip and the rarity the right, so a long type never runs into it.
            bool left = alignment == TMPro.TextAlignmentOptions.Left;
            text.rectTransform.anchorMin = new Vector2(left ? 0f : 0.6f, 0f);
            text.rectTransform.anchorMax = new Vector2(left ? 0.6f : 1f, 1f);
            text.rectTransform.offsetMin = new Vector2(left ? 6f : 2f, 0f);
            text.rectTransform.offsetMax = new Vector2(left ? -2f : -6f, 0f);
        }

        /// <summary>A quick side-to-side shake: this card can't be played right now.</summary>
        System.Collections.IEnumerator RefuseShake()
        {
            var rect = (RectTransform)transform;
            Vector2 home = rect.anchoredPosition;
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / 0.25f)
            {
                rect.anchoredPosition = home + new Vector2(Mathf.Sin(t * Mathf.PI * 6f) * 8f * (1f - t), 0f);
                yield return null;
            }
            rect.anchoredPosition = home;
        }

        public async void OnClickPlayCard()
        {
            if (displayOnly || card == null || resolver == null) return;
            if (PlayInterceptor != null && PlayInterceptor(this)) return;

            // Check if game is over
            if (combatManager != null && combatManager.IsGameOver)
            {
                Debug.Log("[CardUI] Cannot play card - game is over");
                return;
            }
            // Cards are only played in the player's phase: not once End Turn is clicked, while
            // the enemy acts and the next round is dealt.
            if (combatManager != null && combatManager.turnManager.currentState != TurnState.PlayerPhase) return;

            // A card that can't be played says why, instead of doing nothing.
            var casterStatus = player != null ? player.GetComponent<Aeternal.Status.StatusManager>() : null;
            string refusal = casterStatus != null && !casterStatus.CanAct() ? "STUNNED"
                : playerResources != null && !resolver.CanPlay(card, playerResources) ? "NOT ENOUGH AP" : null;
            if (refusal != null)
            {
                Aeternal.FX.CombatFXManager.Instance?.Refuse(refusal);
                StartCoroutine(RefuseShake());
                return;
            }

            var ctx = new CardContext
            {
                caster = player,
                explicitTarget = enemy,
                enemy = enemy
            };


            Debug.Log($"[CardUI] Playing {card.id} on enemy: {(enemy ? enemy.name : "NULL")}");

            bool success = await resolver.ResolvePlayAsync(card, ctx, playerResources, deckManager);
            if (success)
            {
                Aeternal.Core.RunStatsTracker.NoteCardPlayed(card);
                // Spawn a ghost of the card flying at the enemy so the play is visible,
                // then remove from hand.
                Aeternal.FX.CombatFXManager.Instance?.NotifyCardPlayed(
                    card.artwork, transform.position);
                Destroy(gameObject);
            }
        }
    }
}
