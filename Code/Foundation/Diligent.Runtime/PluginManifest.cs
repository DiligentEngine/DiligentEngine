using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using static Diligent.Xml.Serialization.XmlFormat;
using MemoryStream = Diligent.Core.IO.MemoryStream;
using Path = Diligent.Core.IO.Path;

namespace Diligent.Runtime;

/// The parts a package may have, named after the hosts that take them. A part's project is
/// `&lt;Name&gt;.&lt;Kind&gt;`, `&lt;Name&gt;` being the package's folder.
public enum PluginPartKind : byte
{
    /// The runtime half: every host.
    Engine,

    /// Asset types, importers, builders, creators: the editor and the CLI tools.
    Pipeline,

    /// Headless tooling (MCP tools, export hooks): the editor, Export and Mcp.
    Tooling,

    /// Editor UI only.
    Editor,
}

public static class PluginPartKinds
{
    public const int Count = 4;

    /// The kind a manifest names: exact and case sensitive, since the name is also the part's
    /// project suffix.
    ///
    /// Each value's name compared rather than `Enum.TryParse`, which also accepts a number and
    /// would read "0" as Engine.
    public static Result<PluginPartKind> Parse(ReadOnlySpan<char> name)
    {
        for (int i = 0; i < Count; i++)
        {
            PluginPartKind kind = (PluginPartKind)i;
            if (name.SequenceEqual(kind.ToString()))
            {
                return Result<PluginPartKind>.Ok(kind);
            }
        }

        return Result<PluginPartKind>.Fail(ErrorCode.InvalidArgument);
    }
}

/// A version as manifests write it: "major.minor" or "major.minor.patch", decimal.
public struct PluginVersion : IEquatable<PluginVersion>
{
    public uint Major;
    public uint Minor;
    public uint Patch;

    public PluginVersion(uint major, uint minor, uint patch = 0)
    {
        Major = major;
        Minor = minor;
        Patch = patch;
    }

    public static Result<PluginVersion> Parse(ReadOnlySpan<char> text)
    {
        Span<uint> fields = stackalloc uint[3];
        int count = 0;
        int start = 0;

        for (int i = 0; i <= text.Length; i++)
        {
            if (i < text.Length && text[i] != '.')
            {
                if (!char.IsAsciiDigit(text[i]))
                {
                    return Result<PluginVersion>.Fail(ErrorCode.InvalidArgument);
                }

                continue;
            }

            if (i == start || count == 3)
            {
                // An empty field, or a fourth one.
                return Result<PluginVersion>.Fail(ErrorCode.InvalidArgument);
            }

            ulong value = 0;
            foreach (char c in text[start..i])
            {
                value = (value * 10) + (ulong)(c - '0');
                if (value > 0xFFFFFFFF)
                {
                    return Result<PluginVersion>.Fail(ErrorCode.InvalidArgument);
                }
            }

            fields[count++] = (uint)value;
            start = i + 1;
        }

        if (count < 2)
        {
            return Result<PluginVersion>.Fail(ErrorCode.InvalidArgument);
        }

        return Result<PluginVersion>.Ok(new PluginVersion(fields[0], fields[1], fields[2]));
    }

    /// Whether <paramref name="version"/> is <paramref name="minimum"/> or later (a dependency's
    /// version against what a plugin asks).
    public static bool AtLeast(PluginVersion version, PluginVersion minimum)
    {
        if (version.Major != minimum.Major)
        {
            return version.Major > minimum.Major;
        }

        if (version.Minor != minimum.Minor)
        {
            return version.Minor > minimum.Minor;
        }

        return version.Patch >= minimum.Patch;
    }

    /// Whether an engine at <paramref name="engine"/> satisfies a plugin written for
    /// <paramref name="required"/>: the same major, and at least the required minor and patch.
    /// Before 1.0 a minor release may break plugins, so there the minor must match too.
    public static bool EngineSatisfies(PluginVersion engine, PluginVersion required)
    {
        if (engine.Major != required.Major)
        {
            return false;
        }

        if (engine.Major == 0)
        {
            return engine.Minor == required.Minor && engine.Patch >= required.Patch;
        }

        if (engine.Minor != required.Minor)
        {
            return engine.Minor > required.Minor;
        }

        return engine.Patch >= required.Patch;
    }

    public bool Equals(PluginVersion other) =>
        Major == other.Major && Minor == other.Minor && Patch == other.Patch;

    public override bool Equals(object? obj) => obj is PluginVersion other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(Major, Minor, Patch);

    public static bool operator ==(PluginVersion a, PluginVersion b) => a.Equals(b);

    public static bool operator !=(PluginVersion a, PluginVersion b) => !a.Equals(b);

    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"{Major}.{Minor}.{Patch}");
}

/// What a plugin needs loaded before it: one plugin by id, at least `Version`, or whichever
/// enabled plugin provides `Slot` ("physics.backend"), any version. One of `Id` and `Slot`.
[Serialized]
public sealed partial class PluginDependency
{
    /// The plugin depended on.
    public string Id = string.Empty;

    /// Its minimum version.
    public string Version = string.Empty;

    /// Or the slot depended on, filled by any one provider. A manifest from before slots has
    /// no key for it.
    [Appended]
    public string Slot = string.Empty;

    public bool IsSlot => Slot.Length != 0;

    /// What the dependency names in a message: the plugin's id, or "a provider of 'slot'".
    public string Named() => IsSlot ? $"a provider of '{Slot}'" : $"'{Id}'";
}

[Serialized]
public sealed partial class PluginManifestPart
{
    /// A PluginPartKind's name.
    public string Kind = string.Empty;
}

/// A platform the plugin supports and the files it deploys there (relative to the package).
/// Android, iOS and console entries later add their non-managed pieces as more fields here.
[Serialized]
public sealed partial class PluginPlatform
{
    /// The export platform's tag: "Linux64", "Win64", "Web", "Android64".
    public string Platform = string.Empty;

    public List<string> Deploy = [];
}

/// A plugin package's manifest, `&lt;package&gt;/Plugin.xml`: the one place its identity, parts,
/// dependencies and platforms are written. The plugin host reads it to decide what it enables,
/// and each part carries its package's manifest compiled in, so a player with no package files on
/// disk still checks versions, dependencies and slots.
///
/// FIELD ORDER IS THE WIRE: append, and bump the version when the shape has to change.
/// Version 2: a dependency may name a slot. A version 1 manifest (ids alone) still reads.
[Serialized(2, minReadVersion: 1)]
public sealed partial class PluginManifest
{
    public const string FileName = "Plugin.xml";

    /// Stable and lower case (IsValidId): it keys the project's entry and its settings, and
    /// renaming it orphans every project's entry.
    public string Id = string.Empty;

    /// For display.
    public string Name = string.Empty;

    /// The plugin's own version.
    public string Version = string.Empty;

    /// The engine version it was written for (PluginVersion.EngineSatisfies).
    public string EngineVersion = string.Empty;

    public List<PluginDependency> DependsOn = [];

    /// Named slots, at most one enabled provider each ("online.backend").
    public List<string> Provides = [];

    public List<PluginManifestPart> Parts = [];

    /// A platform not listed is unsupported.
    public List<PluginPlatform> Platforms = [];

    /// A plugin id: lower case ASCII letters, digits and underscores, starting with a letter.
    public static bool IsValidId(ReadOnlySpan<char> id)
    {
        if (id.IsEmpty || id[0] is < 'a' or > 'z')
        {
            return false;
        }

        foreach (char c in id)
        {
            if (!(c is >= 'a' and <= 'z' || char.IsAsciiDigit(c) || c == '_'))
            {
                return false;
            }
        }

        return true;
    }

    /// A slot's name: plugin-id-like segments joined by dots ("online.backend", "physics.backend").
    public static bool IsValidSlotName(ReadOnlySpan<char> slot)
    {
        int start = 0;
        for (int i = 0; i <= slot.Length; i++)
        {
            if ((i == slot.Length) || (slot[i] == '.'))
            {
                if (!IsValidId(slot[start..i]))
                {
                    return false;
                }

                start = i + 1;
            }
        }

        return true;
    }

    public bool HasPart(PluginPartKind kind)
    {
        string name = kind.ToString();
        foreach (PluginManifestPart part in Parts)
        {
            if (part.Kind == name)
            {
                return true;
            }
        }

        return false;
    }

    /// The platform's entry, or null when the plugin does not support it.
    public PluginPlatform? FindPlatform(string platform)
    {
        foreach (PluginPlatform entry in Platforms)
        {
            if (entry.Platform == platform)
            {
                return entry;
            }
        }

        return null;
    }

    /// Checks what the reader cannot: the id's form, the versions, the part kinds, the
    /// dependencies, and that an engine at <paramref name="engineVersion"/> satisfies the plugin.
    /// False with the reason appended; a host refuses the plugin with that message and never
    /// faults on it.
    public bool Check(string engineVersion, StringBuilder outWhyNot)
    {
        ArgumentNullException.ThrowIfNull(outWhyNot);

        if (!IsValidId(Id))
        {
            _ = outWhyNot.Append($"plugin id '{Id}' is not lower case letters, digits and underscores starting with a letter");
            return false;
        }

        if (PluginVersion.Parse(Version).IsError)
        {
            _ = outWhyNot.Append($"plugin '{Id}': version '{Version}' is not major.minor[.patch]");
            return false;
        }

        Result<PluginVersion> requiredResult = PluginVersion.Parse(EngineVersion);
        if (requiredResult.IsError)
        {
            _ = outWhyNot.Append($"plugin '{Id}': engineVersion '{EngineVersion}' is not major.minor[.patch]");
            return false;
        }

        Result<PluginVersion> engine = PluginVersion.Parse(engineVersion);
        if (engine.IsError || !PluginVersion.EngineSatisfies(engine.Value, requiredResult.Value))
        {
            _ = outWhyNot.Append($"plugin '{Id}' needs engine {EngineVersion}; this engine is {engineVersion}");
            return false;
        }

        for (int i = 0; i < Parts.Count; i++)
        {
            string kind = Parts[i].Kind;
            if (PluginPartKinds.Parse(kind).IsError)
            {
                _ = outWhyNot.Append($"plugin '{Id}': unknown part kind '{kind}' (Engine, Pipeline, Tooling or Editor)");
                return false;
            }

            for (int j = 0; j < i; j++)
            {
                if (Parts[j].Kind == kind)
                {
                    _ = outWhyNot.Append($"plugin '{Id}': part '{kind}' is listed twice");
                    return false;
                }
            }
        }

        foreach (PluginDependency dependency in DependsOn)
        {
            if (dependency.IsSlot)
            {
                if ((dependency.Id.Length != 0) || (dependency.Version.Length != 0))
                {
                    _ = outWhyNot.Append($"plugin '{Id}': the dependency on slot '{dependency.Slot}' also names a plugin or a version; it is any provider of the slot");
                    return false;
                }

                if (!IsValidSlotName(dependency.Slot))
                {
                    _ = outWhyNot.Append($"plugin '{Id}': slot '{dependency.Slot}' is not dot-separated lower case names");
                    return false;
                }

                foreach (string provided in Provides)
                {
                    if (provided == dependency.Slot)
                    {
                        _ = outWhyNot.Append($"plugin '{Id}' depends on slot '{dependency.Slot}', which it provides itself");
                        return false;
                    }
                }

                continue;
            }

            if (!IsValidId(dependency.Id) || dependency.Id == Id)
            {
                _ = outWhyNot.Append($"plugin '{Id}': dependency '{dependency.Id}' is not another plugin's id");
                return false;
            }

            if (PluginVersion.Parse(dependency.Version).IsError)
            {
                _ = outWhyNot.Append($"plugin '{Id}': dependency '{dependency.Id}' version '{dependency.Version}' is not major.minor[.patch]");
                return false;
            }
        }

        return true;
    }

    /// Reads a manifest from a stream (the XML of a Plugin.xml).
    public static Result Read(IStream stream, PluginManifest outManifest)
    {
        ArgumentNullException.ThrowIfNull(outManifest);

        SerializerFactory factory = XmlSerializerFactory();
        SerializerContext context = factory(stream, SerializeMode.Read);
        if (context.Serializer is null)
        {
            return ErrorCode.Internal;
        }

        ((ISerializable)outManifest).Serialize(context.Serializer);
        return context.Serializer.Status;
    }

    /// Reads a manifest from its text (a part's compiled-in manifest).
    public static Result Read(string xml, PluginManifest outManifest)
    {
        ArgumentNullException.ThrowIfNull(xml);

        MemoryStream stream = new MemoryStream();
        _ = stream.Write(Encoding.UTF8.GetBytes(xml));
        _ = stream.Seek(0, System.IO.SeekOrigin.Begin);
        return Read(stream, outManifest);
    }

    /// Reads `&lt;packageDir&gt;/Plugin.xml`. NotFound when the package has none.
    public static Result Load(string packageDir, PluginManifest outManifest)
    {
        string path = Path.Join(packageDir, FileName);

        List<byte> text = [];
        if (FileSystem.ReadFile(path, text).IsError)
        {
            return ErrorCode.NotFound;
        }

        return Read(Encoding.UTF8.GetString(text.ToArray()), outManifest);
    }

    /// The manifest as XML (the scaffold and the tests write manifests this way).
    public Result<string> Write()
    {
        MemoryStream buffer = new MemoryStream();
        SerializerFactory factory = XmlSerializerFactory();
        SerializerContext context = factory(buffer, SerializeMode.Write);
        if (context.Serializer is null)
        {
            return Result<string>.Fail(ErrorCode.Internal);
        }

        ((ISerializable)this).Serialize(context.Serializer);
        if (context.Serializer.Status.TryGetError(out ErrorCode error))
        {
            return Result<string>.Fail(error);
        }

        context.Flush(buffer);
        return Result<string>.Ok(Encoding.UTF8.GetString(buffer.Bytes));
    }
}
