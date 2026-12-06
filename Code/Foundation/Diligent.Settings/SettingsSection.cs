using Diligent.Core.Serialization;

namespace Diligent.Settings;

/// One live section: the object, and the qualified type name it is stored under.
///
/// The name is kept rather than derived on demand because it is what the file records and what a
/// later load resolves the type by. The store owns the object.
public sealed class SettingsSection
{
    public string TypeName { get; set; } = string.Empty;

    public ISerializable? Object { get; set; }
}
