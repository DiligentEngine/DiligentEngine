using Diligent.Core;
using JoltC;

using static JoltC.JoltCNative;

namespace Diligent.Physics;

/// One worker pool for every world. Each world made its own, a thread per core per world, so a
/// game with a few scenes ran several pools' worth of threads. Refcounted by the worlds: made
/// with the first and gone with the last.
internal static unsafe class PhysicsJobPool
{
    private static readonly object Gate = new object();

    private static int s_users;
    private static JPH_JobSystem* s_pool;

    /// How many worlds hold the pool.
    public static int Users
    {
        get
        {
            lock (Gate)
            {
                return s_users;
            }
        }
    }

    /// The shared pool, made if no world holds it. Paired with Release.
    public static JPH_JobSystem* Acquire()
    {
        lock (Gate)
        {
            if (s_users++ == 0)
            {
                JobSystemThreadPoolConfig config = new JobSystemThreadPoolConfig
                {
                    maxJobs = (uint)JoltCConstants.JPH_MAX_PHYSICS_JOBS,
                    maxBarriers = (uint)JoltCConstants.JPH_MAX_PHYSICS_BARRIERS,

                    // One less than the machine has, since the calling thread joins the step.
                    numThreads = System.Math.Max(JobSystem.LogicalCoreCount - 1, 1),
                };
                s_pool = JPH_JobSystemThreadPool_Create(&config);
            }

            return s_pool;
        }
    }

    public static void Release()
    {
        lock (Gate)
        {
            if (--s_users == 0)
            {
                if (s_pool is not null)
                {
                    JPH_JobSystem_Destroy(s_pool);
                }

                s_pool = null;
            }
        }
    }
}
