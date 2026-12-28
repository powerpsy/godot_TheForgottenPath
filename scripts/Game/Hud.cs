using ArannaLike.Core;
using Godot;

namespace ArannaLike;

/// <summary>Minimal HUD: player health/XP, wave, enemy count, target, controls.</summary>
public sealed partial class Hud : CanvasLayer
{
    private GameSession? _session;
    private Label _status = null!;
    private Label _help = null!;
    private Label _message = null!;
    private Label _wave = null!;
    private Label _dash = null!;
    private ProgressBar _healthBar = null!;
    private ProgressBar _xpBar = null!;

    public static Hud Create(GameSession session)
    {
        var hud = new Hud { Name = "Hud" };
        hud._session = session;
        return hud;
    }

    public override void _Ready()
    {
        // Ignore mouse so clicks pass through to the game (target picking in Main).
        var root = new Control { Name = "Root", MouseFilter = Control.MouseFilterEnum.Ignore };
        root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(root);

        var panel = new PanelContainer
        {
            Position = new Vector2(16f, 16f),
            SelfModulate = new Color(1f, 1f, 1f, 0.94f),
        };
        var vbox = new VBoxContainer { CustomMinimumSize = new Vector2(330f, 0f) };
        vbox.AddThemeConstantOverride("separation", 6);
        panel.AddChild(vbox);
        root.AddChild(panel);

        _status = new Label { Name = "Status" };
        vbox.AddChild(_status);

        _healthBar = new ProgressBar
        {
            Name = "Health",
            CustomMinimumSize = new Vector2(330f, 22f),
            ShowPercentage = true,
            MaxValue = 100,
            Value = 100,
        };
        vbox.AddChild(_healthBar);

        _xpBar = new ProgressBar
        {
            Name = "Experience",
            CustomMinimumSize = new Vector2(330f, 14f),
            ShowPercentage = false,
            MaxValue = 50,
            Value = 0,
        };
        vbox.AddChild(_xpBar);

        _wave = new Label { Name = "Wave" };
        vbox.AddChild(_wave);

        _dash = new Label { Name = "Dash" };
        vbox.AddChild(_dash);

        _help = new Label
        {
            Name = "Help",
            Text = "ZQSD/WASD move · SPACE dash · Q/E orbit · +/- zoom · wheel zoom\nTAB inventory/pause (ESC close) · Left-click an enemy to lock · R restart\n1/2/3/4 party: melee · ranged · mage · nature · § speed x1 → x2",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        vbox.AddChild(_help);

        _message = new Label
        {
            Name = "Message",
            Text = "",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Modulate = new Color(1f, 0.9f, 0.4f),
        };
        _message.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
        _message.Position = new Vector2(0f, 80f);
        root.AddChild(_message);
    }

    public override void _Process(double delta)
    {
        if (_session == null)
        {
            return;
        }

        if (_session.TryGetHealth(_session.PlayerEntityId, out var health))
        {
            _healthBar.MaxValue = health.Max;
            _healthBar.Value = health.Current;
        }

        string text;
        int enemies = _session.CountAliveEnemies();
        string targetName = "-";
        bool inCombat = false;
        if (_session.TryGetAggro(_session.PlayerEntityId, out var aggro)
            && aggro.Target != 0
            && _session.TryGetHealth(aggro.Target, out var targetHealth))
        {
            targetName = $"{targetHealth.Current:0}/{targetHealth.Max:0}";
            inCombat = _session.PlayerInCombat;
        }

        if (_session.TryGetProgression(_session.PlayerEntityId, out var progression))
        {
            _xpBar.MaxValue = progression.ExperienceToNext;
            _xpBar.Value = progression.Experience;
            text = $"Level {progression.Level}  ·  XP {progression.Experience}/{progression.ExperienceToNext}\n"
                   + $"Enemies alive: {enemies}  ·  Target: {targetName}";
            if (progression.UnspentAttributePoints > 0 || progression.UnspentSkillPoints > 0)
            {
                text += $"  ·  TAB to spend {progression.UnspentAttributePoints}A/{progression.UnspentSkillPoints}S";
            }
        }
        else
        {
            text = $"Enemies alive: {enemies}  ·  Target: {targetName}";
        }
        _status.Text = text;
        _wave.Text = $"Wave {_session.Wave}" + (inCombat ? "   ·   IN COMBAT" : "")
                     + $"   ·   Speed {GameSpeedStore.Speed.Label} ({GameSpeed.PercentLabel(GameSpeedStore.Factor)})";
        float dashCooldown = _session.PlayerDashCooldown;
        _dash.Text = dashCooldown <= 0f
            ? "Dash: READY (SPACE)"
            : $"Dash cooldown: {dashCooldown:0.0}s";

        if (_session.GameOver)
        {
            _message.Text = "You fell. Press R to restart.";
        }
        else if (_session.WaveCleared)
        {
            _message.Text = $"Wave {_session.Wave} cleared!";
        }
        else
        {
            _message.Text = "";
        }
    }

    public void SetHelp(string text) => _help.Text = text;
}
