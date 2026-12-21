using Godot;
using ArannaLike.Core;

namespace ArannaLike;

/// <summary>
/// Animation tuner settings: data/tuner.json saves the weapon placement (rotation, grip,
/// length) and the game applies the same values to the hero weapon (HeroVisual). This
/// test round-trips the settings file and checks the hero picks it up.
/// </summary>
public partial class TunerTest : Node3D
{
    private int _failures;

    public override void _Ready()
    {
        string path = ProjectSettings.GlobalizePath("res://data/tuner_test.json");

        // Round trip of the settings file.
        var saved = new TunerSettings();
        saved.Staff.RotX = 75f;
        saved.Staff.RotY = 10f;
        saved.Staff.RotZ = -5f;
        saved.Staff.Grip = 0.3f;
        saved.Staff.OffsetX = 0.05f;
        saved.Staff.OffsetY = -0.02f;
        saved.Staff.OffsetZ = 0.1f;
        saved.Enemy.Distance = 4.5f;
        saved.Enemy.Angle = 30f;
        saved.AttackLockout = 0.6f;
        TunerSettingsStore.Save(saved, path);
        bool loaded = TunerSettingsStore.Reload(path);
        Check("settings file loaded", loaded);
        Check("staff rotation round trip", TunerSettingsStore.Current.Staff.RotX == 75f && TunerSettingsStore.Current.Staff.RotY == 10f && TunerSettingsStore.Current.Staff.RotZ == -5f);
        Check("staff grip round trip", TunerSettingsStore.Current.Staff.Grip == 0.3f);
        Check("staff offset round trip", TunerSettingsStore.Current.Staff.OffsetX == 0.05f && TunerSettingsStore.Current.Staff.OffsetY == -0.02f && TunerSettingsStore.Current.Staff.OffsetZ == 0.1f);
        Check("enemy scenario round trip", TunerSettingsStore.Current.Enemy.Distance == 4.5f && TunerSettingsStore.Current.Enemy.Angle == 30f);
        Check("attack lockout round trip", TunerSettingsStore.Current.AttackLockout == 0.6f);

        // The hero visual applies the tuner placement to its weapon: rotate a staff.
        TunerSettingsStore.Current.Staff.RotX = 60f;
        TunerSettingsStore.Current.Staff.Grip = 0.4f;
        TunerSettingsStore.Current.Staff.OffsetX = 0.07f;
        TunerSettingsStore.Current.Staff.OffsetY = 0.03f;
        TunerSettingsStore.Current.Staff.OffsetZ = -0.02f;
        var hero = HeroVisual.Create(1, Colors.White, 1f, AttackStyle.Magic, false);
        AddChild(hero);
        var hand = hero.FindChild("HandRight", true, false) as Node3D;
        Check("hero has a hand attachment", hand != null);
        var weapon = hand?.GetChildCount() > 0 ? hand.GetChild(0) as Node3D : null;
        Check("hero has a weapon in the hand", weapon != null);
        Check($"weapon rotation follows tuner settings (is {weapon?.RotationDegrees})", weapon != null && Mathf.IsEqualApprox(weapon.RotationDegrees.X, 60f));
        Check($"weapon position follows tuner offsets (is {weapon?.Position})", weapon != null
            && Mathf.IsEqualApprox(weapon.Position.X, 0.07f)
            && Mathf.IsEqualApprox(weapon.Position.Y, 0.03f));

        // Live re-apply: change settings and call ReapplyWeaponPlacement.
        TunerSettingsStore.Current.Staff.RotX = 80f;
        hero.ReapplyWeaponPlacement();
        Check($"reapply updates the weapon rotation (is {weapon?.RotationDegrees})", weapon != null && Mathf.IsEqualApprox(weapon.RotationDegrees.X, 80f));

        RemoveChild(hero);
        hero.QueueFree();
        GD.Print(_failures == 0 ? "[tuner] OK" : $"[tuner] FAILED ({_failures})");
        _exitCode = _failures == 0 ? 0 : 1;
        _quitPending = true;
    }

    private bool _quitPending;
    private int _exitCode;
    private int _quitFrames;

    public override void _Process(double delta)
    {
        if (!_quitPending)
        {
            return;
        }
        _quitFrames++;
        if (_quitFrames == 3)
        {
            GetTree().Quit(_exitCode);
        }
    }

    private void Check(string what, bool ok)
    {
        GD.Print(ok ? $"[tuner] PASS {what}" : $"[tuner] FAIL {what}");
        if (!ok)
        {
            _failures++;
        }
    }
}
