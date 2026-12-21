using Godot;
using ArannaLike.Core;

namespace ArannaLike;

/// <summary>
/// Clips such as Sword_Regular_A carry root motion: playing them used to slide the
/// character forward inside its node (visible at the end of the attack, "stuck" near the
/// enemy). Stripped tracks keep the root at its rest position.
/// </summary>
public partial class RootMotionTest : Node3D
{
    private int _failures;
    private HeroVisual _hero = null!;
    private Skeleton3D _skeleton = null!;
    private int _frame;
    private Vector3 _rootRest;
    private float _maxDrift;

    public override void _Ready()
    {
        _hero = HeroVisual.Create(1, Colors.White, 1f, AttackStyle.Melee, false);
        AddChild(_hero);
        _skeleton = _hero.FindChild("Skeleton3D", true, false) as Skeleton3D;
        Check("skeleton", _skeleton != null);
        var anim = _hero.FindChild("AnimationPlayer", true, false) as AnimationPlayer;
        Check("Sword_Regular_A has no root position track",
            anim != null && HasNoRootPositionTrack(anim, "Sword_Regular_A"));
        Check("Roll has no root position track", anim != null && HasNoRootPositionTrack(anim, "Roll"));
        Check("Sword_Regular_C has no root position track", anim != null && HasNoRootPositionTrack(anim, "Sword_Regular_C"));
        Check("Jog_Fwd still has its pelvis track",
            anim != null && anim.GetAnimation("Jog_Fwd").GetTrackCount() > 0);
        _rootRest = RootPose();
    }

    private bool HasNoRootPositionTrack(AnimationPlayer anim, string clip)
    {
        var a = anim.GetAnimation(clip);
        for (int i = 0; i < a.GetTrackCount(); i++)
        {
            if (a.TrackGetType(i) == Animation.TrackType.Position3D && TrackNode(a, i) == "root")
            {
                return false;
            }
        }
        return true;
    }

    private static string TrackNode(Animation a, int i)
    {
        string path = a.TrackGetPath(i).ToString();
        return path.Contains(':') ? path[(path.LastIndexOf(':') + 1)..] : path;
    }

    private Vector3 RootPose()
    {
        int bone = _skeleton!.FindBone("root");
        return _skeleton.GetBonePosePosition(bone);
    }

    public override void _Process(double delta)
    {
        _frame++;
        // Attack for the whole clip.
        bool attacking = _frame < 40;
        _hero.Sync(new Position(0f, 0f, 0f), 0f, 100f, 100f, false, false, attacking, false, (float)delta);
        if (_skeleton != null && _frame > 2)
        {
            _maxDrift = Mathf.Max(_maxDrift, RootPose().DistanceTo(_rootRest));
        }
        if (_frame == 120)
        {
            GD.Print($"[rootmotion] max root drift during attack = {_maxDrift:0.0000} m");
            Check("root stays in place during the attack", _maxDrift < 0.01f);
            Check("hero node did not move", _hero.Position.Length() < 0.001f);
            GD.Print(_failures == 0 ? "[rootmotion] OK" : $"[rootmotion] FAILED ({_failures})");
            _exitCode = _failures == 0 ? 0 : 1;
            _quitPending = true;
        }
        if (_quitPending && _frame > 123)
        {
            GetTree().Quit(_exitCode);
        }
    }

    private bool _quitPending;
    private int _exitCode;

    private void Check(string what, bool ok)
    {
        GD.Print(ok ? $"[rootmotion] PASS {what}" : $"[rootmotion] FAIL {what}");
        if (!ok)
        {
            _failures++;
        }
    }
}
