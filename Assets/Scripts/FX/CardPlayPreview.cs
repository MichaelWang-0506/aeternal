using System.Text;
using TMPro;
using UnityEngine;
using Aeternal.Cards;
using Aeternal.Combat;
using Aeternal.Stats;
using Aeternal.UI;

namespace Aeternal.FX
{
    /// <summary>
    /// While a card in hand is under the mouse, draws on the battlefield what playing it would do
    /// (CardForecast): a ghost of the player on the square a move ends on, with a path to it and
    /// whether the enemy's attack lands there; the damage on the enemy and the stretch of its
    /// health bar that would go; what the player gains or pays; and terrain about to rise.
    /// Display only. Built by BattlefieldStyler; CardUI calls Show and Hide.
    /// </summary>
    public class CardPlayPreview : MonoBehaviour
    {
        const int StepCount = 4;
        const int GlowOrder = -3;    // on the tile face, under the characters
        const int GhostOrder = 3;    // just over the characters
        const int StepOrder = 16;    // over the enemy's attack chevrons
        const int TagOrder = 22;     // over everything else on the field
        const int ShadeOrder = 21;   // a dark patch behind text that lies over a character

        static CardPlayPreview instance;

        /// <summary>The forecast on screen, or null when no card is being previewed.</summary>
        public static CardForecast Current => instance != null && instance.shown ? instance.forecast : null;

        /// <summary>Previews a card for as long as its owner (the card in hand) lives or until Hide.</summary>
        public static void Show(Object owner, CardData card)
        {
            if (instance == null) return;
            instance.owner = owner;
            instance.card = card;
            instance.Refresh();
        }

        /// <summary>Ends the preview if it belongs to this owner.</summary>
        public static void Hide(Object owner)
        {
            if (instance == null || instance.owner != owner) return;
            instance.owner = null;
            instance.card = null;
            instance.Refresh();
        }

        BattlefieldStyle style;
        CombatManager combat;
        TerrainWalls walls;
        GameObject player, enemy;
        HealthComponent playerHealth, enemyHealth;
        SpriteRenderer playerBody, enemyBody;
        Vector3 centre;
        readonly SpriteRenderer[] tiles = new SpriteRenderer[4];
        readonly Transform[] squares = new Transform[4];

        SpriteRenderer ghost, glow;
        readonly SpriteRenderer[] steps = new SpriteRenderer[StepCount];
        TextMeshPro moveTag, enemyTag, selfTag;
        SpriteRenderer enemyShade, selfShade;
        float tileSize;

        Object owner;
        CardData card;
        CardForecast forecast;
        bool shown;
        readonly StringBuilder text = new StringBuilder();

        /// <summary>Builds the (hidden) preview layers for a fight. directionTiles: 0=Up, 1=Right, 2=Down, 3=Left.</summary>
        public static CardPlayPreview Create(Transform parent, BattlefieldStyle style, CombatManager combat,
            SpriteRenderer[] directionTiles, Vector3 centre, SpriteRenderer playerBody, SpriteRenderer enemyBody, TerrainWalls walls)
        {
            var preview = new GameObject("Card Play Preview").AddComponent<CardPlayPreview>();
            preview.transform.SetParent(parent, false);
            preview.style = style;
            preview.combat = combat;
            preview.walls = walls;
            preview.centre = centre;
            preview.playerBody = playerBody;
            preview.enemyBody = enemyBody;
            preview.playerHealth = combat.playerHealth;
            preview.player = combat.playerHealth.gameObject;
            preview.enemy = combat.enemy.gameObject;
            preview.enemyHealth = combat.enemy.GetComponent<HealthComponent>();
            var places = combat.playerVisualPositioner;
            preview.squares[0] = places.upPosition;
            preview.squares[1] = places.rightPosition;
            preview.squares[2] = places.downPosition;
            preview.squares[3] = places.leftPosition;
            for (int i = 0; i < 4; i++) preview.tiles[i] = directionTiles[i];
            preview.Build();
            instance = preview;
            return preview;
        }

        void OnDestroy()
        {
            if (instance == this) instance = null;
        }

        void Build()
        {
            var tile = tiles[0];
            float size = tile.bounds.size.x;
            glow = Layer("Landing Glow", ProceduralSprites.SoftEllipse(), GlowOrder);
            glow.transform.localScale = Vector3.one * size * 1.7f;
            ghost = Layer("Ghost", null, GhostOrder);
            for (int k = 0; k < StepCount; k++)
            {
                steps[k] = Layer("Step", ProceduralSprites.Chevron(), StepOrder);
                steps[k].transform.localScale = Vector3.one * size * style.previewStepSize;
            }
            tileSize = size;
            enemyShade = Layer("Enemy Forecast Shade", ProceduralSprites.SoftEllipse(), ShadeOrder);
            selfShade = Layer("Player Forecast Shade", ProceduralSprites.SoftEllipse(), ShadeOrder);
            moveTag = Tag("Move Verdict", size);
            enemyTag = Tag("Enemy Forecast", size);
            selfTag = Tag("Player Forecast", size);
        }

        SpriteRenderer Layer(string name, Sprite sprite, int order)
        {
            var sr = new GameObject(name, typeof(SpriteRenderer)).GetComponent<SpriteRenderer>();
            sr.transform.SetParent(transform, false);
            sr.sprite = sprite;
            sr.sortingLayerID = tiles[0].sortingLayerID;
            sr.sortingOrder = order;
            sr.enabled = false;
            return sr;
        }

        TextMeshPro Tag(string name, float size)
        {
            var tag = new GameObject(name, typeof(RectTransform)).AddComponent<TextMeshPro>();
            tag.transform.SetParent(transform, false);
            tag.rectTransform.sizeDelta = new Vector2(size * 3f, size * 1.6f);
            tag.alignment = TextAlignmentOptions.Center;
            tag.fontStyle = FontStyles.Bold;
            tag.fontSize = size * style.previewTextSize;
            tag.textWrappingMode = TextWrappingModes.NoWrap;
            tag.lineSpacing = -25f;
            tag.outlineWidth = 0.3f;
            tag.outlineColor = new Color32(0, 0, 0, 255);
            tag.color = Color.white;
            tag.sortingLayerID = tiles[0].sortingLayerID;
            tag.sortingOrder = TagOrder;
            tag.enabled = false;
            return tag;
        }

        void Update() => Refresh();

        void Refresh()
        {
            // Unity's null: a card destroyed when it was played no longer owns the preview.
            bool show = card != null && owner != null && !combat.IsGameOver
                        && combat.turnManager.currentState == TurnState.PlayerPhase;
            if (!show)
            {
                if (shown) Clear();
                return;
            }
            shown = true;
            forecast = CardForecast.For(card, player, enemy, BattlefieldTerrain.Current);
            Draw(forecast);
        }

        void Clear()
        {
            shown = false;
            forecast = null;
            ghost.enabled = glow.enabled = false;
            foreach (var step in steps) step.enabled = false;
            moveTag.enabled = enemyTag.enabled = selfTag.enabled = false;
            enemyShade.enabled = selfShade.enabled = false;
            walls.SetGhost(-1);
            Forecast(enemyHealth, 0);
            Forecast(playerHealth, 0);
        }

        static void Forecast(HealthComponent health, int loss)
        {
            var hud = CharacterHUD.For(health);
            if (hud != null) hud.SetForecast(loss);
        }

        void Draw(CardForecast f)
        {
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * style.previewPulseSpeed * Mathf.PI * 2f);
            var playerBounds = playerBody.bounds;

            if (!f.Playable)
            {
                ghost.enabled = glow.enabled = false;
                foreach (var step in steps) step.enabled = false;
                moveTag.enabled = enemyTag.enabled = false;
                enemyShade.enabled = false;
                walls.SetGhost(-1);
                Forecast(enemyHealth, 0);
                Forecast(playerHealth, 0);
                Say(selfTag, selfShade, Paint(f.canAct ? "NOT ENOUGH AP" : "STUNNED", style.previewWarnColor),
                    new Vector3(playerBounds.center.x, playerBounds.center.y + playerBounds.extents.y * 0.3f, 0f));
                return;
            }

            // Where the enemy's attack leaves the player after this card.
            var verdictColor = !f.attacked ? style.previewSafeColor : f.incoming > 0 ? style.previewDangerColor : style.previewWarnColor;
            string verdict = f.inevitable ? "INEVITABLE" : !f.attacked ? "SAFE" : f.incoming <= 0 ? "NO DAMAGE" : f.tracked ? $"TRACKED -{f.incoming}" : $"HIT -{f.incoming}";

            bool moves = f.Moves && f.fromSquare >= 0 && f.toSquare >= 0;
            ghost.enabled = glow.enabled = moves;
            foreach (var step in steps) step.enabled = moves;
            if (moves)
            {
                var landing = tiles[f.toSquare].bounds;
                ghost.sprite = playerBody.sprite;
                ghost.flipX = playerBody.flipX;
                ghost.transform.localScale = playerBody.transform.lossyScale;
                ghost.transform.position = playerBody.transform.position + squares[f.toSquare].position - squares[f.fromSquare].position;
                var tint = Color.Lerp(Color.white, verdictColor, 0.3f);
                tint.a = Mathf.Lerp(0.6f, 0.9f, pulse);
                ghost.color = tint;

                glow.transform.position = landing.center;
                var light = verdictColor;
                light.a = Mathf.Lerp(0.35f, 0.7f, pulse);
                glow.color = light;

                DrawPath(tiles[f.fromSquare].bounds.center, landing.center, (f.toSquare - f.fromSquare + 4) % 4 == 2, verdictColor);
                Say(moveTag, null, Paint(verdict, verdictColor), new Vector3(landing.center.x, landing.min.y + landing.size.y * 0.14f, 0f));
            }
            else moveTag.enabled = false;

            walls.SetGhost(f.wallSquare);

            // On the enemy: the damage, big, then whatever else lands on it.
            text.Clear();
            if (f.enemyHealthLoss > 0) Line($"<size=150%>-{f.enemyHealthLoss}</size>", style.previewDamageColor);
            if (f.enemyShieldLoss > 0) Line($"-{f.enemyShieldLoss} SHIELD", style.shieldBarColor);
            if (f.enemyDies) Line("KILL", style.previewWarnColor);
            foreach (string note in f.enemyNotes) Line($"<size=75%>{note}</size>", style.previewNoteColor);
            var enemyBounds = enemyBody.bounds;
            Say(enemyTag, enemyShade, text.ToString(), new Vector3(enemyBounds.center.x, enemyBounds.center.y + enemyBounds.extents.y * 0.25f, 0f));
            Forecast(enemyHealth, f.enemyHealthLoss);

            // On the player: what the card costs and gives, and the attack's outcome if the card changes it.
            text.Clear();
            if (f.selfHealthLoss > 0) Line($"-{f.selfHealthLoss} HP", style.previewDangerColor);
            if (f.heal > 0) Line($"+{f.heal} HP", style.previewSafeColor);
            if (f.shield > 0) Line($"+{f.shield} SHIELD", style.shieldBarColor);
            foreach (string note in f.selfNotes) Line($"<size=75%>{note}</size>", style.previewNoteColor);
            if (!moves && f.moveBlocked) Line("MOVE BLOCKED", style.previewWarnColor);
            bool defends = !moves && f.attacked && (f.shield > 0 || f.givesDodge || (f.inevitable && f.selfNotes.Contains("DODGE HAS NO EFFECT")));
            if (defends) Line(verdict, verdictColor);
            Say(selfTag, selfShade, text.ToString(), new Vector3(playerBounds.center.x, playerBounds.center.y + playerBounds.extents.y * 0.3f, 0f));
            Forecast(playerHealth, f.selfHealthLoss + (moves || defends ? f.incoming : 0));
        }

        /// <summary>
        /// Chevrons marching from one square to another: round the outside for a step to a
        /// neighbouring square, in an arc past the enemy for a leap to the far side.
        /// </summary>
        void DrawPath(Vector3 from, Vector3 to, bool leap, Color color)
        {
            Vector3 middle = (from + to) * 0.5f;
            Vector3 along = to - from;
            Vector3 control = leap
                ? centre + new Vector3(-along.y, along.x, 0f).normalized * along.magnitude * 0.45f
                : centre + (middle - centre) * 2.1f;
            float march = Mathf.Repeat(Time.time * style.intentMarchSpeed, 1f);
            for (int k = 0; k < StepCount; k++)
            {
                // Kept off the two squares' middles, where the characters stand.
                float u = Mathf.Lerp(0.14f, 0.86f, (k + march) / StepCount);
                float v = 1f - u;
                Vector3 point = v * v * from + 2f * v * u * control + u * u * to;
                Vector3 heading = 2f * v * (control - from) + 2f * u * (to - control);
                steps[k].transform.position = point;
                steps[k].transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(heading.y, heading.x) * Mathf.Rad2Deg - 90f);   // the art points up
                var c = color;
                c.a = Mathf.Sin((k + march) / StepCount * Mathf.PI);
                steps[k].color = c;
            }
        }

        void Line(string line, Color color)
        {
            if (text.Length > 0) text.Append('\n');
            text.Append(Paint(line, color));
        }

        static string Paint(string line, Color color) => $"<color=#{ColorUtility.ToHtmlStringRGB(color)}>{line}</color>";

        /// <summary>Shows text at a place (hidden when empty), with a dark patch behind it sized to its lines.</summary>
        void Say(TextMeshPro tag, SpriteRenderer shade, string content, Vector3 position)
        {
            bool any = !string.IsNullOrEmpty(content);
            tag.enabled = any;
            if (shade != null) shade.enabled = any;
            if (!any) return;
            if (tag.text != content) tag.text = content;
            tag.transform.position = position;
            if (shade == null) return;
            int lines = 1;
            foreach (char c in content) if (c == '\n') lines++;
            shade.transform.position = position;
            shade.transform.localScale = new Vector3(tileSize * 2.3f, tileSize * (0.55f + 0.42f * lines), 1f);
            shade.color = new Color(0f, 0f, 0f, 0.72f);
        }
    }
}
