using System;
using Diligent.Core;
using Diligent.Scenes;

namespace Diligent.Behavior;

/// What kind of value a behaviour message carries, or a behaviour property holds.
public enum BehaviorValueKind : byte
{
    /// No value: a message that is only a name.
    None = 0,

    Bool,
    Int,
    Float,
    Text,

    /// Another entity (a contact's other side, a target handed over).
    Entity,

    Float3,
    Float4,

    /// An asset by id, which the behaviour binds itself when it uses it.
    Asset,
}

/// One value a message carries or a property holds.
///
/// THIS IS NOT THE BEEF'S `ScriptValue`, and it does not do that type's job. `ScriptValue` was the
/// call protocol: every handler took a span of them and a native class marshalled each into a typed
/// slot. Here a handler is a method and its arguments are its own, so this type is left with the
/// one job the engine genuinely needs a variant for: carrying a payload whose kind is decided by
/// data (an authored property override, a message relayed from a domain's entity event, a
/// replicated value on the wire).
[NoAlloc]
public readonly struct BehaviorValue : IEquatable<BehaviorValue>
{
    private readonly double m_number;
    private readonly Float4 m_vector;
    private readonly string? m_text;
    private readonly EntityHandle m_entity;
    private readonly Guid m_asset;

    /// `entity` is NULLABLE rather than defaulted: `default(EntityHandle)` is index nought, a real
    /// entity, where the handle's own parameterless constructor is the invalid one. A value that
    /// carries no handle has to say so, or every bool and every number would answer AsEntity()
    /// with a handle to whatever entity nought is.
    private BehaviorValue(BehaviorValueKind kind, double number = 0.0, Float4 vector = default,
        string? text = null, EntityHandle? entity = null, Guid asset = default)
    {
        Kind = kind;
        m_number = number;
        m_vector = vector;
        m_text = text;
        m_entity = entity ?? EntityHandle.Invalid;
        m_asset = asset;
    }

    public static BehaviorValue None => default;

    public BehaviorValueKind Kind { get; }

    public bool IsNone => Kind == BehaviorValueKind.None;

    public static BehaviorValue FromBool(bool value) =>
        new BehaviorValue(BehaviorValueKind.Bool, value ? 1.0 : 0.0);

    public static BehaviorValue FromInt(long value) =>
        new BehaviorValue(BehaviorValueKind.Int, value);

    public static BehaviorValue FromFloat(float value) =>
        new BehaviorValue(BehaviorValueKind.Float, value);

    public static BehaviorValue FromText(string? value) =>
        new BehaviorValue(BehaviorValueKind.Text, text: value ?? string.Empty);

    public static BehaviorValue FromEntity(EntityHandle value) =>
        new BehaviorValue(BehaviorValueKind.Entity, entity: value);

    /// An AUTHORED entity reference: the scene's entity guid rather than a live handle, which
    /// means nothing in a file. It keeps the Entity kind and carries the guid in the same slot an
    /// asset's id uses, as the Beef's one `Id` field did, so what the kind means stays on disk:
    /// an entity reference stored as an Asset would be collected as one, and the scene would ask
    /// its resource manager for an asset that is really an entity. BehaviorApply resolves it to a
    /// handle when it writes the value into a live instance, which is the one place that knows
    /// both the scene and the property's declared kind.
    public static BehaviorValue FromEntityId(Guid value) =>
        new BehaviorValue(BehaviorValueKind.Entity, asset: value);

    public static BehaviorValue FromFloat3(Float3 value) =>
        new BehaviorValue(BehaviorValueKind.Float3,
            vector: new Float4(value.X, value.Y, value.Z, 0.0f));

    public static BehaviorValue FromFloat4(Float4 value) =>
        new BehaviorValue(BehaviorValueKind.Float4, vector: value);

    public static BehaviorValue FromAsset(Guid value) =>
        new BehaviorValue(BehaviorValueKind.Asset, asset: value);

    /// The value as a bool: a number is true when it is not nought, text when it is not empty.
    public bool AsBool() => Kind switch
    {
        BehaviorValueKind.Bool or BehaviorValueKind.Int or BehaviorValueKind.Float =>
            m_number != 0.0,
        BehaviorValueKind.Text => !string.IsNullOrEmpty(m_text),
        BehaviorValueKind.None => false,
        _ => true,
    };

    public long AsInt() => Kind switch
    {
        BehaviorValueKind.Bool or BehaviorValueKind.Int => (long)m_number,
        BehaviorValueKind.Float => (long)m_number,
        _ => 0,
    };

    public float AsFloat() => Kind switch
    {
        BehaviorValueKind.Bool or BehaviorValueKind.Int or BehaviorValueKind.Float =>
            (float)m_number,
        _ => 0.0f,
    };

    /// The text, or an empty string for a value that is not text. A number does NOT format itself
    /// here: a message's payload is read by whoever knows what it is.
    public string AsText() => m_text ?? string.Empty;

    /// The LIVE handle: a message's entity, or a value read back off a running instance. An
    /// authored reference has none, and names its entity by guid instead (FromEntityId). Kept
    /// behind the kind so the struct's own default, which runs no constructor, answers with the
    /// invalid handle rather than with entity nought.
    public EntityHandle AsEntity() =>
        (Kind == BehaviorValueKind.Entity) ? m_entity : EntityHandle.Invalid;

    public Float3 AsFloat3() => new Float3(m_vector.X, m_vector.Y, m_vector.Z);

    public Float4 AsFloat4() => m_vector;

    /// The id: an Asset's, or an authored Entity reference's. One slot for both, as the Beef's
    /// single `Id` field was.
    public Guid AsAsset() => m_asset;

    public bool Equals(BehaviorValue other) =>
        (Kind == other.Kind)
        && m_number.Equals(other.m_number)
        && m_vector.Equals(other.m_vector)
        && string.Equals(m_text, other.m_text, StringComparison.Ordinal)
        && m_entity.Equals(other.m_entity)
        && (m_asset == other.m_asset);

    public override bool Equals(object? obj) => obj is BehaviorValue other && Equals(other);

    public override int GetHashCode() =>
        HashCode.Combine(Kind, m_number, m_vector, m_text, m_entity, m_asset);

    public static bool operator ==(BehaviorValue a, BehaviorValue b) => a.Equals(b);

    public static bool operator !=(BehaviorValue a, BehaviorValue b) => !a.Equals(b);
}
