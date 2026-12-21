using Godot;
using ArannaLike.Core;

namespace ArannaLike;

/// <summary>
/// Nature magic class: the party can be switched to Nature (4th style), Nature casters do
/// not damage enemies but heal the most injured ally over time via a Regeneration effect.
/// </summary>
public partial class NatureTest : Node3D
{
    private int _failures;

    public override void _Ready()
    {
        var content = ContentLoader.Load(ProjectSettings.GlobalizePath(GameSession.ContentPath));
        var session = GameSession.Create(content, "nature", null);
        AddChild(session);
        session.SetProcess(false);

        session.SetPartyStyle(AttackStyle.Nature);
        bool allNature = true;
        int members = 0;
        foreach (var (entity, _) in session.World.Query<PartyMember>())
        {
            members++;
            if (!session.World.TryGet<AttackStyleComponent>(entity, out var comp) || comp.Style != AttackStyle.Nature)
            {
                allNature = false;
            }
        }
        Check($"party switched to Nature ({members} members)", allNature && members == 4);

        // Hero visual can be created for the Nature style (outfit + staff + magic clip).
        var hero = HeroVisual.Create(999, Colors.White, 1f, AttackStyle.Nature, false);
        AddChild(hero);
        var anim = hero.FindChild("AnimationPlayer", true, false) as AnimationPlayer;
        Check("nature hero has animation player", anim != null);
        Check("nature hero weapon exists", hero.FindChild("WeaponTrail", true, false) != null);
        RemoveChild(hero);
        hero.QueueFree();

        // Injure a party member and let the nature casters act: regeneration must heal.
        int caster = 0;
        int ally = 0;
        foreach (var (entity, _) in session.World.Query<PartyMember>())
        {
            if (caster == 0) caster = entity; else ally = entity;
        }
        var allyHealth = session.World.Get<Health>(ally);
        allyHealth.Current = 10f;
        session.World.Set(ally, allyHealth);
        // Put the ally next to the caster so the 12 m nature range reaches it.
        var casterPos = session.World.Get<Position>(caster);
        session.World.Set(ally, new Position(casterPos.X + 1.5f, 0f, casterPos.Z));

        float before = session.World.Get<Health>(ally).Current;
        for (int i = 0; i < 120; i++) // 2 s
        {
            session.Advance(1f / 60f);
        }
        float after = session.World.Get<Health>(ally).Current;
        Check($"nature caster heals the injured ally ({before:0} -> {after:0})", after > before);
        Check("heal respects the max health", after <= session.World.Get<Health>(ally).Max + 0.001f);

        GD.Print(_failures == 0 ? "[nature] OK" : $"[nature] FAILED ({_failures})");
        // Quit on a later frame so freed nodes (hero visual, queued projectile effects) are
        // fully processed before the engine shuts down.
        _exitCode = _failures == 0 ? 0 : 1;
        _quitPending = true;
    }

    private bool _quitPending;
    private int _exitCode;
    private int _quitFrames;

    public override void _Process(double delta)
    {
        if (!_quitPending)
        {
            return;
        }
        _quitFrames++;
        if (_quitFrames == 3)
        {
            GetTree().Quit(_exitCode);
        }
    }

    private void Check(string what, bool ok)
    {
        GD.Print(ok ? $"[nature] PASS {what}" : $"[nature] FAIL {what}");
        if (!ok)
        {
            _failures++;
        }
    }
}
