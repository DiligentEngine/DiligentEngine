using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Diligent.RenderGraph;

/// Checks a compiled graph for the mistakes the declarations make possible.
///
/// None of it is fatal: a graph that reads something nothing wrote will draw the wrong thing, and
/// saying so beats guessing at the intent.
public static class GraphValidator
{
    public static void Validate(RenderGraph graph, List<ValidationMessage> outMessages)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(outMessages);

        CheckUninitializedReads(graph, outMessages);
        CheckEmptyPasses(graph, outMessages);
        CheckRedundantWrites(graph, outMessages);
    }

    public static void ValidateToString(RenderGraph graph, StringBuilder outReport)
    {
        ArgumentNullException.ThrowIfNull(outReport);

        List<ValidationMessage> messages = [];
        Validate(graph, messages);

        if (messages.Count == 0)
        {
            _ = outReport.Append("Render graph validation: OK (no issues)\n");
            return;
        }

        _ = outReport.Append(CultureInfo.InvariantCulture,
            $"Render graph validation: {messages.Count} issue(s)\n");
        foreach (ValidationMessage message in messages)
        {
            string prefix = (message.Severity == ValidationSeverity.Error) ? "ERROR" : "WARNING";
            _ = outReport.Append(CultureInfo.InvariantCulture,
                $"  [{prefix}] {message.Message}\n");
        }
    }

    /// Reads of a resource NOTHING has written yet.
    ///
    /// Transient only: an imported or persistent resource was filled in by whoever owns it, which
    /// is exactly what those lifetimes mean.
    private static void CheckUninitializedReads(RenderGraph graph,
        List<ValidationMessage> outMessages)
    {
        ReadOnlySpan<RenderGraphResource?> resources = graph.Resources;
        HashSet<uint> written = [];

        for (uint i = 0; i < (uint)resources.Length; i++)
        {
            RenderGraphResource? resource = resources[(int)i];
            if ((resource != null)
                && ((resource.Lifetime == RGResourceLifetime.Imported)
                    || (resource.Lifetime == RGResourceLifetime.Persistent)))
            {
                _ = written.Add(i);
            }
        }

        foreach (RenderGraphPass pass in graph.Passes)
        {
            foreach (RGResourceAccess access in pass.Accesses)
            {
                if (!access.IsRead || !access.Handle.IsValid)
                {
                    continue;
                }

                if (written.Contains(access.Handle.Index))
                {
                    continue;
                }

                outMessages.Add(new ValidationMessage(ValidationSeverity.Error,
                    string.Create(CultureInfo.InvariantCulture,
                        $"Pass '{pass.Name}' reads resource '{NameOf(resources, access.Handle.Index)}' (index {access.Handle.Index}) which has not been written to")));
            }

            // The pass's own writes count only for the passes AFTER it, which is what makes this
            // an ordering check rather than a set membership one.
            foreach (RGResourceAccess access in pass.Accesses)
            {
                if (access.IsWrite && access.Handle.IsValid)
                {
                    _ = written.Add(access.Handle.Index);
                }
            }
        }
    }

    /// A pass with no body records nothing, which is almost always a setup that forgot one.
    private static void CheckEmptyPasses(RenderGraph graph, List<ValidationMessage> outMessages)
    {
        foreach (RenderGraphPass pass in graph.Passes)
        {
            bool hasCallback = pass.Type switch
            {
                RGPassType.Render =>
                    (pass.ExecuteCallback != null) || (pass.BundleCallback != null),
                RGPassType.Compute => pass.ComputeCallback != null,
                RGPassType.Copy => pass.CopyCallback != null,
                _ => false,
            };

            if (!hasCallback)
            {
                outMessages.Add(new ValidationMessage(ValidationSeverity.Warning,
                    string.Create(CultureInfo.InvariantCulture,
                        $"Pass '{pass.Name}' has no execute callback")));
            }
        }
    }

    /// A resource written twice with no read in between: the first write was thrown away.
    private static void CheckRedundantWrites(RenderGraph graph,
        List<ValidationMessage> outMessages)
    {
        ReadOnlySpan<RenderGraphResource?> resources = graph.Resources;
        Dictionary<uint, string> lastWriter = [];

        foreach (RenderGraphPass pass in graph.Passes)
        {
            // A read consumes what was written, so the write before it was not wasted.
            foreach (RGResourceAccess access in pass.Accesses)
            {
                if (access.IsRead && access.Handle.IsValid)
                {
                    _ = lastWriter.Remove(access.Handle.Index);
                }
            }

            foreach (RGResourceAccess access in pass.Accesses)
            {
                if (!access.IsWrite || !access.Handle.IsValid)
                {
                    continue;
                }

                if (lastWriter.TryGetValue(access.Handle.Index, out string? previous))
                {
                    outMessages.Add(new ValidationMessage(ValidationSeverity.Warning,
                        string.Create(CultureInfo.InvariantCulture,
                            $"Resource '{NameOf(resources, access.Handle.Index)}' written by pass '{pass.Name}' was already written by '{previous}' without being read")));
                }

                lastWriter[access.Handle.Index] = pass.Name;
            }
        }
    }

    private static string NameOf(ReadOnlySpan<RenderGraphResource?> resources, uint index)
    {
        if ((index < (uint)resources.Length) && (resources[(int)index] != null))
        {
            return resources[(int)index]!.Name;
        }

        return "???";
    }
}
