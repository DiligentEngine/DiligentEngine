using System.IO;
using System.Reflection;

namespace PluginUnload.Part;

/// The part's manifest, embedded as the official plugins carry theirs.
internal static class ProbeManifest
{
    public static readonly string Xml = Read();

    private static string Read()
    {
        using Stream stream = typeof(ProbeManifest).Assembly.GetManifestResourceStream("Plugin.xml")!;
        using StreamReader reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
