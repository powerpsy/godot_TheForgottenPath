namespace ArannaLike.Core;

/// <summary>
/// A system mutates components of the world during a fixed simulation step.
/// Systems run in registration order; keep them small and focused.
/// </summary>
public interface ISystem
{
    void Update(EcsWorld world, float delta);
}
