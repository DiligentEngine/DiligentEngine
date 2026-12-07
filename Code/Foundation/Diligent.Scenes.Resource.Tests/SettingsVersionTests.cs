using System;
using Diligent.Core.Serialization;
using Xunit;

using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Scenes.Resource.Tests;

/// A settings block's version bump: refused when the system keeps no reader for the old
/// layout, read at the new fields' defaults when it does.
public class SettingsVersionTests
{
    /// The WorldSystem's block at version 2, which appends a fog density, and reads version 1.
    private class WorldSystemV2 : SceneSystem
    {
        public WorldSettings Block { get; } = new WorldSettings();

        public float Fog { get; private set; } = 0.25f;

        public override Type SettingsType => typeof(WorldSettings);

        public override object? Settings => Block;

        public override string SettingsId => "test.World";

        public override uint SettingsDataVersion => 2;

        public override uint SettingsMinReadDataVersion => 1;

        public override void SerializeSettings(ISerializer ar)
        {
            ArgumentNullException.ThrowIfNull(ar);

            SerializeValue(ar, "gravity", ref Block.Gravity);
            SerializeValue(ar, "wind", ref Block.Wind);
            if ((ar.Mode == SerializeMode.Read) && (ar.Version == 1))
            {
                return;
            }

            // Through a local, since Fog is a property and a `ref` cannot name one.
            float fog = Fog;
            SerializeValue(ar, "fog", ref fog);
            Fog = fog;
        }
    }

    /// The same bump with no reader for the layout before.
    private sealed class WorldSystemV2Strict : WorldSystemV2
    {
        public override uint SettingsMinReadDataVersion => 0;
    }

    [Fact]
    public void ABlockWithALegacyReaderReadsTheVersionBefore()
    {
        Core.IO.MemoryStream buffer = WriteVersionOne();

        using Scene target = new Scene();
        WorldSystemV2 world = target.AddSystem<WorldSystemV2>();
        BinarySerializer reader = new BinarySerializer(buffer, SerializeMode.Read);
        SceneSerializer.SerializeScene(reader, target, ScenePrefabMode.Referenced, true,
            SceneStreamEncoding.Binary);

        Assert.True(reader.IsOk, "version 1 is still read");
        Assert.Equal(-3.5f, world.Block.Gravity);
        Assert.Equal(0.25f, world.Fog);
    }

    [Fact]
    public void ABlockWithoutOneRefusesIt()
    {
        Core.IO.MemoryStream buffer = WriteVersionOne();

        using Scene target = new Scene();
        WorldSystemV2Strict world = target.AddSystem<WorldSystemV2Strict>();
        BinarySerializer reader = new BinarySerializer(buffer, SerializeMode.Read);
        SceneSerializer.SerializeScene(reader, target, ScenePrefabMode.Referenced, true,
            SceneStreamEncoding.Binary);

        Assert.False(reader.IsOk, "a stored version 1 is refused, as the text path refuses it");
        Assert.Equal(new WorldSettings().Gravity, world.Block.Gravity);
    }

    private static Core.IO.MemoryStream WriteVersionOne()
    {
        Core.IO.MemoryStream buffer = new Core.IO.MemoryStream();
        using Scene source = new Scene("world");
        WorldSystem world = source.AddSystem<WorldSystem>();
        world.Block.Gravity = -3.5f;
        BinarySerializer writer = new BinarySerializer(buffer, SerializeMode.Write);
        SceneSerializer.SerializeScene(writer, source, ScenePrefabMode.Referenced, true,
            SceneStreamEncoding.Binary);
        Assert.True(writer.IsOk);
        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);
        return buffer;
    }
}
