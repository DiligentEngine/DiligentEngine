using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Runtime.CompilerServices;
using Diligent.Runtime;

/// The game's Engine part: what registers the game's package with the host as its assembly loads,
/// so the project's entry for it can enable it. Load is where the game adds what it contributes to
/// every scene (a component manager, a system), as an official plugin's Engine part does.
///
/// In the global namespace, beside the game's behaviours: a namespace named after the game would
/// collide with a class of that name, which a game's run behaviour often is.
public sealed class MasqueradeEnginePart : PluginPart
{
    private const string ManifestResource = "Masquerade.Engine.Plugin.xml";

    private static string? s_manifest;

    public override string PluginId => "masquerade";

    public override PluginPartKind Kind => PluginPartKind.Engine;

    public override string ManifestXml => s_manifest ??= ReadManifest();

    public override void Load(PluginContext context)
    {
    }

    [ModuleInitializer]
    [SuppressMessage("Usage", "CA2255",
        Justification = "A plugin part registers as its assembly loads, which is the only moment "
            + "a part nothing names runs in.")]
    internal static void Register() => PluginRegistry.Register(new MasqueradeEnginePart());

    private static string ReadManifest()
    {
        using Stream? stream = typeof(MasqueradeEnginePart).Assembly
            .GetManifestResourceStream(ManifestResource);
        if (stream == null)
        {
            return string.Empty;
        }

        using StreamReader reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
