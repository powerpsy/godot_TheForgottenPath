using System.Collections.Generic;
using ArannaLike.Core;
using Godot;

namespace ArannaLike;

/// <summary>
/// Party status panel flush against the right edge of the screen. One block per member:
///   1. name + current/max health ("Aryn 120/120")
///   2. 3D portrait with the attack timer ring around it (one full turn = attack cooldown)
///   3. active status icons (weapon type; a green foot when the dash is ready)
///   4. a spacer before the next member
/// </summary>
public sealed partial class PartyPanel : CanvasLayer
{
    private const int PortraitSize = 56;
    private const int BlockWidth = 150;
    private const int NameHeight = 20;
    private const int StatusHeight = 30;
    private const int SpacerHeight = 14;
    private const int BlockHeight = NameHeight + PortraitSize + StatusHeight + SpacerHeight;
    private const int RightMargin = 4;

    private GameSession? _session;
    private readonly List<MemberRow> _rows = new();
    private Control _root = null!;
    private Control _list = null!;
    private int _builtCount = -1;

    private sealed class MemberRow
    {
        public int Entity;
        public RingDraw Ring = null!;
        public DashIcon DashIcon = null!;
        public Label Name = null!;
        public WeaponIcon Weapon = null!;
    }

    public static PartyPanel Create(GameSession session)
    {
        var panel = new PartyPanel { Name = "PartyPanel", Layer = 5 };
        panel._session = session;
        return panel;
    }

    public override void _Ready()
    {
        // Root fills the whole screen; its size is refreshed every frame from the visible
        // viewport rectangle (see _Process) so the panel always sits at the real right edge.
        _root = new Control { Name = "Root", MouseFilter = Control.MouseFilterEnum.Ignore };
        _root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _root.Size = GetViewport().GetVisibleRect().Size;
        AddChild(_root);

        _list = new Control
        {
            Name = "Rows",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Size = new Vector2(BlockWidth, BlockHeight * 4f),
        };
        _root.AddChild(_list);
    }

    public override void _Process(double delta)
    {
        if (_session == null)
        {
            return;
        }
        // Flush to the right edge of the visible viewport, recomputed every frame so window
        // resizes and the canvas_items stretch never move the panel away from the edge.
        Vector2 viewport = GetViewport().GetVisibleRect().Size;
        if (_root.Size != viewport)
        {
            _root.Size = viewport;
        }
        _list.Position = new Vector2(viewport.X - BlockWidth - RightMargin, 8f);

        var party = _session.GetPartyPanel();
        if (party.Count != _builtCount)
        {
            Rebuild(party);
        }
        for (int i = 0; i < party.Count && i < _rows.Count; i++)
        {
            var info = party[i];
            var row = _rows[i];
            row.Ring.Charge = info.AttackCharge;
            row.Ring.Dead = info.Dead;
            row.Ring.QueueRedraw();
            row.DashIcon.Visible = info.HasDash && info.DashCooldown <= 0f && !info.Dead;
            row.Name.Text = $"{info.Name} {Mathf.Ceil(info.HealthCurrent):0}/{Mathf.Ceil(info.HealthMax):0}";
            row.Name.Modulate = info.Dead ? new Color(0.85f, 0.3f, 0.3f, 0.95f) : new Color(1f, 1f, 1f, 0.95f);
            row.Weapon.Style = info.Style;
            row.Weapon.QueueRedraw();
        }
    }

    private void Rebuild(List<GameSession.PartyPanelInfo> party)
    {
        foreach (var child in _list.GetChildren())
        {
            child.QueueFree();
        }
        _rows.Clear();
        _builtCount = party.Count;

        for (int index = 0; index < party.Count; index++)
        {
            var info = party[index];
            var row = new MemberRow { Entity = info.Entity };

            var holder = new Control
            {
                Position = new Vector2(0f, index * BlockHeight),
                Size = new Vector2(BlockWidth, BlockHeight),
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            _list.AddChild(holder);

            // Line 1: "Name HP/HP".
            row.Name = new Label
            {
                Text = $"{info.Name} {Mathf.Ceil(info.HealthCurrent):0}/{Mathf.Ceil(info.HealthMax):0}",
                Position = new Vector2(0f, 0f),
                Size = new Vector2(BlockWidth, NameHeight),
                HorizontalAlignment = HorizontalAlignment.Right,
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Modulate = info.Dead ? new Color(0.85f, 0.3f, 0.3f, 0.95f) : new Color(1f, 1f, 1f, 0.95f),
            };
            row.Name.AddThemeFontSizeOverride("font_size", 13);
            holder.AddChild(row.Name);

            // Line 2: portrait + ring, right-aligned in the block.
            float portraitX = BlockWidth - PortraitSize;
            var portraitHolder = new Control
            {
                Position = new Vector2(portraitX, NameHeight),
                Size = new Vector2(PortraitSize, PortraitSize),
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            holder.AddChild(portraitHolder);
            BuildPortrait(portraitHolder, info);
            row.Ring = new RingDraw
            {
                Position = Vector2.Zero,
                Size = new Vector2(PortraitSize, PortraitSize),
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Charge = info.AttackCharge,
                Dead = info.Dead,
            };
            portraitHolder.AddChild(row.Ring);

            // Line 3: active statuses (weapon icon + dash foot), right-aligned.
            float statusY = NameHeight + PortraitSize + 2f;
            row.DashIcon = new DashIcon
            {
                Position = new Vector2(BlockWidth - 30f, statusY),
                Size = new Vector2(28f, 28f),
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Visible = info.HasDash && info.DashCooldown <= 0f && !info.Dead,
            };
            holder.AddChild(row.DashIcon);

            row.Weapon = new WeaponIcon
            {
                Position = new Vector2(BlockWidth - 64f, statusY),
                Size = new Vector2(28f, 28f),
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Style = info.Style,
            };
            holder.AddChild(row.Weapon);

            // Line 4 is a spacer (included in BlockHeight).

            _rows.Add(row);
        }
    }

    private static void BuildPortrait(Control parent, GameSession.PartyPanelInfo info)
    {
        // 3D portrait rendered in its own tiny world.
        var container = new SubViewportContainer
        {
            Stretch = true,
            Position = Vector2.Zero,
            Size = new Vector2(PortraitSize, PortraitSize),
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Name = $"Portrait_{info.Entity}",
        };
        parent.AddChild(container);

        var viewport = new SubViewport
        {
            Size = new Vector2I(PortraitSize, PortraitSize),
            OwnWorld3D = true,
            TransparentBg = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
            HandleInputLocally = false,
        };
        container.AddChild(viewport);

        viewport.AddChild(new DirectionalLight3D
        {
            RotationDegrees = new Vector3(-40f, -30f, 0f),
            LightEnergy = 2.0f,
        });
        viewport.AddChild(new DirectionalLight3D
        {
            RotationDegrees = new Vector3(-10f, 160f, 0f),
            LightEnergy = 0.9f,
        });
        viewport.AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color,
                BackgroundColor = new Color(0.12f, 0.14f, 0.18f),
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color(0.55f, 0.6f, 0.7f),
                AmbientLightEnergy = 0.9f,
            },
        });

        var camera = new Camera3D
        {
            Fov = 28f,
            Position = new Vector3(0f, 1.35f, 2.6f),
            Current = true,
        };
        viewport.AddChild(camera);
        camera.LookAt(new Vector3(0f, 1.0f, 0f));

        if (!string.IsNullOrEmpty(info.ModelPath) && ResourceLoader.Exists(info.ModelPath))
        {
            var scene = GD.Load<PackedScene>(info.ModelPath);
            var model = scene.Instantiate<Node3D>();
            viewport.AddChild(model);

            var animation = model.GetNodeOrNull<AnimationPlayer>("AnimationPlayer");
            if (animation != null && animation.HasAnimation("Idle"))
            {
                animation.Play("Idle");
                animation.Pause();
            }
        }
    }

    /// <summary>Draws the attack timer ring around the portrait; full ring (360°) = attack ready.</summary>
    public sealed partial class RingDraw : Control
    {
        public float Charge;
        public bool Dead;

        public override void _Draw()
        {
            Vector2 center = Size * 0.5f;
            float radius = Size.X * 0.5f - 3f;
            Color track = new(0.25f, 0.28f, 0.34f, 0.9f);
            DrawArc(center, radius, 0f, Mathf.Tau, 48, track, 4f, true);
            if (Dead)
            {
                DrawArc(center, radius, 0f, Mathf.Tau, 48, new Color(0.5f, 0.1f, 0.1f, 0.9f), 4f, true);
                return;
            }
            float sweep = Mathf.Tau * Mathf.Clamp(Charge, 0f, 1f);
            if (sweep > 0.001f)
            {
                Color color = Charge >= 0.999f ? new Color(1f, 0.85f, 0.3f) : new Color(0.95f, 0.45f, 0.2f);
                DrawArc(center, radius, -Mathf.Pi / 2f, -Mathf.Pi / 2f + sweep, 48, color, 4f, true);
            }
            DrawRect(new Rect2(Vector2.Zero, Size), new Color(0.55f, 0.6f, 0.7f, 0.9f), false, 2f);
        }
    }

    /// <summary>Small pictogram for the selected weapon type: sword (melee), arrow (ranged), star (magic).</summary>
    public sealed partial class WeaponIcon : Control
    {
        public AttackStyle Style;

        public override void _Draw()
        {
            Vector2 c = Size * 0.5f;
            Color color;
            switch (Style)
            {
                case AttackStyle.Ranged:
                    color = new Color(0.95f, 0.85f, 0.45f);
                    DrawLine(c + new Vector2(-9f, 9f), c + new Vector2(8f, -8f), color, 2.5f, true);
                    DrawLine(c + new Vector2(8f, -8f), c + new Vector2(8f, 0f), color, 2.5f, true);
                    DrawLine(c + new Vector2(8f, -8f), c + new Vector2(0f, -8f), color, 2.5f, true);
                    DrawLine(c + new Vector2(-9f, 9f), c + new Vector2(-3f, 9f), color, 2f, true);
                    DrawLine(c + new Vector2(-9f, 9f), c + new Vector2(-9f, 3f), color, 2f, true);
                    break;
                case AttackStyle.Magic:
                    color = new Color(0.75f, 0.55f, 1f);
                    DrawLine(c + new Vector2(0f, -11f), c + new Vector2(0f, 11f), color, 2.5f, true);
                    DrawLine(c + new Vector2(-11f, 0f), c + new Vector2(11f, 0f), color, 2.5f, true);
                    DrawLine(c + new Vector2(-6f, -6f), c + new Vector2(6f, 6f), color, 1.5f, true);
                    DrawLine(c + new Vector2(-6f, 6f), c + new Vector2(6f, -6f), color, 1.5f, true);
                    DrawCircle(c, 2.5f, color);
                    break;
                case AttackStyle.Nature:
                    // Green leaf: nature magic (regeneration).
                    color = new Color(0.45f, 0.95f, 0.55f);
                    DrawLine(c + new Vector2(-9f, 9f), c + new Vector2(7f, -7f), color, 2.5f, true);
                    DrawLine(c + new Vector2(7f, -7f), c + new Vector2(7f, 2f), color, 2f, true);
                    DrawLine(c + new Vector2(7f, -7f), c + new Vector2(-2f, -7f), color, 2f, true);
                    DrawLine(c + new Vector2(-5f, 5f), c + new Vector2(-1f, 8f), color, 1.5f, true);
                    DrawCircle(c + new Vector2(4f, 9f), 2f, color);
                    break;
                default:
                    color = new Color(0.8f, 0.85f, 0.95f);
                    DrawLine(c + new Vector2(-8f, 8f), c + new Vector2(8f, -8f), color, 3f, true);
                    DrawLine(c + new Vector2(4f, -6f), c + new Vector2(7f, -3f), color, 2f, true);
                    DrawLine(c + new Vector2(-6f, 6f), c + new Vector2(-9f, 9f), color, 2.5f, true);
                    break;
            }
        }
    }

    /// <summary>Small "foot" pictogram shown when the dash is ready.</summary>
    public sealed partial class DashIcon : Control
    {
        public override void _Draw()
        {
            Color color = new Color(0.55f, 0.9f, 0.55f);
            Vector2 c = Size * 0.5f;
            DrawCircle(c + new Vector2(-2f, 3f), 7f, color);
            DrawCircle(c + new Vector2(4f, -8f), 2.4f, color);
            DrawCircle(c + new Vector2(8f, -4f), 2.1f, color);
            DrawCircle(c + new Vector2(9.5f, 1f), 1.8f, color);
        }
    }
}
