using System.Collections.Generic;
using TMPro;
using UnityEngine;
using Aeternal.Combat;

namespace Aeternal.FX
{
    /// <summary>
    /// The walls that terrain raises on the battlefield's squares: a region's own wall (coral
    /// reef, basalt split by magma, bones) that bursts out of the ground in a cloud of dust,
    /// glows while it stands, shows the rounds it has left on a plaque, and crumbles into
    /// rubble when its time is up. Display only; built by BattlefieldStyler.
    /// </summary>
    public class TerrainWalls : MonoBehaviour
    {
        const int WallOrder = -4;      // on its tile, under the characters
        const int DustOrder = -2;
        const int PlaqueOrder = 20;
        const float RiseSeconds = 0.42f;
        const float FallSeconds = 0.35f;

        class Wall
        {
            public SpriteRenderer tile, body, glow;
            public Transform root, plaque;
            public TextMeshPro rounds;
            public bool standing, ghost;
            public float changedAt;
            public Vector3 foot;
            public float width;
        }

        struct Bit
        {
            public SpriteRenderer sprite;
            public Vector3 velocity;
            public float born, life, gravity, grow;
            public Color color;
        }

        BattlefieldStyle style;
        BattlefieldTerrain terrain;
        bool darkStone;   // basalt: the stone stays dark and only the cracks take the terrain colour
        readonly Wall[] walls = new Wall[4];
        readonly List<Bit> bits = new List<Bit>();

        /// <summary>Builds a hidden wall on each direction tile; look as ProceduralSprites.Wall.</summary>
        public static TerrainWalls Create(Transform parent, BattlefieldStyle style, BattlefieldTerrain terrain,
            SpriteRenderer[] directionTiles, int look)
        {
            var walls = new GameObject("Terrain Walls").AddComponent<TerrainWalls>();
            walls.transform.SetParent(parent, false);
            walls.style = style;
            walls.terrain = terrain;
            walls.darkStone = look == 1;
            ProceduralSprites.Wall(look, out var body, out var glow);
            for (int i = 0; i < 4; i++)
                if (directionTiles[i] != null) walls.walls[i] = walls.Build(directionTiles[i], body, glow);
            return walls;
        }

        Wall Build(SpriteRenderer tile, Sprite bodySprite, Sprite glowSprite)
        {
            var bounds = tile.bounds;
            var wall = new Wall { tile = tile, width = bounds.size.x * style.wallWidth };
            wall.foot = new Vector3(bounds.center.x, bounds.min.y + bounds.size.y * 0.08f, 0f);

            wall.root = new GameObject("Wall").transform;
            wall.root.SetParent(transform, false);
            wall.root.position = wall.foot;
            wall.body = Layer(wall.root, bodySprite, tile, WallOrder, BodyColor);
            wall.glow = Layer(wall.root, glowSprite, tile, WallOrder + 1, style.TerrainTipColor);

            // Rounds left, on a plaque at the tile's top-left corner.
            float size = bounds.size.x * 0.36f;
            wall.plaque = new GameObject("Rounds Left").transform;
            wall.plaque.SetParent(transform, false);
            wall.plaque.position = new Vector3(bounds.min.x + size * 0.3f, bounds.max.y - size * 0.3f, 0f);
            var rim = Layer(wall.plaque, ProceduralSprites.Disc(), tile, PlaqueOrder, style.TerrainColor);
            rim.transform.localScale = Vector3.one * size;
            var face = Layer(wall.plaque, ProceduralSprites.Disc(), tile, PlaqueOrder + 1, new Color(0.06f, 0.06f, 0.08f, 1f));
            face.transform.localScale = Vector3.one * size * 0.8f;
            wall.rounds = new GameObject("Number", typeof(RectTransform)).AddComponent<TextMeshPro>();
            wall.rounds.transform.SetParent(wall.plaque, false);
            wall.rounds.rectTransform.sizeDelta = new Vector2(size * 1.5f, size);
            wall.rounds.alignment = TextAlignmentOptions.Center;
            wall.rounds.fontStyle = FontStyles.Bold;
            wall.rounds.fontSize = size * 5.5f;
            wall.rounds.color = style.TerrainColor;
            wall.rounds.sortingLayerID = tile.sortingLayerID;
            wall.rounds.sortingOrder = PlaqueOrder + 2;

            wall.root.gameObject.SetActive(false);
            wall.plaque.gameObject.SetActive(false);
            wall.changedAt = -10f;
            return wall;
        }

        Color BodyColor => darkStone ? Color.Lerp(new Color(0.42f, 0.38f, 0.4f, 1f), style.TerrainColor, 0.22f) : style.TerrainColor;

        static SpriteRenderer Layer(Transform parent, Sprite sprite, SpriteRenderer tile, int order, Color color)
        {
            var sr = new GameObject(sprite.name, typeof(SpriteRenderer)).GetComponent<SpriteRenderer>();
            sr.transform.SetParent(parent, false);
            sr.sprite = sprite;
            sr.color = color;
            sr.sortingLayerID = tile.sortingLayerID;
            sr.sortingOrder = order;
            return sr;
        }

        int ghostSquare = -1;

        /// <summary>Shows a faint wall on a square where a card would raise one (0=Up .. 3=Left); -1 for none.</summary>
        public void SetGhost(int square) => ghostSquare = square;

        void Update()
        {
            for (int i = 0; i < 4; i++)
            {
                var wall = walls[i];
                if (wall == null) continue;
                bool blocked = terrain != null && terrain.IsBlocked(i);
                if (blocked != wall.standing)
                {
                    wall.standing = blocked;
                    wall.changedAt = Time.time;
                    if (blocked)
                    {
                        wall.root.gameObject.SetActive(true);
                        Burst(wall, 9, ProceduralSprites.SoftEllipse(), 0.5f, 0.55f, 0f, 1.6f);
                    }
                    else Burst(wall, 12, ProceduralSprites.VerticalGradient(), 0.12f, 0.6f, -9f, 0f);
                }
                wall.plaque.gameObject.SetActive(blocked);
                if (blocked) wall.rounds.text = terrain.RoundsLeft(i).ToString();
                // A wall a hovered card would raise: faint and still, until it rises for real.
                bool ghost = i == ghostSquare && !blocked && (wall.ghost || !wall.root.gameObject.activeSelf);
                if (ghost != wall.ghost)
                {
                    wall.ghost = ghost;
                    wall.root.gameObject.SetActive(ghost || blocked);
                }
                if (ghost)
                {
                    wall.root.position = wall.foot;
                    wall.root.localScale = new Vector3(wall.width, wall.width, 1f);
                    float faint = Mathf.Lerp(0.3f, 0.6f, 0.5f + 0.5f * Mathf.Sin(Time.time * 6f));
                    var ghostBody = BodyColor;
                    ghostBody.a = faint;
                    wall.body.color = ghostBody;
                    var ghostGlow = darkStone ? style.TerrainColor : style.TerrainTipColor;
                    ghostGlow.a = faint;
                    wall.glow.color = ghostGlow;
                    continue;
                }
                if (!wall.root.gameObject.activeSelf) continue;

                float t = Time.time - wall.changedAt;
                float height, alpha = 1f, shake = 0f;
                if (wall.standing)
                {
                    float k = Mathf.Clamp01(t / RiseSeconds);
                    // Shoots past its height and settles (ease-out-back), rattling as it comes.
                    const float back = 1.9f;
                    float m = k - 1f;
                    height = 1f + (back + 1f) * m * m * m + back * m * m;
                    shake = (1f - k) * wall.width * 0.05f * Mathf.Sin(t * 95f);
                }
                else
                {
                    float k = Mathf.Clamp01(t / FallSeconds);
                    height = 1f - k * k;
                    alpha = 1f - k;
                    shake = wall.width * 0.03f * Mathf.Sin(t * 80f);
                    if (k >= 1f) { wall.root.gameObject.SetActive(false); continue; }
                }
                wall.root.position = wall.foot + Vector3.right * shake;
                wall.root.localScale = new Vector3(wall.width, wall.width * Mathf.Max(0.01f, height), 1f);
                var body = BodyColor;
                body.a = alpha;
                wall.body.color = body;
                var glow = darkStone ? style.TerrainColor : style.TerrainTipColor;
                glow.a = alpha * Mathf.Lerp(0.65f, 1f, 0.5f + 0.5f * Mathf.Sin(Time.time * 3.2f + i));
                wall.glow.color = glow;
            }

            for (int i = bits.Count - 1; i >= 0; i--)
            {
                var bit = bits[i];
                float k = (Time.time - bit.born) / bit.life;
                if (k >= 1f)
                {
                    Destroy(bit.sprite.gameObject);
                    bits.RemoveAt(i);
                    continue;
                }
                bit.velocity += Vector3.up * bit.gravity * Time.deltaTime;
                bit.sprite.transform.position += bit.velocity * Time.deltaTime;
                bit.sprite.transform.localScale += Vector3.one * bit.grow * Time.deltaTime;
                var c = bit.color;
                c.a *= 1f - k;
                bit.sprite.color = c;
                bits[i] = bit;
            }
        }

        /// <summary>Throws dust (soft, rising, growing) or rubble (small, falling) out from a wall's foot.</summary>
        void Burst(Wall wall, int count, Sprite sprite, float size, float life, float gravity, float grow)
        {
            var color = Color.Lerp(style.TerrainColor, new Color(0.6f, 0.58f, 0.55f, 1f), gravity < 0f ? 0.15f : 0.6f);
            color.a = gravity < 0f ? 1f : 0.55f;
            for (int n = 0; n < count; n++)
            {
                float side = count > 1 ? n / (float)(count - 1) * 2f - 1f : 0f;   // -1 .. 1 across the wall
                var sr = Layer(transform, sprite, wall.tile, DustOrder, color);
                sr.transform.position = wall.foot + new Vector3(side * wall.width * 0.45f, wall.width * Random.Range(0.05f, gravity < 0f ? 0.8f : 0.2f), 0f);
                sr.transform.localScale = Vector3.one * wall.width * size * Random.Range(0.7f, 1.2f);
                bits.Add(new Bit
                {
                    sprite = sr,
                    velocity = new Vector3(side * Random.Range(0.6f, 1.5f), Random.Range(0.5f, gravity < 0f ? 2.6f : 1.1f), 0f),
                    born = Time.time,
                    life = life * Random.Range(0.75f, 1.15f),
                    gravity = gravity,
                    grow = grow * wall.width,
                    color = color,
                });
            }
        }
    }
}
