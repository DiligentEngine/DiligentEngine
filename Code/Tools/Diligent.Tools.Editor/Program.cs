using Diligent.Editor.Main;

namespace Diligent.Tools.Editor;

/// The stock editor executable. The startup is EditorMain's, in a library, so a project's own build
/// runs the same editor with its packages linked in.
public static class Program
{
    public static int Main(string[] args) => Diligent.CrashReport.CrashSender.Run(args, EditorMain.Run);
}
