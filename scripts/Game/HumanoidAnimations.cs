using System;
using System.Collections.Generic;
using Godot;

namespace ArannaLike;

/// <summary>
/// Helper to give a Quaternius humanoid model (Universal rig, 65 joints) the shared
/// animation clips from UAL1/UAL2. Both share the same node layout ("Armature" skeleton),
/// so animation track paths are compatible once the library is copied.
/// </summary>
public static class HumanoidAnimations
{
    public static readonly string[] LibraryPaths =
    {
        "res://assets/models/animations/UAL1.glb",
        "res://assets/models/animations/UAL2.glb",
    };

    private static AnimationLibrary? _combined;

    /// <summary>Loads all animation clips from UAL1 + UAL2 once (they are shared by every humanoid).</summary>
    public static AnimationLibrary Combined()
    {
        if (_combined != null)
        {
            return _combined;
        }
        var combined = new AnimationLibrary();
        foreach (string path in LibraryPaths)
        {
            if (!ResourceLoader.Exists(path))
            {
                continue;
            }
            var scene = GD.Load<PackedScene>(path);
            var instance = scene.Instantiate<Node>();
            var player = instance.FindChild("AnimationPlayer", true, false) as AnimationPlayer;
            if (player != null)
            {
                foreach (StringName name in player.GetAnimationList())
                {
                    if (!combined.HasAnimation(name))
                    {
                        var anim = player.GetAnimation(name);
                        StripRootMotion(anim);
                        combined.AddAnimation(name, anim);
                    }
                }
            }
            instance.Free();
        }
        _combined = combined;
        return combined;
    }

    /// <summary>Copies the shared animation library into the model's AnimationPlayer (root "animations").</summary>
    public static AnimationPlayer? Attach(Node3D model)
    {
        var player = model.FindChild("AnimationPlayer", true, false) as AnimationPlayer;
        if (player == null)
        {
            player = new AnimationPlayer { Name = "AnimationPlayer" };
            model.AddChild(player);
        }
        var library = Combined();
        if (!player.HasAnimationLibrary(""))
        {
            player.AddAnimationLibrary("", library);
            foreach (StringName name in library.GetAnimationList())
            {
                var anim = library.GetAnimation(name);
                if (IsLoop(name))
                {
                    anim.LoopMode = Animation.LoopModeEnum.Linear;
                }
            }
        }
        return player;
    }

    /// <summary>
    /// Removes the root-bone translation tracks from a shared clip. Several clips
    /// (Sword_Regular_A, Sword_Regular_C, Roll, …) carry root motion that would slide the
    /// character forward inside its model node; the gameplay position is driven by the
    /// simulation, so animations must stay in place. Root rotation is kept.
    /// </summary>
    private static void StripRootMotion(Animation anim)
    {
        for (int i = anim.GetTrackCount() - 1; i >= 0; i--)
        {
            if (anim.TrackGetType(i) != Animation.TrackType.Position3D)
            {
                continue;
            }
            string path = anim.TrackGetPath(i).ToString();
            string node = path.Contains(':') ? path[(path.LastIndexOf(':') + 1)..] : path;
            if (node == "root")
            {
                anim.RemoveTrack(i);
            }
        }
    }

    private static bool IsLoop(StringName name)
    {
        string n = name.ToString();
        return n == "Idle" || n == "Walk" || n == "Jog_Fwd" || n == "Sprint" || n == "Walk_Formal" || n.StartsWith("Idle_");
    }

    /// <summary>Finds the right-hand bone node (used to attach weapons).</summary>
    public static Node3D? FindHand(Node3D model)
    {
        var skeleton = model.FindChild("Skeleton3D", true, false) as Skeleton3D;
        if (skeleton == null)
        {
            return null;
        }
        int bone = skeleton.FindBone("hand_r");
        if (bone < 0)
        {
            return null;
        }
        var attachment = new BoneAttachment3D { Name = "HandRight", BoneIdx = bone, BoneName = "hand_r" };
        skeleton.AddChild(attachment);
        return attachment;
    }
}
