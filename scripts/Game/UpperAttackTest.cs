using Godot;
using ArannaLike.Core;
namespace ArannaLike;
public partial class UpperAttackTest : Node3D
{
    private int _failures;
    public override void _Ready()
    {
        var hero = HeroVisual.Create(1, Colors.White, 1f, AttackStyle.Melee, false);
        AddChild(hero);
        var tree = hero.FindChild("UpperTree", true, false) as AnimationTree;
        Check("upper tree exists", tree != null);
        Check("tree inactive at rest", tree != null && !tree.Active);
        Check("tree has blend root", tree != null && tree.TreeRoot is AnimationNodeBlendTree);
        bool ok = hero.PlayUpperAttack("Sword_Regular_A");
        Check("PlayUpperAttack true", ok);
        Check("tree active during attack", tree != null && tree.Active);
        Check("attack layer blended in", tree != null && (float)tree.Get("parameters/mix/blend_amount") > 0.99f);
        GD.Print(_failures == 0 ? "[upperattack] OK" : $"[upperattack] FAILED ({_failures})");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }
    private void Check(string what, bool ok) { GD.Print(ok ? $"[upperattack] PASS {what}" : $"[upperattack] FAIL {what}"); if (!ok) _failures++; }
}
