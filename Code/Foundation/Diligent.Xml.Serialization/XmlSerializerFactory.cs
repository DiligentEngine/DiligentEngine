using Diligent.Core.Serialization;

namespace Diligent.Xml.Serialization;

/// The XML format, as a factory a store can be handed.
///
/// The Beef put this in a nameless static, a free function; C# has none, so it lives on a static
/// class a caller brings in with `using static` where it wants the bare name.
public static class XmlFormat
{
    /// A factory that makes XML serializers.
    ///
    /// This is how a content database gets an XML format without importing one: it is handed the
    /// factory and never names the backend.
    public static SerializerFactory XmlSerializerFactory() =>
        (stream, mode) => new XmlSerializerContext(stream, mode);
}
