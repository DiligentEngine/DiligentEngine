using System.Collections.Generic;
using Diligent.Core.IO;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using Xunit;

namespace Diligent.Editor.Scene.Tests;

/// Prefab payloads a test spawns from.
internal static class PrefabPayloads
{
    /// A one entity template with an optional health amount as prefab bytes.
    public static List<byte> Capture(string name, int? amount)
    {
        using Diligent.Scenes.Scene author = new Diligent.Scenes.Scene("author");
        HealthManager health = author.AddSystem<HealthManager>();
        EntityHandle root = author.CreateEntity(name);
        if (amount.HasValue)
        {
            health.Add(root).Amount = amount.Value;
        }

        MemoryStream payload = new MemoryStream();
        Assert.True(PrefabCapture.Capture(author, root, payload, SceneStreamEncoding.Binary)
            .IsOk);

        List<byte> bytes = [];
        bytes.AddRange(payload.Bytes);
        return bytes;
    }
}
