using System.Collections;
using UnityEngine;
using TMPro;
using Aeternal.Combat;
using Aeternal.Player;

namespace Aeternal.FX
{
    /// <summary>
    /// Turns the round arena into Chronus's clock (the game's battlefield identity): a dial ring
    /// with minute and hour marks, Roman numerals between the four squares (which sit at XII, III,
    /// VI and IX), a slowly turning cog ring, a second hand that ticks, and an hour hand that
    /// points at the square the player stands on. All of it lies on the floor, under the squares,
    /// the attack markers and the characters, in muted metal, so nothing a player has to read is
    /// covered. Time visibly misbehaves at two moments: the hands whirl forward on a Divine Shift
    /// and run backwards when the player dies (the loop rewinding). Created by BattlefieldStyler.
    /// <example><code>ClockDial.Create(styler.transform, centreTile, middle, radius, reach, style, combat, accent);</code></example>
    /// </summary>
    public class ClockDial : MonoBehaviour
    {
        // Over the arena floor (-12), under the attack beams (-9) and the squares (-8 and up).
        const int DialOrder = -11;
        const int HandOrder = -10;
        static readonly string[] Numerals = { "XII", "I", "II", "III", "IIII", "V", "VI", "VII", "VIII", "IX", "X", "XI" };

        static Sprite dialSprite, cogSprite, pixelSprite;

        BattlefieldStyle style;
        CombatManager combat;
        PlayerPositioningComponent player;
        Transform cog, secondHand, hourHand;
        float hourAngle, hourVelocity;
        float secondAngle;
        float whirl;            // extra degrees per second on the second hand, decaying
        bool rewinding;

        /// <summary>The angle (degrees, anticlockwise from the right) the hour hand is settling on.</summary>
        public float HourTarget => player != null ? 90f - 90f * player.facingIndex : 90f;

        /// <summary>Builds the dial on the arena. radius: the floor's; reach: centre to a square's centre.</summary>
        public static ClockDial Create(Transform parent, SpriteRenderer centreTile, Vector3 middle, float radius, float reach,
            BattlefieldStyle style, CombatManager combat, Color accent)
        {
            var dial = new GameObject("Clock Dial").AddComponent<ClockDial>();
            dial.transform.SetParent(parent, false);
            dial.transform.position = middle;
            dial.style = style;
            dial.combat = combat;
            dial.player = combat.playerHealth.GetComponent<PlayerPositioningComponent>();
            dial.Build(centreTile.sortingLayerID, radius, reach, accent);
            return dial;
        }

        void Build(int layer, float radius, float reach, Color accent)
        {
            Color metal = Color.Lerp(style.clockColor, accent, style.clockRegionTint);
            metal.a = style.clockColor.a;

            var ring = Layer("Dial", Dial(), layer, DialOrder, metal);
            ring.transform.localScale = Vector3.one * radius * 2f;

            var cogRing = Layer("Cog Ring", Cog(), layer, DialOrder, Fade(metal, 0.7f));
            cogRing.transform.localScale = Vector3.one * reach * style.clockCogSize * 2f;
            cog = cogRing.transform;

            // Numerals for the hours between the squares; the squares themselves are XII, III, VI and IX.
            for (int hour = 0; hour < 12; hour++)
            {
                if (hour % 3 == 0) continue;
                float a = (90f - 30f * hour) * Mathf.Deg2Rad;
                var text = new GameObject("Numeral " + Numerals[hour], typeof(RectTransform)).AddComponent<TextMeshPro>();
                text.transform.SetParent(transform, false);
                text.transform.localPosition = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * radius * style.clockNumeralRadius;
                text.rectTransform.sizeDelta = new Vector2(radius * 0.5f, radius * 0.25f);
                text.text = Numerals[hour];
                text.alignment = TextAlignmentOptions.Center;
                text.fontStyle = FontStyles.Bold;
                text.fontSize = radius * style.clockNumeralSize;
                text.color = metal;
                text.sortingLayerID = layer;
                text.sortingOrder = DialOrder;
            }

            hourHand = Hand("Hour Hand", layer, reach * 0.66f, radius * 0.06f, style.clockHandColor);
            secondHand = Hand("Second Hand", layer, reach * 1.05f, radius * 0.026f, Fade(style.clockHandColor, 0.85f));
            var hub = Layer("Hub", ProceduralSprites.Disc(), layer, HandOrder, style.clockHandColor);
            hub.transform.localScale = Vector3.one * radius * 0.09f;

            hourAngle = HourTarget;
            combat.OnDeckShifted += OnShifted;
            combat.OnCombatEnded += OnEnded;
        }

        void OnDestroy()
        {
            if (combat == null) return;
            combat.OnDeckShifted -= OnShifted;
            combat.OnCombatEnded -= OnEnded;
        }

        /// <summary>A hand: a bar from the hub outwards (the returned transform's rotation aims it).</summary>
        Transform Hand(string name, int layer, float length, float width, Color colour)
        {
            var pivot = new GameObject(name).transform;
            pivot.SetParent(transform, false);
            var bar = Layer("Bar", Pixel(), layer, HandOrder, colour);
            bar.transform.SetParent(pivot, false);
            bar.transform.localPosition = new Vector3(length * 0.5f, 0f, 0f);
            bar.transform.localScale = new Vector3(length, width, 1f);
            return pivot;
        }

        SpriteRenderer Layer(string name, Sprite sprite, int layer, int order, Color colour)
        {
            var sr = new GameObject(name, typeof(SpriteRenderer)).GetComponent<SpriteRenderer>();
            sr.transform.SetParent(transform, false);
            sr.sprite = sprite;
            sr.color = colour;
            sr.sortingLayerID = layer;
            sr.sortingOrder = order;
            return sr;
        }

        void OnShifted(string deck) => whirl = style.clockShiftWhirl;

        void OnEnded(bool playerWon)
        {
            if (!playerWon) StartCoroutine(Rewind());
        }

        /// <summary>The player died: both hands run backwards, fast then slowing, as the loop takes hold.</summary>
        IEnumerator Rewind()
        {
            rewinding = true;
            for (float t = 0f; t < style.clockRewindSeconds; t += Time.unscaledDeltaTime)
            {
                float speed = Mathf.Lerp(style.clockRewindSpeed, 0f, t / style.clockRewindSeconds);
                secondAngle += speed * Time.unscaledDeltaTime;
                hourAngle += speed / 12f * Time.unscaledDeltaTime;
                Aim();
                yield return null;
            }
        }

        void Update()
        {
            cog.Rotate(0f, 0f, style.clockCogSpeed * Time.deltaTime);
            if (rewinding) return;

            // The hour hand swings to the player's square on a spring, so it overshoots a little like a real needle.
            hourAngle = Mathf.SmoothDampAngle(hourAngle, HourTarget, ref hourVelocity, style.clockHandSettle);

            // The second hand ticks once a second; a Shift throws it forward.
            float ticking = -6f * Mathf.Floor(Time.time);
            if (whirl > 1f)
            {
                secondAngle -= whirl * Time.deltaTime;
                whirl = Mathf.Lerp(whirl, 0f, Time.deltaTime * 3f);
                Aim(secondAngle + ticking);
                return;
            }
            Aim(secondAngle + ticking);
        }

        void Aim() => Aim(secondAngle);

        void Aim(float second)
        {
            hourHand.localRotation = Quaternion.Euler(0f, 0f, hourAngle);
            secondHand.localRotation = Quaternion.Euler(0f, 0f, 90f + second);
        }

        static Color Fade(Color c, float a) => new Color(c.r, c.g, c.b, c.a * a);

        // ------------------------------------------------------------------ sprites

        static Sprite Pixel()
        {
            if (pixelSprite != null) return pixelSprite;
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            tex.SetPixels(new[] { Color.white, Color.white, Color.white, Color.white });
            tex.Apply();
            return pixelSprite = Sprite.Create(tex, new Rect(0, 0, 2, 2), new Vector2(0.5f, 0.5f), 2f);
        }

        /// <summary>The dial: a rim line, sixty minute marks and twelve longer hour marks. One unit across.</summary>
        static Sprite Dial()
        {
            if (dialSprite != null) return dialSprite;
            const int size = 256;
            var tex = NewTexture(size);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f) / size * 2f - 1f, dy = (y + 0.5f) / size * 2f - 1f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float turn = Mathf.Repeat(Mathf.Atan2(dy, dx) / (2f * Mathf.PI), 1f);
                float minute = Mathf.Abs(Mathf.Repeat(turn * 60f + 0.5f, 1f) - 0.5f);   // 0 on a minute mark
                float hour = Mathf.Abs(Mathf.Repeat(turn * 12f + 0.5f, 1f) - 0.5f);
                bool on = (r > 0.955f && r < 0.985f)                                     // rim
                          || (r > 0.9f && r < 0.955f && minute < 0.16f)                   // minute marks
                          || (r > 0.84f && r < 0.955f && hour < 0.045f);                  // hour marks
                tex.SetPixel(x, y, on ? Color.white : Color.clear);
            }
            tex.Apply();
            return dialSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }

        /// <summary>A thin ring with square teeth on its outside. One unit across.</summary>
        static Sprite Cog()
        {
            if (cogSprite != null) return cogSprite;
            const int size = 192;
            const int teeth = 24;
            var tex = NewTexture(size);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f) / size * 2f - 1f, dy = (y + 0.5f) / size * 2f - 1f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float turn = Mathf.Repeat(Mathf.Atan2(dy, dx) / (2f * Mathf.PI) * teeth, 1f);
                bool on = (r > 0.86f && r < 0.91f) || (r >= 0.91f && r < 0.98f && turn < 0.5f);
                tex.SetPixel(x, y, on ? Color.white : Color.clear);
            }
            tex.Apply();
            return cogSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }

        static Texture2D NewTexture(int size) =>
            new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point };
    }
}
