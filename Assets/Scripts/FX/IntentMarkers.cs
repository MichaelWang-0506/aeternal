using TMPro;
using UnityEngine;
using Aeternal.Combat;
using Aeternal.Enemies;

namespace Aeternal.FX
{
    /// <summary>
    /// Draws the enemy's coming attack on the battlefield itself: a band of light and marching
    /// chevrons from the enemy to every square it will strike, a target mark on each of those
    /// squares, and a short tag beside the damage badge for what the blow adds (TRACKS, burn).
    /// A tracking blow also marks, in amber, the squares it can turn to. Display only; built by
    /// BattlefieldStyler.
    /// </summary>
    public class IntentMarkers : MonoBehaviour
    {
        /// <summary>An extra line shown on every struck square (a boss's scripted blow). Null: none.</summary>
        public static string Note;
        /// <summary>Name of the charged attack being telegraphed this round (a boss's Thunderbolt). Null: none.</summary>
        public static string Charged;
        /// <summary>The one square the charged attack spares (0=Up, 1=Right, 2=Down, 3=Left); -1 when none.</summary>
        public static int SafeSquare = -1;

        const int ChevronCount = 3;
        const int BeamOrder = -9;      // over the arena floor, under the tiles
        const int ReticleOrder = -4;   // on the tile face, under the characters
        const int ChevronOrder = 15;   // over the characters, in the gap between squares
        const int TagOrder = 21;

        BattlefieldStyle style;
        EnemyController enemy;
        BattlefieldTerrain terrain;
        Vector3 centre;
        readonly SpriteRenderer[] tiles = new SpriteRenderer[4];
        readonly SpriteRenderer[] beams = new SpriteRenderer[4];
        readonly SpriteRenderer[] reticles = new SpriteRenderer[4];
        readonly SpriteRenderer[,] chevrons = new SpriteRenderer[4, ChevronCount];
        readonly TextMeshPro[] tags = new TextMeshPro[4];
        readonly bool[] struck = new bool[4];
        readonly bool[] follows = new bool[4];

        /// <summary>Whether a tracking blow can turn onto this square (0=Up, 1=Right, 2=Down, 3=Left).</summary>
        public bool Follows(int direction) => direction >= 0 && direction < 4 && follows[direction];

        /// <summary>Builds the markers for the four direction tiles around the centre tile.</summary>
        public static IntentMarkers Create(Transform parent, BattlefieldStyle style, EnemyController enemy,
            BattlefieldTerrain terrain, SpriteRenderer[] directionTiles, Vector3 centre)
        {
            var markers = new GameObject("Intent Markers").AddComponent<IntentMarkers>();
            markers.transform.SetParent(parent, false);
            markers.style = style;
            markers.enemy = enemy;
            markers.terrain = terrain;
            markers.centre = centre;
            for (int i = 0; i < 4; i++)
            {
                markers.tiles[i] = directionTiles[i];
                if (directionTiles[i] != null) markers.Build(i, directionTiles[i]);
            }
            return markers;
        }

        void OnDestroy() { Note = null; Charged = null; SafeSquare = -1; }

        void Build(int direction, SpriteRenderer tile)
        {
            var bounds = tile.bounds;
            float size = bounds.size.x;
            Vector3 to = bounds.center - centre;
            float angle = Mathf.Atan2(to.y, to.x) * Mathf.Rad2Deg;

            var beam = Layer("Beam " + direction, ProceduralSprites.SoftEllipse(), tile, BeamOrder);
            beam.transform.position = centre + to * 0.5f;
            beam.transform.rotation = Quaternion.Euler(0f, 0f, angle);
            beam.transform.localScale = new Vector3(to.magnitude * 1.5f, size * style.intentBeamWidth, 1f);
            beams[direction] = beam;

            var reticle = Layer("Target " + direction, ProceduralSprites.Reticle(), tile, ReticleOrder);
            reticle.transform.position = bounds.center;
            reticles[direction] = reticle;

            for (int k = 0; k < ChevronCount; k++)
            {
                var chevron = Layer("Chevron " + direction, ProceduralSprites.Chevron(), tile, ChevronOrder);
                chevron.transform.rotation = Quaternion.Euler(0f, 0f, angle - 90f);   // the art points up
                chevron.transform.localScale = Vector3.one * size * style.intentChevronSize;
                chevrons[direction, k] = chevron;
            }

            // Hangs under the damage badge in the tile's top-right corner.
            float badge = size * style.damageBadgeSize;
            var tag = new GameObject("Tag " + direction, typeof(RectTransform)).AddComponent<TextMeshPro>();
            tag.transform.SetParent(transform, false);
            tag.rectTransform.pivot = new Vector2(1f, 1f);
            tag.rectTransform.sizeDelta = new Vector2(size * 1.6f, size * 0.5f);
            tag.transform.position = new Vector3(bounds.max.x + badge * 0.2f, bounds.max.y - badge * 0.85f, 0f);
            tag.alignment = TextAlignmentOptions.TopRight;
            tag.fontStyle = FontStyles.Bold;
            tag.fontSize = size * 2.1f;
            tag.textWrappingMode = TextWrappingModes.NoWrap;
            tag.lineSpacing = -30f;
            tag.outlineWidth = 0.3f;
            tag.outlineColor = new Color32(0, 0, 0, 255);
            tag.sortingLayerID = tile.sortingLayerID;
            tag.sortingOrder = TagOrder;
            tags[direction] = tag;
        }

        SpriteRenderer Layer(string name, Sprite sprite, SpriteRenderer tile, int order)
        {
            var sr = new GameObject(name, typeof(SpriteRenderer)).GetComponent<SpriteRenderer>();
            sr.transform.SetParent(transform, false);
            sr.sprite = sprite;
            sr.sortingLayerID = tile.sortingLayerID;
            sr.sortingOrder = order;
            sr.enabled = false;
            return sr;
        }

        void Update()
        {
            for (int i = 0; i < 4; i++) struck[i] = follows[i] = false;
            bool alive = enemy != null && enemy.IsAlive;
            if (alive)
            {
                foreach (int d in enemy.GetAttackDirections())
                    if (d >= 0 && d < 4) struck[d] = true;
                if (enemy.Tracking)
                {
                    // A tracking blow turns one square after the player: both neighbours are in reach.
                    for (int d = 0; d < 4; d++)
                    {
                        if (!struck[d]) continue;
                        foreach (int n in new[] { (d + 1) % 4, (d + 3) % 4 })
                            if (!struck[n] && (terrain == null || !terrain.IsBlocked(n))) follows[n] = true;
                    }
                }
            }

            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * style.attackPulseSpeed * Mathf.PI * 2f);
            float march = Mathf.Repeat(Time.time * style.intentMarchSpeed, 1f);
            for (int i = 0; i < 4; i++)
            {
                if (tiles[i] == null) continue;
                var bounds = tiles[i].bounds;
                float size = bounds.size.x;

                // A charged attack is drawn in its own colour, and the square it spares is marked.
                bool charged = alive && !string.IsNullOrEmpty(Charged);
                bool safe = charged && i == SafeSquare && !struck[i];
                beams[i].enabled = struck[i];
                if (struck[i])
                {
                    var c = charged ? style.chargedColor : style.attackGlowColor;
                    c.a = Mathf.Lerp(0.45f, 0.85f, pulse);
                    beams[i].color = c;
                }

                bool marked = struck[i] || follows[i] || safe;
                reticles[i].enabled = marked;
                if (marked)
                {
                    var c = safe ? style.safeSquareColor : !struck[i] ? style.trackingColor
                        : charged ? style.chargedColor : style.attackBorderColor;
                    c.a = struck[i] || safe ? Mathf.Lerp(0.55f, 0.95f, pulse) : 0.5f;
                    reticles[i].color = c;
                    // The mark closes in on a struck square; it sits small and still on one a blow may follow to.
                    float s = struck[i] ? Mathf.Lerp(0.86f, 0.74f, pulse) : 0.62f;
                    reticles[i].transform.localScale = Vector3.one * size * s;
                }

                // Chevrons march from the enemy's tile edge to this tile's edge.
                Vector3 to = bounds.center - centre;
                float length = to.magnitude;
                Vector3 dir = length > 0.001f ? to / length : Vector3.up;
                float from = size * 0.5f, span = Mathf.Max(0.05f, length - size);
                for (int k = 0; k < ChevronCount; k++)
                {
                    var chevron = chevrons[i, k];
                    chevron.enabled = struck[i];
                    if (!struck[i]) continue;
                    float u = (k + march) / ChevronCount;
                    chevron.transform.position = centre + dir * (from + span * u);
                    var c = charged ? style.chargedColor : style.attackBorderColor;
                    c.a = Mathf.Sin(u * Mathf.PI);   // fades in at the enemy, out at the square
                    chevron.color = c;
                }

                string text = "";
                if (struck[i])
                {
                    if (charged) text = $"<size=75%>{Charged}</size>";
                    if (enemy.Tracking) text = "TRACKS";
                    if (enemy.BurnOnHit > 0) text += (text.Length > 0 ? "\n" : "") + $"+{enemy.BurnOnHit} BURN";
                    if (!string.IsNullOrEmpty(Note)) text += (text.Length > 0 ? "\n" : "") + $"<size=70%>{Note}</size>";
                }
                else if (follows[i]) text = "FOLLOWS";
                else if (safe) text = "SAFE";
                var tag = tags[i];
                if (tag.text != text) tag.text = text;
                tag.color = safe ? style.safeSquareColor : !struck[i] ? style.trackingColor
                    : charged ? style.chargedColor : style.intentColor;
            }
        }
    }
}
