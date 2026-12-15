using System;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Aeternal.Core;

namespace Aeternal.UI
{
    /// <summary>
    /// Chronus's bonus page (GDD §5, "the roguelike portion"): opens by itself when a run ends,
    /// by defeat or by clearing the last region, before the loop starts the next run. The run's Aether
    /// has been banked by then; here it buys bonuses that last through every loop. Unspent
    /// Aether stays banked. Built at runtime over whatever scene the run ended in; Continue
    /// shuts it and calls onClose.
    /// </summary>
    public class ChronusPanel : MonoBehaviour
    {
        static readonly Color Gold = new Color(1f, 0.82f, 0.36f, 1f);
        static readonly Color AetherColor = new Color(0.62f, 0.89f, 1f, 1f);

        ChronusProgress progress;
        Action onClose;
        RectTransform list;
        TMP_Text aetherText;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Hook()
        {
            // A finished run is summed up first (RunSummaryPanel), then Chronus's page opens.
            RunManager.RunEndInterlude = (banked, proceed) =>
            {
                Action chronus = () => Show(ChronusProgress.Current, banked, proceed);
                if (RunManager.LastRun != null) RunSummaryPanel.Show(RunManager.LastRun, chronus);
                else chronus();
            };
        }

        /// <summary>Opens the page; banked is the Aether the run that just ended added.</summary>
        public static ChronusPanel Show(ChronusProgress progress, int banked, Action onClose)
        {
            var go = new GameObject("Chronus Page", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 400; // above the story overlay and every run panel, below the hover preview and pause menu
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            var panel = go.AddComponent<ChronusPanel>();
            panel.progress = progress;
            panel.onClose = onClose;
            Aeternal.Audio.GameAudio.SetMusic(Aeternal.Audio.MusicTrack.Chronus);
            panel.Build(banked);
            return panel;
        }

        /// <summary>Label of the button that leaves for the main menu without starting the next loop.</summary>
        public const string MainMenuLabel = "Main Menu";

        void ToMainMenu()
        {
            onClose = null; // the next loop is not started
            Destroy(gameObject);
            UnityEngine.SceneManagement.SceneManager.LoadScene(RunManager.Instance.mainMenuSceneName);
        }

        void Close()
        {
            if (this == null) return;
            var closing = onClose;
            onClose = null;
            Destroy(gameObject);
            closing?.Invoke();
        }

        void Build(int banked)
        {
            var dim = MakeRect("Dim", transform);
            Fill(dim);
            dim.gameObject.AddComponent<Image>().color = new Color(0.02f, 0.02f, 0.04f, 1f); // opaque: the scene the run ended in is over
            Aeternal.FX.UISkin.Backdrop(dim, new Color(0.2f, 0.17f, 0.34f, 1f));

            var title = MakeText(dim, "CHRONUS'S LOOP", 54f, Gold);
            title.fontStyle = FontStyles.Bold;
            Place(title.rectTransform, new Vector2(0f, 440f), new Vector2(1400f, 70f));
            var line = MakeText(dim, "The loop turns again. Spend Aether on bonuses that stay with you through every loop.",
                26f, new Color(1f, 1f, 1f, 0.7f));
            line.fontStyle = FontStyles.Italic;
            Place(line.rectTransform, new Vector2(0f, 385f), new Vector2(1500f, 40f));

            aetherText = MakeText(dim, "", 36f, AetherColor);
            aetherText.fontStyle = FontStyles.Bold;
            aetherText.alignment = TextAlignmentOptions.Right;
            var aetherRect = aetherText.rectTransform;
            aetherRect.anchorMin = aetherRect.anchorMax = aetherRect.pivot = new Vector2(1f, 1f);
            aetherRect.anchoredPosition = new Vector2(-50f, -40f);
            aetherRect.sizeDelta = new Vector2(400f, 50f);

            if (banked > 0)
            {
                var earned = MakeText(dim, $"+{banked} from this loop", 24f, new Color(AetherColor.r, AetherColor.g, AetherColor.b, 0.75f));
                earned.alignment = TextAlignmentOptions.Right;
                var earnedRect = earned.rectTransform;
                earnedRect.anchorMin = earnedRect.anchorMax = earnedRect.pivot = new Vector2(1f, 1f);
                earnedRect.anchoredPosition = new Vector2(-50f, -90f);
                earnedRect.sizeDelta = new Vector2(400f, 34f);
            }

            list = MakeRect("Bonuses", dim);
            Place(list, new Vector2(0f, 30f), new Vector2(1400f, 600f));
            var layout = list.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 14f;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = layout.childControlHeight = false;
            layout.childForceExpandWidth = layout.childForceExpandHeight = false;

            var note = MakeText(dim, "Aether you don't spend is kept for the next loop.", 22f, new Color(1f, 1f, 1f, 0.6f));
            Place(note.rectTransform, new Vector2(0f, -330f), new Vector2(1500f, 40f));

            var close = MakeButton(dim, "Begin the Next Loop", 380f, Close);
            var closeRect = (RectTransform)close.transform;
            closeRect.anchorMin = closeRect.anchorMax = closeRect.pivot = new Vector2(0.5f, 0f);
            closeRect.anchoredPosition = new Vector2(0f, 50f);

            // Stopping here is allowed: the run is over and banked, so nothing is lost by leaving.
            var leave = MakeButton(dim, MainMenuLabel, 240f, ToMainMenu);
            var leaveRect = (RectTransform)leave.transform;
            leaveRect.anchorMin = leaveRect.anchorMax = leaveRect.pivot = new Vector2(1f, 0f);
            leaveRect.anchoredPosition = new Vector2(-60f, 50f);

            Refresh();
        }

        void Refresh()
        {
            aetherText.text = $"Aether: {progress.Aether}";
            foreach (Transform child in list)
            {
                child.gameObject.SetActive(false); // out of the layout now; destroyed at frame end
                Destroy(child.gameObject);
            }

            if (progress.Bonuses.Count == 0)
            {
                var empty = MakeText(list, "Chronus has nothing to offer yet.", 30f, Color.white);
                empty.rectTransform.sizeDelta = new Vector2(1300f, 60f);
            }
            foreach (var bonus in progress.Bonuses) Row(bonus);
        }

        void Row(ChronusBonus bonus)
        {
            var row = new GameObject(bonus.id, typeof(RectTransform), typeof(Image), typeof(Outline));
            Aeternal.FX.UISkin.Frame(row);
            var rect = (RectTransform)row.transform;
            rect.SetParent(list, false);
            rect.sizeDelta = new Vector2(1300f, 132f);
            row.GetComponent<Image>().color = new Color(0.08f, 0.07f, 0.09f, 0.97f);
            var edge = row.GetComponent<Outline>();
            edge.effectColor = new Color(Gold.r, Gold.g, Gold.b, 0.6f);
            edge.effectDistance = new Vector2(2f, -2f);

            int level = progress.Level(bonus);
            int cost = progress.NextCost(bonus);
            int total = level * bonus.amountPerLevel;

            var heading = MakeText(rect, $"<b>{bonus.title}</b>   <size=70%><color=#FFFFFF>Level <color=#9FE3FF>{level}</color>/{bonus.MaxLevel}</color></size>", 34f, Gold);
            heading.alignment = TextAlignmentOptions.TopLeft;
            Anchor(heading.rectTransform, new Vector2(28f, -14f), new Vector2(900f, 46f));

            var description = MakeText(rect, bonus.description, 24f, new Color(1f, 1f, 1f, 0.85f));
            description.alignment = TextAlignmentOptions.TopLeft;
            Anchor(description.rectTransform, new Vector2(28f, -60f), new Vector2(900f, 32f));

            string next = cost >= 0 ? $" <color=#9FE3FF>(next +{total + bonus.amountPerLevel})</color>" : "";
            var now = MakeText(rect, $"Now: +{total}{next}", 24f, new Color(1f, 1f, 1f, 0.7f));
            now.alignment = TextAlignmentOptions.TopLeft;
            Anchor(now.rectTransform, new Vector2(28f, -92f), new Vector2(900f, 32f));

            string label = cost < 0 ? "Max level" : $"Upgrade  ·  {cost} Aether";
            var button = MakeButton(rect, label, 320f, () =>
            {
                if (progress.TryUpgrade(bonus)) Refresh();
            });
            button.interactable = cost >= 0 && progress.Aether >= cost;
            var buttonRect = (RectTransform)button.transform;
            buttonRect.anchorMin = buttonRect.anchorMax = buttonRect.pivot = new Vector2(1f, 0.5f);
            buttonRect.anchoredPosition = new Vector2(-24f, 0f);
            buttonRect.sizeDelta = new Vector2(320f, 84f);
        }

        // ------------------------------------------------------------------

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

        /// <summary>Places a rect from its parent's top-left corner.</summary>
        static void Anchor(RectTransform rect, Vector2 position, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }

        static Button MakeButton(Transform parent, string label, float width, Action onClick)
        {
            var go = new GameObject("Button", typeof(RectTransform), typeof(Image), typeof(Button), typeof(Outline));
            go.transform.SetParent(parent, false);
            ((RectTransform)go.transform).sizeDelta = new Vector2(width, 76f);
            go.GetComponent<Image>().color = new Color(0.12f, 0.1f, 0.12f, 0.95f);
            var edge = go.GetComponent<Outline>();
            edge.effectColor = new Color(Gold.r, Gold.g, Gold.b, 0.6f);
            edge.effectDistance = new Vector2(2f, -2f);
            Aeternal.FX.UISkin.Frame(go);
            var button = go.GetComponent<Button>();
            var colors = button.colors;
            colors.disabledColor = new Color(0.5f, 0.5f, 0.5f, 0.5f);
            button.colors = colors;
            button.onClick.AddListener(() => onClick());
            go.AddComponent<HoverScale>();
            var text = MakeText(go.transform, label, 28f, Color.white);
            Fill(text.rectTransform);
            return button;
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
