using UnityEngine;
using UnityEngine.UI;

namespace Aeternal.FX
{
    /// <summary>
    /// The look shared by every screen's panels and buttons: a bevelled metal frame over the
    /// element's own fill, and a dimmed backdrop painting for full-screen pages. Looks only.
    /// </summary>
    public static class UISkin
    {
        const string FrameName = "Frame";
        // Frame pixels per canvas unit: 1 keeps the frame 8 units wide on the 1920x1080 canvases.
        const float FrameScale = 1f;

        /// <summary>
        /// Puts the metal frame around a panel or button (once), in place of its Outline. bright:
        /// full gold, for a primary button; otherwise slightly dulled.
        /// </summary>
        public static void Frame(GameObject go, bool bright = false)
        {
            var outline = go.GetComponent<Outline>();
            if (outline != null) outline.enabled = false;
            if (go.transform.Find(FrameName) != null) return;

            var frame = new GameObject(FrameName, typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            var rect = (RectTransform)frame.transform;
            rect.SetParent(go.transform, false);
            rect.SetAsFirstSibling(); // under the element's text and icons
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            frame.GetComponent<LayoutElement>().ignoreLayout = true;

            var image = frame.GetComponent<Image>();
            image.sprite = ProceduralSprites.Frame();
            image.type = Image.Type.Sliced;
            image.fillCenter = false; // the element keeps its own fill
            image.pixelsPerUnitMultiplier = FrameScale;
            image.color = bright ? Color.white : new Color(0.86f, 0.84f, 0.8f, 1f);
            image.raycastTarget = false;
        }

        /// <summary>
        /// Fills a full-screen page with the style's backdrop painting, tinted dark, under a
        /// vignette, so the page is not a flat colour. Added behind everything already there.
        /// </summary>
        public static void Backdrop(RectTransform page, Color tint)
        {
            var style = BattlefieldStyle.Load();
            if (style.backgroundSprite == null) return;
            var vignette = Layer("Backdrop Vignette", page);
            vignette.sprite = ProceduralSprites.Vignette();
            vignette.color = new Color(0f, 0f, 0f, 0.9f);
            var art = Layer("Backdrop", page);
            art.sprite = style.backgroundSprite;
            art.color = tint;
        }

        static Image Layer(string name, RectTransform page)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            var rect = (RectTransform)go.transform;
            rect.SetParent(page, false);
            rect.SetAsFirstSibling();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            go.GetComponent<LayoutElement>().ignoreLayout = true;
            var image = go.GetComponent<Image>();
            image.raycastTarget = false;
            return image;
        }
    }
}
