using System;
using Diligent.Content;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;

namespace Diligent.Pipeline.Cook;

/// One asset the plan says needs cooking.
public sealed class CookItem
{
    public Guid Source = Guid.Empty;

    /// The source instance's path, for the progress line and for placing the product.
    public string Path = string.Empty;

    /// BORROWED from the registry.
    public IAssetBuilder? Builder;

    /// The deserialised source object, read for the build once the plan finds the item dirty (the
    /// plan itself keeps no objects) and LET GO as soon as it finishes. Holding every item's object
    /// until the whole cook ended runs a large scene out of memory, mesh blobs and texture tables
    /// and all; the Beef deleted it, and here the reference is dropped.
    public ISerializable? AssetObject;

    public ulong RecipeHash;
    public AssetDependencies Deps = new AssetDependencies();

    /// What the plan learnt from the asset, kept in its record once it cooks.
    public CookScanMemo Scan = new CookScanMemo();

    /// The dependency depth. Items cook level by level, in parallel within a level.
    public int Level;

    /// BORROWED, and pre-created SERIALLY before any worker runs.
    public Instance? Product;

    /// BORROWED, snapshotted at the same time for the same reason.
    public Instance? SourceInstance;

    /// True when an invariant product was carried over from the host database rather than cooked
    /// again.
    public bool CopiedForward;
}
