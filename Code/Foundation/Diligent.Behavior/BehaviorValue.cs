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

    private BehaviorValue(BehaviorValueKind kind, double number = 0.0, Float4 vector = default,
        string? text = null, EntityHandle entity = default, Guid asset = default)
    {
        Kind = kind;
        m_number = number;
        m_vector = vector;
        m_text = text;
        m_entity = entity;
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

    public EntityHandle AsEntity() => m_entity;

    public Float3 AsFloat3() => new Float3(m_vector.X, m_vector.Y, m_vector.Z);

    public Float4 AsFloat4() => m_vector;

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
