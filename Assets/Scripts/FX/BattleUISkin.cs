using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Aeternal.UI;

namespace Aeternal.FX
{
    /// <summary>
    /// Restyles the combat scene's UGUI (bottom panels, hand tray, End Turn / Guard / discard
    /// buttons, combat log): one riveted metal console across the bottom with the resources and
    /// the hand set into recessed wells, plate buttons, and a caption on the discard counter; nothing moves and
    /// no game state changes. Called by BattlefieldStyler once the scene's UI exists.
    /// </summary>
    public static class BattleUISkin
    {
        /// <summary>Applies the style's battle UI colours to the current combat scene.</summary>
        public static void Apply(BattlefieldStyle style)
        {
            // The bottom of the screen is one riveted console; what sits in it is set into wells.
            var console = Sliced("Bottom Panel", ProceduralSprites.Plate(), style.consoleColor);
            if (console != null) Trim(console.rectTransform, style.consoleTrimColor);
            var status = Sliced("Player Status Panel", ProceduralSprites.Inset(), style.consoleWellColor);
            Panel("Card Panel", Color.clear, Color.clear);
            Sliced("Card Hand", ProceduralSprites.Inset(), style.consoleWellColor);
            if (status != null)
            {
                foreach (var pips in status.GetComponentsInChildren<ResourcePips>())
                    GaugeSlot((RectTransform)pips.transform, style.consoleWellColor * 0.6f);
            }
            Panel("Discard Pile Card Panel", style.panelColor, style.panelEdgeColor);

            foreach (var endTurn in Object.FindObjectsByType<EndTurnButton>(FindObjectsSortMode.None))
                Button(endTurn.gameObject, style.primaryButtonColor, style, bold: true);
            foreach (var guard in Object.FindObjectsByType<GuardButton>(FindObjectsSortMode.None))
                Button(guard.gameObject, style.buttonColor, style, bold: false);
            foreach (var shift in Object.FindObjectsByType<ShiftHUD>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (shift.shiftButton != null) Button(shift.shiftButton.gameObject, style.shiftButtonColor, style, bold: true);
            foreach (var discard in Object.FindObjectsByType<DiscardPileButton>(FindObjectsSortMode.None))
            {
                Button(discard.gameObject, style.buttonColor, style, bold: true);
                Caption(discard.transform as RectTransform, "Discard", style.buttonTextColor);
            }

            var log = ActionLog.Instance;
            if (log != null)
            {
                log.entryFontSize = style.logFontSize;
                log.entryColor = style.logColor;
                // Lines logged before this ran (the first "Round Start") get the same look.
                if (log.logParent != null)
                {
                    foreach (var line in log.logParent.GetComponentsInChildren<TMP_Text>())
                    {
                        line.enableAutoSizing = false;
                        line.fontSize = style.logFontSize;
                        line.color = style.logColor;
                    }
                }
            }
        }

        /// <summary>Gives a panel a sliced sprite with chunky pixels (2 canvas units each) in place of its flat fill.</summary>
        static Image Sliced(string objectName, Sprite sprite, Color tint)
        {
            var go = GameObject.Find(objectName);
            var image = go != null ? go.GetComponent<Image>() : null;
            if (image == null) return null;
            var outline = go.GetComponent<Outline>();
            if (outline != null) outline.enabled = false;
            image.sprite = sprite;
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = 0.5f;
            tint.a = 1f;
            image.color = tint;
            return image;
        }

        /// <summary>A riveted rail along a panel's top edge.</summary>
        static void Trim(RectTransform panel, Color tint)
        {
            var go = new GameObject("Trim", typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)go.transform;
            rect.SetParent(panel, false);
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(0f, 20f);
            var image = go.GetComponent<Image>();
            image.sprite = ProceduralSprites.Rail();
            image.type = Image.Type.Tiled;
            image.pixelsPerUnitMultiplier = 0.5f;
            image.color = tint;
            image.raycastTarget = false;
        }

        const float GaugeSlotWidth = 460f;

        /// <summary>A dark slot behind a resource row, so the icons sit in a gauge rather than on bare panel.</summary>
        static void GaugeSlot(RectTransform row, Color tint)
        {
            var go = new GameObject(row.name + " Slot", typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)go.transform;
            rect.SetParent(row.parent, false);
            rect.SetSiblingIndex(row.GetSiblingIndex());   // behind the row
            // The row's content overflows its rect to the right: start at its left edge, fixed width.
            rect.anchorMin = row.anchorMin;
            rect.anchorMax = row.anchorMax;
            rect.pivot = new Vector2(0f, 0.5f);
            rect.anchoredPosition = new Vector2(row.anchoredPosition.x - row.sizeDelta.x * row.pivot.x - 18f, row.anchoredPosition.y);
            rect.sizeDelta = new Vector2(GaugeSlotWidth, 62f);
            var image = go.GetComponent<Image>();
            image.sprite = ProceduralSprites.Inset();
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = 0.5f;
            tint.a = 1f;
            image.color = tint;
            image.raycastTarget = false;
        }

        static void Panel(string objectName, Color fill, Color edge, bool framed = false)
        {
            var go = GameObject.Find(objectName);
            var image = go != null ? go.GetComponent<Image>() : null;
            if (image == null) return;
            image.color = fill;
            if (edge.a <= 0f) return;
            if (framed)
            {
                UISkin.Frame(go);
                return;
            }
            var outline = go.GetComponent<Outline>();
            if (outline == null) outline = go.AddComponent<Outline>();
            outline.effectColor = edge;
            outline.effectDistance = new Vector2(2f, -2f);
        }

        /// <summary>Same tints as MainMenuController's buttons: rest slightly dark, light up on hover.</summary>
        static void Button(GameObject go, Color fill, BattlefieldStyle style, bool bold)
        {
            var image = go.GetComponent<Image>();
            if (image != null)
            {
                // The plate art is mid grey: brighten the tint so the button keeps its colour.
                image.sprite = ProceduralSprites.Plate();
                image.type = Image.Type.Sliced;
                image.pixelsPerUnitMultiplier = 0.5f;
                image.color = new Color(Mathf.Min(1f, fill.r * 1.7f + 0.08f), Mathf.Min(1f, fill.g * 1.7f + 0.08f), Mathf.Min(1f, fill.b * 1.7f + 0.08f), 1f);
            }

            var button = go.GetComponent<Button>();
            if (button != null)
            {
                var colors = button.colors;
                colors.normalColor = new Color(0.82f, 0.82f, 0.82f, 1f);
                colors.highlightedColor = Color.white;
                colors.selectedColor = colors.normalColor;
                colors.pressedColor = new Color(0.65f, 0.62f, 0.58f, 1f);
                colors.disabledColor = new Color(0.45f, 0.45f, 0.45f, 0.6f);
                button.colors = colors;
            }
            if (go.GetComponent<HoverScale>() == null) go.AddComponent<HoverScale>();

            foreach (var text in go.GetComponentsInChildren<TMP_Text>(true))
            {
                text.color = style.buttonTextColor;
                if (bold) text.fontStyle |= FontStyles.Bold;
            }
        }

        /// <summary>A small label above a counter button, so a bare number says what it counts.</summary>
        static void Caption(RectTransform target, string label, Color color)
        {
            if (target == null || target.parent == null) return;
            var go = new GameObject(label + " Caption", typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            rect.SetParent(target.parent, false);
            rect.anchorMin = target.anchorMin;
            rect.anchorMax = target.anchorMax;
            rect.pivot = new Vector2(0.5f, 0f);
            rect.sizeDelta = new Vector2(Mathf.Max(90f, target.rect.width), 24f);
            var top = target.anchoredPosition.y + target.rect.height * (1f - target.pivot.y);
            var centre = target.anchoredPosition.x + target.rect.width * (0.5f - target.pivot.x);
            rect.anchoredPosition = new Vector2(centre, top + 4f);

            var text = go.AddComponent<TextMeshProUGUI>();
            text.text = label;
            text.fontSize = 18f;
            text.alignment = TextAlignmentOptions.Center;
            text.color = color;
            text.raycastTarget = false;
        }
    }
}
