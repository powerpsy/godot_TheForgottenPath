using System;
using System.Collections.Generic;

namespace ArannaLike.Core;

/// <summary>
/// Executes the systems in a deterministic fixed-step order.
/// Add/remove systems at construction time; keep the order stable so replays
/// and tests stay reproducible.
/// </summary>
public sealed class Simulation
{
    private readonly List<ISystem> _systems = new();
    private float _accumulator;

    public Simulation(EcsWorld world, Rng rng)
    {
        World = world;
        Rng = rng;
        Combat = new CombatSystem(rng);
        Nature = new NatureMagicSystem();
        Stun = new StunSystem();
        Dash = new DashSystem();
        Aggro = new AggroSystem();
        Party = new PartyFollowSystem();
        Movement = new MovementSystem();
        Cleanup = new DeathCleanupSystem();

        Add(Combat);
        Add(Nature);
        Add(Stun);
        Add(Dash);
        Add(Aggro);
        Add(Party);
        Add(Movement);
        Add(Cleanup);
    }

    public EcsWorld World { get; }
    public Rng Rng { get; }
    public CombatSystem Combat { get; }
    public NatureMagicSystem Nature { get; }
    public StunSystem Stun { get; }
    public DashSystem Dash { get; }
    public AggroSystem Aggro { get; }
    public PartyFollowSystem Party { get; }
    public MovementSystem Movement { get; }
    public DeathCleanupSystem Cleanup { get; }

    public IReadOnlyList<ISystem> Systems => _systems;

    public void Add(ISystem system) => _systems.Add(system);

    /// <summary>Feeds real frame time and runs up to <see cref="SimConstants.MaxSubSteps"/> fixed steps.</summary>
    public void Tick(float realDelta)
    {
        _accumulator += realDelta;
        int steps = 0;
        while (_accumulator >= SimConstants.FixedStep && steps < SimConstants.MaxSubSteps)
        {
            Step(SimConstants.FixedStep);
            _accumulator -= SimConstants.FixedStep;
            steps++;
        }
        if (steps == SimConstants.MaxSubSteps)
        {
            // Drop the backlog instead of simulating a long catch-up.
            _accumulator = 0f;
        }
    }

    public void Step(float delta)
    {
        // Copy the list so systems can add systems safely (rare, but predictable).
        for (int i = 0; i < _systems.Count; i++)
        {
            _systems[i].Update(World, delta);
        }
    }
}
