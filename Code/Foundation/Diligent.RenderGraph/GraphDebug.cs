using System;
using System.Globalization;
using System.Text;

namespace Diligent.RenderGraph;

/// Turning a compiled graph into something a person can read.
public static class GraphDebug
{
    /// Graphviz DOT: the passes as boxes, the resources as ellipses and diamonds, and every access
    /// as an edge. What was culled is dashed and grey, so a pass that vanished and the reason it
    /// did are both on the page.
    public static void ExportDOT(RenderGraph graph, StringBuilder outText)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(outText);

        ReadOnlySpan<RenderGraphPass> passes = graph.Passes;
        ReadOnlySpan<RenderGraphResource?> resources = graph.Resources;

        _ = outText.Append("digraph RenderGraph {\n");
        _ = outText.Append("  rankdir=LR;\n");
        _ = outText.Append("  node [fontname=\"Helvetica\"];\n\n");

        for (int i = 0; i < passes.Length; i++)
        {
            RenderGraphPass pass = passes[i];
            string style = pass.IsCulled ? "dashed" : "filled";
            string fontColor = pass.IsCulled ? "gray" : "white";

            _ = outText.Append(CultureInfo.InvariantCulture,
                $"  pass{i} [label=\"{pass.Name}\" shape=box style={style} fillcolor=\"{PassColor(pass.Type)}\" fontcolor=\"{fontColor}\"");
            if (pass.IsCulled)
            {
                _ = outText.Append(" color=gray");
            }

            _ = outText.Append("];\n");
        }

        _ = outText.Append('\n');

        for (int i = 0; i < resources.Length; i++)
        {
            RenderGraphResource? resource = resources[i];
            if (resource == null)
            {
                continue;
            }

            string shape = (resource.ResourceType == RGResourceType.Texture)
                ? "ellipse" : "diamond";
            _ = outText.Append(CultureInfo.InvariantCulture,
                $"  res{i} [label=\"{resource.Name}\\n({LifetimeLabel(resource.Lifetime)})\" shape={shape}];\n");
        }

        _ = outText.Append('\n');

        for (int passIndex = 0; passIndex < passes.Length; passIndex++)
        {
            RenderGraphPass pass = passes[passIndex];
            foreach (RGResourceAccess access in pass.Accesses)
            {
                if (!access.Handle.IsValid || (access.Handle.Index >= (uint)resources.Length))
                {
                    continue;
                }

                if (resources[(int)access.Handle.Index] == null)
                {
                    continue;
                }

                string label = AccessLabel(access.Type);

                // A read write access draws BOTH edges, which is what says the pass depends on
                // what it is about to overwrite.
                if (access.IsRead)
                {
                    _ = outText.Append(CultureInfo.InvariantCulture,
                        $"  res{access.Handle.Index} -> pass{passIndex} [label=\"{label}\"");
                    if (pass.IsCulled)
                    {
                        _ = outText.Append(" style=dashed color=gray");
                    }

                    _ = outText.Append("];\n");
                }

                if (access.IsWrite)
                {
                    _ = outText.Append(CultureInfo.InvariantCulture,
                        $"  pass{passIndex} -> res{access.Handle.Index} [label=\"{label}\"");
                    if (pass.IsCulled)
                    {
                        _ = outText.Append(" style=dashed color=gray");
                    }

                    _ = outText.Append("];\n");
                }
            }
        }

        _ = outText.Append("}\n");
    }

    /// The counts and the execution order, for a log line rather than a graph viewer.
    public static void ExportSummary(RenderGraph graph, StringBuilder outText)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(outText);

        ReadOnlySpan<RenderGraphPass> passes = graph.Passes;
        ReadOnlySpan<RenderGraphResource?> resources = graph.Resources;
        ReadOnlySpan<int> executionOrder = graph.ExecutionOrder;

        int active = 0;
        int culled = 0;
        foreach (RenderGraphPass pass in passes)
        {
            if (pass.IsCulled)
            {
                culled++;
            }
            else
            {
                active++;
            }
        }

        int total = 0;
        int transient = 0;
        int persistent = 0;
        int imported = 0;
        foreach (RenderGraphResource? resource in resources)
        {
            if (resource == null)
            {
                continue;
            }

            total++;
            switch (resource.Lifetime)
            {
                case RGResourceLifetime.Transient:
                    transient++;
                    break;

                case RGResourceLifetime.Persistent:
                    persistent++;
                    break;

                case RGResourceLifetime.Imported:
                    imported++;
                    break;

                default:
                    break;
            }
        }

        _ = outText.Append("=== Render Graph Summary ===\n");
        _ = outText.Append(CultureInfo.InvariantCulture,
            $"Passes: {active} active, {culled} culled, {passes.Length} total\n");
        _ = outText.Append(CultureInfo.InvariantCulture,
            $"Resources: {total} total ({transient} transient, {persistent} persistent, {imported} imported)\n");
        _ = outText.Append(CultureInfo.InvariantCulture,
            $"Output: {graph.OutputWidth}x{graph.OutputHeight}\n\n");

        if (executionOrder.IsEmpty)
        {
            return;
        }

        _ = outText.Append("Execution order:\n");
        for (int i = 0; i < executionOrder.Length; i++)
        {
            RenderGraphPass pass = passes[executionOrder[i]];
            _ = outText.Append(CultureInfo.InvariantCulture,
                $"  {i + 1}. [{PassTypeLabel(pass.Type)}] {pass.Name}\n");
        }
    }

    private static string PassColor(RGPassType type) => type switch
    {
        RGPassType.Render => "#4488cc",
        RGPassType.Compute => "#cc8844",
        RGPassType.Copy => "#44aa44",
        _ => "#888888",
    };

    private static string LifetimeLabel(RGResourceLifetime lifetime) => lifetime switch
    {
        RGResourceLifetime.Transient => "transient",
        RGResourceLifetime.Persistent => "persistent",
        RGResourceLifetime.Imported => "imported",
        _ => "unknown",
    };

    private static string AccessLabel(RGAccessType type) => type switch
    {
        RGAccessType.ReadTexture => "read",
        RGAccessType.ReadBuffer => "read",
        RGAccessType.ReadDepthStencil => "depth-read",
        RGAccessType.SampleDepthStencil => "depth-sample",
        RGAccessType.ReadCopySrc => "copy-src",
        RGAccessType.WriteColorTarget => "color-out",
        RGAccessType.WriteDepthTarget => "depth-out",
        RGAccessType.WriteStorage => "storage-write",
        RGAccessType.WriteCopyDst => "copy-dst",
        RGAccessType.ReadWriteStorage => "rw-storage",
        RGAccessType.ReadWriteDepthTarget => "depth-rw",
        RGAccessType.ReadWriteColorTarget => "color-rw",
        _ => "unknown",
    };

    private static string PassTypeLabel(RGPassType type) => type switch
    {
        RGPassType.Render => "Render",
        RGPassType.Compute => "Compute",
        RGPassType.Copy => "Copy",
        _ => "Unknown",
    };
}
