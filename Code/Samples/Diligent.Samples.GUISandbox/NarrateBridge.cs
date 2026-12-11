using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Core.Logging;
using Diligent.GUI;

namespace Diligent.Samples.GUISandbox;

/// The narrate flag: a bridge that speaks to the console as a screen reader would aloud: each
/// focus change (what it reached, what it is, its value and states) and each announcement.
public sealed class NarrateBridge : IAccessibilityBridge
{
    /// Copies of the nodes the updates sent, by id (the bridge keeps what it needs).
    private readonly Dictionary<ulong, AccessNode> m_nodes = [];

    private ulong m_focus;

    public bool IsListening => true;

    public void Update(AccessTreeUpdate update)
    {
        ArgumentNullException.ThrowIfNull(update);

        if (update.Full)
        {
            m_nodes.Clear();
        }

        foreach (AccessNode node in update.Nodes)
        {
            if (m_nodes.TryGetValue(node.Id, out AccessNode? known))
            {
                known.Set(node);
                continue;
            }

            AccessNode copy = new AccessNode();
            copy.Set(node);
            m_nodes[node.Id] = copy;
        }

        if (update.Focus == m_focus)
        {
            return;
        }

        m_focus = update.Focus;
        if (!m_nodes.TryGetValue(update.Focus, out AccessNode? focused)
            || (focused.Role == AccessRole.Window))
        {
            return;
        }

        StringBuilder line = new StringBuilder();
        _ = line.Append((focused.Name.Length == 0) ? "(no name)" : focused.Name);
        _ = line.Append(", ").Append(Accessibility.AccessRoleName(focused.Role));
        if (focused.Value.Length != 0)
        {
            _ = line.Append(", ").Append(focused.Value);
        }

        // "3 of 100000".
        if ((focused.PositionInSet > 0) && (focused.SetSize > 0))
        {
            _ = line.Append(
                CultureInfo.InvariantCulture,
                $", {focused.PositionInSet} of {focused.SetSize}");
        }

        if (focused.Level > 0)
        {
            _ = line.Append(CultureInfo.InvariantCulture, $", level {focused.Level}");
        }

        if (focused.Has(Accessibility.AccessSelected))
        {
            _ = line.Append(", selected");
        }

        if (focused.Has(Accessibility.AccessChecked))
        {
            _ = line.Append(", checked");
        }

        if (focused.Has(Accessibility.AccessCollapsed))
        {
            _ = line.Append(", collapsed");
        }

        if (focused.Has(Accessibility.AccessExpanded))
        {
            _ = line.Append(", expanded");
        }

        if (focused.Has(Accessibility.AccessDisabled))
        {
            _ = line.Append(", dimmed");
        }

        if (focused.Description.Length != 0)
        {
            _ = line.Append(". ").Append(focused.Description);
        }

        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"narrate: {line}"));
    }

    public void Announce(ReadOnlySpan<char> text, AnnouncePriority priority) =>
        Console.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"narrate ({((priority == AnnouncePriority.Assertive) ? "now" : "next")}): {text}"));
}

/// What warned or erred while the sweep ran: a logger beside the application's, counting.
public sealed class SweepLog : ILogger
{
    public uint Problems { get; private set; }

    public LogLevel MinimumLogLevel { get; set; } = LogLevel.Warning;

    public string Name => "GUISandbox sweep";

    public bool IsEnabled(LogLevel logLevel) => logLevel >= MinimumLogLevel;

    /// WHERE THE BEEF'S LOGGER TOOK A FORMAT AND ITS ARGUMENTS, the port's takes the finished
    /// text, which is all this one needed anyway: it counts and reads nothing.
    public void Write(LogLevel logLevel, ReadOnlySpan<char> message)
    {
        if ((logLevel >= LogLevel.Warning) && (logLevel < LogLevel.None))
        {
            Problems++;
        }
    }
}
