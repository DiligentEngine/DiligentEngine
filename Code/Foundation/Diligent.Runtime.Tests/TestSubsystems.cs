using System.Collections.Generic;

namespace Diligent.Runtime.Tests;

/// A shared log every test subsystem writes into, so ORDER can be asserted rather than just the
/// fact that something happened.
internal static class Trace
{
    public static List<string> Lines { get; } = [];

    public static void Clear() => Lines.Clear();

    public static void Add(string line) => Lines.Add(line);

    public static bool Has(string line) => Lines.Contains(line);

    public static int IndexOf(string line) => Lines.IndexOf(line);

    /// True only when BOTH lines are present and <paramref name="first"/> came before
    /// <paramref name="second"/>.
    ///
    /// Comparing IndexOf results directly is a trap: a missing line reads as -1, which compares
    /// as "earliest", so an ordering assertion passes precisely when the step it was checking
    /// never happened at all.
    public static bool Before(string first, string second)
    {
        int a = IndexOf(first);
        int b = IndexOf(second);
        return a >= 0 && b >= 0 && a < b;
    }

    public static string Join() => string.Join(',', Lines);
}

internal class Recording : Subsystem
{
    private readonly int m_order;

    public int Inits;
    public int Readies;
    public int Shutdowns;
    public int Updates;

    public Recording(string label, int order = 0)
    {
        Label = label;
        m_order = order;
    }

    public string Label { get; set; }

    public override int UpdateOrder => m_order;

    public override void BeginFrame(float dt) => Trace.Add($"{Label}.begin");

    public override void Update(float dt)
    {
        Updates++;
        Trace.Add($"{Label}.update");
    }

    public override void PostUpdate(float dt) => Trace.Add($"{Label}.post");

    public override void EndFrame() => Trace.Add($"{Label}.end");

    protected override void OnInit()
    {
        Inits++;
        Trace.Add($"{Label}.init");
    }

    protected override void OnReady()
    {
        Readies++;
        Trace.Add($"{Label}.ready");
    }

    protected override void OnPrepareShutdown() => Trace.Add($"{Label}.prepare");

    protected override void OnShutdown()
    {
        Shutdowns++;
        Trace.Add($"{Label}.shutdown");
    }
}

internal sealed class Early : Recording
{
    public Early()
        : base("early", -10)
    {
    }
}

internal sealed class Middle : Recording
{
    public Middle()
        : base("middle", 0)
    {
    }
}

internal sealed class Late : Recording
{
    public Late()
        : base("late", 10)
    {
    }
}
