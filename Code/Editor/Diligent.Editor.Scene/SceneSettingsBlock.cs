using System;
using System.Collections.Generic;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Scenes;

namespace Diligent.Editor.Scene;

/// A settings block as bytes: the versioned payload the scene file stores it as, so a body can gate
/// on the version in both directions.
public static class SceneSettingsBlock
{
    public static void Capture(SceneSystem system, List<byte> outBlob)
    {
        ArgumentNullException.ThrowIfNull(system);
        ArgumentNullException.ThrowIfNull(outBlob);

        MemoryStream buffer = new MemoryStream();
        BinarySerializer ar = new BinarySerializer(buffer, SerializeMode.Write);
        Serialize(system, ar);
        outBlob.Clear();
        outBlob.AddRange(buffer.Bytes);
    }

    public static bool Apply(SceneSystem system, List<byte> blob)
    {
        ArgumentNullException.ThrowIfNull(system);
        ArgumentNullException.ThrowIfNull(blob);

        MemoryStream buffer = new MemoryStream();
        if (buffer.Write([.. blob]) != blob.Count)
        {
            return false;
        }

        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);

        BinarySerializer ar = new BinarySerializer(buffer, SerializeMode.Read);
        Serialize(system, ar);
        return ar.IsPayloadOk;
    }

    private static void Serialize(SceneSystem system, ISerializer ar)
    {
        VersionedPayload.Begin(ar, TypeId.Of(system.SettingsId), system.SettingsDataVersion,
            system.SettingsMinReadDataVersion);
        system.SerializeSettings(ar);
        VersionedPayload.End(ar);
    }
}
