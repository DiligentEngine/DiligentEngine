using System.Runtime.CompilerServices;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;
using Diligent.Runtime;

namespace PluginUnload.Part;

/// A component type the plugin owns, as a real plugin's components are.
[Serialized]
public sealed partial class ProbeComponent
{
    public int Value;
}

/// A subsystem the plugin owns, which its Unload takes back out.
public sealed class ProbeSubsystem : Subsystem
{
}

/// The part: a subsystem, a serializable type and a type description, the three kinds of thing
/// a real Engine part registers.
public sealed class ProbePart : PluginPart
{
    public const string Id = "probe";

    public override string PluginId => Id;

    public override PluginPartKind Kind => PluginPartKind.Engine;

    public override string ManifestXml => ProbeManifest.Xml;

    public override void Load(PluginContext context)
    {
        _ = context.Subsystems.RegisterSubsystem(new ProbeSubsystem());
        GlobalSerializableRegistry.Current.Register(ProbeComponent.StableTypeId,
            () => new ProbeComponent());
        GlobalTypeCatalog.Current.Add(new TypeDescriptor("ProbeComponent", "PluginUnload.Part",
            null, [], [], []));
    }

    public override void Unload(PluginContext context) =>
        context.Subsystems.RemoveSubsystem<ProbeSubsystem>();
}

/// How a real part registers itself: as its assembly loads.
internal static class ProbeRegistration
{
    [ModuleInitializer]
    internal static void Register() => PluginRegistry.Register(new ProbePart());
}
