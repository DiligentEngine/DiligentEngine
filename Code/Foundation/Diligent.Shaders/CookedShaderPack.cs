namespace Diligent.Shaders;

using global::System;
using global::System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.IO;

/// A compiler free store of cooked shader variants, keyed by name, stage, flags and format.
///
/// A shipped build carries no DXC and no naga: every variant the runtime can request is
/// precompiled into this at export time and looked up by the distribution's source provider.
/// One pack can hold several formats, since a desktop build may ship SPIR-V and DXIL
/// together; an export stages only the target backend's.
///
/// It is self describing on purpose, carrying the name table, so tooling can still enumerate
/// what is inside without a separate manifest.
public sealed class CookedShaderPack
{
    /// "DSPK" little endian.
    private const uint Magic = 0x4b505344;

    /// Version 2 added the declared mask table; 3 the entry point table; 4 the effect tables.
    /// An older pack is refused: it would run every stage as "main", so the export cooks it
    /// again (and below 4 too: a pack is cooked with the engine that reads it).
    private const uint Version = 4;

    private readonly List<Entry> m_entries = [];

    /// Combined key to index into m_entries.
    private readonly Dictionary<ulong, int> m_index = [];

    /// Name hash to name, for enumeration.
    private readonly Dictionary<ulong, string> m_names = [];

    /// Mask key to the declared flag bits.
    private readonly Dictionary<ulong, uint> m_declaredMasks = [];

    /// Mask key to the entry point that stage was cooked for.
    private readonly Dictionary<ulong, string> m_entryPoints = [];

    /// The corpus's effect tables.
    private readonly ShaderEffectLibrary m_effects = new ShaderEffectLibrary();

    /// The effect tables the cook recorded. Stable while the pack is not modified.
    public ShaderEffectLibrary Effects => m_effects;

    public int Count => m_entries.Count;

    public bool IsEmpty => m_entries.Count == 0;

    /// Records a copy of an effect's table (an "effect" block of the corpus's includes), so a
    /// game reads an effect's parameters without its sources. False, with the reason, when its
    /// name or its flag is already recorded.
    public bool AddEffect(ShaderEffect effect, out string error) =>
        m_effects.Add(effect, out error);

    /// Adds one cooked variant, copying the blob.
    ///
    /// Re-adding a variant OVERWRITES in place rather than appending: a pushed duplicate
    /// would stay orphaned in the entry list and be serialised, and counted, twice.
    public void Add(string name, ShaderStage stage, ShaderFlags flags,
        CookedShaderFormat format, ReadOnlySpan<byte> blob)
    {
        ulong nameHash = ShaderFlagNames.ShaderNameHash(name);
        if (!m_names.ContainsKey(nameHash))
        {
            m_names[nameHash] = name;
        }

        ulong key = CombineKey(nameHash, stage, flags, format);
        if (m_index.TryGetValue(key, out int existing))
        {
            FillEntry(m_entries[existing], nameHash, stage, flags, format, blob);
            return;
        }

        Entry entry = new Entry();
        FillEntry(entry, nameHash, stage, flags, format, blob);
        m_index[key] = m_entries.Count;
        m_entries.Add(entry);
    }

    /// Records a stage's declared variant mask so a shipped runtime can canonicalize a
    /// request onto a variant that was actually cooked.
    ///
    /// The cook calls this once per stage. Absent means None, which is single variant.
    public void AddDeclaredMask(string name, ShaderStage stage, ShaderFlags mask) =>
        m_declaredMasks[MaskKey(ShaderFlagNames.ShaderNameHash(name), stage)] = (uint)mask;

    /// The declared mask for a name and stage, or None when the stage declared none or is
    /// absent entirely.
    public ShaderFlags DeclaredMask(ulong nameHash, ShaderStage stage) =>
        m_declaredMasks.TryGetValue(MaskKey(nameHash, stage), out uint mask)
            ? (ShaderFlags)mask
            : ShaderFlags.None;

    public ShaderFlags DeclaredMask(string name, ShaderStage stage) =>
        DeclaredMask(ShaderFlagNames.ShaderNameHash(name), stage);

    /// Records the entry point a stage was cooked for, its function's name in the source; the
    /// runtime gives it to the module it creates, so pipelines run the function the source
    /// declares. The cook calls this once per stage.
    public void AddEntryPoint(string name, ShaderStage stage, string entryPoint) =>
        m_entryPoints[MaskKey(ShaderFlagNames.ShaderNameHash(name), stage)] = entryPoint;

    /// The entry point a name and stage were cooked for; empty when the stage is absent.
    public string EntryPoint(ulong nameHash, ShaderStage stage) =>
        m_entryPoints.TryGetValue(MaskKey(nameHash, stage), out string? entryPoint)
            ? entryPoint
            : string.Empty;

    public string EntryPoint(string name, ShaderStage stage) =>
        EntryPoint(ShaderFlagNames.ShaderNameHash(name), stage);

    /// The cooked blob, or a failure when absent, which at runtime is a cook coverage bug
    /// rather than a normal miss.
    public Result<ReadOnlyMemory<byte>> Find(ulong nameHash, ShaderStage stage,
        ShaderFlags flags, CookedShaderFormat format)
    {
        if (m_index.TryGetValue(CombineKey(nameHash, stage, flags, format), out int index))
        {
            return new ReadOnlyMemory<byte>(m_entries[index].Blob);
        }

        return ErrorCode.Unknown;
    }

    public Result<ReadOnlyMemory<byte>> Find(string name, ShaderStage stage, ShaderFlags flags,
        CookedShaderFormat format) =>
        Find(ShaderFlagNames.ShaderNameHash(name), stage, flags, format);

    /// Every variant the pack holds for a name and stage.
    ///
    /// Diagnostic: the runtime miss path reports what WAS cooked against the request that
    /// missed, so a coverage gap shows its shape, a wrong format or wrong flags, instead of
    /// just "missing".
    public void ForEachVariant(ulong nameHash, ShaderStage stage,
        Action<ShaderFlags, CookedShaderFormat> visit)
    {
        ArgumentNullException.ThrowIfNull(visit);
        foreach (Entry entry in m_entries)
        {
            if ((entry.NameHash == nameHash) && (entry.Stage == stage))
            {
                visit(entry.Flags, entry.Format);
            }
        }
    }

    /// The distinct shader names in the pack.
    public void CollectNames(List<string> outNames)
    {
        ArgumentNullException.ThrowIfNull(outNames);
        foreach (KeyValuePair<ulong, string> pair in m_names)
        {
            outNames.Add(pair.Value);
        }
    }

    public Result Write(IStream stream)
    {
        BinaryWriter writer = new BinaryWriter(stream);
        writer.Write(Magic);
        writer.Write(Version);

        writer.Write((uint)m_names.Count);
        foreach (KeyValuePair<ulong, string> pair in m_names)
        {
            writer.Write(pair.Key);
            writer.WriteString(pair.Value);
        }

        writer.Write((uint)m_declaredMasks.Count);
        foreach (KeyValuePair<ulong, uint> pair in m_declaredMasks)
        {
            writer.Write(pair.Key);
            writer.Write(pair.Value);
        }

        writer.Write((uint)m_entryPoints.Count);
        foreach (KeyValuePair<ulong, string> pair in m_entryPoints)
        {
            writer.Write(pair.Key);
            writer.WriteString(pair.Value);
        }

        writer.Write((uint)m_entries.Count);
        foreach (Entry entry in m_entries)
        {
            writer.Write(entry.NameHash);
            writer.Write((uint)entry.Stage);
            writer.Write((uint)entry.Flags);
            writer.Write((uint)entry.Format);
            writer.Write((uint)entry.Blob.Length);
            writer.WriteBytes(entry.Blob);
        }

        writer.Write((uint)m_effects.Count);
        foreach (ShaderEffect effect in m_effects.All)
        {
            writer.WriteString(effect.Name);
            writer.Write((uint)effect.Flag);
            writer.Write(effect.GateIndex);
            writer.Write(effect.UniformSize);
            writer.Write((uint)effect.Properties.Count);
            foreach (ShaderProperty property in effect.Properties)
            {
                writer.WriteString(property.Name);
                writer.Write((uint)property.Type);
                writer.Write(property.Value.X);
                writer.Write(property.Value.Y);
                writer.Write(property.Value.Z);
                writer.Write(property.Value.W);
                writer.Write(property.HasRange ? 1u : 0u);
                writer.Write(property.RangeMin);
                writer.Write(property.RangeMax);
                writer.Write(property.Line);
                writer.Write(property.Offset);
                writer.Write(property.Size);
                writer.Write(property.Binding);
            }
        }

        return writer.IsOk ? Result.Ok : ErrorCode.Unknown;
    }

    public Result Read(IStream stream)
    {
        Clear();

        BinaryReader reader = new BinaryReader(stream);
        reader.Read(out uint magic);
        reader.Read(out uint version);
        if (!reader.IsOk || (magic != Magic) || (version != Version))
        {
            return ErrorCode.Unknown;
        }

        if (!ReadNames(reader) || !ReadMasks(reader) || !ReadEntryPoints(reader)
            || !ReadEntries(reader))
        {
            return ErrorCode.Unknown;
        }

        if (!reader.IsOk || !ReadEffects(reader))
        {
            return ErrorCode.Unknown;
        }

        return reader.IsOk ? Result.Ok : ErrorCode.Unknown;
    }

    private static void FillEntry(Entry entry, ulong nameHash, ShaderStage stage,
        ShaderFlags flags, CookedShaderFormat format, ReadOnlySpan<byte> blob)
    {
        entry.NameHash = nameHash;
        entry.Stage = stage;
        entry.Flags = flags;
        entry.Format = format;
        entry.Blob = blob.ToArray();
    }

    /// Every count below is bounded against what is left in the stream, so a truncated or
    /// corrupt pack fails cleanly instead of attempting a multi gigabyte allocation on a
    /// garbage length.
    ///
    /// BinaryReader.Holds is where the Beef computed a Remaining(stream) of its own and
    /// divided by the record's minimum size: the same bound, asked of the reader, which also
    /// skips the two system calls for a count small enough not to need them.
    private bool ReadNames(BinaryReader reader)
    {
        reader.Read(out uint count);

        // Hash and length are 12 bytes minimum per record.
        if (!reader.Holds((ulong)count * 12))
        {
            return false;
        }

        for (uint i = 0; (i < count) && reader.IsOk; ++i)
        {
            reader.Read(out ulong nameHash);
            reader.ReadString(out string name);
            m_names[nameHash] = name;
        }

        return true;
    }

    private bool ReadMasks(BinaryReader reader)
    {
        reader.Read(out uint count);

        // Key and mask are 12 bytes per record.
        if (!reader.Holds((ulong)count * 12))
        {
            return false;
        }

        for (uint i = 0; (i < count) && reader.IsOk; ++i)
        {
            reader.Read(out ulong key);
            reader.Read(out uint mask);
            m_declaredMasks[key] = mask;
        }

        return true;
    }

    private bool ReadEntryPoints(BinaryReader reader)
    {
        reader.Read(out uint count);

        // Key and length are 12 bytes minimum per record.
        if (!reader.Holds((ulong)count * 12))
        {
            return false;
        }

        for (uint i = 0; (i < count) && reader.IsOk; ++i)
        {
            reader.Read(out ulong key);
            reader.ReadString(out string entryPoint);
            m_entryPoints[key] = entryPoint;
        }

        return true;
    }

    private bool ReadEntries(BinaryReader reader)
    {
        reader.Read(out uint count);

        // The fixed header of an entry is 24 bytes.
        if (!reader.Holds((ulong)count * 24))
        {
            return false;
        }

        for (uint i = 0; (i < count) && reader.IsOk; ++i)
        {
            Entry entry = new Entry();
            reader.Read(out ulong nameHash);
            reader.Read(out uint stage);
            reader.Read(out uint flags);
            reader.Read(out uint format);
            reader.Read(out uint blobLength);
            entry.NameHash = nameHash;
            entry.Stage = (ShaderStage)stage;
            entry.Flags = (ShaderFlags)flags;
            entry.Format = (CookedShaderFormat)format;

            if (!reader.IsOk || !reader.Holds(blobLength))
            {
                return false;
            }

            if (blobLength > 0)
            {
                byte[] blob = new byte[blobLength];
                reader.ReadBytes(blob);
                entry.Blob = blob;
            }

            if (!reader.IsOk)
            {
                break;
            }

            m_index[CombineKey(entry.NameHash, entry.Stage, entry.Flags, entry.Format)] =
                m_entries.Count;
            m_entries.Add(entry);
        }

        return true;
    }

    private bool ReadEffects(BinaryReader reader)
    {
        reader.Read(out uint count);

        // A name's length, the flag, the gate, the size and the count: 20 bytes minimum.
        if (!reader.Holds((ulong)count * 20))
        {
            return false;
        }

        for (uint i = 0; (i < count) && reader.IsOk; ++i)
        {
            ShaderEffect effect = new ShaderEffect();
            reader.ReadString(out string name);
            effect.Name = name;
            reader.Read(out uint flag);
            reader.Read(out uint gateIndex);
            reader.Read(out uint uniformSize);
            reader.Read(out uint propertyCount);
            effect.Flag = (ShaderFlags)flag;
            effect.GateIndex = gateIndex;
            effect.UniformSize = uniformSize;

            // The fixed bytes of a property: 52.
            if (!reader.IsOk || !reader.Holds((ulong)propertyCount * 52))
            {
                return false;
            }

            for (uint k = 0; (k < propertyCount) && reader.IsOk; ++k)
            {
                ShaderProperty property = new ShaderProperty();
                effect.Properties.Add(property);
                reader.ReadString(out string propertyName);
                property.Name = propertyName;
                reader.Read(out uint type);
                reader.Read(out float x);
                reader.Read(out float y);
                reader.Read(out float z);
                reader.Read(out float w);
                property.Value = new Float4(x, y, z, w);
                reader.Read(out uint hasRange);
                reader.Read(out float rangeMin);
                reader.Read(out float rangeMax);
                property.RangeMin = rangeMin;
                property.RangeMax = rangeMax;
                reader.Read(out uint line);
                reader.Read(out uint offset);
                reader.Read(out uint size);
                reader.Read(out uint binding);
                property.Line = line;
                property.Offset = offset;
                property.Size = size;
                property.Binding = binding;
                property.Type = (ShaderPropertyType)type;
                property.HasRange = hasRange != 0;
            }

            // A cook records each effect once.
            if (!reader.IsOk || !m_effects.Add(effect, out string _))
            {
                return false;
            }
        }

        return true;
    }

    private void Clear()
    {
        m_effects.Clear();
        m_entries.Clear();
        m_index.Clear();
        m_names.Clear();
        m_declaredMasks.Clear();
        m_entryPoints.Clear();
    }

    private static ulong MaskKey(ulong nameHash, ShaderStage stage) =>
        (nameHash << 4) ^ (ulong)stage;

    /// The format in bits 0 to 2, every one of the 32 flag bits in 3 to 34, the stage from 35: each
    /// in its own field. The stage sat at bit 16, inside the flags' field, so a fourteenth flag
    /// would have made one stage's variant answer for another's with no error. The key is the
    /// index's in memory alone; nothing stored changes.
    private static ulong CombineKey(ulong nameHash, ShaderStage stage, ShaderFlags flags,
        CookedShaderFormat format)
    {
        // The FNV prime spreads the name hash before the small fields are folded in, so two
        // names differing in one bit do not land in adjacent buckets.
        ulong key = unchecked(nameHash * Hashing.FnvPrime);
        key ^= ((ulong)stage << 35) | ((ulong)flags << 3) | (ulong)format;
        return key;
    }

    private sealed class Entry
    {
        public ulong NameHash { get; set; }

        public ShaderStage Stage { get; set; }

        public ShaderFlags Flags { get; set; }

        public CookedShaderFormat Format { get; set; }

        public byte[] Blob { get; set; } = [];
    }
}
