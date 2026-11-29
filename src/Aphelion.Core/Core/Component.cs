namespace Aphelion;

/// <summary>Base class for all behaviours attached to an <see cref="Entity"/>.</summary>
public abstract class Component
{
    public Entity Entity { get; internal set; } = null!;
    public Transform Transform => Entity.Transform;
    public Scene Scene => Entity.Scene;
    public bool Enabled { get; set; } = true;
    public bool IsActive => Enabled && Entity.ActiveInHierarchy;
    internal bool Started;

    /// <summary>Called right after the component is added.</summary>
    protected internal virtual void OnAttach() { }
    /// <summary>Called once, before the first Update.</summary>
    protected internal virtual void OnStart() { }
    protected internal virtual void Update(float dt) { }
    protected internal virtual void FixedUpdate(float fixedDt) { }
    protected internal virtual void LateUpdate(float dt) { }
    /// <summary>Called when the entity is destroyed or the component removed.</summary>
    protected internal virtual void OnDestroy() { }
}
