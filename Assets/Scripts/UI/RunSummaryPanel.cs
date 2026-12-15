using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Aeternal.Core;

namespace Aeternal.UI
{
    /// <summary>
    /// The page a run ends on, before Chronus's bonuses: a win and a loss each get their own
    /// heading, then what the run did (RunStats). One button goes on to Chronus's page.
    /// <example><code>RunSummaryPanel.Show(RunManager.LastRun, () => { /* open Chronus's page */ });</code></example>
    /// </summary>
    public class RunSummaryPanel : MonoBehaviour
    {
        static readonly Color Gold = new Color(1f, 0.82f, 0.3f, 1f);
        static readonly Color DefeatColor = new Color(0.85f, 0.42f, 0.38f, 1f);
        static readonly Color Muted = new Color(1f, 1f, 1f, 0.7f);

        public const string VictoryTitle = "DEATH DEFEATED";
        public const string DefeatTitle = "THE LOOP TURNS";
        public const string ContinueLabel = "Continue to Chronus";

        Action onClose;

        /// <summary>The page's heading, as shown.</summary>
        public string Title { get; private set; }
        /// <summary>The rows of the page, label and value, as shown.</summary>
        public List<KeyValuePair<string, string>> Rows { get; } = new List<KeyValuePair<string, string>>();

        /// <summary>Opens the page for a finished run; onClose runs when the player goes on.</summary>
        public static RunSummaryPanel Show(RunStats stats, Action onClose)
        {
            var go = new GameObject("Run Summary", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 400; // where Chronus's page will be: over the story overlay and every run panel
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            var panel = go.AddComponent<RunSummaryPanel>();
            panel.onClose = onClose;
            panel.Build(stats);
            Aeternal.Audio.GameAudio.SetMusic(Aeternal.Audio.MusicTrack.Chronus);
            return panel;
        }

        /// <summary>Goes on to what follows (the Continue button).</summary>
        public void Close()
        {
            var closing = onClose;
            onClose = null;
            Destroy(gameObject);
            closing?.Invoke();
        }

        void Build(RunStats stats)
        {
            var dim = MakeRect("Dim", transform);
            Fill(dim);
            dim.gameObject.AddComponent<Image>().color = new Color(0.02f, 0.02f, 0.04f, 1f); // the scene the run ended in is over
            Aeternal.FX.UISkin.Backdrop(dim, stats.victory ? new Color(0.36f, 0.28f, 0.1f, 1f) : new Color(0.3f, 0.1f, 0.12f, 1f));

            Title = stats.victory ? VictoryTitle : DefeatTitle;
            var title = MakeText(dim, Title, 76f, stats.victory ? Gold : DefeatColor);
            title.fontStyle = FontStyles.Bold;
            Place(title.rectTransform, new Vector2(0f, 400f), new Vector2(1500f, 96f));

            string line = stats.victory
                ? "The ruler has reclaimed the power of the gods."
                : string.IsNullOrEmpty(stats.regionName) ? "The ruler has fallen." : $"Fallen in {stats.regionName}";
            var sub = MakeText(dim, line, 32f, Muted);
            sub.fontStyle = FontStyles.Italic;
            Place(sub.rectTransform, new Vector2(0f, 322f), new Vector2(1500f, 44f));
            if (stats.firstClear)
            {
                var first = MakeText(dim, "FIRST VICTORY", 30f, Gold);
                first.fontStyle = FontStyles.Bold;
                Place(first.rectTransform, new Vector2(0f, 274f), new Vector2(900f, 40f));
            }

            if (!stats.victory && !string.IsNullOrEmpty(stats.defeatedBy)) Rows.Add(Row("Defeated By", stats.defeatedBy));
            if (stats.regionsTotal > 0) Rows.Add(Row("Regions Cleared", $"{stats.regionsCleared} / {stats.regionsTotal}"));
            Rows.Add(Row("Enemies Defeated", stats.enemiesDefeated.ToString()));
            Rows.Add(Row("Bosses Defeated", stats.bossesDefeated.ToString()));
            Rows.Add(Row("Cards Played", stats.cardsPlayed.ToString()));
            Rows.Add(Row("Divine Shifts", stats.shifts.ToString()));
            Rows.Add(Row("Damage Dealt", stats.damageDealt.ToString()));
            Rows.Add(Row("Damage Avoided", stats.damageAvoided.ToString()));
            Rows.Add(Row("Aether Earned", stats.aetherBanked.ToString()));
            Rows.Add(Row("Run Duration", stats.Duration));
            if (!string.IsNullOrEmpty(stats.finalDecks)) Rows.Add(Row("Final Decks", $"{stats.finalDecks}  ({stats.deckSize} cards)"));

            var box = MakeRect("Rows", dim);
            const float RowHeight = 46f, Width = 860f;
            Place(box, new Vector2(0f, 10f), new Vector2(Width + 80f, Rows.Count * RowHeight + 40f));
            var back = box.gameObject.AddComponent<Image>();
            back.color = new Color(0.05f, 0.05f, 0.08f, 0.9f);
            Aeternal.FX.UISkin.Frame(box.gameObject);
            for (int i = 0; i < Rows.Count; i++)
            {
                float y = (Rows.Count - 1) * RowHeight * 0.5f - i * RowHeight;
                var label = MakeText(box, Rows[i].Key, 30f, Muted);
                label.alignment = TextAlignmentOptions.Left;
                Place(label.rectTransform, new Vector2(0f, y), new Vector2(Width, RowHeight));
                var value = MakeText(box, Rows[i].Value, 30f, Color.white);
                value.alignment = TextAlignmentOptions.Right;
                value.fontStyle = FontStyles.Bold;
                Place(value.rectTransform, new Vector2(0f, y), new Vector2(Width, RowHeight));
            }

            var kept = MakeText(dim, stats.victory ? "The loop is not finished with you. Chronus is waiting." : "Your Aether has been kept.", 28f, Muted);
            Place(kept.rectTransform, new Vector2(0f, -330f), new Vector2(1500f, 40f));

            var button = MakeButton(dim, ContinueLabel, 460f, Close);
            Place((RectTransform)button.transform, new Vector2(0f, -420f), new Vector2(460f, 84f));
        }

        static KeyValuePair<string, string> Row(string label, string value) => new KeyValuePair<string, string>(label, value);

        static RectTransform MakeRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        static void Fill(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        static void Place(RectTransform rect, Vector2 position, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }

        static Button MakeButton(Transform parent, string label, float width, Action onClick)
        {
            var go = new GameObject("Button", typeof(RectTransform), typeof(Image), typeof(Button), typeof(Outline));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = new Color(0.12f, 0.1f, 0.12f, 0.95f);
            var edge = go.GetComponent<Outline>();
            edge.effectColor = new Color(Gold.r, Gold.g, Gold.b, 0.6f);
            edge.effectDistance = new Vector2(2f, -2f);
            Aeternal.FX.UISkin.Frame(go, true);
            go.GetComponent<Button>().onClick.AddListener(() => onClick());
            go.AddComponent<HoverScale>();
            var text = MakeText(go.transform, label, 30f, Color.white);
            Fill(text.rectTransform);
            return go.GetComponent<Button>();
        }

        static TMP_Text MakeText(Transform parent, string content, float size, Color color)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var text = go.GetComponent<TextMeshProUGUI>();
            text.text = content;
            text.fontSize = size;
            text.color = color;
            text.alignment = TextAlignmentOptions.Center;
            text.raycastTarget = false;
            return text;
        }
    }
}
