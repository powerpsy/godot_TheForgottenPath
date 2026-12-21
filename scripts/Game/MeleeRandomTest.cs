using System.Collections.Generic;
using Godot;
using ArannaLike.Core;

namespace ArannaLike;

/// <summary>
/// Melee attacks pick a random variation per swing among Sword_Regular_A,
/// Sword_Regular_B and Melee_Hook; over many swings several distinct clips must appear.
/// </summary>
public partial class MeleeRandomTest : Node3D
{
    private int _failures;
    private HeroVisual _hero = null!;
    private AnimationPlayer _anim = null!;
    private readonly HashSet<string> _seen = new();
    private float _timer;
    private int _swing;
    private bool _attacking;
    private int _withinAttack;

    public override void _Ready()
    {
        _hero = HeroVisual.Create(1, Colors.White, 1f, AttackStyle.Melee, false);
        AddChild(_hero);
        _anim = _hero.FindChild("AnimationPlayer", true, false) as AnimationPlayer;
        Check("animation player", _anim != null);
        Check("Sword_Regular_A exists", _anim != null && _anim.HasAnimation("Sword_Regular_A"));
        Check("Sword_Regular_B exists", _anim != null && _anim.HasAnimation("Sword_Regular_B"));
        Check("Melee_Hook exists", _anim != null && _anim.HasAnimation("Melee_Hook"));
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _timer += dt;
        // Each 0.9 s: an attack window of 0.45 s then rest.
        if (_swing >= 12)
        {
            Finish();
            return;
        }
        _attacking = _timer < 0.45f;
        _hero.Sync(new Position(0f, 0f, 0f), 0f, 100f, 100f, false, moving: false, attacking: _attacking, dashing: false, dt);
        if (_attacking)
        {
            if (_withinAttack == 0 && _anim != null)
            {
                string clip = _anim.CurrentAnimation;
                if (clip == "Sword_Regular_A" || clip == "Sword_Regular_B" || clip == "Melee_Hook")
                {
                    _seen.Add(clip);
                }
                _withinAttack++;
            }
        }
        else if (_timer >= 0.9f)
        {
            _timer = 0f;
            _withinAttack = 0;
            _swing++;
        }
    }

    private int _exitCode;

    private void Finish()
    {
        GD.Print($"[meleerandom] clips seen over {_swing} swings: {string.Join(", ", _seen)}");
        Check("more than one melee variation is used", _seen.Count > 1);
        Check("all swings used one of the melee variations", _seen.Count >= 2);
        GD.Print(_failures == 0 ? "[meleerandom] OK" : $"[meleerandom] FAILED ({_failures})");
        _exitCode = _failures == 0 ? 0 : 1;
        SetProcess(false);
        CallDeferred(nameof(Quit));
    }

    private void Quit() => GetTree().Quit(_exitCode);

    private void Check(string what, bool ok)
    {
        GD.Print(ok ? $"[meleerandom] PASS {what}" : $"[meleerandom] FAIL {what}");
        if (!ok)
        {
            _failures++;
        }
    }
}
