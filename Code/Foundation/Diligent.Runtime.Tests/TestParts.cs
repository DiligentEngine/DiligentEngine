using System.Collections.Generic;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;

namespace Diligent.Runtime.Tests;

[Serialized]
internal sealed partial class PluginOwnedType
{
    public int Value;
}

[Serialized]
internal sealed partial class HostOwnedType
{
    public int Value;
}

/// A part that registers a subsystem and a serializable type, the way a real one would.
internal sealed class TestPart : PluginPart
{
    private readonly string m_name;
    private Recording? m_subsystem;

    public TestPart(string name) => m_name = name;

    public bool RegistersASerializable { get; set; }

    /// Whether the load DESCRIBES a type, which is what a plugin's reflect catalog does: the
    /// loader observes the catalog across the load exactly as it observes the serializable
    /// registry, so a description comes back out with the part.
    public bool DescribesAType { get; set; }

    /// The full name of what DescribesAType adds.
    public const string DescribedTypeName = "Plugin.Probe.DescribedType";

    /// Off for tests that only care about ordering. Two parts registering the SAME subsystem type
    /// is a genuine conflict, and not the thing under test here.
    public bool RegistersASubsystem { get; set; } = true;

    public override string PluginId => m_name;

    public override PluginPartKind Kind => PluginPartKind.Engine;

    public override void Load(PluginContext context)
    {
        Trace.Add($"{m_name}.load");

        if (RegistersASubsystem)
        {
            m_subsystem = new Recording(m_name, 0);
            _ = context.Subsystems.RegisterSubsystem(m_subsystem);
        }

        if (RegistersASerializable)
        {
            GlobalSerializableRegistry.Current.Register(PluginOwnedType.StableTypeId,
                () => new PluginOwnedType());
        }

        if (DescribesAType)
        {
            GlobalTypeCatalog.Current.Add(new TypeDescriptor("DescribedType", "Plugin.Probe",
                null, [], [], []));
        }
    }

    public override void Unload(PluginContext context)
    {
        Trace.Add($"{m_name}.unload");

        // The part owns its subsystem, so it takes it back out itself: the recording reverses
        // registrations, not what a part made.
        if (m_subsystem is not null)
        {
            context.Subsystems.RemoveSubsystem<Recording>();
            m_subsystem = null;
        }
    }
}

/// A recorder over a table Runtime knows nothing about, standing in for the scene manager's
/// contributions.
///
/// This is the shape a layer above Runtime supplies: its own table, its own ids, armed and
/// reversed by the host along with everything else.
internal sealed class FakeContributionRecorder : IRegistrationRecorder
{
    private List<ulong>? m_sink;

    /// The layer's own table.
    public List<ulong> Contributions { get; } = [];

    public int ArmCount { get; private set; }

    public int DisarmCount { get; private set; }

    /// What a plugin calls into. Only a REAL addition is reported, because reversing one another
    /// party already owned would tear out something still in use.
    public void Contribute(ulong id)
    {
        if (Contributions.Contains(id))
        {
            return;
        }

        Contributions.Add(id);
        m_sink?.Add(id);
    }

    public void Arm(List<ulong> sink)
    {
        m_sink = sink;
        ArmCount++;
    }

    public void Disarm()
    {
        m_sink = null;
        DisarmCount++;
    }

    public void Reverse(ulong id) => Contributions.Remove(id);
}

/// A part whose load contributes to a table above Runtime.
internal sealed class ContributingPart : PluginPart
{
    private readonly FakeContributionRecorder m_recorder;
    private readonly ulong m_id;

    public ContributingPart(FakeContributionRecorder recorder, ulong id)
    {
        m_recorder = recorder;
        m_id = id;
    }

    public override string PluginId => "contributor";

    public override PluginPartKind Kind => PluginPartKind.Engine;

    public override void Load(PluginContext context) => m_recorder.Contribute(m_id);
}
