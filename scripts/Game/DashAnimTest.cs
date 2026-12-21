using Godot;
using ArannaLike.Core;

namespace ArannaLike;

/// <summary>Checks the dash plays its own animation instead of just speeding up running.</summary>
public partial class DashAnimTest : Node3D
{
    private int _failures;

    public override void _Ready()
    {
        var hero = HeroVisual.Create(1, Colors.White, 1f, AttackStyle.Melee, false);
        AddChild(hero);
        var anim = hero.FindChild("AnimationPlayer", true, false) as AnimationPlayer;
        Check("animation player", anim != null);
        Check("Roll clip available", anim != null && anim.HasAnimation("Roll"));

        // Normal running.
        hero.Sync(new Position(0f, 0f, 0f), 0f, 100f, 100f, false, moving: true, attacking: false, dashing: false, 0.016f);
        Check($"run clip playing (is {anim?.CurrentAnimation})", anim != null && anim.CurrentAnimation == "Jog_Fwd");

        // Dashing: the Roll animation plays, sped up to fit the dash.
        hero.Sync(new Position(0f, 0f, 0f), 0f, 100f, 100f, false, moving: true, attacking: false, dashing: true, 0.016f);
        Check($"dash plays Roll (is {anim?.CurrentAnimation})", anim != null && anim.CurrentAnimation == "Roll");
        Check($"dash speed scale > 1 (is {anim?.SpeedScale:0.0})", anim != null && anim.SpeedScale > 2f);

        // Dash over, still moving: back to running.
        hero.Sync(new Position(0f, 0f, 0f), 0f, 100f, 100f, false, moving: true, attacking: false, dashing: false, 0.016f);
        Check($"back to run after dash (is {anim?.CurrentAnimation})", anim != null && anim.CurrentAnimation == "Jog_Fwd");
        Check("run speed restored", anim != null && anim.SpeedScale < 2f);

        // Dashing while standing still also plays the roll.
        hero.Sync(new Position(0f, 0f, 0f), 0f, 100f, 100f, false, moving: false, attacking: false, dashing: true, 0.016f);
        Check($"dash while idle plays Roll (is {anim?.CurrentAnimation})", anim != null && anim.CurrentAnimation == "Roll");

        GD.Print(_failures == 0 ? "[dashanim] OK" : $"[dashanim] FAILED ({_failures})");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void Check(string what, bool ok)
    {
        GD.Print(ok ? $"[dashanim] PASS {what}" : $"[dashanim] FAIL {what}");
        if (!ok)
        {
            _failures++;
        }
    }
}
