using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Diligent.Core.Serialization;

/// Brackets a payload stamped with its type's data version.
///
/// ONE supported layout per type by default: the current one. A payload written under any other
/// version is refused, not migrated. The one allowance is a type that keeps a LEGACY READER,
/// which names the oldest concrete version it still understands; the scope then reports the
/// STORED version so its body can branch on it.
///
/// The Beef declared these at namespace scope, as `BeginVersionedPayload`; here they are
/// `Begin` and <see cref="End"/> on the type the file is named for, which is what a
/// generated body will call.
public static class VersionedPayload
{
    /// A chain longer than this is not a chain, it is a corrupt length being trusted. Reading the
    /// first sixteen and leaving the rest in the stream would desync everything after it; failing
    /// outright says so instead.
    private const uint MaxChainLength = 64;

    private const string EnvelopeKey = "dataVersions";

    /// Writes the version chain the payload carries and pushes it as the active scope, so the
    /// body between here and End sees the version its DATA was written with rather
    /// than the version this build declares.
    ///
    /// Writing emits what the type declares. Reading takes whatever the stream stored and REFUSES
    /// anything but the declared chain, so a body reads one layout: the scope is what the data
    /// said rather than what this build assumed, and a mismatch has already failed the payload by
    /// the time the body runs.
    ///
    /// <paramref name="minReadVersion"/> is the oldest CONCRETE version a legacy reader still
    /// accepts, nought meaning the current one alone, unless <paramref name="keepsLegacyReader"/>
    /// says the type keeps one: then nought is a floor like any other, and a payload stored before
    /// the type was versioned at all (no envelope) reads as version 0, where the backend can tell
    /// a key is missing (a keyed one, the text format; a positional one cannot, and reads on,
    /// refusing what it finds). Only the first entry, the concrete type's, is relaxed: a base in
    /// the chain stays exact, since nothing branches on a base's version.
    public static void Begin(
        ISerializer ar,
        ReadOnlySpan<SerializedDataVersion> declared,
        uint minReadVersion = 0,
        bool keepsLegacyReader = false)
    {
        ArgumentNullException.ThrowIfNull(ar);

        List<SerializedDataVersion> chain = [];
        uint count = 0;

        // Never versioned: what the data was before the type had an envelope, its version 0.
        if (ar.Mode == SerializeMode.Read
            && keepsLegacyReader
            && minReadVersion == 0
            && !ar.HasKey(EnvelopeKey))
        {
            foreach (SerializedDataVersion entry in declared)
            {
                chain.Add(new SerializedDataVersion(entry.TypeId, 0));
            }

            ar.PushVersionScope(CollectionsMarshal.AsSpan(chain));
            return;
        }

        if (ar.Mode == SerializeMode.Write)
        {
            count = (uint)declared.Length;
            foreach (SerializedDataVersion entry in declared)
            {
                chain.Add(entry);
            }
        }

        ar.Key(EnvelopeKey);
        ar.BeginArray(ref count);

        if (ar.Mode == SerializeMode.Read)
        {
            if (count > MaxChainLength)
            {
                // The stream is desynced from here on whatever we do, so say so and stop rather
                // than allocating whatever the count happened to be.
                ar.FailPayload(ErrorCode.OutOfRange);
                ar.EndArray();
                ar.PushVersionScope(default);
                return;
            }

            CollectionsMarshal.SetCount(chain, (int)count);
        }

        for (int i = 0; i < (int)count; i++)
        {
            // Read and written through locals, where the Beef took the address of the list's
            // element: SerializedDataVersion is readonly here, and a local pair says the same
            // thing without making the struct mutable for this one loop.
            ulong typeId = chain[i].TypeId;
            uint version = chain[i].Version;

            ar.Key("type");
            Serializing.Serialize(ar, ref typeId);
            ar.Key("version");
            Serializing.Serialize(ar, ref version);

            chain[i] = new SerializedDataVersion(typeId, version);
        }

        ar.EndArray();

        // ONE supported layout per type, unless a legacy reader says otherwise.
        //
        // A stored chain that differs in any way, its length, a type id or a version, is REFUSED
        // rather than guessed at: a reader that assumed an older layout would decode the wrong
        // fields and hand back a value that looks plausible, which is worse than saying no. The
        // exception is a version at or above `minReadVersion` in the concrete slot, which a type
        // with a legacy reader has declared it can still decode.
        if (ar.Mode == SerializeMode.Read)
        {
            bool matches = (int)count == declared.Length;
            for (int i = 0; matches && i < (int)count; i++)
            {
                bool legacy = i == 0
                    && (minReadVersion != 0 || keepsLegacyReader)
                    && chain[i].Version >= minReadVersion
                    && chain[i].Version < declared[i].Version;

                // A former identity is the same type saved before it moved (SerializableRenames).
                bool sameType = chain[i].TypeId == declared[i].TypeId
                    || SerializableRenames.IsFormerId(chain[i].TypeId, declared[i].TypeId);

                matches = sameType && (chain[i].Version == declared[i].Version || legacy);
            }

            if (!matches)
            {
                ar.FailPayload(ErrorCode.NotSupported);
            }
        }

        // Copied into the serializer's own stack, so the local chain can go.
        ar.PushVersionScope(CollectionsMarshal.AsSpan(chain));
    }

    /// One type's own version, which is the common case: no versioned bases.
    public static void Begin(
        ISerializer ar,
        ulong typeId,
        uint version,
        uint minReadVersion = 0,
        bool keepsLegacyReader = false)
    {
        ReadOnlySpan<SerializedDataVersion> one = [new SerializedDataVersion(typeId, version)];
        Begin(ar, one, minReadVersion, keepsLegacyReader);
    }

    public static void End(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);
        ar.PopVersionScope();
    }
}
