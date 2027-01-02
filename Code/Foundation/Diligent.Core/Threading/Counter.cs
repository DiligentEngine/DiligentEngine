namespace Diligent.Core;

using System.Collections.Generic;
using System.Threading;

/// A completion counter. Jobs signal it by decrementing on completion, and may depend on it by
/// running only once it reaches zero.
///
/// Caller-SEEDED: Submit does not add to it, so construct it with the number of jobs about to be
/// submitted against it. Seeding it below that count makes a wait return while jobs are still
/// running; above it, the wait never ends.
///
/// The Beef also said caller-OWNED, and that it had to be kept alive until every wait on it had
/// finished. The collector keeps it alive here, which is why <see cref="JobSystem.Wait"/> no
/// longer ends with a fence against its own caller freeing it.
///
/// The three fields below are `internal` where the Beef reached them with `[Friend]`: the
/// JobSystem drives the count and the continuations, and nothing outside this assembly may.
public sealed class Counter
{
    internal readonly object Gate = new object();

    internal int Count;

    internal readonly List<JobItem> Continuations = [];

    /// The pools with a thread asleep in a Wait on this counter, woken when it reaches zero.
    internal readonly List<JobSystem> Waiters = [];

    public Counter(int initial = 0)
    {
        Count = initial;
    }

    public int Value => Volatile.Read(ref Count);
}
