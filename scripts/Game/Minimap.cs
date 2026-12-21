using System;
using System.Collections.Generic;
using ArannaLike.Core;
using Godot;

namespace ArannaLike;

/// <summary>
/// Translucent minimap in the bottom-right corner: a small top-down picture of the campaign
/// grid (grass, trees, paths, river, fields) with the party (blue) and enemies (red) as
/// moving dots. Rebuilt when the level changes and redrawn as the entities move.
/// </summary>
public sealed partial class Minimap : CanvasLayer
{
    private const float Margin = 8f;
    private const float MapWidth = 230f;
    private const float MapHeight = 172f;

    /// <summary>Panel alpha (0 = invisible, 1 = opaque) and map image alpha.</summary>
    public const float PanelAlpha = 0.55f;
    public const float MapAlpha = 0.82f;

    private static readonly Dictionary<char, Color> TileColors = new()
    {
        ['.'] = new Color(0.42f, 0.62f, 0.36f),
        ['T'] = new Color(0.16f, 0.36f, 0.18f),
        ['P'] = new Color(0.78f, 0.68f, 0.5f),
        ['~'] = new Color(0.25f, 0.45f, 0.75f),
        ['='] = new Color(0.6f, 0.42f, 0.25f),
        ['f'] = new Color(0.55f, 0.6f, 0.35f),
        ['C'] = new Color(0.75f, 0.7f, 0.3f),
        ['F'] = new Color(0.7f, 0.45f, 0.6f),
        ['S'] = new Color(0.8f, 0.8f, 0.8f),
    };

    private GameSession? _session;
    private MinimapView _view = null!;

    /// <summary>Camera yaw (radians): the minimap rotates so the camera's forward is up.</summary>
    public float CameraYaw
    {
        get => _view?.CameraYaw ?? 0f;
        set
        {
            if (_view != null)
            {
                _view.CameraYaw = value;
            }
        }
    }

    public static Minimap Create(GameSession session)
    {
        return new Minimap { Name = "Minimap", Layer = 4, _session = session };
    }

    public override void _Ready()
    {
        var root = new Control { Name = "Root", MouseFilter = Control.MouseFilterEnum.Ignore };
        root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        AddChild(root);
        _view = new MinimapView
        {
            Name = "View",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Session = _session,
            ClipContents = true,
        };
        root.AddChild(_view);
    }

    /// <summary>Custom-drawn map: texture for the terrain, dots for living entities.</summary>
    public sealed partial class MinimapView : Control
    {
        public GameSession? Session;

        /// <summary>Camera yaw (radians). The map is rotated by this angle so camera forward = up.</summary>
        public float CameraYaw;

        private LevelDefinition? _textureLevel;
        private ImageTexture? _texture;
        private int _mapWidth;
        private int _mapHeight;

        /// <summary>Scale that guarantees the rotated map always covers the panel (its diagonal).</summary>
        private static float CoverScale => Mathf.Sqrt(MapWidth * MapWidth + MapHeight * MapHeight) / Mathf.Min(MapWidth, MapHeight);

        public override void _Process(double delta)
        {
            Vector2 viewport = GetViewport().GetVisibleRect().Size;
            Size = new Vector2(MapWidth, MapHeight);
            Position = new Vector2(viewport.X - MapWidth - Margin, viewport.Y - MapHeight - Margin);
            QueueRedraw();
        }

        public override void _Draw()
        {
            if (Session == null)
            {
                return;
            }
            // Translucent background behind the map for readability over the world.
            DrawRect(new Rect2(0f, 0f, MapWidth, MapHeight), new Color(0.05f, 0.07f, 0.09f, PanelAlpha));

            LevelDefinition? level = Session.Level;
            if (level == null || level.Width <= 0 || level.Height <= 0)
            {
                DrawRect(new Rect2(0f, 0f, MapWidth, MapHeight), new Color(1f, 1f, 1f, 0.25f), false, 1.5f);
                return;
            }
            if (!ReferenceEquals(level, _textureLevel) || _texture == null)
            {
                BuildTexture(level);
            }

            Vector2 center = new Vector2(MapWidth, MapHeight) * 0.5f;
            float cover = CoverScale;
            // The hero (light blue dot) is the centre of the minimap: its world position is
            // pinned to the centre of the panel, the map slides underneath it.
            Vector3 heroPos = Session.GetPlayerPosition();
            float mapScale = Mathf.Min(MapWidth / level.Width, MapHeight / level.Height);
            Vector2 worldToMap(float x, float z) => new Vector2(
                (x / level.TileSize + level.Width * 0.5f) * mapScale,
                (z / level.TileSize + level.Height * 0.5f) * mapScale);
            Vector2 heroMap = worldToMap(heroPos.X, heroPos.Z);
            var worldSize = new Vector2(level.Width * mapScale, level.Height * mapScale);
            // World -> screen: rotate + cover-scale around the hero, which sits at the centre.
            Vector2 ToScreen(float x, float z) => center + (worldToMap(x, z) - heroMap).Rotated(CameraYaw) * cover;

            // The map texture is drawn larger than the panel (cover scale) so it always fills
            // the panel whatever its rotation; ClipContents clips it to the panel.
            if (_texture != null)
            {
                // Centre the texture on the hero: local (0,0) is the hero-map point, so the
                // texture rect spans -heroMap .. worldSize - heroMap in map units.
                DrawSetTransform(center, CameraYaw, new Vector2(cover, cover));
                DrawTextureRect(_texture,
                    new Rect2(-heroMap.X, -heroMap.Y, worldSize.X, worldSize.Y), false, new Color(1f, 1f, 1f, MapAlpha));
                DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
            }

            // Enemies: red dots (only living ones).
            foreach (var (entity, _) in Session.World.Query<EnemyTag>())
            {
                if (Session.World.TryGet<Health>(entity, out var health) && health.Dead)
                {
                    continue;
                }
                if (Session.World.TryGet<Position>(entity, out var pos))
                {
                    DrawCircle(ToScreen(pos.X, pos.Z), 2.4f, new Color(0.95f, 0.25f, 0.2f, 0.95f));
                }
            }
            // Party: blue dots, the player is the brighter/larger one (at the centre).
            foreach (var (entity, member) in Session.World.Query<PartyMember>())
            {
                if (Session.World.TryGet<Health>(entity, out var health) && health.Dead)
                {
                    continue;
                }
                if (Session.World.TryGet<Position>(entity, out var pos))
                {
                    Vector2 p = ToScreen(pos.X, pos.Z);
                    bool isPlayer = member.Slot == 0 || Session.World.Has<PlayerTag>(entity);
                    DrawCircle(p, isPlayer ? 3.6f : 2.8f, isPlayer ? new Color(0.45f, 0.85f, 1f) : new Color(0.35f, 0.6f, 0.95f));
                }
            }

            // Border on top of the clipped map.
            DrawRect(new Rect2(0f, 0f, MapWidth, MapHeight), new Color(1f, 1f, 1f, 0.25f), false, 1.5f);
        }

        private void BuildTexture(LevelDefinition level)
        {
            var image = Image.CreateEmpty(level.Width, level.Height, false, Image.Format.Rgba8);
            for (int row = 0; row < level.Height; row++)
            {
                for (int col = 0; col < level.Width; col++)
                {
                    char ch = level.Tile(col, row);
                    Color color = TileColors.TryGetValue(ch, out var c) ? c : TileColors['.'];
                    image.SetPixel(col, row, color);
                }
            }
            _texture = ImageTexture.CreateFromImage(image);
            _textureLevel = level;
            _mapWidth = level.Width;
            _mapHeight = level.Height;
        }
    }
}
