using System.Collections.Generic;
using Diligent.Core.Serialization;

namespace Diligent.Editor.Project;

/// The editors this user has: the one section of editors.xml (EditorRegistry). Launchers and
/// editors of different versions read and write it, so none of its types bumps its version: each
/// grows only by [Appended] fields, which an older reader passes by.
[Serialized(1)]
public sealed partial class EditorRegistrySettings
{
    /// Installed editors and listed folders, in the order they were added.
    public List<RegisteredEditor> Editors = [];

    /// The executable of the launcher that ran last (absolute; empty: none yet), which an editor
    /// started without one named starts when it has no project.
    public string LauncherPath = string.Empty;

    /// The editor listed at `root`, by the registry's key; null when there is none.
    public RegisteredEditor? Find(string root)
    {
        string key = ProjectRegistry.RegistryKeyOf(root);
        foreach (RegisteredEditor editor in Editors)
        {
            if (ProjectRegistry.RegistryKeyOf(editor.Root) == key)
            {
                return editor;
            }
        }

        return null;
    }
}

/// One editor the registry lists: its root (absolute), and whether the launcher installed it into
/// its own folder (which Remove deletes) or the user listed a folder (a checkout or an editor
/// unpacked by hand, which Remove only unlists).
[Serialized(1)]
public sealed partial class RegisteredEditor
{
    public string Root = string.Empty;

    public bool Managed;
}
