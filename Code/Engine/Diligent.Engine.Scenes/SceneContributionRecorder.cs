using System;
using System.Collections.Generic;
using Diligent.Runtime;
using Diligent.Scenes;

namespace Diligent.Engine.Scenes;

/// Records the scene managers a plugin contributes, so unloading it takes them back out.
///
/// Runtime cannot name Scenes, so it takes a recorder instead of reaching for the contribution
/// registry itself. The host arms this around one plugin's OnLoad, every contribution registered
/// in that window lands in the sink, and each id comes back to Reverse on unload. Without it a
/// plugin would leave managers behind in live scenes while the code that built them is being
/// unmapped.
public sealed class SceneContributionRecorder : IRegistrationRecorder
{
    /// One per process, because the registry it observes is process wide for the same reason: a
    /// plugin loading has to reach the one list every scene consults.
    private static readonly SceneContributionRecorder s_global = new SceneContributionRecorder();

    /// THE ID THE BEEF DID NOT NEED. Its registry keyed a contribution by a uint64 hash of the
    /// system type's name and handed that straight to Remove; this port keys a contribution by
    /// Type (the divergence PORT_STATUS records under the Scene row, since Scene.RemoveSystem
    /// takes the same), while Runtime's recorder contract passes ulong ids it treats as opaque.
    /// So the recorder mints its own and keeps the mapping: Runtime only ever round trips an id
    /// back to Reverse, so what the number means is this recorder's business alone.
    private readonly Dictionary<ulong, Type> m_recorded = [];

    private ulong m_nextId;

    public static SceneContributionRecorder Global => s_global;

    /// How many ids are still outstanding, for a test.
    public int RecordedCount => m_recorded.Count;

    public void Arm(List<ulong> sink)
    {
        ArgumentNullException.ThrowIfNull(sink);

        // A closure where the Beef held a delegate field it owned and freed: Arm and Disarm
        // bracket one OnLoad and never nest, so there is nothing to keep across calls.
        SceneModuleContributions.Global.SetRegistrationObserver(type =>
        {
            m_nextId++;
            m_recorded[m_nextId] = type;
            sink.Add(m_nextId);
        });
    }

    public void Disarm() => SceneModuleContributions.Global.SetRegistrationObserver(null);

    public void Reverse(ulong id)
    {
        if (m_recorded.Remove(id, out Type? type))
        {
            SceneModuleContributions.Global.Remove(type);
        }
    }
}
