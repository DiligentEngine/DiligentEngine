using System;
using Diligent.Core.Serialization;

namespace Diligent.Resource;

/// The resource reference a component holds.
///
/// Three things in one: an IDENTITY that is serialized, a runtime BINDING to the manager, and a
/// DIRECT override for an object that was made in code and has no identity at all. Get prefers
/// the direct object, so a procedural mesh wins over anything the identity would have resolved
/// to.
///
/// ONLY THE IDENTITY IS SERIALIZED. The binding and the override are runtime state, and a
/// reference read from a file arrives unbound.
///
/// The direct object is BORROWED: whoever created it owns it and must outlive this. A stored
/// binding is retained and forgotten by the component that holds it, as it was in the Beef, so
/// the handle knows something is watching it.
public struct Ref<T> : IReferenceId
    where T : class
{
    /// The serialized identity. Nil means unset, or an object that only exists in code.
    public Guid Id;

    readonly Guid IReferenceId.ReferenceId => Id;

    /// Points it at id, then binds it through resources, or with none drops the stale binding so
    /// the next resolve binds the new id.
    void IReferenceId.Point(Guid id, ResourceManager? resources)
    {
        Id = id;
        if (resources is not null)
        {
            Rebind(resources);
        }
        else
        {
            ClearBinding();
        }
    }

    private Proxy<T> m_proxy;
    private T? m_direct;

    public Ref(Guid id)
    {
        Id = id;
        m_proxy = default;
        m_direct = null;
    }

    /// The object, or null. The direct override wins over the binding.
    public T? Get => m_direct ?? m_proxy.Get;

    public bool HasValue => Get is not null;

    /// The bound handle, or null when unbound (a direct override has none). What keeps a product
    /// it reads beyond the call holds it (ResourceHold).
    public ResourceHandle? Handle => m_proxy.Handle;

    public bool IsBound => !m_proxy.IsNull;

    public ResourceState State =>
        m_direct is not null ? ResourceState.Ready : m_proxy.State;

    /// Points this at an object made in code. It is not serialized, and it wins over the binding
    /// for as long as it is set.
    public void SetDirect(T? instance) => m_direct = instance;

    public void SetId(Guid id) => Id = id;

    /// Attaches the runtime binding for the current identity, or lets the one it had go when the
    /// identity is nil: a reference cleared (an inspector's None) and bound again must stop
    /// drawing what it named before. A direct override, code's own, stays. Without a manager it
    /// does nothing.
    public void Bind(ResourceManager? manager)
    {
        if (manager is null)
        {
            return;
        }

        if (Id == Guid.Empty)
        {
            m_proxy = default;
            return;
        }

        // Through the async path while the manager is in that mode, which a scene load turns on
        // around resolving its resources. The proxy reads null until Pump finalizes it, which
        // Proxy already tolerates.
        m_proxy = manager.AsyncBindsEnabled ? manager.BindAsync<T>(Id) : manager.Bind<T>(Id);
    }

    /// Re-points at the current identity, dropping the override and any previous binding. What an
    /// editor picker does after assigning a different asset.
    public void Rebind(ResourceManager? manager)
    {
        ClearBinding();
        Bind(manager);
    }

    /// Drops the binding AND the override.
    ///
    /// Deserialization calls this when an incoming identity replaces a different one: reading a
    /// NIL identity has to actually unbind, or the old resource carries on being rendered by
    /// something that was told to stop.
    public void ClearBinding()
    {
        m_proxy = default;
        m_direct = null;
    }

    /// For a reference being STORED, which keeps the handle observable. Balanced by Forget.
    public void Retain() => m_proxy.Retain();

    public void Forget() => m_proxy.Forget();

    /// Identity only. The wire shape is a guid, exactly as if the field were one, so a component
    /// that gains a resource reference where it had a bare identity reads its old data unchanged.
    public void Serialize(ISerializer ar)
    {
        Guid before = Id;
        Serializing.Serialize(ar, ref Id);

        // Replaying over a LIVE component, which is what a paste or an undo does: a changed
        // identity must drop the stale binding rather than keep showing the previous resource.
        if (Id != before)
        {
            ClearBinding();
        }
    }
}

/// A reference-shaped value's identity, read and pointed elsewhere without naming its type: a
/// Ref&lt;T&gt; whatever T, or an id reference ([IdReference]). What generic tooling (an agent's
/// component_set, the inspector's picker) changes, through the value BOXED: a call on the box
/// changes the box, which the caller writes back where it came from.
public interface IReferenceId
{
    Guid ReferenceId { get; }

    /// Names id instead; a Ref&lt;T&gt; binds it through resources when given (an id reference
    /// takes the id alone).
    void Point(Guid id, ResourceManager? resources);
}
