using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Diligent.Integration.ShaderBlocks;

/// A block's member as DXC compiled it: its name and byte offset.
internal sealed class SpirvMember
{
    public string Name { get; set; } = string.Empty;

    public uint Offset { get; set; }

    public bool HasOffset { get; set; }
}

/// The debug names and the member offsets of every named struct type in a SPIR-V module. Only
/// OpName (5), OpMemberName (6) and OpMemberDecorate (72) with Offset (35) are read; the
/// annotations all precede the first function, so the walk stops there (OpFunction, 54).
internal sealed class SpirvBlocks
{
    private readonly List<(uint Id, string Name)> m_typeNames = [];
    private readonly List<TypeMembers> m_members = [];

    public SpirvBlocks(ReadOnlySpan<byte> blob)
    {
        ReadOnlySpan<uint> words = MemoryMarshal.Cast<byte, uint>(blob);
        int count = words.Length;
        if ((count < 5) || (words[0] != 0x07230203))
        {
            return;
        }

        int i = 5;
        while (i < count)
        {
            uint head = words[i];
            uint op = head & 0xFFFF;
            int length = (int)(head >> 16);
            if ((length == 0) || ((i + length) > count) || (op == 54))
            {
                break;
            }

            if ((op == 5) && (length >= 3))
            {
                m_typeNames.Add((words[i + 1], Text(blob, i + 2, i + length)));
            }
            else if ((op == 6) && (length >= 4))
            {
                Member(words[i + 1], words[i + 2]).Name = Text(blob, i + 3, i + length);
            }
            else if ((op == 72) && (length >= 5) && (words[i + 3] == 35))
            {
                SpirvMember member = Member(words[i + 1], words[i + 2]);
                member.Offset = words[i + 4];
                member.HasOffset = true;
            }

            i += length;
        }
    }

    /// The members of the struct named `name` (DXC's names: `type.&lt;cbuffer&gt;`,
    /// `type.ConstantBuffer.&lt;struct&gt;`, or a structured buffer element's own name); null if
    /// absent.
    public List<SpirvMember>? Find(string name)
    {
        foreach ((uint id, string typeName) in m_typeNames)
        {
            if (typeName != name)
            {
                continue;
            }

            foreach (TypeMembers members in m_members)
            {
                if (members.Type == id)
                {
                    return members.Members;
                }
            }
        }

        return null;
    }

    /// A literal string from word `at`, nul terminated within the instruction.
    private static string Text(ReadOnlySpan<byte> blob, int at, int endWord)
    {
        ReadOnlySpan<byte> bytes = blob[(at * 4)..(endWord * 4)];
        int n = bytes.IndexOf((byte)0);
        return System.Text.Encoding.UTF8.GetString((n >= 0) ? bytes[..n] : bytes);
    }

    private SpirvMember Member(uint type, uint index)
    {
        TypeMembers? found = null;
        foreach (TypeMembers members in m_members)
        {
            if (members.Type == type)
            {
                found = members;
                break;
            }
        }

        if (found == null)
        {
            found = new TypeMembers { Type = type };
            m_members.Add(found);
        }

        while (found.Members.Count <= (int)index)
        {
            found.Members.Add(new SpirvMember());
        }

        return found.Members[(int)index];
    }

    private sealed class TypeMembers
    {
        public uint Type { get; set; }

        public List<SpirvMember> Members { get; } = [];
    }
}
