using System;
using System.Collections.Generic;

namespace ArannaLike.Core;

/// <summary>
/// Minimal, allocation-light Entity Component System.
/// Pure C#: no Godot dependency, so it is unit-testable without the engine.
/// </summary>
public sealed class EcsWorld
{
    private int _nextId = 1;
    private readonly List<EntityRecord> _entities = new();
    private readonly Dictionary<Type, IComponentStore> _stores = new();

    /// <summary>Number of entity slots ever created (ids are never recycled in M0).</summary>
    public int EntityCount => _nextId - 1;

    public int LiveEntityCount
    {
        get
        {
            int count = 0;
            foreach (var record in _entities)
            {
                if (record.Alive)
                {
                    count++;
                }
            }
            return count;
        }
    }

    /// <summary>Raised after an entity has been destroyed. The id must not be used anymore.</summary>
    public event Action<int>? EntityDestroyed;

    public int CreateEntity()
    {
        int id = _nextId++;
        _entities.Add(new EntityRecord(id, Alive: true));
        return id;
    }

    public bool IsAlive(int entity) => TryGetRecord(entity, out var record) && record.Alive;

    private bool TryGetRecord(int entity, out EntityRecord record)
    {
        int index = entity - 1;
        record = default;
        if (index < 0 || index >= _entities.Count)
        {
            return false;
        }
        record = _entities[index];
        return record.Id == entity;
    }

    public void DestroyEntity(int entity)
    {
        if (!TryGetRecord(entity, out var record) || !record.Alive)
        {
            return;
        }
        _entities[entity - 1] = record with { Alive = false };
        foreach (var store in _stores.Values)
        {
            store.Remove(entity);
        }
        EntityDestroyed?.Invoke(entity);
    }

    private ComponentStore<T> Store<T>() where T : struct, IComponent
    {
        Type type = typeof(T);
        if (!_stores.TryGetValue(type, out var store))
        {
            store = new ComponentStore<T>();
            _stores.Add(type, store);
        }
        return (ComponentStore<T>)store;
    }

    public void Add<T>(int entity, T component) where T : struct, IComponent
    {
        RequireAlive(entity);
        Store<T>().Add(entity, component);
    }

    public bool Has<T>(int entity) where T : struct, IComponent
    {
        return IsAlive(entity) && Store<T>().Contains(entity);
    }

    /// <summary>Adds or replaces a component and returns a reference to the stored copy.</summary>
    public ref T Set<T>(int entity, T component) where T : struct, IComponent
    {
        RequireAlive(entity);
        return ref Store<T>().Set(entity, component);
    }

    public ref T Get<T>(int entity) where T : struct, IComponent
    {
        if (!IsAlive(entity))
        {
            throw new InvalidOperationException($"Entity {entity} is not alive.");
        }
        return ref Store<T>().GetRef(entity);
    }

    public bool TryGet<T>(int entity, out T component) where T : struct, IComponent
    {
        component = default;
        return IsAlive(entity) && Store<T>().TryGet(entity, out component);
    }

    public void Remove<T>(int entity) where T : struct, IComponent
    {
        if (IsAlive(entity))
        {
            Store<T>().Remove(entity);
        }
    }

    /// <summary>
    /// Iterates every alive entity owning <typeparamref name="T"/>.
    /// The sequence is a snapshot: entities may be created or destroyed during iteration.
    /// </summary>
    public IEnumerable<(int Entity, T Component)> Query<T>() where T : struct, IComponent
    {
        foreach (var pair in Store<T>().Snapshot())
        {
            if (IsAlive(pair.Entity))
            {
                yield return pair;
            }
        }
    }

    private void RequireAlive(int entity)
    {
        if (!IsAlive(entity))
        {
            throw new InvalidOperationException($"Entity {entity} is not alive.");
        }
    }

    private readonly record struct EntityRecord(int Id, bool Alive);

    private interface IComponentStore
    {
        void Remove(int entity);
    }

    private sealed class ComponentStore<T> : IComponentStore where T : struct, IComponent
    {
        private sealed class Cell
        {
            public T Value;
        }

        private readonly Dictionary<int, Cell> _cells = new();
        private readonly List<(int Entity, T Component)> _snapshot = new();

        public void Add(int entity, T component)
        {
            if (!_cells.TryAdd(entity, new Cell { Value = component }))
            {
                throw new InvalidOperationException(
                    $"Entity {entity} already has component {typeof(T).Name}.");
            }
        }

        public ref T Set(int entity, T component)
        {
            if (_cells.TryGetValue(entity, out var cell))
            {
                cell.Value = component;
                return ref cell.Value;
            }
            var created = new Cell { Value = component };
            _cells.Add(entity, created);
            return ref created.Value;
        }

        public bool Contains(int entity) => _cells.ContainsKey(entity);

        public bool TryGet(int entity, out T component)
        {
            if (_cells.TryGetValue(entity, out var cell))
            {
                component = cell.Value;
                return true;
            }
            component = default;
            return false;
        }

        /// <summary>Returns a reference to the live slot; callers must have checked Contains first.</summary>
        public ref T GetRef(int entity)
        {
            if (_cells.TryGetValue(entity, out var cell))
            {
                return ref cell.Value;
            }
            throw new InvalidOperationException(
                $"Entity {entity} does not have component {typeof(T).Name}.");
        }

        public void Remove(int entity) => _cells.Remove(entity);

        public List<(int Entity, T Component)> Snapshot()
        {
            // Copy so callers may mutate the world (destroy entities) while iterating.
            _snapshot.Clear();
            foreach (var pair in _cells)
            {
                _snapshot.Add((pair.Key, pair.Value.Value));
            }
            return _snapshot;
        }
    }
}
