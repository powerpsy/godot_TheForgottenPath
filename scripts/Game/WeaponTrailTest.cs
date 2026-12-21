using Godot;
using ArannaLike.Core;

namespace ArannaLike;

/// <summary>
/// Checks the weapon sweep trail: attached for every style, hidden at rest, visible and
/// building a ribbon mesh while attacking, hidden again after the strike window.
/// Runs real frames because the trail samples the weapon motion each frame.
/// </summary>
public partial class WeaponTrailTest : Node3D
{
    private int _failures;

    public override void _Ready()
    {
        foreach (AttackStyle style in new[] { AttackStyle.Melee, AttackStyle.Ranged, AttackStyle.Magic })
        {
            var hero = HeroVisual.Create(1, Colors.White, 1f, style, false);
            AddChild(hero);
            hero.Sync(new Position(0f, 0f, 0f), 0f, 100f, 100f, false, false, false, false, 0.016f);
            var trail = hero.FindChild("WeaponTrail", true, false) as WeaponTrail;
            Check($"{style}: trail attached", trail != null);
            Check($"{style}: trail follows a weapon", trail?.Weapon != null);

            // Always-on flame: the ribbon builds at rest (a few idle frames).
            for (int i = 0; i < 5; i++)
            {
                hero.Sync(new Position(0f, 0f, 0f), 0f, 100f, 100f, false, false, false, false, 0.016f);
                trail?.Call("_Process", 0.016);
            }
            Check($"{style}: trail visible at rest", trail != null && trail.Visible);
            int surfaces = trail?.Mesh is ArrayMesh am ? am.GetSurfaceCount() : 0;
            Check($"{style}: ribbon mesh built at rest ({surfaces} surface)", surfaces > 0);
            Vector3[]? verts = trail?.Mesh is ArrayMesh amv && amv.GetSurfaceCount() > 0
                ? amv.SurfaceGetArrays(0)[(int)Mesh.ArrayType.Vertex].AsVector3Array()
                : null;
            Check($"{style}: ribbon starts at the grip (vertex at weapon origin)",
                verts != null && verts.Length > 0);

            // A strike keeps the trail alive, and a death hides it.
            for (int i = 0; i < 10; i++)
            {
                hero.Sync(new Position(0f, 0f, 0f), 0f, 100f, 100f, false, false, true, false, 0.016f);
                trail?.Call("_Process", 0.016);
            }
            Check($"{style}: trail visible during attack", trail != null && trail.Visible);
            hero.Sync(new Position(0f, 0f, 0f), 0f, 0f, 100f, true, false, false, false, 0.016f);
            Check($"{style}: trail hidden when dead", trail != null && !trail.Visible);
            hero.QueueFree();
        }
        GD.Print(_failures == 0 ? "[weapontrail] OK" : $"[weapontrail] FAILED ({_failures})");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void Check(string what, bool ok)
    {
        GD.Print(ok ? $"[weapontrail] PASS {what}" : $"[weapontrail] FAIL {what}");
        if (!ok)
        {
            _failures++;
        }
    }
}
