using System.Runtime.CompilerServices;
using Diligent.Core;
using Diligent.Scenes;

namespace Diligent.Engine.Physics;

/// The pool of characters.
public class CharacterComponentManager : SerializableComponentManager<CharacterComponent>,
    ISceneCharacterMotion
{
    /// BORROWED: the scene's physics system while its world runs, else null.
    private IPhysicsReleaser? m_releaser;

    /// An animator walks its character by root motion through this, with no physics dependency:
    /// Move, which keeps gravity, jumps and collisions the controller's.
    public override ISceneCharacterMotion AsCharacterMotion => this;

    public void SetReleaser(IPhysicsReleaser releaser) => m_releaser = releaser;

    public bool HasCharacter(EntityHandle entity) => !Unsafe.IsNullRef(ref Get(entity));

    public void MoveCharacter(EntityHandle entity, Float3 velocity)
    {
        ref CharacterComponent character = ref Edit(entity);
        if (!Unsafe.IsNullRef(ref character))
        {
            character.Move(velocity.X, velocity.Z);
        }
    }

    /// A removed component's character leaves the world with it.
    ///
    /// The Beef cleared its releaser in a destructor, because the base's own destructor swept the
    /// components through here and the physics system might already be gone; the port's teardown
    /// is ordered by Dispose, and the null check carries the same rule.
    protected override void OnComponentDestroyed(ref CharacterComponent component,
        EntityHandle entity)
    {
        if ((m_releaser != null) && component.Character.IsValid)
        {
            m_releaser.ReleaseCharacter(component.Character);
        }

        component.Character = default;
    }
}
