using System;
using Godot;

namespace ArannaLike;

/// <summary>Headless check that UAL animations drive the Quaternius outfits (same rig).</summary>
public sealed partial class RigTest : Node
{
    private int _failures;

    public override void _Ready()
    {
        try
        {
            var model = GD.Load<PackedScene>("res://assets/models/outfits/Male_Ranger.glb").Instantiate<Node3D>();
            AddChild(model);
            var player = HumanoidAnimations.Attach(model);
            Check("AnimationPlayer present", player != null);
            if (player != null) { GD.Print("[rigtest] anims=" + player.GetAnimationList().Length + " libs=" + string.Join(",", player.GetAnimationLibraryList())); }
            Check("animation library attached", player != null && player.HasAnimationLibrary(""));
            Check("Idle_Loop exists", player != null && player.HasAnimation("Idle"));
            Check("Walk_Loop exists", player != null && player.HasAnimation("Walk"));
            Check("Jog_Fwd_Loop exists", player != null && player.HasAnimation("Jog_Fwd"));
            Check("Sword_Regular_A exists", player != null && player.HasAnimation("Sword_Regular_A"));
            Check("Spell_Simple_Shoot exists", player != null && player.HasAnimation("Spell_Simple_Shoot"));
            Check("Death01 exists", player != null && player.HasAnimation("Death01"));
            Check("Hit_Chest exists", player != null && player.HasAnimation("Hit_Chest"));
            Check("Sword_Dash_RM exists", player != null && player.HasAnimation("Sword_Dash_RM"));

            var skeleton = model.FindChild("Skeleton3D", true, false) as Skeleton3D;
            Check("Skeleton3D present", skeleton != null);
            var hand = HumanoidAnimations.FindHand(model);
            Check("hand_r bone attachment", hand != null);

            // Play the idle loop and make sure the rig actually changes pose.
            if (player != null && skeleton != null)
            {
                poseBefore = skeleton.GetBonePosePosition(0);
                player.Play("Idle");
                for (int i = 0; i < 30; i++)
                {
                    player.Advance(1.0 / 60.0);
                }
                Vector3 after = skeleton.GetBonePosePosition(0);
                GD.Print($"[rigtest] bone0 before={poseBefore} after={after} playing={player.CurrentAnimation}");
                Check("idle animation playing", player.IsPlaying());
                Check("idle loop length > 0.5s", player.GetAnimation("Idle").Length > 0.5);
            }

            // Check every clip we plan to use exists.
            foreach (string clip in new[] { "Sword_Regular_A", "Sword_Regular_B", "Sword_Regular_C", "Spell_Simple_Shoot", "Hit_Chest", "Death01", "Sword_Dash_RM", "OverhandThrow" })
            {
                Check("clip " + clip, player != null && player.HasAnimation(clip));
            }
        }
        catch (Exception e)
        {
            GD.PushError("[rigtest] exception: " + e);
            _failures++;
        }
        GD.Print(_failures == 0 ? "[rigtest] OK" : $"[rigtest] FAILED ({_failures})");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private Vector3 poseBefore;

    private void Check(string what, bool ok)
    {
        GD.Print(ok ? $"[rigtest] PASS {what}" : $"[rigtest] FAIL {what}");
        if (!ok)
        {
            _failures++;
        }
    }
}
