using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;
using Aeternal.Combat;
using Aeternal.Core;

/// <summary>
/// Puts the tutorial into the prologue: when the first fight of a game begun at the prologue
/// loads, builds the tutorial's slides over that fight and hands them to a TutorialManager.
/// Each slide is a text box plus grey sheets over the parts of the screen it is not about
/// (positions on a 1920x1080 canvas, as the tutorial scene had them). Slides with an action
/// have no sheets: the manager spotlights the action's target itself.
/// Needs no scene wiring.
/// </summary>
public static class TutorialBuilder
{
    static readonly Color SheetColor = new Color(1f, 1f, 1f, 0.62f);
    static readonly Color TextBoxColor = new Color(0f, 0f, 0f, 0.88f);
    const int CanvasOrder = 90; // under the manager's control bar (100)

    /// <summary>One step. textBox and sheets: x, y = anchored position; width, height = size (sheets: size delta of a stretched rect).</summary>
    readonly struct Slide
    {
        public readonly string name;
        public readonly TutorialManager.Gate gate;
        public readonly Rect textBox;
        public readonly Rect[] sheets;
        public readonly string text;

        public Slide(string name, TutorialManager.Gate gate, Rect textBox, Rect[] sheets, string text)
        {
            this.name = name;
            this.gate = gate;
            this.textBox = textBox;
            this.sheets = sheets;
            this.text = text;
        }
    }

    static readonly Slide[] Slides =
    {
        new Slide("1-Welcome", TutorialManager.Gate.None, new Rect(0f, 0f, 1200f, 600f),
            new[] { new Rect(0f, 0f, 0f, 0f) },
            "Welcome to Aeternal!\n\nAeternal is a roguelike deck-builder: fight your way across the map with a deck of cards, and grow it after every victory.\n\nThis first fight is a guided one. Use <b>Next</b> (or Space) to continue, <b>Back</b> to review, or <b>Skip Tutorial</b> at any time."),
        new Slide("2-Gameplay area", TutorialManager.Gate.None, new Rect(0f, -318.3f, 1200f, 400f),
            new[] { new Rect(0f, -325f, 0f, -650f) },
            "This is the battlefield. The enemy stands in the center; you stand on one of the four squares around it.\n\n<b>Each round the enemy marks the square(s) it will attack - they glow red. If you are standing there when your turn ends, you get hit.</b>\n\nMovement cards let you step out of the way. Dodging is the heart of every fight."),
        new Slide("3-Player Stats", TutorialManager.Gate.None, new Rect(-346.4f, 100f, 1200f, 440f),
            new[] { new Rect(0f, 205f, 0f, -410f), new Rect(250f, -333.1f, -500f, -666.3f) },
            "Bottom left are your resources, one icon per point:\n- <b>Action Points (AP)</b> - copper gears: spent to play cards, refilled every round\n- <b>Divine Focus (DF)</b> - blue crystals: spent to Shift, does NOT refill on its own\n\nLit icons are what you have left; dim ones are spent.\nYour Health, Shield and status effects are shown under your character."),
        new Slide("4-Enemy Stats", TutorialManager.Gate.None, new Rect(0f, -318.3f, 1200f, 400f),
            new[] { new Rect(0f, -325f, 0f, -650f) },
            "Everything about a fighter is shown on the fighter:\n- The bar under each character is its <b>Health</b>; the blue part is <b>Shield</b>, which absorbs damage first\n- Colored labels next to the name are <b>status effects</b>, with rounds left in brackets\n\nThe enemy's <b>Intent</b> is drawn on the battlefield: red arrows run from the enemy to every square it will strike, and the badge on that square shows the damage. Check it every round before you play your cards."),
        new Slide("5-Card Area", TutorialManager.Gate.PlayCard, new Rect(19.3f, 152.8f, 1656.5f, 557.5f),
            new Rect[0],
            "These are the cards in your hand. The number in the top left is the AP cost; the text says what the card does.\n\nAttack cards deal damage. Movement cards (like Rotate, Backstab or Sword Swing) change your square.\n\n<b>Play a card now to continue.</b>"),
        new Slide("6-Discard Pile", TutorialManager.Gate.OpenAndCloseDiscardPile, new Rect(17f, -341.9f, 1236.2f, 383.6f),
            new Rect[0],
            "Played cards go to the discard pile. The number shows how many cards are in it.\nWhen your draw pile runs out, the whole discard pile is shuffled back into it. Cards like Recycle bring some back sooner.\n\n<b>Click the discard pile to look inside, then click it again to close it.</b>"),
        new Slide("7-Remaining Deck", TutorialManager.Gate.EndTurn, new Rect(-57.2f, -341.9f, 1236.2f, 383.6f),
            new Rect[0],
            "Bottom right is your draw pile: the cards you have not drawn yet.\n\nWhen you are done playing cards, press <b>End Turn</b>. The enemy attacks the marked square(s), status effects tick, then a new round starts with full AP and new cards.\n\n<b>Press End Turn now and watch the enemy act.</b>"),
        new Slide("8-Status Effects", TutorialManager.Gate.None, new Rect(0f, 0f, 1500f, 800f),
            new[] { new Rect(0f, 0f, 0f, 0f) },
            "Status effects can be put on you or on the enemy. For example:\n- <b>Bleed</b>: deals damage at the end of each round\n- <b>Stun / Blackout</b>: the target skips its next action\n- <b>Dodge</b>: cancels the next attack against you\n\nThey show as badges under the fighter they are on."),
        new Slide("9-Shifting", TutorialManager.Gate.None, new Rect(-346.4f, 100f, 1200f, 440f),
            new[] { new Rect(0f, 205f, 0f, -410f), new Rect(250f, -333.1f, -500f, -666.3f) },
            "Divine Focus powers <b>Shifting</b>.\nDuring your turn, press <b>Z</b> (or the Shift button) to swap your active deck for another, such as a god's deck.\n\nEach Shift costs 1 DF and can trigger special effects when you enter or leave a deck. DF does not refill on its own, so save it for the right moment."),
        new Slide("10-End", TutorialManager.Gate.None, new Rect(0f, 0f, 1500f, 550f),
            new[] { new Rect(0f, 0f, 0f, 0f) },
            "That's everything!\n\nRead the enemy's intent, step out of danger, and strike back.\n\nClick <b>Finish</b> and win this fight. Your story begins here."),
    };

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
        var run = RunManager.Instance;
        if (run == null || !run.HasActiveRun || !run.TutorialPending) return;
        if (Object.FindFirstObjectByType<CombatManager>() == null) return;
        run.TutorialPending = false;
        // Only the run's very first fight is guided.
        if (run.ClearedCount > 0 || Object.FindFirstObjectByType<TutorialManager>() != null) return;
        Build();
    }

    /// <summary>Builds the slides and the manager over the fight in the current scene.</summary>
    public static TutorialManager Build()
    {
        // Inactive until the steps are set: the manager reads them in Awake. The manager sits
        // beside the slides' canvas, not on it: its control bar is a canvas of its own.
        var root = new GameObject("Tutorial");
        root.SetActive(false);
        var slides = new GameObject("Slides", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        slides.transform.SetParent(root.transform, false);
        var canvas = slides.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = CanvasOrder;
        var scaler = slides.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0f;

        var steps = new TutorialManager.Step[Slides.Length];
        for (int i = 0; i < Slides.Length; i++)
        {
            var slide = Slides[i];
            var panel = Stretched(slide.name, slides.transform, Vector2.zero, Vector2.zero);
            foreach (var sheet in slide.sheets)
            {
                var rect = Stretched("Sheet", panel, sheet.position, sheet.size);
                rect.gameObject.AddComponent<Image>().color = SheetColor;
            }

            var box = new GameObject("TextPanel", typeof(RectTransform), typeof(Image));
            box.transform.SetParent(panel, false);
            var boxRect = (RectTransform)box.transform;
            boxRect.anchorMin = boxRect.anchorMax = new Vector2(0.5f, 0.5f);
            boxRect.anchoredPosition = slide.textBox.position;
            boxRect.sizeDelta = slide.textBox.size;
            box.GetComponent<Image>().color = TextBoxColor;

            var textRect = Stretched("Text", box.transform, Vector2.zero, new Vector2(-40f, -40f));
            var text = textRect.gameObject.AddComponent<TextMeshProUGUI>();
            text.text = slide.text;
            text.enableAutoSizing = true;
            text.fontSizeMin = 18f;
            text.fontSizeMax = 72f;
            text.alignment = TextAlignmentOptions.TopLeft;
            text.color = Color.white;
            text.raycastTarget = false;

            panel.gameObject.SetActive(false);
            steps[i] = new TutorialManager.Step { panel = panel.gameObject, gate = slide.gate, restrictToTarget = slide.gate != TutorialManager.Gate.None };
        }

        var manager = root.AddComponent<TutorialManager>();
        manager.steps = steps;
        root.SetActive(true);
        return manager;
    }

    static RectTransform Stretched(string name, Transform parent, Vector2 position, Vector2 sizeDelta)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var rect = (RectTransform)go.transform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.anchoredPosition = position;
        rect.sizeDelta = sizeDelta;
        return rect;
    }
}
