using Diligent.Editor.Main;

namespace Diligent.Tools.Editor;

/// The stock editor executable. The startup is EditorMain's, in a library, so a project's own build
/// runs the same editor with its packages linked in.
public static class Program
{
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reaches EditorMain.Run, which reflects; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
    public static int Main(string[] args) => EditorMain.Run(args);
}
