using System.Collections.Generic;
using Xunit;

namespace Diligent.Core.Generators.Tests;

/// What [NoAlloc] catches, and just as importantly what it leaves alone.
///
/// A performance rule that cries wolf gets suppressed wholesale, so every case here that proves a
/// report has a sibling proving the allocation-free form is silent. The probes are deliberately
/// small: each one is the shape an engine body would actually be written in.
public class NoAllocAnalyzerTests
{
    private const string Preamble = """
        using System;
        using System.Collections.Generic;
        using System.Linq;
        using Diligent.Core;

        namespace Probe;

        """;

    private static AnalyzerRun Run(string source)
    {
        AnalyzerRun run = GeneratorHarness.Analyze(new NoAllocAnalyzer(), Preamble + source);
        Assert.Empty(run.Errors);
        return run;
    }

    private static void Silent(string source) => Assert.Empty(Run(source).Reported);

    private static List<string> Reports(string source)
    {
        AnalyzerRun run = Run(source);
        Assert.All(run.Reported, d => Assert.Equal("DLG1001", d.Id));
        return run.Messages();
    }

    /// Nothing is reported where the attribute is absent, however freely the body allocates.
    /// The rule is opt in, because most code is allowed to allocate.
    [Fact]
    public void AnUnmarkedBodyMayAllocateFreely()
    {
        Silent("""
            internal sealed class Loose
            {
                public object Make() => new object();
            }
            """);
    }

    [Fact]
    public void ConstructingAReferenceTypeIsReported()
    {
        List<string> reports = Reports("""
            internal sealed class Hot
            {
                [NoAlloc]
                public object Make() => new object();
            }
            """);

        Assert.Single(reports);
        Assert.Contains("constructs 'object'", reports[0], System.StringComparison.Ordinal);
    }

    /// A struct is the whole point of the rule: `new` on one costs nothing, so the rule must not
    /// stand in the way of writing it.
    [Fact]
    public void ConstructingAStructIsSilent()
    {
        Silent("""
            internal struct Point
            {
                public int X;

                public Point(int x)
                {
                    X = x;
                }
            }

            internal sealed class Hot
            {
                [NoAlloc]
                public int Make() => new Point(3).X;
            }
            """);
    }

    [Fact]
    public void AnArrayIsReportedAndStackallocIsNot()
    {
        List<string> reports = Reports("""
            internal sealed class Hot
            {
                [NoAlloc]
                public int Sum()
                {
                    int[] values = new int[4];
                    return values[0];
                }
            }
            """);

        Assert.Single(reports);
        Assert.Contains("creates an array", reports[0], System.StringComparison.Ordinal);

        Silent("""
            internal sealed class Hot
            {
                [NoAlloc]
                public int Sum()
                {
                    Span<int> values = stackalloc int[4];
                    return values[0];
                }
            }
            """);
    }

    /// An empty array is not an allocation: the compiler hands over the cached one.
    [Fact]
    public void AnEmptyArrayIsSilent()
    {
        Silent("""
            internal sealed class Hot
            {
                [NoAlloc]
                public int[] None() => new int[0];
            }
            """);
    }

    /// Boxing is the allocation with no syntax of its own, and the one this rule exists for.
    [Fact]
    public void BoxingIsReported()
    {
        List<string> reports = Reports("""
            internal sealed class Hot
            {
                [NoAlloc]
                public object Hold(int value) => value;
            }
            """);

        Assert.Single(reports);
        Assert.Contains("boxes 'int' into 'object'", reports[0], System.StringComparison.Ordinal);
    }

    /// Boxing into an interface counts, which is how a struct reaching for an interface quietly
    /// costs a block per call.
    [Fact]
    public void BoxingIntoAnInterfaceIsReported()
    {
        List<string> reports = Reports("""
            internal struct Tick : IDisposable
            {
                public void Dispose()
                {
                }
            }

            internal sealed class Hot
            {
                [NoAlloc]
                public IDisposable Hold(Tick tick) => tick;
            }
            """);

        Assert.Single(reports);
        Assert.Contains("boxes 'Tick' into 'IDisposable'", reports[0], System.StringComparison.Ordinal);
    }

    /// A generic constrained to the interface is the allocation-free way to write that, and it
    /// must read as such.
    [Fact]
    public void AConstrainedGenericIsSilent()
    {
        Silent("""
            internal sealed class Hot
            {
                [NoAlloc]
                public void Close<T>(T value)
                    where T : struct, IDisposable
                {
                    value.Dispose();
                }
            }
            """);
    }

    [Fact]
    public void AnInterpolatedStringIsReported()
    {
        List<string> reports = Reports("""
            internal sealed class Hot
            {
                [NoAlloc]
                public string Describe(int value) => $"value {value}";
            }
            """);

        Assert.Single(reports);
        Assert.Contains("interpolated string", reports[0], System.StringComparison.Ordinal);
    }

    /// A constant string, interpolated or concatenated, is folded by the compiler and allocates
    /// nothing at run time.
    [Fact]
    public void AConstantStringIsSilent()
    {
        Silent("""
            internal sealed class Hot
            {
                [NoAlloc]
                public string Fixed() => $"no {"holes"}";

                [NoAlloc]
                public string Joined() => "a" + "b";
            }
            """);
    }

    [Fact]
    public void ConcatenatingStringsIsReported()
    {
        List<string> reports = Reports("""
            internal sealed class Hot
            {
                [NoAlloc]
                public string Join(string left, string right) => left + right;
            }
            """);

        Assert.Single(reports);
        Assert.Contains("concatenates strings", reports[0], System.StringComparison.Ordinal);
    }

    /// A capturing lambda is a heap object per call. A lambda that captures nothing is cached in
    /// a static field by the compiler, so it is one allocation for the process and not worth a
    /// report; the engine writes those `static` anyway.
    [Fact]
    public void ACapturingLambdaIsReportedAndANonCapturingOneIsNot()
    {
        List<string> reports = Reports("""
            internal sealed class Hot
            {
                [NoAlloc]
                public Func<int> Counted(int start) => () => start;
            }
            """);

        Assert.Single(reports);
        Assert.Contains("captures state", reports[0], System.StringComparison.Ordinal);

        Silent("""
            internal sealed class Hot
            {
                [NoAlloc]
                public Func<int> Fixed() => static () => 7;
            }
            """);
    }

    /// A lambda using only its OWN parameters and locals captures nothing, and this is where a
    /// naive check gets it wrong.
    [Fact]
    public void ALambdaUsingOnlyItsOwnStateIsSilent()
    {
        Silent("""
            internal sealed class Hot
            {
                [NoAlloc]
                public Func<int, int> Doubler() => static value =>
                {
                    int doubled = value * 2;
                    return doubled;
                };
            }
            """);
    }

    /// An instance method group has to carry the instance; a static one does not.
    [Fact]
    public void AnInstanceMethodGroupIsReportedAndAStaticOneIsNot()
    {
        List<string> reports = Reports("""
            internal sealed class Hot
            {
                [NoAlloc]
                public Func<int> Mine() => Count;

                private int Count() => 1;
            }
            """);

        Assert.Single(reports);
        Assert.Contains("captures state", reports[0], System.StringComparison.Ordinal);

        Silent("""
            internal sealed class Hot
            {
                [NoAlloc]
                public Func<int> Shared() => Count;

                private static int Count() => 1;
            }
            """);
    }

    [Fact]
    public void LinqIsReported()
    {
        List<string> reports = Reports("""
            internal sealed class Hot
            {
                [NoAlloc]
                public int First(List<int> values) => values.Where(static v => v > 0).Count();
            }
            """);

        Assert.Equal(2, reports.Count);
        Assert.Contains("LINQ's 'Where'", reports[0], System.StringComparison.Ordinal);
        Assert.Contains("LINQ's 'Count'", reports[1], System.StringComparison.Ordinal);
    }

    /// A params call builds its array at the call site, and an empty one does not: the compiler
    /// hands over the cached Array.Empty.
    [Fact]
    public void AParamsCallIsReportedUnlessItIsEmpty()
    {
        List<string> reports = Reports("""
            internal sealed class Hot
            {
                [NoAlloc]
                public int Several() => Total(1, 2, 3);

                private static int Total(params int[] values) => values.Length;
            }
            """);

        Assert.Single(reports);
        Assert.Contains("params parameter of 'Total'", reports[0], System.StringComparison.Ordinal);

        Silent("""
            internal sealed class Hot
            {
                [NoAlloc]
                public int None() => Total();

                private static int Total(params int[] values) => values.Length;
            }
            """);
    }

    /// An iterator and an async method are reported as the methods they are: the object that
    /// carries their state exists before the body runs a line.
    [Fact]
    public void AnIteratorAndAnAsyncMethodAreReported()
    {
        List<string> reports = Reports("""
            internal sealed class Hot
            {
                [NoAlloc]
                public IEnumerable<int> Walk()
                {
                    yield return 1;
                }
            }
            """);

        Assert.Single(reports);
        Assert.Contains("it yields", reports[0], System.StringComparison.Ordinal);

        reports = Reports("""
            using System.Threading.Tasks;

            internal sealed class Hot
            {
                [NoAlloc]
                public async Task Wait()
                {
                    await Task.Yield();
                }
            }
            """);

        Assert.Single(reports);
        Assert.Contains("it is async", reports[0], System.StringComparison.Ordinal);
    }

    /// A collection expression into a span of constants is a blob in the binary, not a heap
    /// block; into a List it is an object.
    [Fact]
    public void ACollectionExpressionIsReportedUnlessItIsASpan()
    {
        List<string> reports = Reports("""
            internal sealed class Hot
            {
                [NoAlloc]
                public int Count() => Sum([1, 2, 3]);

                private static int Sum(List<int> values) => values.Count;
            }
            """);

        Assert.Single(reports);
        Assert.Contains("collection expression", reports[0], System.StringComparison.Ordinal);

        Silent("""
            internal sealed class Hot
            {
                [NoAlloc]
                public int Count() => Sum([1, 2, 3]);

                private static int Sum(ReadOnlySpan<int> values) => values.Length;
            }
            """);
    }

    /// On a TYPE the attribute covers every member it declares, which is how a whole hot helper
    /// is marked at once.
    [Fact]
    public void TheAttributeOnATypeCoversItsMembers()
    {
        List<string> reports = Reports("""
            [NoAlloc]
            internal static class Hot
            {
                public static object One() => new object();

                public static object Two() => new object();
            }
            """);

        Assert.Equal(2, reports.Count);
    }

    /// On a property it covers the accessors, which is where a computed property hides work.
    [Fact]
    public void TheAttributeOnAPropertyCoversItsAccessors()
    {
        List<string> reports = Reports("""
            internal sealed class Hot
            {
                [NoAlloc]
                public string Name => $"n {GetHashCode()}";
            }
            """);

        Assert.Single(reports);
    }

    /// A pragma at the expression is how a conscious allocation is accepted, and it is the whole
    /// reason this rule needs no allowlist file: the suppression sits on the line that pays.
    [Fact]
    public void APragmaAtTheExpressionAcceptsIt()
    {
        Silent("""
            internal sealed class Hot
            {
                [NoAlloc]
                public object Make()
                {
            #pragma warning disable DLG1001 // One per process, built on first use.
                    return new object();
            #pragma warning restore DLG1001
                }
            }
            """);
    }

    /// What a throw builds is not what this rule is about. The method has already failed, the
    /// engine's error channel is Result rather than an exception, and a validation message that
    /// costs a string on the way to crashing is the cheapest part of what is happening. Marking
    /// FixedList found eight of these and not one of them was a finding.
    [Fact]
    public void AThrowPathIsNotReported()
    {
        Silent("""
            internal sealed class Hot
            {
                [NoAlloc]
                public void Take(int index, int count)
                {
                    if ((uint)index >= (uint)count)
                    {
                        throw new ArgumentOutOfRangeException(
                            nameof(index), $"{index} of {count}");
                    }
                }
            }
            """);

        // The same construction, not thrown, is still reported.
        List<string> reports = Reports("""
            internal sealed class Hot
            {
                [NoAlloc]
                public Exception Make(int index) => new ArgumentOutOfRangeException(nameof(index));
            }
            """);

        Assert.Single(reports);
    }

    /// [MayAlloc] lifts the rule for the member whose job is to build something, with the reason
    /// written next to it. This is what makes the claim practical on a TYPE: every value type has
    /// a ToString, and without it the attribute would move onto a dozen members one at a time.
    [Fact]
    public void AMayAllocMemberIsExemptAndItsNeighbourIsNot()
    {
        List<string> reports = Reports("""
            [NoAlloc]
            internal struct Pair
            {
                public int First;
                public int Second;

                [MayAlloc("A string is the whole of what it returns.")]
                public override string ToString() => $"{First},{Second}";

                public object Boxed() => First;
            }
            """);

        Assert.Single(reports);
        Assert.Contains("Boxed()", reports[0], System.StringComparison.Ordinal);
    }

    /// On a property it covers the accessors, as [NoAlloc] does.
    [Fact]
    public void AMayAllocPropertyIsExempt()
    {
        Silent("""
            [NoAlloc]
            internal sealed class Hot
            {
                [MayAlloc("The name is built for a log line.")]
                public string Name => $"n {GetHashCode()}";
            }
            """);
    }

    /// Every allocation in the body is named, not only the first: a body cleaned up one report at
    /// a time is a body the author rebuilt several times over.
    [Fact]
    public void EveryAllocationInTheBodyIsNamed()
    {
        AnalyzerRun run = Run("""
            internal sealed class Hot
            {
                [NoAlloc]
                public object Make(int value)
                {
                    object boxed = value;
                    string text = $"v {value}";
                    int[] values = new int[3];
                    return new object();
                }
            }
            """);

        Assert.Equal(4, run.Reported.Length);

        // In source order, so the first report is the first line to fix.
        Assert.Equal([12, 13, 14, 15], run.Lines());
    }
}
