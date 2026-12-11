using Diligent.Net.Manager;
using Diligent.Run;
using Diligent.Runtime;

namespace Diligent.Engine.Net;

/// The once per context networking subsystem, and the owner of the TRANSPORT PUMP.
///
/// Networking splits in two. Injecting the component manager is a once per context concern, which
/// is this; the live endpoint, server or client, is per running game and belongs to that game's
/// controller. Authoring a network component on an entity is then all a game needs for it to
/// replicate.
///
/// Replication itself rides the per scene fixed lane. This is the socket half.
public sealed class NetworkSubsystem : Subsystem
{
    // The component's own reflection is what the serializer reads, so there is no reflected
    // component to register and no OnInit to write.

    /// The transport pump, on the subsystem manager's lane.
    ///
    /// PostUpdate rather than BeginFrame so a server's sends, queued this frame by the per scene
    /// fixed lane, flush on the SAME frame whatever order the subsystems sort in. What arrives is
    /// buffered here and applied by the next frame's fixed lane, where interpolation absorbs the
    /// lag.
    ///
    /// The endpoints are the runs': each run's network controller (its INetworkController service)
    /// holds its live endpoint, re-read every frame, so no endpoint is held across frames.
    // The transport applies replication deltas, which write components by REFLECTION: the seam is
    // open question 6, and the base's PostUpdate carries no annotation to inherit.
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Replication moves components by reflection by design; see open question 6.")]
    public override void PostUpdate(float deltaTime)
    {
        IRunManager? runs = Manager?.RunManager;
        if (runs == null)
        {
            return;
        }

        float deltaMs = deltaTime * 1000.0f;
        runs.ForEachRun(run =>
        {
            INetworkController? controller = RunServices.Get<INetworkController>(run);
            NetworkManager? endpoint = controller?.NetEndpoint;
            if (endpoint == null)
            {
                return;
            }

            // A message's handler may stop the networking or replace the scene: that waits until
            // the pump has returned.
            run.Mutations.Enter();
            endpoint.UpdateTransport(deltaMs);
            run.Mutations.Leave();
            run.Mutations.Flush();
        });
    }
}
