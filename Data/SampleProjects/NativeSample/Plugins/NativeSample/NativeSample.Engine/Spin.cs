using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Scenes;
using static Diligent.Core.Math;
using static Diligent.Core.Serialization.Serializing;

namespace NativeSample;

/// Turns its entity about an axis of the entity's own (its local up by default) while the scene
/// simulates: the game's own component, saved with the scene.
[SerializableComponent("nativesample.Spin")]
[DisplayName("Spin")]
[Category("Native Sample")]
[Description("Turns the entity about an axis of its own while the scene simulates.")]
public struct SpinComponent : ISerializable
{
    [DisplayName("Turns Per Second")]
    public float TurnsPerSecond = 0.25f;

    [DisplayName("Axis")]
    public Float3 Axis = new Float3(0.0f, 1.0f, 0.0f);

    public SpinComponent()
    {
    }

    public void Serialize(ISerializer ar)
    {
        SerializeValue(ar, "turnsPerSecond", ref TurnsPerSecond);
        SerializeValue(ar, "axis", ref Axis);
    }
}

/// The spin components of a scene, saved with it; each update turns their entities. The Engine
/// part adds it to every scene.
public sealed class SpinManager : SerializableComponentManager<SpinComponent>
{
    /// BORROWED: the scene owns this manager.
    private Scene? m_scene;

    /// The editor's edit mode does not turn them; a simulating page, play and the player do.
    public override bool IsSimulationOnly => true;

    public override void OnSceneCreate(Scene scene) => m_scene = scene;

    public override void OnUpdate(ScenePhase phase, float deltaTime)
    {
        Scene? scene = m_scene;
        if ((phase != ScenePhase.Update) || (scene == null))
        {
            return;
        }

        ForEach((ref SpinComponent spin, EntityHandle owner) =>
        {
            if (!scene.IsEffectivelyActive(owner))
            {
                return;
            }

            Quaternion turn = Quaternion.FromAxisAngle(spin.Axis,
                spin.TurnsPerSecond * TwoPi * deltaTime);

            // The turn applies in the entity's own frame; normalizing keeps the rotation a unit
            // one over many frames of accumulated products.
            Transform local = scene.GetLocalTransform(owner);
            Quaternion r = local.Rotation * turn;
            float length = Sqrt((r.X * r.X) + (r.Y * r.Y) + (r.Z * r.Z) + (r.W * r.W));
            local.Rotation = (length > 0.0f)
                ? new Quaternion(r.X / length, r.Y / length, r.Z / length, r.W / length)
                : Quaternion.Identity;
            scene.SetLocalTransform(owner, local);
        });
    }
}
