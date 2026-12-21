using System;
using System.Collections.Generic;
using ArannaLike.Core;
using Godot;

namespace ArannaLike;

/// <summary>
/// Overlap screen (TAB): pauses the game and shows the party inventory. Each character can
/// switch attack style (melee / ranged / magic) and spend level-up points:
/// 1 attribute point + 1 skill point per level.
/// </summary>
public sealed partial class InventoryScreen : CanvasLayer
{
    private GameSession? _session;
    private Control _root = null!;
    private Label _title = null!;
    private Label _points = null!;
    private VBoxContainer _membersBox = null!;
    private int _selectedMember = 0;
    private readonly List<int> _party = new();

    public bool IsOpen => _root.Visible;

    public static InventoryScreen Create(GameSession session)
    {
        var screen = new InventoryScreen { Name = "InventoryScreen", Layer = 20 };
        screen._session = session;
        return screen;
    }

    public override void _Ready()
    {
        _root = new Control { Name = "Root", MouseFilter = Control.MouseFilterEnum.Stop };
        _root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_root);

        var dim = new ColorRect { Color = new Color(0.02f, 0.03f, 0.05f, 0.72f) };
        dim.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(dim);

        var panel = new PanelContainer { Position = new Vector2(80f, 60f), CustomMinimumSize = new Vector2(980f, 600f) };
        _root.AddChild(panel);

        var margin = new MarginContainer { CustomMinimumSize = new Vector2(960f, 580f) };
        margin.AddThemeConstantOverride("margin_left", 20);
        margin.AddThemeConstantOverride("margin_right", 20);
        margin.AddThemeConstantOverride("margin_top", 16);
        margin.AddThemeConstantOverride("margin_bottom", 16);
        panel.AddChild(margin);

        var outer = new VBoxContainer();
        outer.AddThemeConstantOverride("separation", 10);
        margin.AddChild(outer);

        _title = new Label { Text = "INVENTORY — PAUSED", HorizontalAlignment = HorizontalAlignment.Center };
        outer.AddChild(_title);

        _points = new Label { Name = "Points" };
        outer.AddChild(_points);

        var split = new HBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        split.AddThemeConstantOverride("separation", 24);
        outer.AddChild(split);

        var left = new VBoxContainer { CustomMinimumSize = new Vector2(260f, 0f) };
        split.AddChild(left);
        _membersBox = new VBoxContainer();
        left.AddChild(_membersBox);

        var hint = new Label
        {
            Text = "TAB or ESC: close\nClick a member, then spend points.",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        left.AddChild(hint);

        _content = new VBoxContainer { Name = "Content", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        split.AddChild(_content);

        _root.Visible = false;
    }

    private VBoxContainer _content = null!;

    /// <summary>Party entities ordered by slot.</summary>
    private List<int> Party()
    {
        _party.Clear();
        if (_session == null)
        {
            return _party;
        }
        foreach (var (entity, member) in _session.World.Query<PartyMember>())
        {
            _party.Add(entity);
        }
        _party.Sort((a, b) =>
        {
            int sa = _session.World.Get<PartyMember>(a).Slot;
            int sb = _session.World.Get<PartyMember>(b).Slot;
            return sa.CompareTo(sb);
        });
        return _party;
    }

    public void Open()
    {
        _root.Visible = true;
        _selectedMember = 0;
        Rebuild();
    }

    public void Close() => _root.Visible = false;

    public void Toggle()
    {
        if (IsOpen)
        {
            Close();
        }
        else
        {
            Open();
        }
    }

    private void Rebuild()
    {
        if (_session == null)
        {
            return;
        }
        foreach (var childNode in _membersBox.GetChildren())
        {
            childNode.QueueFree();
        }
        foreach (var child in _content.GetChildren())
        {
            child.QueueFree();
        }

        var party = Party();
        if (party.Count == 0)
        {
            return;
        }
        if (_selectedMember >= party.Count)
        {
            _selectedMember = 0;
        }

        for (int i = 0; i < party.Count; i++)
        {
            int entity = party[i];
            string name = _session.World.Get<DisplayName>(entity).Value;
            var button = new Button
            {
                Text = name,
                ToggleMode = true,
                ButtonPressed = i == _selectedMember,
                CustomMinimumSize = new Vector2(240f, 44f),
            };
            int captured = i;
            button.Pressed += () =>
            {
                _selectedMember = captured;
                Rebuild();
            };
            _membersBox.AddChild(button);
        }

        BuildCharacter(party[_selectedMember]);
    }

    private void BuildCharacter(int entity)
    {
        if (_session == null)
        {
            return;
        }
        var world = _session.World;
        if (!world.TryGet<Progression>(entity, out var progression)
            || !world.TryGet<Attributes>(entity, out var attributes)
            || !world.TryGet<Skills>(entity, out var skills)
            || !world.TryGet<AttackStyleComponent>(entity, out var style)
            || !world.TryGet<DisplayName>(entity, out var name))
        {
            return;
        }

        _content.AddChild(new Label
        {
            Text = $"{name.Value} — Level {progression.Level}  (XP {progression.Experience}/{progression.ExperienceToNext})",
        });
        _points.Text = $"Points to spend: {progression.UnspentAttributePoints} attribute, {progression.UnspentSkillPoints} skill";

        // Attack style selector.
        var styleRow = new HBoxContainer();
        _content.AddChild(new Label { Text = "Attack style" });
        _content.AddChild(styleRow);
        AddStyleButton(styleRow, entity, AttackStyle.Melee, "Melee", style.Style);
        AddStyleButton(styleRow, entity, AttackStyle.Ranged, "Ranged", style.Style);
        AddStyleButton(styleRow, entity, AttackStyle.Magic, "Magic", style.Style);
        AddStyleButton(styleRow, entity, AttackStyle.Nature, "Nature", style.Style);

        if (world.TryGet<MeleeAttack>(entity, out var attack))
        {
            _content.AddChild(new Label
            {
                Text = $"Current attack: {style.Style}  ·  damage {attack.DamageMin:0}-{attack.DamageMax:0}  ·  range {attack.Range:0.0} m  ·  cooldown {attack.Cooldown:0.00} s",
            });
        }

        // Attributes.
        _content.AddChild(new Label { Text = "Attributes" });
        AddStatRow("Strength", attributes.Strength, () => SpendAttribute(entity, AttributeKind.Strength), progression.UnspentAttributePoints > 0);
        AddStatRow("Dexterity", attributes.Dexterity, () => SpendAttribute(entity, AttributeKind.Dexterity), progression.UnspentAttributePoints > 0);
        AddStatRow("Intelligence", attributes.Intelligence, () => SpendAttribute(entity, AttributeKind.Intelligence), progression.UnspentAttributePoints > 0);
        AddStatRow("Movement speed", attributes.MovementSpeed, () => SpendAttribute(entity, AttributeKind.MovementSpeed), progression.UnspentAttributePoints > 0);
        _content.AddChild(new Label
        {
            Text = $"  → {CharacterRules.MoveSpeed(attributes):0.00} m/s (base {CharacterRules.BaseMoveSpeed:0.0} + {CharacterRules.MovementSpeedPerPoint:0.00} per point)",
        });

        // Skills.
        _content.AddChild(new Label { Text = "Skills" });
        AddStatRow("Melee", skills.Melee, () => SpendSkill(entity, SkillKind.Melee), progression.UnspentSkillPoints > 0);
        AddStatRow("Ranged", skills.Ranged, () => SpendSkill(entity, SkillKind.Ranged), progression.UnspentSkillPoints > 0);
        AddStatRow("Damage dealt", skills.DamageDealt, () => SpendSkill(entity, SkillKind.DamageDealt), progression.UnspentSkillPoints > 0);
        AddStatRow("Armor", skills.Armor, () => SpendSkill(entity, SkillKind.Armor), progression.UnspentSkillPoints > 0);
        AddStatRow("Nature magic", skills.NatureMagic, () => SpendSkill(entity, SkillKind.NatureMagic), progression.UnspentSkillPoints > 0);
        AddStatRow("Attack magic", skills.AttackMagic, () => SpendSkill(entity, SkillKind.AttackMagic), progression.UnspentSkillPoints > 0);
    }

    private void AddStyleButton(HBoxContainer row, int entity, AttackStyle style, string label, AttackStyle current)
    {
        var button = new Button
        {
            Text = style == current ? $"[{label}]" : label,
            ToggleMode = false,
            CustomMinimumSize = new Vector2(130f, 40f),
        };
        button.Pressed += () =>
        {
            _session?.SetAttackStyle(entity, style);
            Rebuild();
        };
        row.AddChild(button);
    }

    private void AddStatRow(string label, int value, Action spend, bool enabled)
    {
        var row = new HBoxContainer();
        row.AddChild(new Label { Text = label, CustomMinimumSize = new Vector2(220f, 0f) });
        row.AddChild(new Label { Text = value.ToString(), CustomMinimumSize = new Vector2(60f, 0f) });
        var plus = new Button
        {
            Text = "+",
            Disabled = !enabled,
            CustomMinimumSize = new Vector2(44f, 34f),
        };
        plus.Pressed += () =>
        {
            spend();
            Rebuild();
        };
        row.AddChild(plus);
        _content.AddChild(row);
    }

    private void SpendAttribute(int entity, AttributeKind kind)
    {
        if (_session == null)
        {
            return;
        }
        _session.SpendAttribute(entity, kind);
    }

    private void SpendSkill(int entity, SkillKind kind)
    {
        if (_session == null)
        {
            return;
        }
        _session.SpendSkill(entity, kind);
    }
}
