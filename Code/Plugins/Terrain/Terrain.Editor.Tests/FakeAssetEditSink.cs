using System;
using Diligent.Editor.Core;

namespace Terrain.Tests;

/// Records what a brush registers, keeping the last closure so a test can run it against
/// a real database.
internal sealed class FakeAssetEditSink : IAssetEditSink
{
    public int Count { get; private set; }

    public Guid LastId { get; private set; }

    /// The history the last edit was registered with: its page's save writes it.
    public EditorCommandStack? LastOwner { get; private set; }

    public AssetEditPersist? LastPersist { get; private set; }

    public bool HasPersist => LastPersist != null;

    public void RegisterAssetEdit(EditorCommandStack owner, Guid assetId,
        AssetEditPersist persist)
    {
        Count++;
        LastOwner = owner;
        LastId = assetId;
        LastPersist = persist;
    }
}
