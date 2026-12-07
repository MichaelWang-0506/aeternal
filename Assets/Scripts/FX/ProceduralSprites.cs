using UnityEngine;

namespace Aeternal.FX
{
    /// <summary>
    /// Small sprites generated at runtime for battlefield depth (soft shadows, vignette,
    /// tile shading) and placeholder icons (AP gear, DF crystal), so they need no art assets.
    /// Each is one world unit across and cached. Shapes are white/grey; tint them where used.
    /// </summary>
    public static class ProceduralSprites
    {
        static Sprite softEllipse;
        static Sprite vignette;
        static Sprite frame;
        static Sprite verticalGradient;
        static Sprite gear;
        static Sprite crystal;
        static Sprite drop;
        static Sprite star;
        static Sprite disc;
        static Sprite cageRing;

        /// <summary>A soft ring, for the water cage around a caged enemy.</summary>
        public static Sprite CageRing()
        {
            if (cageRing != null) return cageRing;
            const int size = 96;
            var tex = NewTexture(size, size);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f) / size * 2f - 1f;
                float dy = (y + 0.5f) / size * 2f - 1f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01(1f - Mathf.Abs(r - 0.86f) / 0.1f);
                a = Mathf.Max(a, Mathf.Clamp01(0.86f - r) * 0.25f); // a faint fill of water inside
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
            tex.Apply();
            return cageRing = ToSprite(tex);
        }

        static Sprite Pattern(string[] rows, char on)
        {
            int h = rows.Length, w = rows[0].Length;
            var tex = NewTexture(w, h);
            tex.filterMode = FilterMode.Point;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                tex.SetPixel(x, h - 1 - y, rows[y][x] == on ? Color.white : Color.clear);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), w);
        }

        /// <summary>Crisp disc, slightly lit from the top; tint it for map nodes.</summary>
        public static Sprite Disc()
        {
            if (disc != null) return disc;
            const int size = 128;
            const float aa = 2f / size;
            var tex = NewTexture(size, size);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f) / size * 2f - 1f;
                float dy = (y + 0.5f) / size * 2f - 1f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01((0.98f - r) / aa);
                float v = 0.82f + 0.18f * dy;
                if (r > 0.86f) v *= 1.15f;                                   // a lighter rim
                tex.SetPixel(x, y, new Color(Mathf.Min(1f, v), Mathf.Min(1f, v), Mathf.Min(1f, v), a));
            }
            tex.Apply();
            return disc = ToSprite(tex);
        }

        /// <summary>Shaded teardrop, point up; tint it red for Bleed.</summary>
        public static Sprite Drop()
        {
            if (drop != null) return drop;
            const int size = 64;
            const float aa = 2f / size;
            var tex = NewTexture(size, size);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f) / size * 2f - 1f;
                float dy = (y + 0.5f) / size * 2f - 1f;
                // Round bottom (circle at y=-0.3), narrowing to a point at the top.
                float r = 0.55f;
                float cy = -0.3f;
                float inside;
                if (dy <= cy) inside = r - Mathf.Sqrt(dx * dx + (dy - cy) * (dy - cy));
                else
                {
                    float half = r * Mathf.Clamp01(1f - (dy - cy) / (0.95f - cy));
                    inside = half - Mathf.Abs(dx);
                }
                float a = Mathf.Clamp01(inside / aa);
                float v = 0.75f + 0.25f * (-dx) - 0.15f * Mathf.Max(0f, -dy);   // lit from the upper left
                if (dx < -0.15f && dx > -0.32f && dy < 0.05f && dy > -0.45f) v = 1f;  // highlight
                tex.SetPixel(x, y, new Color(v, v, v, a));
            }
            tex.Apply();
            return drop = ToSprite(tex);
        }

        /// <summary>Five-pointed star; tint it yellow for Stun.</summary>
        public static Sprite Star()
        {
            if (star != null) return star;
            const int size = 64;
            const float aa = 2f / size;
            var tex = NewTexture(size, size);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f) / size * 2f - 1f;
                float dy = (y + 0.5f) / size * 2f - 1f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                // Radius of the star's edge at this angle: alternates between tip and notch.
                float ang = Mathf.Atan2(dx, dy);                         // 0 = straight up
                float seg = Mathf.Repeat(ang / (2f * Mathf.PI) * 5f, 1f);
                float k = Mathf.Abs(seg - 0.5f) * 2f;                    // 1 at a tip, 0 at a notch
                float edge = Mathf.Lerp(0.4f, 0.97f, k * k);               // squared: concave sides, sharp tips
                float a = Mathf.Clamp01((edge - r) / aa);
                float v = 0.8f + 0.2f * dy;
                tex.SetPixel(x, y, new Color(v, v, v, a));
            }
            tex.Apply();
            return star = ToSprite(tex);
        }

        /// <summary>
        /// Shaded grey cog (lit from the top, with a hub hole and a groove); tint it for the
        /// Action Point icon.
        /// </summary>
        public static Sprite Gear()
        {
            if (gear != null) return gear;
            const int size = 64;
            const int teeth = 8;
            const float aa = 2f / size;
            var tex = NewTexture(size, size);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f) / size * 2f - 1f;
                float dy = (y + 0.5f) / size * 2f - 1f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float turn = Mathf.Repeat(Mathf.Atan2(dy, dx) / (2f * Mathf.PI) * teeth, 1f);
                bool tooth = Mathf.Abs(turn - 0.5f) < 0.24f;
                float outer = tooth ? 0.96f : 0.76f;

                float a = Mathf.Clamp01((outer - r) / aa) * Mathf.Clamp01((r - 0.26f) / aa);
                float v = 0.78f + 0.22f * dy;                                   // lit from the top
                if (r > 0.48f && r < 0.56f) v *= 0.62f;                         // groove
                if (r > outer - 0.08f) v *= 0.85f;                              // darker rim
                tex.SetPixel(x, y, new Color(v, v, v, a));
            }
            tex.Apply();
            return gear = ToSprite(tex);
        }

        /// <summary>
        /// Faceted diamond crystal with a soft halo; tint it for the Divine Focus icon.
        /// </summary>
        public static Sprite Crystal()
        {
            if (crystal != null) return crystal;
            const int size = 64;
            const float aa = 2f / size;
            var tex = NewTexture(size, size);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f) / size * 2f - 1f;
                float dy = (y + 0.5f) / size * 2f - 1f;
                // Diamond: 1 on its edge, below 1 inside.
                float d = Mathf.Abs(dx) / 0.56f + Mathf.Abs(dy) / 0.92f;
                float body = Mathf.Clamp01((1f - d) / aa);

                // Four facets: left brighter than right, top brighter than bottom.
                float v = (dx < 0f ? 1f : 0.72f) * (dy > 0f ? 1f : 0.82f);
                if (d < 0.35f) v = Mathf.Min(1f, v + 0.25f);                    // inner shine

                float halo = Mathf.Clamp01(1f - (d - 1f) / 0.6f);
                halo = halo * halo * 0.45f;
                float alpha = Mathf.Max(body, halo);
                float shade = body > 0f ? Mathf.Lerp(1f, v, body) : 1f;
                tex.SetPixel(x, y, new Color(shade, shade, shade, alpha));
            }
            tex.Apply();
            return crystal = ToSprite(tex);
        }

        /// <summary>White disc fading to transparent at the edge; tint it for a ground shadow.</summary>
        public static Sprite SoftEllipse()
        {
            if (softEllipse != null) return softEllipse;
            const int size = 64;
            var tex = NewTexture(size, size);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f) / size * 2f - 1f;
                float dy = (y + 0.5f) / size * 2f - 1f;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01(1f - d);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
            }
            tex.Apply();
            return softEllipse = ToSprite(tex);
        }

        /// <summary>Transparent centre, opaque white edges; tint it to darken the screen edges.</summary>
        public static Sprite Vignette()
        {
            if (vignette != null) return vignette;
            const int size = 128;
            var tex = NewTexture(size, size);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f) / size * 2f - 1f;
                float dy = (y + 0.5f) / size * 2f - 1f;
                float d = Mathf.Sqrt(dx * dx + dy * dy) / Mathf.Sqrt(2f);
                float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 1f, d));
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
            tex.Apply();
            return vignette = ToSprite(tex);
        }

        /// <summary>White at the top shading to grey at the bottom; tint it for a lit tile face.</summary>
        public static Sprite VerticalGradient()
        {
            if (verticalGradient != null) return verticalGradient;
            const int size = 32;
            var tex = NewTexture(size, size);
            for (int y = 0; y < size; y++)
            {
                float v = Mathf.Lerp(0.62f, 1f, (y + 0.5f) / size);
                for (int x = 0; x < size; x++) tex.SetPixel(x, y, new Color(v, v, v, 1f));
            }
            tex.Apply();
            return verticalGradient = ToSprite(tex);
        }

        /// <summary>
        /// A bevelled metal frame with an empty middle, for sliced Images over a panel or button:
        /// dark outline, a gold band lit from the top left, a dark inner line and a soft shadow
        /// inside the top edge. Hard pixels; its border is FrameBorder pixels wide.
        /// </summary>
        public static Sprite Frame()
        {
            if (frame != null) return frame;
            const int size = 32;
            var outline = new Color(0.05f, 0.04f, 0.03f, 1f);
            var lit = new Color(1f, 0.86f, 0.46f, 1f);
            var mid = new Color(0.82f, 0.62f, 0.26f, 1f);
            var shaded = new Color(0.5f, 0.35f, 0.14f, 1f);
            var tex = NewTexture(size, size);
            tex.filterMode = FilterMode.Point;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int left = x, right = size - 1 - x, bottom = y, top = size - 1 - y;
                int d = Mathf.Min(Mathf.Min(left, right), Mathf.Min(bottom, top));
                bool upperLeft = Mathf.Min(left, top) <= Mathf.Min(right, bottom);
                Color c;
                if (d == 0) c = (left == 0 || right == 0) && (bottom == 0 || top == 0) ? Color.clear : outline; // corners cut
                else if (d == 1) c = upperLeft ? lit : shaded;
                else if (d == 2) c = upperLeft ? mid : shaded;
                else if (d == 3) c = outline;
                else if (top == 4 || left == 4) c = new Color(0f, 0f, 0f, 0.38f);
                else if (top == 5) c = new Color(0f, 0f, 0f, 0.16f);
                else if (bottom == 4) c = new Color(1f, 1f, 1f, 0.05f);
                else c = Color.clear;
                tex.SetPixel(x, y, c);
            }
            tex.Apply();
            float b = FrameBorder;
            return frame = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(b, b, b, b));
        }

        /// <summary>Width of Frame()'s border in its own pixels.</summary>
        public const int FrameBorder = 8;

        static Sprite chevron, reticle, arena, plate, inset, rail;
        static readonly Sprite[] wallBodies = new Sprite[3];
        static readonly Sprite[] wallGlows = new Sprite[3];

        static readonly string[] ChevronPattern =
        {
            "....##....",
            "...####...",
            "..######..",
            ".###..###.",
            "###....###",
            "##......##",
        };

        /// <summary>A pixel chevron pointing up; rotate and tint it to point an attack at a square.</summary>
        public static Sprite Chevron() => chevron != null ? chevron : chevron = Pattern(ChevronPattern, '#');

        /// <summary>Four corner brackets and a centre dot: the mark on a square an attack is aimed at.</summary>
        public static Sprite Reticle()
        {
            if (reticle != null) return reticle;
            const int size = 16;
            var tex = NewTexture(size, size);
            tex.filterMode = FilterMode.Point;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int ex = Mathf.Min(x, size - 1 - x), ey = Mathf.Min(y, size - 1 - y);
                bool bracket = (ex <= 1 && ey <= 4) || (ey <= 1 && ex <= 4);
                bool dot = ex >= 7 && ey >= 7;
                tex.SetPixel(x, y, bracket || dot ? Color.white : Color.clear);
            }
            tex.Apply();
            return reticle = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }

        /// <summary>Stable pseudo-random value in 0..1 for a pixel.</summary>
        static float Hash(int x, int y)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xffff) / 65535f;
            }
        }

        /// <summary>
        /// The round stone floor the fight stands on, seen from above: paved rings, a lighter
        /// walkway through the four squares, four spokes to the centre and a raised rim.
        /// One unit across; walkwayRadius is where the squares sit, as a fraction of the radius.
        /// </summary>
        public static Sprite ArenaFloor(float walkwayRadius)
        {
            if (arena != null) return arena;
            const int size = 176;
            var tex = NewTexture(size, size);
            tex.filterMode = FilterMode.Point;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f) / size * 2f - 1f;
                float dy = (y + 0.5f) / size * 2f - 1f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                if (r > 1f) { tex.SetPixel(x, y, Color.clear); continue; }

                float ang = Mathf.Atan2(dy, dx);
                // Paving: rings of slabs, each ring's joints offset from the next.
                int ring = Mathf.FloorToInt(r * 6f);
                float slabs = 6f + ring * 5f;
                float turn = Mathf.Repeat(ang / (2f * Mathf.PI) * slabs + ring * 0.37f, 1f);
                int slab = Mathf.FloorToInt(Mathf.Repeat(ang / (2f * Mathf.PI) * slabs + ring * 0.37f, slabs));
                float v = 0.52f + (Hash(ring, slab) - 0.5f) * 0.12f + (Hash(x, y) - 0.5f) * 0.05f;
                bool joint = Mathf.Abs(r * 6f - Mathf.Round(r * 6f)) < 0.045f || turn < 0.5f / (slabs * r * 3.2f + 1f);
                if (joint) v *= 0.62f;

                // The walkway the player moves along, and the spokes the enemy strikes down.
                float walk = Mathf.Abs(r - walkwayRadius);
                float spoke = Mathf.Min(Mathf.Abs(dx), Mathf.Abs(dy));
                if (walk < 0.13f || (spoke < 0.1f && r < walkwayRadius)) v += 0.1f;
                if (Mathf.Abs(walk - 0.14f) < 0.012f) v *= 0.55f;

                // Rim: a dark edge, a lit lip (brighter toward the top), then a shadowed groove.
                if (r > 0.975f) v = 0.14f;
                else if (r > 0.94f) v = 0.66f + 0.2f * dy;
                else if (r > 0.92f) v = 0.26f;
                v += 0.06f * dy; // lit from the top
                tex.SetPixel(x, y, new Color(v, v, v, 1f));
            }
            tex.Apply();
            return arena = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }

        /// <summary>
        /// A wall standing on a square: body (grey, tint it) and its glowing or coloured details
        /// (tint with the tip colour). 0 = coral reef, 1 = basalt with magma cracks, 2 = bones.
        /// One unit wide, pivot at the bottom centre so it can grow out of the ground.
        /// </summary>
        public static void Wall(int look, out Sprite body, out Sprite glow)
        {
            look = Mathf.Clamp(look, 0, 2);
            if (wallBodies[look] == null) BuildWall(look);
            body = wallBodies[look];
            glow = wallGlows[look];
        }

        static void BuildWall(int look)
        {
            const int w = 26, h = 32;
            var solid = new bool[w, h];
            var seam = new bool[w, h];
            var lit = new bool[w, h];

            void Fill(int x, int y) { if (x >= 1 && x < w - 1 && y >= 1 && y < h - 1) solid[x, y] = true; }
            void Glow(int x, int y) { if (x >= 1 && x < w - 1 && y >= 1 && y < h - 1) { solid[x, y] = true; lit[x, y] = true; } }

            if (look == 0)
            {
                // Coral: a mound of rock, four wavering trunks, short forks ending in buds.
                for (int x = 1; x < w - 1; x++)
                {
                    float k = (x - 12.5f) / 12f;
                    int top = 2 + Mathf.RoundToInt(5f * Mathf.Sqrt(Mathf.Max(0f, 1f - k * k)));
                    for (int y = 1; y < top; y++) Fill(x, y);
                }
                int[][] trunks = { new[] { 4, 18 }, new[] { 10, 27 }, new[] { 16, 22 }, new[] { 21, 15 } };
                for (int n = 0; n < trunks.Length; n++)
                {
                    int tx = trunks[n][0], th = trunks[n][1];
                    for (int y = 3; y <= th; y++)
                    {
                        int sway = (y + n * 3) % 9 >= 5 ? 1 : 0;
                        Fill(tx + sway, y);
                        Fill(tx + sway + 1, y);
                    }
                    int side = n % 2 == 0 ? -1 : 1;
                    for (int y = 9; y < th - 3; y += 6, side = -side)
                    {
                        int from = side < 0 ? tx : tx + 2;
                        for (int s = 0; s < 3; s++) { Fill(from + side * (s + 1), y + s); Fill(from + side * (s + 1), y + s + 1); }
                        Glow(from + side * 3, y + 4);
                        Glow(from + side * 4, y + 4);
                    }
                    int crown = (th + n * 3) % 9 >= 5 ? 1 : 0;
                    Glow(tx + crown, th + 1);
                    Glow(tx + crown + 1, th + 1);
                    Glow(tx + crown, th + 2);
                }
            }
            else if (look == 1)
            {
                // Basalt: five columns with chamfered tops, a seam between each, magma in the cracks.
                int[] heights = { 16, 25, 20, 29, 18 };
                for (int c = 0; c < heights.Length; c++)
                {
                    int x0 = 1 + c * 5, ch = heights[c];
                    for (int y = 1; y <= ch; y++)
                    for (int i = 0; i < 4; i++)
                    {
                        if (y == ch && (i == 0 || i == 3)) continue;
                        Fill(x0 + i, y);
                    }
                    if (c + 1 < heights.Length)
                        for (int y = 1; y <= Mathf.Min(ch, heights[c + 1]) - 1; y++) { Fill(x0 + 4, y); seam[x0 + 4, y] = true; }
                    int crack = Mathf.RoundToInt(ch * (c % 2 == 0 ? 0.8f : 0.55f));
                    for (int y = 1; y < crack; y++) Glow(x0 + 1 + (y / 3 % 2), y);
                }
                // Magma pooling in the seams near the foot.
                for (int c = 0; c + 1 < heights.Length; c++)
                    for (int y = 1; y < 5 + c % 2 * 3; y++) lit[5 + c * 5, y] = true;
            }
            else
            {
                // Bone: a palisade of long bones with knuckled ends, lashed by two cross-bones.
                int[] heights = { 19, 27, 22, 29, 21, 25 };
                for (int c = 0; c < heights.Length; c++)
                {
                    int x0 = 2 + c * 4, ch = heights[c];
                    for (int y = 1; y <= ch; y++) { Fill(x0, y); Fill(x0 + 1, y); }
                    for (int y = ch - 2; y <= ch; y++) { Fill(x0 - 1, y); Fill(x0 + 2, y); }
                    solid[x0, ch] = solid[x0 + 1, ch] = false;      // the notch between the knuckles
                    Fill(x0 - 1, 1); Fill(x0 + 2, 1); Fill(x0 - 1, 2); Fill(x0 + 2, 2);
                    lit[x0, ch - 1] = true;
                }
                for (int x = 1; x < w - 1; x++)
                {
                    Fill(x, 8); Fill(x, 9);
                    Fill(x, 15 + (x > 12 ? 1 : 0)); Fill(x, 16 + (x > 12 ? 1 : 0));
                }
            }

            var body = NewTexture(w, h);
            var glow = NewTexture(w, h);
            body.filterMode = glow.filterMode = FilterMode.Point;
            var outline = new Color(0.07f, 0.07f, 0.08f, 1f);
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                bool Solid(int px, int py) => px >= 0 && px < w && py >= 0 && py < h && solid[px, py];
                var b = Color.clear;
                if (solid[x, y])
                {
                    // Lit from the upper left: bright on open left and top edges, dark on the right.
                    float v = !Solid(x - 1, y) ? 1f : !Solid(x + 1, y) ? 0.48f : !Solid(x, y + 1) ? 0.92f : 0.72f;
                    v *= 0.74f + 0.26f * y / h;
                    v += (Hash(x * 5 + look, y * 3) - 0.5f) * 0.08f;
                    if (seam[x, y]) v = 0.2f;
                    b = new Color(v, v, v, 1f);
                }
                else if (Solid(x - 1, y) || Solid(x + 1, y) || Solid(x, y - 1) || Solid(x, y + 1)) b = outline;
                body.SetPixel(x, y, b);
                glow.SetPixel(x, y, lit[x, y] ? Color.white : Color.clear);
            }
            body.Apply();
            glow.Apply();
            var pivot = new Vector2(0.5f, 0f);
            wallBodies[look] = Sprite.Create(body, new Rect(0, 0, w, h), pivot, w);
            wallGlows[look] = Sprite.Create(glow, new Rect(0, 0, w, h), pivot, w);
        }

        /// <summary>Border of Plate() and Inset() in their own pixels.</summary>
        public const int PlateBorder = 10;

        /// <summary>
        /// A riveted metal plate for sliced Images (console panels): brushed face, bevelled edge
        /// lit from the top left, a rivet in each corner. Grey; tint it.
        /// </summary>
        public static Sprite Plate()
        {
            if (plate != null) return plate;
            const int size = 40;
            var tex = NewTexture(size, size);
            tex.filterMode = FilterMode.Point;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int left = x, right = size - 1 - x, bottom = y, top = size - 1 - y;
                int d = Mathf.Min(Mathf.Min(left, right), Mathf.Min(bottom, top));
                bool upperLeft = Mathf.Min(left, top) <= Mathf.Min(right, bottom);
                float v = 0.62f + (Hash(x / 3, y) - 0.5f) * 0.07f;   // brushed along x
                if (d == 0) v = 0.1f;
                else if (d == 1) v = upperLeft ? 1f : 0.34f;
                else if (d == 2) v = upperLeft ? 0.82f : 0.42f;
                // Rivets, 3 pixels across, lit on their upper left.
                int rx = Mathf.Min(left, right) - 5, ry = Mathf.Min(bottom, top) - 5;
                if (Mathf.Abs(rx) <= 1 && Mathf.Abs(ry) <= 1)
                {
                    bool corner = Mathf.Abs(rx) == 1 && Mathf.Abs(ry) == 1;
                    int towardLight = (left < right ? -rx : rx) + (top < bottom ? -ry : ry);
                    v = corner ? 0.4f : towardLight > 0 ? 1f : towardLight < 0 ? 0.3f : 0.8f;
                }
                tex.SetPixel(x, y, new Color(v, v, v, 1f));
            }
            tex.Apply();
            float b = PlateBorder;
            return plate = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(b, b, b, b));
        }

        /// <summary>
        /// A recessed well for sliced Images (the hand tray, gauge slots): dark face, shadow
        /// under the top and left lips, a light catch on the bottom and right. Grey; tint it.
        /// </summary>
        public static Sprite Inset()
        {
            if (inset != null) return inset;
            const int size = 40;
            var tex = NewTexture(size, size);
            tex.filterMode = FilterMode.Point;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int left = x, right = size - 1 - x, bottom = y, top = size - 1 - y;
                int d = Mathf.Min(Mathf.Min(left, right), Mathf.Min(bottom, top));
                bool upperLeft = Mathf.Min(left, top) <= Mathf.Min(right, bottom);
                float v = 0.5f + (Hash(x, y) - 0.5f) * 0.05f;
                if (d == 0) v = upperLeft ? 0.2f : 1f;            // outer lip: dark above, lit below
                else if (d == 1) v = 0.08f;
                else if (d <= 4 && upperLeft) v *= 0.45f + 0.14f * (d - 2);   // shadow cast into the well
                tex.SetPixel(x, y, new Color(v, v, v, 1f));
            }
            tex.Apply();
            float b = PlateBorder;
            return inset = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(b, b, b, b));
        }

        /// <summary>A strip of trim with a rivet every 32 pixels, for a tiled Image along a panel's edge. Grey; tint it.</summary>
        public static Sprite Rail()
        {
            if (rail != null) return rail;
            const int w = 32, h = 10;
            var tex = NewTexture(w, h);
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Repeat;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float v = y == 0 || y == h - 1 ? 0.12f : y == h - 2 ? 1f : y == 1 ? 0.4f : 0.72f;
                int rx = x - 16, ry = y - 4;
                if (Mathf.Abs(rx) <= 1 && ry >= 0 && ry <= 2) v = ry == 2 ? 1f : ry == 0 ? 0.3f : 0.55f;
                tex.SetPixel(x, y, new Color(v, v, v, 1f));
            }
            tex.Apply();
            return rail = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
        }

        static Texture2D NewTexture(int width, int height)
        {
            return new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
        }

        static Sprite ToSprite(Texture2D tex)
        {
            return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), tex.width);
        }
    }
}
