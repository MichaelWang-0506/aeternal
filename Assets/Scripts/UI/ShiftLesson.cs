using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Aeternal.Combat;
using Aeternal.FX;

namespace Aeternal.UI
{
    /// <summary>
    /// A one-line lesson for the fight that introduces Divine Shift (EncounterData.shiftLesson):
    /// a prompt beside the field and a pulse on the Shift button on the player's turn, until the
    /// player Shifts once. It then shows the encounter's follow-up line for a few seconds and
    /// goes away. It never blocks a card or the End Turn button: the fight can be won without it.
    /// </summary>
    public class ShiftLesson : MonoBehaviour
    {
        [Header("Look (1920x1080 canvas)")]
        public Vector2 promptPosition = new Vector2(36f, 140f);
        public Vector2 promptSize = new Vector2(560f, 250f);
        public Color promptColor = new Color(0.04f, 0.04f, 0.07f, 0.92f);
        public Color highlightColor = new Color(1f, 0.78f, 0.2f, 1f);
        public float pulseSpeed = 1.4f;
        public float pulseScale = 0.06f;
        [Tooltip("Seconds the follow-up line stays after the Shift.")]
        public float doneSeconds = 6f;
        const int CanvasOrder = 90;

        /// <summary>Whether the player has Shifted in this fight.</summary>
        public bool Learned { get; private set; }
        /// <summary>The text on the prompt right now ("" while hidden).</summary>
        public string PromptText => canvas != null && canvas.activeSelf ? body.text : "";

        string lesson, followUp;
        CombatManager combat;
        ShiftHUD hud;
        CombatManager.DeckSlot startDeck;
        GameObject canvas;
        TMP_Text body;
        float doneAt;

        /// <summary>Starts the lesson in the loaded fight.</summary>
        public static ShiftLesson Attach(string lesson, string followUp)
        {
            var go = new GameObject("Shift Lesson");
            var made = go.AddComponent<ShiftLesson>();
            made.lesson = lesson;
            made.followUp = followUp;
            return made;
        }

        void Start()
        {
            combat = FindFirstObjectByType<CombatManager>();
            hud = FindFirstObjectByType<ShiftHUD>();
            Build();
            canvas.SetActive(false);
        }

        void Update()
        {
            if (combat == null || combat.IsGameOver) { Destroy(gameObject); return; }
            if (Learned)
            {
                if (Time.time >= doneAt) Destroy(gameObject);
                return;
            }
            bool myTurn = combat.turnManager.currentState == TurnState.PlayerPhase && !EncounterStoryDirector.IntroPlaying;
            if (startDeck == null)
            {
                if (!myTurn) return;
                startDeck = combat.ActiveSlot; // the deck the fight was begun with
            }
            if (combat.ActiveSlot != startDeck)
            {
                Learned = true;
                doneAt = Time.time + doneSeconds;
                hud.shiftButton.transform.localScale = Vector3.one;
                body.text = followUp;
                canvas.SetActive(!string.IsNullOrEmpty(followUp));
                return;
            }
            bool can = myTurn && combat.ShiftBlockedReason == null;
            canvas.SetActive(can);
            float pulse = can ? 1f + pulseScale * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * pulseSpeed * Mathf.PI * 2f)) : 1f;
            hud.shiftButton.transform.localScale = Vector3.one * pulse;
        }

        void Build()
        {
            canvas = new GameObject("Lesson Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            canvas.transform.SetParent(transform, false);
            var c = canvas.GetComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = CanvasOrder;
            var scaler = canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            var box = new GameObject("Prompt", typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)box.transform;
            rect.SetParent(canvas.transform, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 0.5f);
            rect.pivot = new Vector2(0f, 0.5f);
            rect.anchoredPosition = promptPosition;
            rect.sizeDelta = promptSize;
            var image = box.GetComponent<Image>();
            image.color = promptColor;
            image.raycastTarget = false;
            UISkin.Frame(box);

            var heading = Label(box.transform, 34f, FontStyles.Bold, highlightColor, new Vector2(24f, -18f), new Vector2(promptSize.x - 48f, 44f));
            heading.text = "DIVINE SHIFT";
            body = Label(box.transform, 28f, FontStyles.Normal, Color.white, new Vector2(24f, -66f), new Vector2(promptSize.x - 48f, promptSize.y - 88f));
            body.enableAutoSizing = true;
            body.fontSizeMin = 20f;
            body.fontSizeMax = 28f;
            body.text = lesson;
        }

        static TMP_Text Label(Transform parent, float size, FontStyles style, Color color, Vector2 topLeft, Vector2 area)
        {
            var go = new GameObject("Text", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var text = go.AddComponent<TextMeshProUGUI>();
            text.fontSize = size;
            text.fontStyle = style;
            text.color = color;
            text.alignment = TextAlignmentOptions.TopLeft;
            text.raycastTarget = false;
            var rect = text.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = topLeft;
            rect.sizeDelta = area;
            return text;
        }
    }
}
