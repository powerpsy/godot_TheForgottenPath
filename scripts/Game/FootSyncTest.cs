using Godot;
using ArannaLike.Core;

namespace ArannaLike;

/// <summary>
/// Foot-plant sync: the run clip is played at the real ground speed divided by the clip's
/// implied ground speed (measured ~6.76 m/s at Peasant scale 1.16), and the MovementSpeed
/// character attribute drives that ground speed.
/// </summary>
public partial class FootSyncTest : Node3D
{
    private int _failures;

    public override void _Ready()
    {
        var hero = HeroVisual.Create(1, Colors.White, 1f, AttackStyle.Melee, false);
        AddChild(hero);
        var anim = hero.FindChild("AnimationPlayer", true, false) as AnimationPlayer;
        Check("animation player", anim != null);

        // Moving at the clip's own ground speed (6.76 m/s at scale 1.16): speed scale = 1.
        hero.Sync(new Position(0f, 0f, 0f), 0f, 100f, 100f, false, moving: true, attacking: false, dashing: false, 0.016f, 6.76f);
        Check($"at clip ground speed, run plays x1 (is {anim?.SpeedScale:0.00})", anim != null && Mathf.Abs(anim.SpeedScale - 1.0f) < 0.02f);

        // Half speed: half playback rate.
        hero.Sync(new Position(0f, 0f, 0f), 0f, 100f, 100f, false, moving: true, attacking: false, dashing: false, 0.016f, 3.38f);
        Check($"at half speed, run plays x0.5 (is {anim?.SpeedScale:0.00})", anim != null && Mathf.Abs(anim.SpeedScale - 0.5f) < 0.02f);

        // The player's MovementSpeed attribute (base 4.5 + 4 points * 0.05 = 4.7) gives ~0.695.
        var content = ContentLoader.Load(ProjectSettings.GlobalizePath(GameSession.ContentPath));
        var session = GameSession.Create(content, "footsync", null);
        AddChild(session);
        var attributes = session.World.Get<Attributes>(session.PlayerEntityId);
        float speed = session.World.Get<MoveSpeed>(session.PlayerEntityId).Value;
        Check($"player speed comes from attribute ({speed:0.00} m/s)", Mathf.Abs(speed - CharacterRules.MoveSpeed(attributes)) < 0.001f);
        Check("player has speed attribute points", attributes.MovementSpeed > 0);

        // Ranged outfit (Ranger, scale 0.98): clip ground speed scales with model size.
        var ranger = HeroVisual.Create(2, Colors.White, 1f, AttackStyle.Ranged, false);
        AddChild(ranger);
        var ranim = ranger.FindChild("AnimationPlayer", true, false) as AnimationPlayer;
        ranger.Sync(new Position(0f, 0f, 0f), 0f, 100f, 100f, false, moving: true, attacking: false, dashing: false, 0.016f, speed);
        float expectedRanger = speed / (6.76f * 0.98f / 1.16f);
        Check($"ranger run scale matches its clip speed (is {ranim?.SpeedScale:0.00}, expect {expectedRanger:0.00})",
            ranim != null && Mathf.Abs(ranim.SpeedScale - expectedRanger) < 0.02f);

        // Spending a MovementSpeed point (more speed) makes the same character run faster.
        var progression = session.World.Get<Progression>(session.PlayerEntityId);
        progression.UnspentAttributePoints = 1;
        session.World.Set(session.PlayerEntityId, progression);
        bool spent = session.SpendAttribute(session.PlayerEntityId, AttributeKind.MovementSpeed);
        float after = session.World.Get<MoveSpeed>(session.PlayerEntityId).Value;
        Check("spending MovementSpeed raises MoveSpeed", spent && after > speed);

        GD.Print(_failures == 0 ? "[footsync] OK" : $"[footsync] FAILED ({_failures})");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void Check(string what, bool ok)
    {
        GD.Print(ok ? $"[footsync] PASS {what}" : $"[footsync] FAIL {what}");
        if (!ok)
        {
            _failures++;
        }
    }
}
