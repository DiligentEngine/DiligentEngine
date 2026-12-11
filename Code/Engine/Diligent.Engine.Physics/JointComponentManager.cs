using Diligent.Scenes;

namespace Diligent.Engine.Physics;

/// The pool of joints.
public class JointComponentManager : SerializableComponentManager<JointComponent>
{
    /// BORROWED: the scene's physics system while its world runs, else null.
    private IPhysicsReleaser? m_releaser;

    public void SetReleaser(IPhysicsReleaser releaser) => m_releaser = releaser;

    /// A removed component's joint leaves the world with it.
    protected override void OnComponentDestroyed(ref JointComponent component,
        EntityHandle entity)
    {
        if ((m_releaser != null) && component.Joint.IsValid)
        {
            m_releaser.ReleaseJoint(component.Joint);
        }

        component.Joint = default;
    }
}
