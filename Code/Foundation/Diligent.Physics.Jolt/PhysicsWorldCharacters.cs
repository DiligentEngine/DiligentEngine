using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Diligent.Core;
using JoltC;

using static Diligent.Core.Math;
using static JoltC.JoltCNative;

namespace Diligent.Physics;

/// Character controllers: swept capsules with slope, stair and floor handling.
public sealed unsafe partial class PhysicsWorld
{
    // ==================== characters ====================

    public CharacterId CreateCharacter(CharacterDesc desc)
    {
        JPH_CharacterVirtualSettings settings = default;
        JPH_CharacterVirtualSettings_Init(&settings);

        // Init hands back a default empty shape holding a reference, so replacing the pointer
        // below would strand it.
        if (settings.@base.shape is not null)
        {
            JPH_Shape_Destroy((JPH_Shape*)settings.@base.shape);
        }

        JPH_Shape* shape = (JPH_Shape*)JPH_CapsuleShape_Create(desc.CapsuleHalfHeight,
            desc.CapsuleRadius);
        if (shape is null)
        {
            return CharacterId.Invalid;
        }

        try
        {
            settings.@base.shape = shape;

            // Support only under the BOTTOM sphere: standing on a ledge at waist height is not
            // standing on it.
            settings.@base.supportingVolume = new JPH_Plane
            {
                normal = new JPH_Vec3 { x = 0.0f, y = 1.0f, z = 0.0f },
                distance = -desc.CapsuleHalfHeight,
            };
            settings.@base.maxSlopeAngle = desc.MaxSlopeDegrees
                * (JoltCConstants.JPH_M_PI / 180.0f);
            settings.mass = desc.Mass;
            settings.maxStrength = desc.MaxStrength;

            // An inner body of the same capsule makes the character part of the world: rays,
            // overlaps and sweeps find it (with its user word), and dynamic bodies collide with
            // it. The character itself never collides with its own inner body.
            settings.innerBodyShape = shape;
            settings.innerBodyLayer = PhysicsLayers.From(PhysicsLayers.Character, 0);

            JPH_Vec3 position = ToJolt(desc.Position);
            JPH_Quat rotation = ToJolt(Quaternion.Identity);
            JPH_CharacterVirtual* character = JPH_CharacterVirtual_Create(&settings, &position,
                &rotation, desc.UserData, m_system);
            if (character is null)
            {
                return CharacterId.Invalid;
            }

            // Characters block each other: each is checked against the rest as it moves.
            JPH_CharacterVirtual_SetCharacterVsCharacterCollision(character, m_characterCollision);
            JPH_CharacterVsCharacterCollisionSimple_AddCharacter(m_characterCollision, character);

            CharacterSlot slot = new CharacterSlot
            {
                Character = character,
                StepUp = desc.StepUp,
                StepDown = desc.StepDown,
                Sensors = [],
            };
            CharacterId id = m_characters.Allocate(slot);
            if (!id.IsValid)
            {
                DestroyCharacterSlot(slot);
            }

            return id;
        }
        finally
        {
            JPH_Shape_Destroy(shape);
        }
    }

    public void DestroyCharacter(CharacterId id)
    {
        if (m_characters.Free(id, out CharacterSlot slot))
        {
            DestroyCharacterSlot(slot);
        }
    }

    /// Destroying the character removes its inner body too. The Beef deleted the slot's sensor
    /// list here; in C# it is the collector's.
    private void DestroyCharacterSlot(CharacterSlot slot)
    {
        JPH_CharacterVsCharacterCollisionSimple_RemoveCharacter(m_characterCollision,
            slot.Character);
        JPH_CharacterBase_Destroy((JPH_CharacterBase*)slot.Character);
    }

    /// The FULL velocity for the coming update: the caller folds gravity and jumping in.
    public void SetCharacterVelocity(CharacterId id, Float3 velocity)
    {
        ref CharacterSlot slot = ref m_characters.Get(id);
        if (Unsafe.IsNullRef(ref slot))
        {
            return;
        }

        JPH_Vec3 value = ToJolt(velocity);
        JPH_CharacterVirtual_SetLinearVelocity(slot.Character, &value);
    }

    public Float3 CharacterVelocity(CharacterId id)
    {
        ref CharacterSlot slot = ref m_characters.Get(id);
        if (Unsafe.IsNullRef(ref slot))
        {
            return new Float3(0, 0, 0);
        }

        JPH_Vec3 value = default;
        JPH_CharacterVirtual_GetLinearVelocity(slot.Character, &value);
        return FromJolt(value);
    }

    /// The most it pushes a dynamic body with, in newtons. Set live each step, so an authored or
    /// inspector change takes effect; creating one seeds it too.
    public void SetCharacterStrength(CharacterId id, float strength)
    {
        ref CharacterSlot slot = ref m_characters.Get(id);
        if (Unsafe.IsNullRef(ref slot))
        {
            return;
        }

        JPH_CharacterVirtual_SetMaxStrength(slot.Character, strength);
    }

    /// Sweeps the character against the world: sliding, stairs and sticking to the floor. Once per
    /// fixed step, AFTER the step itself.
    public void UpdateCharacter(CharacterId id, float deltaTime)
    {
        ref CharacterSlot slot = ref m_characters.Get(id);
        if (Unsafe.IsNullRef(ref slot))
        {
            return;
        }

        JPH_ExtendedUpdateSettings settings = new JPH_ExtendedUpdateSettings
        {
            walkStairsStepUp = new JPH_Vec3 { x = 0.0f, y = slot.StepUp, z = 0.0f },
            stickToFloorStepDown = new JPH_Vec3 { x = 0.0f, y = -slot.StepDown, z = 0.0f },
            walkStairsMinStepForward = 0.02f,
            walkStairsStepForwardTest = 0.15f,
            walkStairsCosAngleForwardContact =
                Cos(75.0f * (JoltCConstants.JPH_M_PI / 180.0f)),
            walkStairsStepDownExtra = default,
        };

        // It sweeps against the DYNAMIC layer's filters, which is what a character collides with;
        // its own group is nought, since a character is not a designer group member. Other
        // characters' inner bodies are left out: characters meet through the character check.
        JPH_BodyFilter* sweep = JPH_BodyFilter_Create((void*)NoCharacters);
        try
        {
            JPH_CharacterVirtual_ExtendedUpdate(slot.Character, deltaTime, &settings,
                PhysicsLayers.From(PhysicsLayer.Dynamic, 0), m_system, sweep, null);
        }
        finally
        {
            JPH_BodyFilter_Destroy(sweep);
        }

        SenseTriggers(ref slot);
    }

    /// After a character's sweep: the triggers it now stands inside against those of the last
    /// sweep, raised as TriggerEnter and TriggerExit into the contact stream the bodies feed (the
    /// trigger on side A, the character's user word on side B, at the character). A character is
    /// not a body in the solver, so no contact reports them otherwise; they are drained with the
    /// next step's contacts.
    private void SenseTriggers(ref CharacterSlot slot)
    {
        JPH_CharacterVirtual* character = slot.Character;

        // The triggers the capsule overlaps where the sweep left it, each body once.
        List<BodyId> inside = [];
        JPH_BodyFilter* sensorsOnly = JPH_BodyFilter_Create((void*)SensorsOnly);
        GCHandle handle = GCHandle.Alloc(inside);
        try
        {
            JPH_Mat4 transform = default;
            JPH_CharacterVirtual_GetCenterOfMassTransform(character, &transform);
            JPH_CollideShapeSettings settings = default;
            JPH_CollideShapeSettings_Init(&settings);
            JPH_Vec3 scale = new JPH_Vec3 { x = 1.0f, y = 1.0f, z = 1.0f };
            JPH_Vec3 baseOffset = default;
            _ = JPH_NarrowPhaseQuery_CollideShape2(JPH_PhysicsSystem_GetNarrowPhaseQuery(m_system),
                JPH_CharacterBase_GetShape((JPH_CharacterBase*)character), &scale, &transform,
                &settings, &baseOffset,
                JPH_CollisionCollectorType.JPH_CollisionCollectorType_AllHit, &CollectOverlap,
                UserWord(handle), null, null, sensorsOnly, null);
        }
        finally
        {
            handle.Free();
            JPH_BodyFilter_Destroy(sensorsOnly);
        }

        JPH_Vec3 position = default;
        JPH_CharacterVirtual_GetPosition(character, &position);
        Float3 at = FromJolt(position);
        ulong characterUser = JPH_CharacterVirtual_GetUserData(character);
        List<BodyId> before = slot.Sensors;
        foreach (BodyId sensor in inside)
        {
            if (!before.Contains(sensor))
            {
                RaiseCharacterTrigger(ContactKind.TriggerEnter, sensor, characterUser, at);
            }
        }

        foreach (BodyId sensor in before)
        {
            if (!inside.Contains(sensor))
            {
                RaiseCharacterTrigger(ContactKind.TriggerExit, sensor, characterUser, at);
            }
        }

        before.Clear();
        before.AddRange(inside);
    }

    /// A character's trigger event, as the listener reports a body's.
    private void RaiseCharacterTrigger(ContactKind kind, BodyId sensor, ulong characterUser,
        Float3 at)
    {
        ContactEvent contact = new ContactEvent();
        contact.Kind = kind;
        contact.BodyA = sensor;
        contact.UserA = JPH_BodyInterface_GetUserData(Bodies, ToJolt(sensor));
        contact.UserB = characterUser;
        contact.Point = at;
        Buffer(contact);
    }

    public Float3 CharacterPosition(CharacterId id)
    {
        ref CharacterSlot slot = ref m_characters.Get(id);
        if (Unsafe.IsNullRef(ref slot))
        {
            return new Float3(0, 0, 0);
        }

        JPH_Vec3 value = default;
        JPH_CharacterVirtual_GetPosition(slot.Character, &value);
        return FromJolt(value);
    }

    /// A teleport.
    public void SetCharacterPosition(CharacterId id, Float3 position)
    {
        ref CharacterSlot slot = ref m_characters.Get(id);
        if (Unsafe.IsNullRef(ref slot))
        {
            return;
        }

        JPH_Vec3 value = ToJolt(position);
        JPH_CharacterVirtual_SetPosition(slot.Character, &value);
    }

    /// The normal of the ground the character stands on as of its last update (unit, world space):
    /// a board or a sled steers by it, gravity along a slope being gravity minus its part along
    /// the normal. Straight up in the air, when nothing supports the character (Jolt then leaves a
    /// zero normal) and for an unknown character: never a zero vector.
    public Float3 CharacterGroundNormal(CharacterId id)
    {
        Float3 up = new Float3(0.0f, 1.0f, 0.0f);
        ref CharacterSlot slot = ref m_characters.Get(id);
        if (Unsafe.IsNullRef(ref slot))
        {
            return up;
        }

        JPH_CharacterBase* character = (JPH_CharacterBase*)slot.Character;
        if (JPH_CharacterBase_GetGroundState(character) == JPH_GroundState.JPH_GroundState_InAir)
        {
            return up;
        }

        JPH_Vec3 value = default;
        JPH_CharacterBase_GetGroundNormal(character, &value);
        Float3 normal = FromJolt(value);
        float lengthSquared = (normal.X * normal.X) + (normal.Y * normal.Y)
            + (normal.Z * normal.Z);
        return (lengthSquared > 1.0e-6f) ? normal / Sqrt(lengthSquared) : up;
    }

    public CharacterGround GetCharacterGround(CharacterId id)
    {
        ref CharacterSlot slot = ref m_characters.Get(id);
        if (Unsafe.IsNullRef(ref slot))
        {
            return CharacterGround.InAir;
        }

        return JPH_CharacterBase_GetGroundState((JPH_CharacterBase*)slot.Character) switch
        {
            JPH_GroundState.JPH_GroundState_OnGround => CharacterGround.OnGround,
            JPH_GroundState.JPH_GroundState_OnSteepGround => CharacterGround.OnSteepGround,
            JPH_GroundState.JPH_GroundState_NotSupported => CharacterGround.NotSupported,
            _ => CharacterGround.InAir,
        };
    }
}
