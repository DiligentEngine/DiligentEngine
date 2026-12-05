using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Diligent.Core;

/// What a debugger shows beside a handle: its owner's words for it (a resource's label, and
/// whether it is live). Each owner of a pool registers a function that describes a handle of it,
/// by the handle type's noun ("Buffer", "TextureView") and the pool's id; DebugHandleLabel, which
/// gdb or the IDE's immediate window can call in a live process, finds the one for a handle.
public static unsafe class HandleLabels
{
    /// Describes the handle with this index and generation, appended to <paramref name="text"/>.
    ///
    /// The Beef paired a function pointer with a void* context, because a Beef function pointer
    /// carries no state. A C# delegate closes over its owner, so the context parameter is gone.
    public delegate void HandleDescriber(uint index, uint generation, StringBuilder text);

    /// How much DebugHandleLabel answers in: one buffer, overwritten by the next call.
    private const int AnswerSize = 256;

    private sealed class Owner
    {
        public required string Noun { get; init; }
        public required uint PoolId { get; init; }
        public required HandleDescriber Describe { get; init; }
    }

    private static readonly Lock s_lock = new Lock();
    private static readonly List<Owner> s_owners = new List<Owner>();

    /// Unmanaged on purpose: DebugHandleLabel hands its address to a debugger, so it must not be
    /// a buffer the collector may move. Allocated once and never freed, which is what "one buffer
    /// the next call overwrites" means.
    private static readonly byte* s_answer = (byte*)NativeMemory.AllocZeroed((nuint)AnswerSize);

    public static void Register(string noun, uint poolId, HandleDescriber describe)
    {
        ArgumentNullException.ThrowIfNull(noun);
        ArgumentNullException.ThrowIfNull(describe);

        lock (s_lock)
        {
            s_owners.Add(new Owner { Noun = noun, PoolId = poolId, Describe = describe });
        }
    }

    public static void Unregister(string noun, uint poolId)
    {
        lock (s_lock)
        {
            for (int i = 0; i < s_owners.Count; i++)
            {
                if (s_owners[i].PoolId == poolId && s_owners[i].Noun == noun)
                {
                    s_owners.RemoveAt(i);
                    return;
                }
            }
        }
    }

    /// The owner's description of a handle of type <paramref name="noun"/> with this index and
    /// generation, appended to <paramref name="text"/>; nothing when no owner of its pool is
    /// registered.
    public static void Describe(string noun, uint index, uint generation, StringBuilder text)
    {
        ArgumentNullException.ThrowIfNull(text);

        uint poolId = generation >> HandlePoolIds.PoolIdShift;
        HandleDescriber? describe = null;

        lock (s_lock)
        {
            foreach (Owner owner in s_owners)
            {
                if (owner.PoolId == poolId && owner.Noun == noun)
                {
                    describe = owner.Describe;
                    break;
                }
            }
        }

        // Called outside the lock: an owner's describe reaches into its own pool, and holding this
        // lock while it does invites a deadlock against the owner's own.
        describe?.Invoke(index, generation, text);
    }

    /// For debuggers: Describe, as a C string in one buffer the next call overwrites. Not for
    /// code, and not callable from managed code at all.
    ///
    /// UnmanagedCallersOnly is the counterpart of the Beef's Export and CLink. In the NativeAOT
    /// player this is a real exported symbol a debugger can call by name; under CoreCLR, where the
    /// editor runs, it is not exported from the module and a debugger calls the managed
    /// <see cref="Describe"/> instead.
    [UnmanagedCallersOnly(EntryPoint = "DebugHandleLabel")]
    public static byte* DebugHandleLabel(byte* noun, uint index, uint generation)
    {
        StringBuilder text = new StringBuilder();
        Describe(Marshal.PtrToStringUTF8((nint)noun) ?? string.Empty, index, generation, text);

        Span<byte> answer = new Span<byte>(s_answer, AnswerSize);
        Encoding.UTF8.TryGetBytes(text.ToString(), answer[..(AnswerSize - 1)], out int written);
        answer[written] = 0;
        return s_answer;
    }
}
