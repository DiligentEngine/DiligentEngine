using System;
using System.Collections.Generic;
using Diligent.VFS;

namespace Diligent.Pipeline.Core;

/// What one build consumes BEYOND the asset's own file name, which is implicit.
///
/// The driver hashes the files and chains the reads, so editing either re-cooks this product.
/// References only ORDER the cook: a product that merely points at another at runtime must not
/// re-cook every time that other one changes.
public sealed class AssetDependencies
{
    /// Extra source files read, mount relative.
    public List<SourcePath> Files { get; } = [];

    /// Data streams of the SOURCE instance this build reads.
    ///
    /// Declaring one chains its bytes, which matters because an embedded payload lives in a
    /// sidecar file that the envelope's own hash does not cover.
    public List<string> SourceStreams { get; } = [];

    /// Instances whose CONTENT this build consumes, hash chained.
    public List<Guid> Reads { get; } = [];

    /// Instances the product refers to at runtime. Existence only.
    public List<Guid> References { get; } = [];

    /// Adds a file, taking a copy so the caller keeps its own.
    public void AddFile(string path) => Files.Add(new SourcePath(path));

    /// Adds a source stream name. A string is immutable here, where the Beef took a copy.
    public void AddSourceStream(string name) => SourceStreams.Add(name);
}
