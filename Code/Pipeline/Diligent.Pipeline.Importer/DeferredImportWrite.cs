using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.Serialization;
using static Diligent.Core.IO.FileSystem;

namespace Diligent.Pipeline.Importer;

/// A BULK write an importer defers to the worker flush.
///
/// Three shapes in one class: a data stream write, an envelope write, and a raw file copy.
/// Serialisation runs on the worker too, which matters because rendering a large mesh source to
/// text is the single most expensive part of an import.
///
/// All three are pure file and mount IO with NO in memory database mutation, so they are safe off
/// the interface thread while the job lock keeps cooks out and queues deletes.
public sealed class DeferredImportWrite
{
    /// BORROWED: the database owns it.
    public Instance? Instance;

    /// An envelope write when set.
    ///
    /// The Beef OWNED it and freed it in a destructor, because the object is built during the fan
    /// out and nothing else is alive to hold it until the flush runs; here holding the reference is
    /// what keeps it alive.
    public ISerializable? Object;

    /// A data stream write when set.
    public string StreamName = string.Empty;

    /// BORROWED from the importer's prepared payload, which is kept alive through the flush.
    public ReadOnlyMemory<byte> View;

    /// Owned bytes, which take precedence over the borrowed view when present.
    public List<byte> Owned { get; } = [];

    /// A LAZY payload: run on the worker immediately before the write, filling `Owned`.
    ///
    /// What it holds is the import's CPU bulk, a mesh's conversion, its level of detail chain and
    /// its geometry serialization, so queueing the write costs microseconds and the work itself
    /// happens off the calling thread.
    ///
    /// Whatever it captures has to outlive the FLUSH, not the import call: the caller keeps the
    /// prepared payload alive for exactly this reason.
    public Func<List<byte>, Result>? Produce;

    /// Scratch the producer captures and this write holds, so a lazy payload can hold a small
    /// working set for as long as the write does.
    public List<object> ProduceOwned { get; } = [];

    /// A raw copy when both paths are set.
    public string CopyFrom = string.Empty;
    public string CopyTo = string.Empty;

    public ReadOnlyMemory<byte> Bytes =>
        (Owned.Count == 0) ? View : Owned.ToArray();

    /// What the progress line calls this write.
    public string Label
    {
        get
        {
            if (CopyTo.Length != 0)
            {
                return CopyTo;
            }

            return (Instance != null) ? Instance.Name : "?";
        }
    }

    /// Runs the write on the worker, producing its bytes first when the payload is lazy.
    public Result Execute()
    {
        if (Produce != null)
        {
            Result produced = Produce(Owned);
            if (!produced.IsOk)
            {
                return produced;
            }

            // Dropped once it has run, so a repeated Execute writes what was produced rather than
            // producing it again.
            Produce = null;
        }

        if ((CopyFrom.Length != 0) && (CopyTo.Length != 0))
        {
            return ExecuteCopy();
        }

        if (Instance == null)
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        if (Object != null)
        {
            return Instance.WriteObject(Object);
        }

        return Instance.WriteData(StreamName, Bytes.Span);
    }

    private Result ExecuteCopy()
    {
        List<byte> bytes = [];
        Result read = ReadFile(CopyFrom, bytes);
        if (!read.IsOk)
        {
            return read;
        }

        // IDENTICAL bytes are left alone, so a re-import does not churn the modification time and
        // re-cook everything downstream of it.
        if (FileExists(CopyTo))
        {
            List<byte> existing = [];
            if (ReadFile(CopyTo, existing).IsOk && (existing.Count == bytes.Count))
            {
                bool same = true;
                for (int i = 0; i < bytes.Count; i++)
                {
                    if (existing[i] != bytes[i])
                    {
                        same = false;
                        break;
                    }
                }

                if (same)
                {
                    return Result.Ok;
                }
            }
        }

        // A NESTED destination, which a model referencing "textures/x.jpg" produces, needs its
        // parents made first: the raw write does not create them, unlike the inline path's mount
        // save. Without this every nested texture copy fails and the import never ends.
        int slash = CopyTo.LastIndexOf('/');
        if (slash > 0)
        {
            _ = CreateDirectory(CopyTo[..slash]);
        }

        return WriteFile(CopyTo,
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(bytes));
    }
}
