using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using Xunit;

namespace Diligent.Scenes.Tests;

/// What a component lookup by entity costs: ComponentManager&lt;T&gt;.Get over 100,000 entities, with
/// 10%, 50% and every one of them holding the component, asked for every entity (holders and the
/// rest) in index order and in a shuffled order. Prints `[bench] scene get percent order ns` lines,
/// the median of the timed passes per Get.
///
/// NOT RUN by the battery, and the first benchmark the port has reached. The Beef marked it
/// `[Test(Ignore=true)]`; xunit's counterpart is `Explicit`, which keeps it out of a normal run
/// WITHOUT reporting a skip, so the suite's skip count stays the signal it is. Run it on purpose,
/// from a Release build.
public class ComponentLookupBenchmark
{
    private const int Entities = 100000;
    private const int Passes = 21;

    [Fact(Explicit = true)]
    public void AComponentLookupByEntityOver100000Entities()
    {
        float sink = 0.0f;
        uint[] percents = [10, 50, 100];
        foreach (uint percent in percents)
        {
            using PayloadManager manager = new PayloadManager();
            Core.Random random = new Core.Random(1);
            for (uint index = 0; index < Entities; index++)
            {
                if (random.NextU32() % 100 < percent)
                {
                    _ = manager.Add(new EntityHandle(index, 1));
                }
            }

            List<EntityHandle> inOrder = [];
            for (uint index = 0; index < Entities; index++)
            {
                inOrder.Add(new EntityHandle(index, 1));
            }

            List<EntityHandle> shuffled = [.. inOrder];
            for (int i = shuffled.Count - 1; i > 0; i--)
            {
                int j = (int)(random.NextU32() % (uint)(i + 1));
                (shuffled[i], shuffled[j]) = (shuffled[j], shuffled[i]);
            }

            Console.WriteLine(
                $"[bench] scene get {percent}% index-order {Time(manager, inOrder, ref sink):F2} ns");
            Console.WriteLine(
                $"[bench] scene get {percent}% shuffled {Time(manager, shuffled, ref sink):F2} ns");
        }

        // Keeps the sums alive.
        Assert.True(sink >= 0.0f);
    }

    /// The median nanoseconds per Get of Passes passes asking manager for each of order.
    private static double Time(PayloadManager manager, List<EntityHandle> order, ref float sink)
    {
        List<double> perGet = [];
        for (int pass = 0; pass < Passes; pass++)
        {
            long start = Stopwatch.GetTimestamp();
            float sum = 0.0f;
            foreach (EntityHandle entity in order)
            {
                ref readonly Payload payload = ref manager.Get(entity);
                if (!Unsafe.IsNullRef(in payload))
                {
                    sum += payload.Value;
                }
            }

            double nanos = Stopwatch.GetElapsedTime(start).TotalNanoseconds;
            sink += sum;
            perGet.Add(nanos / order.Count);
        }

        perGet.Sort();
        return perGet[perGet.Count / 2];
    }

    internal struct Payload
    {
        public float Value;
        public uint Pad0;
        public uint Pad1;
        public uint Pad2;

        public Payload() => Value = 1.0f;
    }

    private sealed class PayloadManager : ComponentManager<Payload>
    {
    }
}
