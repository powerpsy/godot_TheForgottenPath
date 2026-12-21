using System;
using ArannaLike.Core;
using Godot;

namespace ArannaLike;

/// <summary>
/// Measures whether the melee attack is actually visible when the hero is running:
/// compares the right-hand bone rotation during plain running vs running while attacking.
/// </summary>
public partial class UpperAttackVisTest : Node3D
{
    private HeroVisual _hero = null!;
    private Skeleton3D _skeleton = null!;
    private int _failures;
    private int _step;
    private float _phaseTime;
    private string _phase = "run";
    private Quaternion _handRun;
    private bool _hasRun;
    private float _maxDeltaFromRun;
    private int _frames;

    public override void _Ready()
    {
        _hero = HeroVisual.Create(1, Colors.White, 1f, AttackStyle.Melee, false);
        AddChild(_hero);
        _skeleton = _hero.FindChild("Skeleton3D", true, false) as Skeleton3D;
    }

    private Quaternion HandRot()
    {
        int bone = _skeleton!.FindBone("hand_r");
        if (bone < 0) bone = _skeleton.FindBone("lowerarm_r");
        return _skeleton.GetBonePoseRotation(bone);
    }

    public override void _Process(double delta)
    {
        _phaseTime += (float)delta;
        _frames++;
        bool attacking = _phase == "attack";
        _hero.Sync(new Position(0f, 0f, 0f), 0f, 100f, 100f, false, moving: true, attacking: attacking, dashing: false, (float)delta);
        Quaternion hand = HandRot();
        if (_phase == "run" && _frames > 20)
        {
            _handRun = hand;
            _hasRun = true;
        }
        else if (_phase == "attack" && _hasRun)
        {
            _maxDeltaFromRun = Mathf.Max(_maxDeltaFromRun, hand.AngleTo(_handRun));
        }

        if (_phaseTime > 0.6f)
        {
            _phaseTime = 0f;
            _step++;
            if (_step == 1)
            {
                _phase = "attack";
            }
            else
            {
                GD.Print($"[upperattackvis] max hand rotation delta during running attack = {_maxDeltaFromRun:0.000} rad");
                Check("running attack visibly moves the hand (upper-body layer active)", _maxDeltaFromRun > 0.15f);
                GD.Print(_failures == 0 ? "[upperattackvis] OK" : $"[upperattackvis] FAILED ({_failures})");
                GetTree().Quit(_failures == 0 ? 0 : 1);
                SetProcess(false);
            }
        }
    }

    private void Check(string what, bool ok)
    {
        GD.Print(ok ? $"[upperattackvis] PASS {what}" : $"[upperattackvis] FAIL {what}");
        if (!ok)
        {
            _failures++;
        }
    }
}
