using System;
using System.Collections.Generic;
using ArannaLike.Core;
using Godot;

namespace ArannaLike;

/// <summary>
/// Verifies the hero animation pipeline really changes the skeleton: idle, run, walk,
/// attack at rest and attack while running. Runs in a real scene loop (frames) because
/// AnimationPlayer/AnimationTree only advance their tracks when the tree processes.
/// </summary>
public partial class AnimPlayTest : Node3D
{
    private HeroVisual _hero = null!;
    private Skeleton3D _skeleton = null!;
    private int _failures;
    private int _step;
    private readonly Dictionary<string, bool> _moved = new();
    private double _t;
    private float _phaseTime;
    private string _phase = "idle";
    private Quaternion _lastRotation = Quaternion.Identity;
    private AnimationPlayer? _anim;
    private float _attackClipPos;
    private float _attackClipMaxPos;

    public override void _Ready()
    {
        _hero = HeroVisual.Create(1, Colors.White, 1f, AttackStyle.Melee, false);
        AddChild(_hero);
        _skeleton = _hero.FindChild("Skeleton3D", true, false) as Skeleton3D;
        _anim = _hero.FindChild("AnimationPlayer", true, false) as AnimationPlayer;
        Check("skeleton", _skeleton != null);
        Check("animation player", _anim != null);
        // Seed an initial pose so the first comparison is meaningful.
        Pose("idle", sample: false, 0f);
        _lastRotation = BoneRot();
    }

    private Quaternion BoneRot()
    {
        // A spine bone moves for idle breathing, running and attacking alike.
        int bone = _skeleton!.FindBone("spine_02");
        if (bone < 0) bone = _skeleton.FindBone("spine_01");
        if (bone < 0) bone = 0;
        return _skeleton.GetBonePoseRotation(bone);
    }

    private void Pose(string phase, bool sample, float delta)
    {
        bool moving = phase == "run" || phase == "attack_running";
        bool attacking = phase.StartsWith("attack");
        _hero.Sync(new Position(0f, 0f, 0f), 0f, 100f, 100f, false, moving, attacking, false, delta);
        if (sample)
        {
            Quaternion rot = BoneRot();
            float diff = rot.AngleTo(_lastRotation);
            if (diff > 0.0005f)
            {
                _moved.TryAdd(phase, true);
            }
            _lastRotation = rot;
            // The melee attack must PLAY FORWARD, not restart every frame: track the
            // AnimationPlayer position while the "attacking" window stays true.
            string current = _anim != null ? _anim.CurrentAnimation : "";
            bool isMeleeClip = current == "Sword_Regular_A" || current == "Sword_Regular_B" || current == "Melee_Hook";
            if (phase == "attack_idle" && _anim != null && isMeleeClip)
            {
                float pos = (float)_anim.CurrentAnimationPosition;
                _attackClipPos = pos;
                _attackClipMaxPos = Mathf.Max(_attackClipMaxPos, pos);
            }
        }
    }

    public override void _Process(double delta)
    {
        _t += delta;
        _phaseTime += (float)delta;
        // Sample a few points in each phase while the scene loop keeps the animation running.
        Pose(_phase, sample: true, (float)delta);

        if (_phaseTime > 0.6f)
        {
            _phaseTime = 0f;
            _step++;
            _phase = _step switch
            {
                1 => "run",
                2 => "attack_running",
                3 => "pause",
                4 => "attack_idle",
                _ => "done",
            };
            if (_phase == "done")
            {
                Finish();
                return;
            }
        }
    }

    private void Finish()
    {
        Check("idle animation moves the skeleton", _moved.ContainsKey("idle"));
        Check("run animation moves the skeleton", _moved.ContainsKey("run"));
        Check("attack while running moves the skeleton", _moved.ContainsKey("attack_running"));
        Check("attack at rest moves the skeleton", _moved.ContainsKey("attack_idle"));
        GD.Print($"[animplay] melee attack clip reached position {_attackClipMaxPos:0.00}s (last {_attackClipPos:0.00}s)");
        Check("melee attack animation plays forward (>0.15s)", _attackClipMaxPos > 0.15f);
        GD.Print(_failures == 0 ? "[animplay] OK" : $"[animplay] FAILED ({_failures})");
        GetTree().Quit(_failures == 0 ? 0 : 1);
        SetProcess(false);
    }

    private void Check(string what, bool ok)
    {
        GD.Print(ok ? $"[animplay] PASS {what}" : $"[animplay] FAIL {what}");
        if (!ok)
        {
            _failures++;
        }
    }
}
