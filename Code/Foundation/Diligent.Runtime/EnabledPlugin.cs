using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core;
using Diligent.Core.Serialization;
using static Diligent.Xml.Serialization.XmlFormat;
using MemoryStream = Diligent.Core.IO.MemoryStream;

namespace Diligent.Runtime;

/// Whether a plugin is enabled on a platform.
public enum PluginEnablement : byte
{
    Enabled,

    /// The entry leaves the platform out, or names none and the manifest lacks it.
    NotEnabled,

    /// The entry names the platform, and the manifest does not support it.
    Unsupported,
}

/// A project's entry for one plugin it enables: which plugin, where a project-local package is,
/// the platforms it is enabled on, and its settings. The settings stay the XML they were read
/// from, in every host and whether or not the plugin is there to read them: the project is read
/// before any plugin loads, and an entry whose plugin is missing must be written back unchanged.
/// A plugin's part reads them into its own type when it loads (PluginContext.Settings&lt;T&gt;),
/// and an editor writes the type back into the entry (WriteSettings).
public sealed class EnabledPlugin : ISerializable
{
    /// The plugin's manifest id.
    public string Id = string.Empty;

    /// A project-local package, relative to the project; empty for the engine's.
    public string Path = string.Empty;

    /// The platforms it is enabled on; empty is every one its manifest supports.
    public List<string> Platforms = [];

    /// Its settings payload, as XML elements (empty: the type's defaults).
    public List<byte> Settings = [];

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        ar.BeginObject();

        // Qualified, as the Beef qualified them: this class has a Serialize of its own, so the
        // free function of that name does not resolve unqualified.
        ar.Key("id");
        Serializing.Serialize(ar, ref Id);
        ar.Key("path");
        Serializing.Serialize(ar, ref Path);
        ar.Key("platforms");
        Serializing.SerializeList(ar, Platforms);

        // Carried verbatim: the XML's remaining elements, and through the binary serializer (a
        // copy) the same bytes inside a framed region.
        ar.Key("settings");
        ar.BeginObject();
        ar.BeginFramedRegion();
        _ = ar.RawRemainder(Settings);
        ar.EndFramedRegion();
        ar.EndObject();

        ar.EndObject();
    }

    /// Whether the entry enables its plugin on <paramref name="platform"/>.
    public PluginEnablement EnablementOn(PluginManifest manifest, string platform)
    {
        ArgumentNullException.ThrowIfNull(manifest);

        bool supported = manifest.FindPlatform(platform) is not null;

        if (Platforms.Count == 0)
        {
            return supported ? PluginEnablement.Enabled : PluginEnablement.NotEnabled;
        }

        foreach (string listed in Platforms)
        {
            if (listed == platform)
            {
                return supported ? PluginEnablement.Enabled : PluginEnablement.Unsupported;
            }
        }

        return PluginEnablement.NotEnabled;
    }

    /// The platforms the entry names that its manifest does not support, appended, which the
    /// project reports.
    public void UnsupportedPlatforms(PluginManifest manifest, List<string> outPlatforms)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(outPlatforms);

        foreach (string listed in Platforms)
        {
            if (manifest.FindPlatform(listed) is null)
            {
                outPlatforms.Add(listed);
            }
        }
    }

    /// Reads settings into <paramref name="into"/>, a versioned payload of its type. Empty
    /// settings leave its defaults; a payload that does not read (another type, a stale data
    /// version, bad XML) fails and leaves it as the reader left it.
    public static Result ReadSettings(ReadOnlySpan<byte> settings, ISerializable into)
    {
        ArgumentNullException.ThrowIfNull(into);

        if (settings.IsEmpty)
        {
            return Result.Ok;
        }

        MemoryStream stream = new MemoryStream();
        _ = stream.Write("<root>"u8);
        _ = stream.Write(settings);
        _ = stream.Write("</root>"u8);
        _ = stream.Seek(0, System.IO.SeekOrigin.Begin);

        SerializerFactory factory = XmlSerializerFactory();
        SerializerContext context = factory(stream, SerializeMode.Read);
        if (context.Serializer is null)
        {
            return ErrorCode.InvalidArgument;
        }

        into.Serialize(context.Serializer);
        return context.Serializer.Status;
    }

    /// Writes <paramref name="from"/> into settings, replacing them: the elements of its payload,
    /// without the document's root.
    public static Result WriteSettings(ISerializable from, List<byte> outSettings)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(outSettings);

        MemoryStream buffer = new MemoryStream();
        SerializerFactory factory = XmlSerializerFactory();
        SerializerContext context = factory(buffer, SerializeMode.Write);
        if (context.Serializer is null)
        {
            return ErrorCode.Internal;
        }

        from.Serialize(context.Serializer);
        if (context.Serializer.Status.TryGetError(out ErrorCode error))
        {
            return error;
        }

        context.Flush(buffer);

        string written = Encoding.UTF8.GetString(buffer.Bytes).Trim();
        const string Open = "<root>";
        const string Close = "</root>";

        if (!written.StartsWith(Open, StringComparison.Ordinal)
            || !written.EndsWith(Close, StringComparison.Ordinal))
        {
            return ErrorCode.Internal;
        }

        string elements = written[Open.Length..^Close.Length].Trim();
        outSettings.Clear();
        outSettings.AddRange(Encoding.UTF8.GetBytes(elements));
        return Result.Ok;
    }
}
