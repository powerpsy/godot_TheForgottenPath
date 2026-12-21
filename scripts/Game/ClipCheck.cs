using Godot;
using ArannaLike.Core;

namespace ArannaLike;

public partial class ClipCheck : Node
{
    public override void _Ready()
    {
        int failures = 0;
        var models = new (string path, AttackStyle style)[]
        {
            ("res://assets/models/adventurers/Knight.glb", AttackStyle.Melee),
            ("res://assets/models/adventurers/Rogue_Hooded.glb", AttackStyle.Ranged),
            ("res://assets/models/adventurers/Mage.glb", AttackStyle.Magic),
            ("res://assets/models/adventurers/Barbarian.glb", AttackStyle.Melee),
        };
        foreach (var m in models)
        {
            var scene = GD.Load<PackedScene>(m.path).Instantiate<Node3D>();
            AddChild(scene);
            var ap = scene.GetNodeOrNull<AnimationPlayer>("AnimationPlayer");
            if (ap == null) { GD.Print($"[clipcheck] FAIL no AnimationPlayer in {m.path}"); failures++; continue; }
            string? idle = First(ap, new[]{"Idle","idle"});
            string? walk = First(ap, new[]{"Walking_A","Running_A","walk"});
            string? attack = m.style switch
            {
                AttackStyle.Ranged => First(ap, new[]{"1H_Ranged_Shoot","2H_Ranged_Shoot","1H_Ranged_Shooting"}),
                AttackStyle.Magic => First(ap, new[]{"Spellcast_Shoot","Spellcast_Raise","Spellcast_Long","Spellcasting"}),
                _ => First(ap, new[]{"1H_Melee_Attack_Slice_Diagonal","1H_Melee_Attack_Slice_Horizontal","1H_Melee_Attack_Chop"}),
            };
            string? die = First(ap, new[]{"Death_A","die"});
            bool ok = idle != null && walk != null && attack != null && die != null;
            GD.Print(ok ? $"[clipcheck] PASS {m.path} idle={idle} walk={walk} attack={attack} die={die}" : $"[clipcheck] FAIL {m.path} idle={idle} walk={walk} attack={attack} die={die}");
            if (!ok) failures++;
        }
        GD.Print(failures == 0 ? "[clipcheck] OK" : $"[clipcheck] FAILED ({failures})");
        GetTree().Quit(failures == 0 ? 0 : 1);
    }

    private static string? First(AnimationPlayer ap, string[] names)
    {
        foreach (var n in names) if (ap.HasAnimation(n)) return n;
        return null;
    }
}
