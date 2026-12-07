using System.Collections.Generic;
using System.Text;
using Diligent.Core.Serialization;
using Diligent.Xml.Serialization;
using Xunit;

namespace Diligent.Scenes.Resource.Tests;

/// A source scene becoming the wire the player reads.
public class SceneTranscodeTests
{
    private static Core.IO.MemoryStream WriteTextScene(Scene scene)
    {
        XmlSerializer serializer = new XmlSerializer();
        SceneSerializer.SerializeScene(serializer, scene, ScenePrefabMode.Referenced, true,
            SceneStreamEncoding.Text);
        Assert.True(serializer.IsOk);

        Core.IO.MemoryStream stream = new Core.IO.MemoryStream();
        _ = stream.Write(Encoding.UTF8.GetBytes(serializer.GetOutput()));
        _ = stream.Seek(0, System.IO.SeekOrigin.Begin);
        return stream;
    }

    private static Scene ReadBinary(List<byte> bytes, out HealthManager manager,
        out WorldSystem? world, bool withWorld)
    {
        Core.IO.MemoryStream buffer = new Core.IO.MemoryStream();
        _ = buffer.Write(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(bytes));
        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);

        Scene loaded = new Scene();
        manager = loaded.AddSystem<HealthManager>();
        world = withWorld ? loaded.AddSystem<WorldSystem>() : null;
        BinarySerializer reader = new BinarySerializer(buffer, SerializeMode.Read);
        SceneSerializer.SerializeScene(reader, loaded, ScenePrefabMode.Referenced, true,
            SceneStreamEncoding.Binary);
        return loaded;
    }

    [Fact]
    public void ATextSourceTranscodesToBinaryWithoutLosingAnything()
    {
        using Scene source = new Scene();
        source.SetName("world");
        HealthManager manager = source.AddSystem<HealthManager>();
        WorldSystem world = source.AddSystem<WorldSystem>();
        world.Block.Gravity = -4.5f;
        EntityHandle player = source.CreateEntity("Player");
        source.SetParent(source.CreateEntity("Weapon"), player);
        manager.Add(player).Value = 12.0f;

        Core.IO.MemoryStream text = WriteTextScene(source);

        // Transcode through a scratch scene carrying the same systems.
        using Scene scratch = new Scene();
        _ = scratch.AddSystem<HealthManager>();
        _ = scratch.AddSystem<WorldSystem>();
        List<byte> binary = [];
        Assert.True(SceneTranscode.ToBinary(text, scratch, binary).IsOk);
        Assert.NotEmpty(binary);

        // And the binary reads back as the same world.
        using Scene loaded = ReadBinary(binary, out HealthManager loadedManager,
            out WorldSystem? loadedWorld, true);

        Assert.Equal("world", loaded.Name);
        Assert.True(loaded.FindEntityByPath("Player/Weapon").IsAssigned);
        Assert.Equal(12.0f, loadedManager.Get(loaded.FindEntityByName("Player")).Value);
        Assert.NotNull(loadedWorld);
        Assert.Equal(-4.5f, loadedWorld.Block.Gravity);
    }

    /// A stream that is ALREADY binary is copied through rather than round tripped:
    /// rewriting bytes that were fine could only lose something.
    [Fact]
    public void AnAlreadyBinaryStreamIsCopiedThrough()
    {
        using Scene source = new Scene();
        _ = source.AddSystem<HealthManager>();
        _ = source.CreateEntity("Solo");

        Core.IO.MemoryStream binary = new Core.IO.MemoryStream();
        BinarySerializer writer = new BinarySerializer(binary, SerializeMode.Write);
        SceneSerializer.SerializeScene(writer, source, ScenePrefabMode.Referenced, true,
            SceneStreamEncoding.Binary);
        _ = binary.Seek(0, System.IO.SeekOrigin.Begin);
        byte[] original = binary.Bytes.ToArray();

        using Scene scratch = new Scene();
        _ = scratch.AddSystem<HealthManager>();
        List<byte> output = [];
        Assert.True(SceneTranscode.ToBinary(binary, scratch, output).IsOk);

        Assert.Equal(original.Length, output.Count);
        Assert.Equal(0u, scratch.EntityCount);
        Assert.Equal(original, output);
    }

    /// A scratch scene MISSING a manager silently drops that component from a TEXT source.
    ///
    /// Not a defect to fix but a constraint to know: a record whose manager is absent is
    /// preserved in the encoding it was captured in, and turning captured markup into the
    /// binary wire means understanding it, which means having the manager. So the scratch
    /// scene has to come from the full composition, and this pins what happens when it does
    /// not, so nobody discovers it from a shipped build with missing components.
    [Fact]
    public void ATextSourceLosesComponentsTheScratchSceneCannotUnderstand()
    {
        using Scene source = new Scene();
        HealthManager manager = source.AddSystem<HealthManager>();
        manager.Add(source.CreateEntity("Player")).Value = 5.0f;

        Core.IO.MemoryStream text = WriteTextScene(source);

        // A scratch scene that knows nothing about Health.
        using Scene scratch = new Scene();
        List<byte> binary = [];
        Assert.True(SceneTranscode.ToBinary(text, scratch, binary).IsOk);
        Assert.Equal(1, scratch.UnresolvedComponents.Length);

        // ...but could not be re-encoded on the way out.
        using Scene loaded = ReadBinary(binary, out HealthManager loadedManager, out _, false);

        Assert.True(loaded.FindEntityByName("Player").IsAssigned, "the entity survived");
        Assert.Equal(0u, loadedManager.Count);
    }

    /// With the manager present, which is what the full composition gives, nothing is lost.
    [Fact]
    public void AScratchSceneFromTheFullCompositionLosesNothing()
    {
        using Scene source = new Scene();
        HealthManager manager = source.AddSystem<HealthManager>();
        manager.Add(source.CreateEntity("Player")).Value = 5.0f;

        Core.IO.MemoryStream text = WriteTextScene(source);

        using Scene scratch = new Scene();
        _ = scratch.AddSystem<HealthManager>();
        List<byte> binary = [];
        Assert.True(SceneTranscode.ToBinary(text, scratch, binary).IsOk);

        using Scene loaded = ReadBinary(binary, out HealthManager loadedManager, out _, false);

        Assert.Equal(1u, loadedManager.Count);
        Assert.Equal(5.0f, loadedManager.Get(loaded.FindEntityByName("Player")).Value);
    }

    /// A BINARY source is the other way round: an unknown component is a blob, so it
    /// survives a scratch scene that cannot read it.
    [Fact]
    public void ABinarySourcePreservesComponentsTheScratchSceneCannotUnderstand()
    {
        using Scene source = new Scene();
        HealthManager manager = source.AddSystem<HealthManager>();
        manager.Add(source.CreateEntity("Player")).Value = 5.0f;

        Core.IO.MemoryStream binarySource = new Core.IO.MemoryStream();
        BinarySerializer writer = new BinarySerializer(binarySource, SerializeMode.Write);
        SceneSerializer.SerializeScene(writer, source, ScenePrefabMode.Referenced, true,
            SceneStreamEncoding.Binary);
        _ = binarySource.Seek(0, System.IO.SeekOrigin.Begin);

        // Read it into a scratch scene with NO manager, then write it back out.
        using Scene scratch = new Scene();
        BinarySerializer reader = new BinarySerializer(binarySource, SerializeMode.Read);
        SceneSerializer.SerializeScene(reader, scratch, ScenePrefabMode.Referenced, true,
            SceneStreamEncoding.Binary);
        Assert.Equal(1, scratch.UnresolvedComponents.Length);

        Core.IO.MemoryStream rewritten = new Core.IO.MemoryStream();
        BinarySerializer rewriter = new BinarySerializer(rewritten, SerializeMode.Write);
        SceneSerializer.SerializeScene(rewriter, scratch, ScenePrefabMode.Referenced, true,
            SceneStreamEncoding.Binary);
        _ = rewritten.Seek(0, System.IO.SeekOrigin.Begin);

        using Scene loaded = new Scene();
        HealthManager loadedManager = loaded.AddSystem<HealthManager>();
        BinarySerializer finalReader = new BinarySerializer(rewritten, SerializeMode.Read);
        SceneSerializer.SerializeScene(finalReader, loaded, ScenePrefabMode.Referenced, true,
            SceneStreamEncoding.Binary);

        // A blob survives a build that cannot read it.
        Assert.Equal(1u, loadedManager.Count);
        Assert.Equal(5.0f, loadedManager.Get(loaded.FindEntityByName("Player")).Value);
    }
}
