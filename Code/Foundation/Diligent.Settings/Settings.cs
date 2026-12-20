using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Core.Serialization;

namespace Diligent.Settings;

/// A typed, versioned, backend agnostic settings store.
///
/// A SECTION is a serializable type, and the store holds one instance per type, created on first
/// access so an absent section simply reads as its declared defaults. One store is one file's
/// worth; layering user settings over project settings means composing two stores, not teaching
/// one store about precedence.
///
/// Load and Save go through the serializer factory, so the CALLER picks the backend: a text one
/// for a file someone edits by hand, binary for a test. Streams only, with no VFS: the caller
/// opens the file and hands over the stream, which keeps this just above Core where both the
/// runtime and an editor can reach it.
public sealed class Settings
{
    /// Written into POSITIONAL streams only. A self describing backend carries its own structure
    /// and needs no version stamp, so text files on disk are unaffected by this.
    public const uint FormatVersion = 1;

    private readonly Dictionary<ulong, SettingsSection> m_sections = [];
    private readonly List<UnknownSection> m_unknown = [];

    /// The backend and registry the last Load read with, so a kept section can be read once its
    /// type registers. Borrowed: the caller's factory and registry outlive the store.
    private SerializerFactory? m_loadFactory;
    private SerializableRegistry? m_loadRegistry;

    /// Fires with a section's type name when something announces a change to it.
    ///
    /// A C# event where the Beef had its own Event type over a string delegate: that type owns
    /// its subscriber list and needs disposing, which is what the Beef's destructor line was for.
    /// A C# event is the language's own and needs neither.
    public event Action<string>? OnChanged;

    public int SectionCount => m_sections.Count;

    /// Sections whose type this build could not create on the last load, kept verbatim so the
    /// next save re-emits them. Zero for a store whose sections are all known.
    public int UnknownSectionCount => m_unknown.Count;

    /// The section of type T, created with its declared defaults on first access. The reference
    /// stays valid for the store's lifetime, and the STORE owns it.
    public T Section<T>()
        where T : class, ISerializable, new()
    {
        string name = NameOf<T>();
        ulong id = TypeId.Of(name);

        if (m_sections.TryGetValue(id, out SettingsSection? existing))
        {
            return (T)existing.Object!;
        }

        SettingsSection? adopted = AdoptKept(name);
        if (adopted != null)
        {
            return (T)adopted.Object!;
        }

        SettingsSection entry = new SettingsSection
        {
            TypeName = name,
            Object = new T(),
        };

        m_sections[id] = entry;
        return (T)entry.Object!;
    }

    /// The section of type T if it is already there, and null otherwise. A read only peek that
    /// does NOT create it, for code that wants to know whether something was configured rather
    /// than what its default is. A section the last load kept because T was not registered yet
    /// counts as there: it is read now.
    public T? Find<T>()
        where T : class, ISerializable
    {
        string name = NameOf<T>();

        if (m_sections.TryGetValue(TypeId.Of(name), out SettingsSection? existing))
        {
            return (T)existing.Object!;
        }

        SettingsSection? adopted = AdoptKept(name);
        return (adopted != null) ? (T)adopted.Object! : null;
    }

    /// Announces that section T was changed.
    ///
    /// Explicit because the store hands out a reference and cannot see writes through it. A caller
    /// that mutates a section and stays quiet gets no notification, which is the honest
    /// consequence of handing out the object itself.
    public void MarkChanged<T>()
        where T : class, ISerializable =>
        OnChanged?.Invoke(NameOf<T>());

    /// Writes every live section, and re-emits anything preserved from a load.
    public Result Save(IStream stream, SerializerFactory factory)
    {
        ArgumentNullException.ThrowIfNull(factory);

        SerializerContext? context = factory(stream, SerializeMode.Write);
        if (context == null)
        {
            return ErrorCode.Internal;
        }

        Serializer? archive = context.Serializer;
        if (archive == null)
        {
            return ErrorCode.Internal;
        }

        if (!archive.IsSelfDescribing)
        {
            uint version = FormatVersion;
            archive.Key("formatVersion");
            archive.Scalar(AsBytes(ref version), ScalarKind.UInt32);
        }

        uint count = (uint)(m_sections.Count + m_unknown.Count);
        archive.Key("sections");
        archive.BeginArray(ref count);

        foreach (KeyValuePair<ulong, SettingsSection> entry in m_sections)
        {
            SettingsSection section = entry.Value;
            archive.BeginObject();
            archive.Key("typeName");
            string typeName = section.TypeName;
            archive.Text(ref typeName);

            // Framed, so a reader that cannot create this type can capture or skip it rather than
            // losing its place in the stream.
            archive.BeginFramedRegion();
            archive.Key("payload");
            archive.BeginObject();
            section.Object!.Serialize(archive);
            archive.EndObject();
            archive.EndFramedRegion();
            archive.EndObject();
        }

        // Appended after the known ones, so the order within each kind stays stable.
        foreach (UnknownSection section in m_unknown)
        {
            archive.BeginObject();
            archive.Key("typeName");
            string typeName = section.TypeName;
            archive.Text(ref typeName);
            archive.BeginFramedRegion();
            _ = archive.RawRemainder(section.Payload);
            archive.EndFramedRegion();
            archive.EndObject();
        }

        archive.EndArray();
        if (!archive.IsOk)
        {
            return archive.Status;
        }

        context.Flush(stream);
        return Result.Ok;
    }

    /// Reads sections, replacing any live instance of the same type.
    ///
    /// A section whose type is not registered is captured verbatim rather than abandoned, which
    /// is what stops an older build from quietly deleting a newer one's settings. The registry is
    /// INJECTED rather than reached for, defaulting to the global one, so a caller can load a file
    /// against a table holding exactly the sections it expects.
    ///
    /// A section kept because its type was not registered yet is read the first time Section or
    /// Find asks for that type once it is (a plugin's preferences, its types arriving after the
    /// file was read), through this load's factory and registry: both must outlive the store, or
    /// the next Load.
    ///
    /// Each section kept is a warning, since a setting the build does not know is about to sit
    /// unread; `othersExpected` says the file holds other programs' sections by design (a program
    /// reading its part of a store it shares), and they are kept without one.
    public Result Load(IStream stream, SerializerFactory factory,
        SerializableRegistry? serializables = null, bool othersExpected = false)
    {
        SerializableRegistry registry = serializables ?? GlobalSerializableRegistry.Current;
        Result loaded = LoadWith(stream, factory, registry,
            othersExpected ? LogLevel.Debug : LogLevel.Warning);
        m_loadFactory = factory;
        m_loadRegistry = registry;
        return loaded;
    }

    private static Span<byte> AsBytes(ref uint value) =>
        MemoryMarshal.AsBytes(MemoryMarshal.CreateSpan(ref value, 1));

    /// The qualified name a section is stored under.
    ///
    /// `typeof(T).FullName` where the Beef called `GetFullName`. A nested type's name would carry
    /// a `+` here against the Beef's `.`, so a section type is expected to be top level, as every
    /// one in the tree is.
    private static string NameOf<T>() => typeof(T).FullName ?? typeof(T).Name;

    /// The kept section named typeName, read through the backend and registry of the last load now
    /// that its type may be registered: written alone in that encoding, then loaded back as a
    /// known section. It joins the live sections and leaves the kept list; null when none is kept,
    /// its type is still unknown, or it does not read.
    ///
    /// A plugin's preferences need this: its section types register as the project opens, after
    /// the user's settings file was read, so the file's section for them was kept. A section kept
    /// under a former name of `typeName` is adopted too: an editor library that moves a type
    /// registers the rename with the type, after the file was read.
    private SettingsSection? AdoptKept(string typeName)
    {
        if ((m_loadFactory == null) || (m_loadRegistry == null))
        {
            return null;
        }

        for (int i = 0; i < m_unknown.Count; i++)
        {
            UnknownSection kept = m_unknown[i];
            if (!string.Equals(kept.TypeName, typeName, StringComparison.Ordinal)
                && (!SerializableRenames.TryCurrentName(kept.TypeName, out string? current)
                    || !string.Equals(current, typeName, StringComparison.Ordinal)))
            {
                continue;
            }

            ulong id = TypeId.Of(typeName);

            Settings alone = new Settings();
            UnknownSection copy = new UnknownSection { TypeName = kept.TypeName };
            copy.Payload.AddRange(kept.Payload);
            alone.m_unknown.Add(copy);

            MemoryStream buffer = new MemoryStream();
            if (!alone.Save(buffer, m_loadFactory).IsOk)
            {
                return null;
            }

            if (buffer.Seek(0, System.IO.SeekOrigin.Begin) != 0)
            {
                return null;
            }

            Settings decoded = new Settings();
            if (!decoded.LoadWith(buffer, m_loadFactory, m_loadRegistry, LogLevel.Warning).IsOk)
            {
                return null;
            }

            if (!decoded.m_sections.Remove(id, out SettingsSection? section))
            {
                return null;
            }

            m_sections[id] = section;
            m_unknown.RemoveAt(i);
            return section;
        }

        return null;
    }

    private Result LoadWith(IStream stream, SerializerFactory factory,
        SerializableRegistry registry, LogLevel keptLevel)
    {
        ArgumentNullException.ThrowIfNull(factory);

        SerializerContext? context = factory(stream, SerializeMode.Read);
        if (context == null)
        {
            return ErrorCode.Internal;
        }

        Serializer? archive = context.Serializer;
        if (archive == null)
        {
            return ErrorCode.Internal;
        }

        // Rebuilt from what this load could not resolve, so a store that loads a file it fully
        // understands stops carrying an older file's leftovers.
        m_unknown.Clear();

        if (!archive.IsSelfDescribing)
        {
            uint version = 0;
            archive.Key("formatVersion");
            archive.Scalar(AsBytes(ref version), ScalarKind.UInt32);

            // Refused rather than guessed at: a positional stream of another version misparses
            // into plausible nonsense.
            if (!archive.IsOk || (version != FormatVersion))
            {
                return ErrorCode.NotSupported;
            }
        }

        uint count = 0;
        archive.Key("sections");
        archive.BeginArray(ref count);

        for (uint i = 0; i < count; i++)
        {
            archive.BeginObject();

            string typeName = string.Empty;
            archive.Key("typeName");
            archive.Text(ref typeName);
            if (!archive.IsOk)
            {
                return archive.Status;
            }

            // A section type that moved loads as its current type and saves under its name.
            if (SerializableRenames.TryCurrentName(typeName, out string? renamed)
                && (renamed != null))
            {
                GlobalLogger.Log(LogLevel.Information,
                    $"Settings: section '{typeName}' loads as '{renamed}'");
                typeName = renamed;
            }

            ulong id = TypeId.Of(typeName);
            ISerializable? instance = registry.Create(id);

            archive.BeginFramedRegion();
            if (instance != null)
            {
                archive.Key("payload");
                archive.BeginObject();
                instance.Serialize(archive);
                archive.EndObject();

                SettingsSection entry = new SettingsSection
                {
                    TypeName = typeName,
                    Object = instance,
                };

                m_sections[id] = entry;
            }
            else
            {
                UnknownSection preserved = new UnknownSection { TypeName = typeName };
                if (archive.RawRemainder(preserved.Payload))
                {
                    m_unknown.Add(preserved);
                    GlobalLogger.Log(keptLevel,
                        $"Settings: preserving unknown section '{typeName}'");
                }
                else
                {
                    // A backend with no frame to capture cannot preserve it. Named, because the
                    // setting is about to disappear on the next save.
                    GlobalLogger.Log(LogLevel.Warning,
                        $"Settings: dropping unknown section '{typeName}', the backend cannot preserve it");
                }
            }

            archive.EndFramedRegion();
            archive.EndObject();

            if (!archive.IsOk)
            {
                return archive.Status;
            }
        }

        archive.EndArray();
        return archive.IsOk ? Result.Ok : archive.Status;
    }
}
