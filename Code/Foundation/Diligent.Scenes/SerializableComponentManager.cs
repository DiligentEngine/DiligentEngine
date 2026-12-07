using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;
using Diligent.Core.Serialization;
using Diligent.Resource;

namespace Diligent.Scenes;

/// A component pool whose components PERSIST.
///
/// Serialization is opt in: subclass this rather than ComponentManager when the components should
/// be saved, and a manager that says nothing simply is not written.
///
/// The identity on disk comes from the component's own [SerializableComponent] attribute, not from
/// this manager: the id describes the TYPE, and stating it here would let two managers of the same
/// component disagree about what it is called.
///
/// The payload is reached through ISerializable, which the constraint here requires: the component
/// states how it is stored rather than a free Serialize being found by lookup.
public class SerializableComponentManager<T> : ComponentManager<T>
    where T : struct, ISerializable
{
    private readonly ulong m_typeIdHash;
    private readonly uint m_dataVersion;

    /// The oldest stored version a legacy reader accepts; nought is the current one alone.
    private readonly uint m_minReadDataVersion;

    /// Reads the component's [SerializableComponent] ONCE PER POOL and keeps the three values.
    ///
    /// The Beef did this at COMPILE time, with `[Comptime]` emitting the literals into the
    /// constructor, for two reasons. The first was that its `Type.GetCustomAttribute` had to
    /// construct the attribute through `MethodInfo.Invoke`, which the wasm runtime could not
    /// dispatch, so the pool used to fatal on the web over an attribute that was plainly there.
    /// That does not arise here: reading an attribute off a type is ordinary .NET, and the
    /// trimmer keeps an attribute whose type is named in code, which this names.
    ///
    /// The second was that it is cheaper and catches a missing attribute at COMPILE time. The cost
    /// is one attribute read per pool per scene, which is nothing. The compile time catch is what
    /// is genuinely lost: a concrete pool whose component forgot its attribute throws when it is
    /// first constructed rather than failing to build. A generator could restore it, as
    /// ReflectCatalogGenerator does for the type surface, and that is the answer if a component
    /// ever ships without one; it is not worth the machinery for a diagnostic that an engine
    /// start, a test run or a cook all reach immediately.
    ///
    /// THROWN rather than logged, as the Beef fatalled rather than warning: a pool that cannot
    /// name itself cannot route a record back on load, so every component it holds would be
    /// silently unreadable.
    public SerializableComponentManager()
    {
        SerializableComponentAttribute? identity =
            typeof(T).GetCustomAttribute<SerializableComponentAttribute>(inherit: false);
        if (identity == null)
        {
            throw new InvalidOperationException(
                $"{typeof(T)} is stored by a SerializableComponentManager but carries no "
                + "[SerializableComponent] attribute");
        }

        SerializationTypeId = identity.StoredTypeId;
        m_typeIdHash = TypeId.Of(identity.StoredTypeId);
        m_dataVersion = identity.DataVersion;
        m_minReadDataVersion = identity.MinReadDataVersion;
    }

    public override bool IsSerializable => true;

    public override string SerializationTypeId { get; }

    /// The ids its components name by an id reference (a field naming a scene): nothing binds them,
    /// so a pruned export learns of them here and keeps what they name. A component's own fields,
    /// read through its reflection; one nested in a struct or a list is not looked into.
    ///
    /// The Beef walked the pool once per id bearing field and read the value at the field's OFFSET
    /// through a pointer into the component. A managed component has no stable address and no
    /// offset to add, so the component is boxed once per visit and the field read off the box. The
    /// walk is the same shape: the fields are found once, outside the per component loop.
    [RequiresUnreferencedCode("Walks the component's fields by reflection; see open question 6.")]
    public override void CollectUnboundReferences(List<Guid> outIds)
    {
        ArgumentNullException.ThrowIfNull(outIds);

        List<FieldInfo> idFields = [];
        foreach (FieldInfo field in typeof(T).GetFields(BindingFlags.Public
            | BindingFlags.NonPublic | BindingFlags.Instance))
        {
            if (ReferenceShape.IsIdReference(field.FieldType))
            {
                idFields.Add(field);
            }
        }

        if (idFields.Count == 0)
        {
            return;
        }

        ForEach((ref T component, EntityHandle owner) =>
        {
            object box = component;
            foreach (FieldInfo field in idFields)
            {
                if (ReferenceShape.Id(field.GetValue(box)).TryGetValue(out Guid id)
                    && (id != Guid.Empty))
                {
                    outIds.Add(id);
                }
            }
        });
    }

    public override void WriteComponent(ISerializer ar, EntityHandle entity)
    {
        // A save reads; Serialize takes the value by reference.
        ref T component = ref Find(entity);
        if (Unsafe.IsNullRef(ref component))
        {
            return;
        }

        VersionedPayload.Begin(ar, m_typeIdHash, m_dataVersion);
        component.Serialize(ar);
        VersionedPayload.End(ar);
    }

    public override void ReadComponent(ISerializer ar, EntityHandle entity)
    {
        ArgumentNullException.ThrowIfNull(ar);

        // OVERWRITE when it is already there. A duplicate record, which is what a corrupt save
        // recovered by the loader produces, has to consume its payload rather than trip the
        // one-per-entity guard in Add and leave the stream mid record.
        ref T component = ref Edit(entity);
        if (Unsafe.IsNullRef(ref component))
        {
            component = ref Add(entity);
        }

        // A refused payload is not read: it is in another layout, and reading it as this one only
        // walks garbage into the component.
        VersionedPayload.Begin(ar, m_typeIdHash, m_dataVersion, m_minReadDataVersion);
        if (ar.IsPayloadOk)
        {
            component.Serialize(ar);
        }

        VersionedPayload.End(ar);
    }
}

/// A serializable pool whose components hold resource references.
///
/// Subclass this rather than SerializableComponentManager when the component implements
/// IComponentResources, and the post load bind happens for every one of them without a line of
/// per manager code.
///
/// The manager the scene was resolved with is kept, so a runtime swap of a reference (a script
/// changing a clip by id) binds through the same one. Before the first resolve there is none, and
/// a swap sets the identity only; the resolve, when it comes, binds it.
public class ResourceBindingComponentManager<T> : SerializableComponentManager<T>
    where T : struct, ISerializable, IComponentResources
{
    /// BORROWED, from the last resolve. Null until then.
    public ResourceManager? Resources { get; private set; }

    public override void ResolveResources(ResourceManager manager)
    {
        Resources = manager;
        ForEachEdit((ref T component, EntityHandle owner) => component.ResolveResources(manager));
    }

    public override void ResolveEntityResources(EntityHandle entity, ResourceManager manager)
    {
        Resources = manager;
        ref T component = ref Edit(entity);
        if (!Unsafe.IsNullRef(ref component))
        {
            component.ResolveResources(manager);
        }
    }
}
