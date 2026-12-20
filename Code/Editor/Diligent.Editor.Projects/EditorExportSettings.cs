using Diligent.Core.Serialization;

namespace Diligent.Editor.Project;

// HERE, in the project manager's library, so the launcher's Setup reads the SDK the editor's
// export runs from the editor's store. It was Diligent.Editor.Core's, which a store saved before
// the move names it by: EditorProjectsSerializables.Register reads that name as this one.

/// The editor level export preferences, a settings section, NOT project local: the tools an
/// Android export runs, the Android SDK's folder and a JDK's, each empty (the default) for the
/// environment's (ANDROID_HOME, JAVA_HOME or java on the PATH).
[Serialized(2, minReadVersion: 1)]
public sealed partial class EditorExportSettings
{
    /// The export templates' folder, which a section of version 1 held. No export reads a template
    /// now, so it is read from such a file alone and never written.
    [Retired(2)]
    public string TemplatesRoot = string.Empty;

    /// "" means $ANDROID_HOME.
    [Appended]
    public string AndroidSdk = string.Empty;

    /// "" means $JAVA_HOME, else java on the PATH.
    [Appended]
    public string JavaHome = string.Empty;
}
