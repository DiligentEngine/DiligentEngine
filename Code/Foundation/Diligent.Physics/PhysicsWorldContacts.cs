using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using JoltC;

using static Diligent.Core.Math;
using static JoltC.JoltCNative;

namespace Diligent.Physics;

/// Contacts: buffered by the backend's worker threads during a step, settled after it.
public sealed unsafe partial class PhysicsWorld
{
    // ==================== contacts ====================

    /// One body pair's contact. Contacts are counted per body pair, not per sub-shape pair: a
    /// compound's children touching one body are one contact, begun on the first and ended with
    /// the last. The backend removes a contact when its bodies fall asleep, though they still
    /// touch; such a pair is kept, asleep, and ends only if its bodies wake apart. A sensor's pair
    /// ends as a trigger exit.
    private struct ContactPair
    {
        public BodyId BodyA;
        public BodyId BodyB;
        public ulong UserA;
        public ulong UserB;

        /// Sub-shape contacts this step.
        public uint Touching;

        public bool Sensor;

        /// Removed by sleep, still touching.
        public bool Asleep;
    }

    /// Jolt's invalid body id.
    private const uint JoltInvalidBody = 0xFFFFFFFF;

    /// A body id carries Jolt's index and sequence number in its low 32 bits; Jolt's invalid id
    /// is the engine's invalid id.
    private static uint ToJolt(BodyId id) => id.IsValid ? (uint)id.Value : JoltInvalidBody;

    private static BodyId FromJolt(uint id) =>
        (id == JoltInvalidBody) ? new BodyId() : new BodyId(id);

    private static ulong PairKey(uint a, uint b) => ((ulong)a << 32) | b;

    /// The pair's record IN PLACE, or a null reference; under the contact lock.
    ///
    /// The Beef returned a pointer from its dictionary's TryGetRef. A C# dictionary gives the same
    /// thing as a `ref`, which callers test with Unsafe.IsNullRef: writing through a copy would
    /// lose every count this bookkeeping turns on.
    private ref ContactPair FindPair(ulong key)
        => ref CollectionsMarshal.GetValueRefOrNullRef(m_contactPairs, key);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnContactAdded(void* user, JPH_Body* bodyA, JPH_Body* bodyB,
        JPH_ContactManifold* manifold, JPH_ContactSettings* settings)
    {
        PhysicsWorld world = Target<PhysicsWorld>(user);

        ContactEvent contact = new ContactEvent();

        // A sensor on either side makes this an overlap rather than a collision: the solver ran no
        // response for it.
        contact.Kind = ((JPH_Body_IsSensor(bodyA) != 0) || (JPH_Body_IsSensor(bodyB) != 0))
            ? ContactKind.TriggerEnter
            : ContactKind.Begin;
        contact.BodyA = FromJolt(JPH_Body_GetID(bodyA));
        contact.BodyB = FromJolt(JPH_Body_GetID(bodyB));
        contact.UserA = JPH_Body_GetUserData(bodyA);
        contact.UserB = JPH_Body_GetUserData(bodyB);

        JPH_Vec3 normal = default;
        JPH_ContactManifold_GetWorldSpaceNormal(manifold, &normal);
        contact.Normal = FromJolt(normal);

        if (JPH_ContactManifold_GetPointCount(manifold) > 0)
        {
            JPH_Vec3 point = default;
            JPH_ContactManifold_GetWorldSpaceContactPointOn1(manifold, 0, &point);
            contact.Point = FromJolt(point);
        }

        // The APPROACH SPEED rather than a solver impulse: the backend does not surface the true
        // impulse cleanly here, and the relative velocity along the normal is the honest measure of
        // how hard the two met.
        JPH_Vec3 velocityA = default;
        JPH_Vec3 velocityB = default;
        JPH_Body_GetLinearVelocity(bodyA, &velocityA);
        JPH_Body_GetLinearVelocity(bodyB, &velocityB);
        contact.Speed = Abs(
            Dot(FromJolt(velocityA) - FromJolt(velocityB), contact.Normal));

        ulong key = PairKey(ToJolt(contact.BodyA), ToJolt(contact.BodyB));
        lock (world.m_contactLock)
        {
            if (!world.m_contactPairs.ContainsKey(key))
            {
                ContactPair fresh = default;
                fresh.BodyA = contact.BodyA;
                fresh.BodyB = contact.BodyB;
                fresh.UserA = contact.UserA;
                fresh.UserB = contact.UserB;
                fresh.Sensor = contact.Kind == ContactKind.TriggerEnter;
                world.m_contactPairs[key] = fresh;
            }

            ref ContactPair pair = ref world.FindPair(key);
            pair.Touching++;
            if (pair.Touching > 1)
            {
                return; // another child of the same pair: already begun
            }

            if (pair.Asleep)
            {
                pair.Asleep = false; // woke still touching: the contact never ended
                return;
            }

            world.m_contacts.Add(contact);
        }
    }

    /// A sub-shape contact went. Nothing here reads a body, which the backend forbids inside this
    /// callback: whether the pair separated or fell asleep is decided after the step.
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnContactRemoved(void* user, JPH_SubShapeIDPair* subShapes)
    {
        PhysicsWorld world = Target<PhysicsWorld>(user);
        ulong key = PairKey(subShapes->Body1ID, subShapes->Body2ID);
        lock (world.m_contactLock)
        {
            ref ContactPair pair = ref world.FindPair(key);
            if (Unsafe.IsNullRef(ref pair) || (pair.Touching == 0))
            {
                return;
            }

            pair.Touching--;
            if (pair.Touching == 0)
            {
                world.m_endedPairs.Add(key); // decided after the step: separated, or asleep
            }
        }
    }

    /// What a body is doing after a step, for a pair's ending: gone, awake, or still (asleep, or
    /// static and so never moving on its own).
    private enum BodyState
    {
        Gone,
        Awake,
        Still,
    }

    private BodyState StateOf(BodyId id)
    {
        JPH_BodyLockInterface* bodies = JPH_PhysicsSystem_GetBodyLockInterface(m_system);
        JPH_BodyLockRead bodyLock = default;
        JPH_BodyLockInterface_LockRead(bodies, ToJolt(id), &bodyLock);
        try
        {
            if (bodyLock.body is null)
            {
                return BodyState.Gone;
            }

            return ((JPH_Body_IsStatic(bodyLock.body) != 0)
                || (JPH_Body_IsActive(bodyLock.body) == 0))
                ? BodyState.Still
                : BodyState.Awake;
        }
        finally
        {
            JPH_BodyLockInterface_UnlockRead(bodies, &bodyLock);
        }
    }

    /// Ends a pair: a sensor's as a trigger exit. A destroyed body's side has user word nought, so
    /// a subsystem skips it rather than acting on a corpse.
    private void EndPair(ContactPair pair, bool goneA, bool goneB)
    {
        ContactEvent contact = new ContactEvent();
        contact.Kind = pair.Sensor ? ContactKind.TriggerExit : ContactKind.End;
        contact.BodyA = pair.BodyA;
        contact.BodyB = pair.BodyB;
        contact.UserA = goneA ? 0 : pair.UserA;
        contact.UserB = goneB ? 0 : pair.UserB;
        m_contacts.Add(contact);
    }

    /// After a step, when bodies may be read: a pair whose bodies woke apart ends now; a pair that
    /// lost its last contact ends unless its bodies only fell asleep.
    private void FinishContacts()
    {
        lock (m_contactLock)
        {
            for (int i = 0; i < m_asleepPairs.Count;)
            {
                ulong key = m_asleepPairs[i];
                ref ContactPair pair = ref FindPair(key);
                if (Unsafe.IsNullRef(ref pair) || !pair.Asleep)
                {
                    RemoveAtFast(m_asleepPairs, i); // touching again: woke still in contact
                    continue;
                }

                BodyState a = StateOf(pair.BodyA);
                BodyState b = StateOf(pair.BodyB);
                if ((a == BodyState.Still) && (b == BodyState.Still))
                {
                    i++; // still asleep together
                    continue;
                }

                // Woke (or went) without touching again.
                EndPair(pair, a == BodyState.Gone, b == BodyState.Gone);
                _ = m_contactPairs.Remove(key);
                RemoveAtFast(m_asleepPairs, i);
            }

            foreach (ulong key in m_endedPairs)
            {
                ref ContactPair pair = ref FindPair(key);
                if (Unsafe.IsNullRef(ref pair) || (pair.Touching > 0) || pair.Asleep)
                {
                    continue; // touching again within the step, or already handled
                }

                BodyState a = StateOf(pair.BodyA);
                BodyState b = StateOf(pair.BodyB);
                if ((a == BodyState.Still) && (b == BodyState.Still))
                {
                    // Fell asleep in contact (or at rest inside a sensor): still touching.
                    pair.Asleep = true;
                    m_asleepPairs.Add(key);
                    continue;
                }

                EndPair(pair, a == BodyState.Gone, b == BodyState.Gone);
                _ = m_contactPairs.Remove(key);
            }

            m_endedPairs.Clear();
        }
    }

    /// The Beef's List.RemoveAtFast: the last element takes the hole, so removal is constant time
    /// and the order is not kept. C#'s List has no such method.
    private static void RemoveAtFast(List<ulong> list, int index)
    {
        list[index] = list[^1];
        list.RemoveAt(list.Count - 1);
    }

    /// Appends one event. Called from the backend's WORKER THREADS, which is the whole reason for
    /// the lock.
    private void Buffer(ContactEvent contact)
    {
        lock (m_contactLock)
        {
            m_contacts.Add(contact);
        }
    }

    /// Moves everything buffered since the last drain. APPENDS, so a caller may drain several
    /// worlds into one list.
    public void DrainContacts(List<ContactEvent> outEvents)
    {
        ArgumentNullException.ThrowIfNull(outEvents);

        lock (m_contactLock)
        {
            outEvents.AddRange(m_contacts);
            m_contacts.Clear();
        }
    }
}
