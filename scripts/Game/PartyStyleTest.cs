using System;
using ArannaLike.Core;
using Godot;

namespace ArannaLike;

/// <summary>Checks SetPartyStyle switches every party member (player + 3 companions).</summary>
public partial class PartyStyleTest : Node
{
    private int _failures;

    public override void _Ready()
    {
        string path = ProjectSettings.GlobalizePath(GameSession.ContentPath);
        var content = ContentLoader.Load(path);
        var session = GameSession.Create(content, "partystyle", null);
        AddChild(session);

        int members = 0;
        foreach (var (_, _) in session.World.Query<PartyMember>())
        {
            members++;
        }
        Check("four party members", members == 4);

        foreach (AttackStyle style in new[] { AttackStyle.Ranged, AttackStyle.Magic, AttackStyle.Nature, AttackStyle.Melee })
        {
            session.SetPartyStyle(style);
            bool all = true;
            int seen = 0;
            foreach (var (entity, _) in session.World.Query<PartyMember>())
            {
                seen++;
                if (!session.World.TryGet<AttackStyleComponent>(entity, out var comp) || comp.Style != style)
                {
                    all = false;
                }
            }
            Check($"entire party is {style} ({seen} members)", all && seen == 4);
        }

        // Visuals follow: every party member wears the matching outfit model.
        session.SetPartyStyle(AttackStyle.Magic);
        bool outfitsOk = true;
        foreach (var panel in session.GetPartyPanel())
        {
            if (panel.ModelPath == null || !panel.ModelPath.Contains("Peasant"))
            {
                outfitsOk = false;
            }
        }
        Check("mage outfits applied to the panel models", outfitsOk);

        GD.Print(_failures == 0 ? "[partystyle] OK" : $"[partystyle] FAILED ({_failures})");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void Check(string what, bool ok)
    {
        GD.Print(ok ? $"[partystyle] PASS {what}" : $"[partystyle] FAIL {what}");
        if (!ok)
        {
            _failures++;
        }
    }
}
