using System;
using System.Collections.Generic;
using Diligent.Engine.Project;
using Diligent.VFS;

using IoPath = System.IO.Path;

namespace Diligent.Editor.Project;

/// The watch on a project's code: Code/ and Plugins/, their .cs and .csproj files and each
/// package's Plugin.xml, what a save in an outside editor or the editor's own changes. A build's
/// output folders (bin/, obj/) are never walked: every build rewrites them.
///
/// Two halves on two threads. Sweep walks the folders and is a worker's job (a task on the
/// editor's watch lane), one sweep at a time. Note and Settled are the main thread's: changes are
/// noted as sweeps report them, and they settle once none has come for QuietSeconds, so saving
/// several files is one build.
public sealed class CodeWatch
{
    /// How long the code must stay unchanged before its changes count as one.
    public const double QuietSeconds = 1.0;

    private readonly NativeChangeSource m_source;
    private readonly List<string> m_swept = [];
    private int m_pending;
    private double m_lastNoted;

    /// Baselines the project's code as it is now, so what is already there is not a change.
    /// A walk of the folders: construct it on a worker.
    public CodeWatch(string projectDirectory)
    {
        NativeFileSystem files = new NativeFileSystem(projectDirectory);
        m_source = new NativeChangeSource(files, IsBuildOutput);
        m_source.Track(ProjectLayout.CodeDir);
        m_source.Track(ProjectLayout.PluginsDir);
    }

    /// The code files changed since the last sweep (paths within the project) into
    /// `outChanged`. A worker's call, never two at once.
    public void Sweep(List<string> outChanged)
    {
        ArgumentNullException.ThrowIfNull(outChanged);
        m_swept.Clear();
        _ = m_source.Poll(m_swept);
        foreach (string path in m_swept)
        {
            if (IsCodeFile(path))
            {
                outChanged.Add(path);
            }
        }
    }

    /// Changes a sweep reported, noted at `now` (seconds, any steady clock).
    public void Note(int changes, double now)
    {
        if (changes <= 0)
        {
            return;
        }

        m_pending += changes;
        m_lastNoted = now;
    }

    /// Whether changes are waiting.
    public bool HasPending => m_pending > 0;

    /// True once, when changes are waiting and none has come for QuietSeconds: the moment to
    /// build. The waiting changes are taken.
    public bool Settled(double now)
    {
        if ((m_pending == 0) || ((now - m_lastNoted) < QuietSeconds))
        {
            return false;
        }

        m_pending = 0;
        return true;
    }

    /// A file the project's code is made of: a source file, a project file, a package's
    /// manifest.
    public static bool IsCodeFile(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        string name = IoPath.GetFileName(path);
        return name.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)
            || name.Equals("Plugin.xml", StringComparison.OrdinalIgnoreCase);
    }

    /// A build's output folder, which the walk skips.
    public static bool IsBuildOutput(string folder)
    {
        ArgumentNullException.ThrowIfNull(folder);
        string name = IoPath.GetFileName(folder);
        return name.Equals("bin", StringComparison.OrdinalIgnoreCase)
            || name.Equals("obj", StringComparison.OrdinalIgnoreCase);
    }
}
