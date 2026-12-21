using Godot;
using ArannaLike.Core;

namespace ArannaLike;

public partial class EnemyVisualTest : Node
{
    private GameSession _session = null!;
    private int _failures;

    public override void _Ready()
    {
        var content = ContentLoader.Load(ProjectSettings.GlobalizePath(GameSession.ContentPath));
        _session = GameSession.Create(content, "ev", null);
        AddChild(_session);
        _session.SetProcess(false);
        foreach (var id in new[] { "mire_crawler", "mire_brute" })
        {
            _session.SpawnMonster(id, new Vector3(5f, 0f, 0f));
        }
        int count = 0;
        foreach (var (e, _) in _session.World.Query<EnemyTag>())
        {
            count++;
            Check("enemy has EnemyVisual " + e, _session.HasEnemyVisual(e));
        }
        Check("two enemies spawned", count >= 2);
        GD.Print(_failures == 0 ? "[enemyvisual] OK" : $"[enemyvisual] FAILED ({_failures})");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void Check(string what, bool ok)
    {
        GD.Print(ok ? $"[enemyvisual] PASS {what}" : $"[enemyvisual] FAIL {what}");
        if (!ok)
        {
            _failures++;
        }
    }
}
