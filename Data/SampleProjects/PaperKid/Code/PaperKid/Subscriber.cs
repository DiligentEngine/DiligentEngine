using System;
using Diligent.Audio;
using Diligent.Core;
using Diligent.Behavior;
using Diligent.Engine.Audio;
using Diligent.Engine.Behavior;
using Diligent.Engine.Input;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using Random = Diligent.Core.Random;

/// Subscriber: a house that takes the paper. On the delivery zone in front of its porch (a static
/// trigger), whose child "Marker" floats above to show the house wants one. The first paper to
/// arrive ("PaperArrived", from Paper) is a delivery: "Delivered" goes out with the points, the
/// marker goes, and the zone switches itself off. It takes no more papers, and an inactive entity
/// has no trigger, so the bike's auto aim (an overlap of the zone group) no longer finds it and
/// stops drawing its arc and ring to a porch already served.
///
/// In a run the scene bus IS the run bus: the Level (which tallies the quota) and the Game (which
/// keeps score) both hear the one "Delivered".
public sealed class Subscriber : EntityBehavior
{
    /// Audio/PaperLand (Kenney, CC0): the slap of the paper on the porch.
    private static readonly Guid LandSound = new Guid("15c1f085-80f5-429a-b858-21b315ab185a");

    /// Audio/Delivered (Kenney, CC0): the chime over it.
    private static readonly Guid DeliveredSound = new Guid("62e647ec-6b76-4dfe-a4af-49204a70894a");

    /// FX/FxSparkle: the sparkle off the porch.
    private static readonly Guid FxSparkle = new Guid("79383ef9-04ef-4b6c-b682-d8456e373eb2");

    /// The pitch each slap is nudged by, so a round of deliveries does not sound like one sample
    /// played five times.
    private static Random s_pitch = Random.FromSystemEntropy();

    private int m_value = 100;

    private bool m_delivered;

    public Subscriber()
    {
        Properties.Bind("value", () => m_value, v => m_value = v);
        Messages.Subscribe("PaperArrived", OnPaperArrived);
    }

    private void OnPaperArrived()
    {
        Scene? scene = Scene;
        if (m_delivered || (scene == null))
        {
            return;
        }

        m_delivered = true;

        RunAudio? audio = FindService<RunAudio>();
        _ = audio?.PlayOneShot(LandSound, AudioBus.Effects, 0.9f, s_pitch.NextFloat(0.95f, 1.05f));
        _ = audio?.PlayOneShot(DeliveredSound, AudioBus.Effects, 0.8f);
        FindService<RunInput>()?.Rumble(0.1f, 0.45f, 0.1f); // a delivery's tap

        Float3 at = scene.GetLocalTransform(Entity).Position;
        _ = scene.GetSystem<PrefabSpawnSystem>()?.Spawn(
            FxSparkle, new Float3(at.X, at.Y + 0.3f, at.Z));
        scene.GetSystem<BehaviorSystem>()?.Emit("Delivered", BehaviorValue.FromInt(m_value));

        EntityHandle marker = scene.FindChildByName(Entity, "Marker");
        if (marker.IsAssigned)
        {
            scene.SetActive(marker, false);
        }

        scene.SetActive(Entity, false);
    }
}
