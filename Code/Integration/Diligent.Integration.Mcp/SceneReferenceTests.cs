using System;
using System.Collections.Generic;
using Diligent.Behavior;
using Diligent.Behavior.Resource;
using Diligent.Core.Serialization;
using Diligent.Editor.Mcp;
using Diligent.Editor.Project;
using Diligent.Engine.Composition;
using Diligent.Json;
using Diligent.Mcp;
using Diligent.Pipeline.Core;
using Diligent.Pipeline.Importer;
using Diligent.Pipeline.Registration;
using Diligent.Scenes;
using Diligent.Scenes.Resource;
using Diligent.VFS;
using Diligent.Xml.Serialization;
using Xunit;
using static Diligent.Core.Hashing;
using static Diligent.Integration.Mcp.McpCalls;

namespace Diligent.Integration.Mcp;

/// The scene format reference: the generated schema's joins, the example's round trip through the
/// real reader, the determinism contract, and the live surface every host serves.
[System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
    Justification = "The tools read settings, options and scene components by reflection; a suite is never trimmed.")]
public class SceneReferenceTests
{
    [Fact]
    public void ThePhysicsSettingsBlockListsItsFieldsInWireOrderAndTheLookupFoldsCase()
    {
        SceneReference reference = Generate();
        JsonValue? physics = SceneReference.FindEntry(Schema(reference), "physics");
        Assert.NotNull(physics);
        Assert.Equal("physics", physics!.Get("system")!.AsString());
        Assert.True(physics.Get("dataVersions")!.Count >= 1);
        Assert.Equal("physics",
            physics.Get("dataVersions")!.At(0)!.Get("typeName")!.AsString());
        JsonValue fields = physics.Get("fields")!;
        Assert.Equal("gravity", fields.At(0)!.Get("key")!.AsString());
        JsonValue? groupNames = Field(fields, "groupNames");
        Assert.NotNull(groupNames);
        Assert.Equal("array", groupNames!.Get("kind")!.AsString());
        Assert.Equal(0, groupNames.Get("count")!.AsNumber());

        // NO ELEMENT TYPE, and the key is UNREFLECTED, where the Beef read both: the port's
        // group names are a read only property (`List<string> GroupNames { get; }`) rather than
        // a field, and the schema joins a key to a FIELD. The list is still described by what the
        // wire carries, which is what an agent writes against; naming its element type again
        // would mean the schema reading properties too.
        Assert.Null(groupNames.Get("elementType"));
        Assert.True(HasString(physics.Get("unreflected")!, "groupNames"));

        // The lookup folds case and also answers to the settings type's name.
        Assert.NotNull(SceneReference.FindEntry(Schema(reference), "PHYSICS"));
        Assert.NotNull(SceneReference.FindEntry(Schema(reference),
            physics.Get("type")!.Get("name")!.AsString()));
        Assert.Null(SceneReference.FindEntry(Schema(reference), "no-such-block"));

        // A key whose data does not live in a field of the component is listed: the spline's
        // points and closed flag are its curve's.
        JsonValue? spline = SceneReference.FindEntry(Schema(reference), "spline");
        Assert.True(HasString(spline!.Get("unreflected")!, "points"));
    }

    /// The join the schema makes, shared with the editor's pickers: a product's asset types, a
    /// cooked form's the assets that cook to it, an authored record's product that record, none
    /// for a type nothing makes.
    [Fact]
    public void SourceAssetTypesForJoinsAProductToWhatMakesIt()
    {
        PipelineRegistration.RegisterPipelineTypes();
        BuilderRegistry builders = new BuilderRegistry();
        PipelineRegistration.RegisterAllBuilders(builders, DataRoot.FindDataRoot());

        List<Type> assets = [];
        SceneReference.SourceAssetTypesFor(builders,
            typeof(Diligent.Engine.Render.EnvironmentProfile), assets);
        Assert.True((assets.Count == 1) && (assets[0].Name == "EnvironmentProfileAsset"));
        assets.Clear();
        SceneReference.SourceAssetTypesFor(builders,
            typeof(Diligent.Textures.Resource.Texture), assets);
        Assert.Equal(2, assets.Count);
        assets.Clear();

        // A cooked form itself (a collision shape's mesh) takes each asset that cooks to one, or
        // to one derived from it: a skinned mesh's source is a static mesh's.
        SceneReference.SourceAssetTypesFor(builders, typeof(Diligent.Geometry.StaticMeshSource),
            assets);
        Assert.Equal(2, assets.Count);
        Assert.True(HasName(assets, "StaticMeshAsset") && HasName(assets, "SkinnedMeshAsset"));
        assets.Clear();

        // A mesh slot (a MeshComponent's, a Ref<StaticMesh>) takes static and skinned meshes, as
        // its factory builds either; a skinned mesh's slot takes skinned meshes alone.
        SceneReference.SourceAssetTypesFor(builders, typeof(Diligent.Geometry.StaticMesh),
            assets);
        Assert.Equal(2, assets.Count);
        Assert.True(HasName(assets, "StaticMeshAsset") && HasName(assets, "SkinnedMeshAsset"));
        assets.Clear();
        SceneReference.SourceAssetTypesFor(builders, typeof(Diligent.Geometry.SkinnedMesh),
            assets);
        Assert.True((assets.Count == 1) && (assets[0].Name == "SkinnedMeshAsset"));
        assets.Clear();
        SceneReference.SourceAssetTypesFor(builders, typeof(string), assets);
        Assert.Empty(assets);

        // A product read from an authored record nothing cooks takes that record's assets: a
        // prefab reference picks prefab documents.
        SceneReference.SourceAssetTypesFor(builders, typeof(PrefabResource), assets);
        Assert.True((assets.Count == 1) && (assets[0] == typeof(PrefabDocument)));
        assets.Clear();

        // By the reference field's type: a Ref<T> as its T, a scene reference its scenes, which
        // nothing builds or loads; a type that is no reference takes nothing.
        SceneReference.AssetTypesForReference(builders,
            typeof(Diligent.Resource.Ref<PrefabResource>), assets);
        Assert.True((assets.Count == 1) && (assets[0] == typeof(PrefabDocument)));
        assets.Clear();
        SceneReference.AssetTypesForReference(builders, typeof(SceneRef), assets);
        Assert.True((assets.Count == 1) && (assets[0] == typeof(SceneDocument)));
        assets.Clear();
        SceneReference.AssetTypesForReference(builders, typeof(Guid), assets);
        Assert.Empty(assets);
    }

    /// Every enum field names its cases, a settings block's as well as a component's: an agent
    /// writes the number, and the names are how it knows which.
    [Fact]
    public void EveryEnumFieldNamesItsCases()
    {
        SceneReference reference = Generate();
        System.Text.StringBuilder empty = new System.Text.StringBuilder();
        foreach (string section in (string[])["components", "settings"])
        {
            JsonValue entries = Schema(reference).Get(section)!;
            for (int e = 0; e < entries.Count; e++)
            {
                JsonValue? fields = entries.At(e)!.Get("fields");
                for (int f = 0; (fields != null) && (f < fields.Count); f++)
                {
                    JsonValue? cases = fields.At(f)!.Get("enum");
                    if ((cases != null) && (cases.Count == 0))
                    {
                        _ = empty.Append($" {section}.{fields.At(f)!.Get("key")!.AsString()}");
                    }
                }
            }
        }

        Assert.True(empty.Length == 0, $"enum fields with no cases:{empty}");
    }

    [Fact]
    public void EntityRefsAreRefEntityAndEveryResourceRefJoinsToItsAssetType()
    {
        SceneReference reference = Generate();

        // mesh.mesh: Ref<StaticMesh>, the geometry module's description, StaticMeshSource, the
        // builder, its asset; and the skinned mesh's builder, whose source derives from it, a
        // second (the factory builds a skinned mesh from it).
        JsonValue? mesh = SceneReference.FindEntry(Schema(reference), "mesh");
        Assert.NotNull(mesh);
        JsonValue meshField = Field(mesh!.Get("fields")!, "mesh")!;
        Assert.Equal("guid", meshField.Get("kind")!.AsString());
        Assert.Equal("StaticMesh", meshField.Get("ref")!.Get("resource")!.AsString());
        Assert.Equal("StaticMeshAsset", meshField.Get("ref")!.Get("asset")!.AsString());
        JsonValue? meshAssets = meshField.Get("ref")!.Get("assets");
        Assert.NotNull(meshAssets);
        Assert.True(HasString(meshAssets!, "StaticMeshAsset")
            && HasString(meshAssets!, "SkinnedMeshAsset"));
        Assert.False(HasString(mesh.Get("unreflected")!, "mesh"));

        // postprocess.gradingLut: Ref<Texture>, whose factory reads a texture's record and a
        // render texture's, so both asset types are named; `asset` stays the first.
        JsonValue? post = SceneReference.FindEntry(Schema(reference), "postprocess");
        Assert.NotNull(post);
        JsonValue? textureRef = Field(post!.Get("fields")!, "gradingLut")!.Get("ref");
        Assert.NotNull(textureRef);
        Assert.Equal("TextureAsset", textureRef!.Get("asset")!.AsString());
        JsonValue? assets = textureRef.Get("assets");
        Assert.True((assets != null) && (assets!.Count == 2));
        Assert.True(HasString(assets!, "TextureAsset")
            && HasString(assets!, "RenderTextureAsset"));

        // The block's profile joins through the render profiles' module and builder.
        JsonValue? profileRef = Field(post.Get("fields")!, "profile")!.Get("ref");
        Assert.NotNull(profileRef);
        Assert.Equal("PostProcessProfile", profileRef!.Get("resource")!.AsString());
        Assert.Equal("PostProcessProfileAsset", profileRef.Get("asset")!.AsString());

        // A reference with one asset type names no list.
        Assert.Null(profileRef.Get("assets"));

        // Entity references are ref: entity: a single one a guid field, a list of them an array
        // annotated through its element type (the animation mesh targets).
        bool sawEntityRef = false;
        bool sawEntityRefList = false;
        JsonValue components = Schema(reference).Get("components")!;
        for (int c = 0; c < components.Count; c++)
        {
            JsonValue fields = components.At(c)!.Get("fields")!;
            for (int i = 0; i < fields.Count; i++)
            {
                JsonValue field = fields.At(i)!;
                JsonValue? joined = field.Get("ref");
                if ((joined != null) && (joined.AsString() == "entity"))
                {
                    string kind = field.Get("kind")!.AsString();
                    Assert.True((kind == "guid") || (kind == "array"));
                    sawEntityRef |= kind == "guid";
                    sawEntityRefList |= kind == "array";
                }

                // Every resource reference resolves: the composition describes a factory for each
                // runtime type a component references and a builder produces each cooked form, so
                // no host serves a resource name alone.
                if ((joined != null) && (joined.Get("resource") != null))
                {
                    Assert.True(joined.Get("asset") != null,
                        $"{field.Get("key")!.AsString()} names no asset");
                }
            }
        }

        Assert.True(sawEntityRef && sawEntityRefList);

        // Enum names ride along: the light's type field names its values; its range carries the
        // inspector's bounds; its colour is a math value, an object of r, g, b, a.
        JsonValue? light = SceneReference.FindEntry(Schema(reference), "light");
        Assert.True(Field(light!.Get("fields")!, "type")!.Get("enum")!.Count >= 2);
        Assert.Equal(500,
            Field(light.Get("fields")!, "range")!.Get("range")!.Get("max")!.AsNumber());
        Assert.Equal(0.1,
            Field(light.Get("fields")!, "intensity")!.Get("range")!.Get("step")!.AsNumber(), 6);
        Assert.Equal(4, Field(light.Get("fields")!, "color")!.Get("fields")!.Count);
        Assert.False(HasString(light.Get("unreflected")!, "r"));
    }

    /// THE BEHAVIOURS' OVERRIDES where the Beef's were a script's: the section is the same one
    /// (`scriptOverrides` on the wire), fed by `BehaviorPropertyOverride` and the behaviour value
    /// kinds, since a behaviour is what carries authored properties here.
    [Fact]
    public void TheOverrideSectionsWorkedHashIsTheRealOneAndEveryKindNamesItsPayloadKey()
    {
        SceneReference reference = Generate();
        JsonValue overrides = Schema(reference).Get("scriptOverrides")!;
        JsonValue example = overrides.Get("hash")!.Get("example")!;
        string name = example.Get("name")!.AsString();
        Assert.NotEqual(string.Empty, name);
        Assert.Equal(BehaviorPropertyNames.HashOf(name).ToString(
            System.Globalization.CultureInfo.InvariantCulture),
            example.Get("nameHash")!.AsString());

        JsonValue kinds = overrides.Get("kinds")!;
        Assert.Equal(Enum.GetValues<BehaviorValueKind>().Length, kinds.Count);
        Assert.Equal("float", PayloadKey(kinds, "Float"));
        Assert.Equal("bool", PayloadKey(kinds, "Bool"));
        Assert.Equal("int", PayloadKey(kinds, "Int"));
        Assert.Equal("text", PayloadKey(kinds, "Text"));
        Assert.Equal("vector", PayloadKey(kinds, "Float3"));
        Assert.Equal("vector", PayloadKey(kinds, "Float4"));
        Assert.Equal("entity", PayloadKey(kinds, "Entity"));
        Assert.Equal("asset", PayloadKey(kinds, "Asset"));

        // A value that is only a name carries no payload at all.
        Assert.Equal(string.Empty, PayloadKey(kinds, "None"));

        // The record framing as the wire has it: the hash, then the value's tag inline, then the
        // payload key the tag selects.
        JsonValue record = overrides.Get("record")!;
        Assert.Equal(2, record.Count);
        Assert.True((record.At(0)!.Get("key")!.AsString() == "nameHash")
            && (record.At(0)!.Get("kind")!.AsString() == "u64"));
        Assert.True((record.At(1)!.Get("key")!.AsString() == "kind")
            && (record.At(1)!.Get("kind")!.AsString() == "u8"));

        // The example's behaviour carries one override per kind, hashed from "<Kind>Value".
        Assert.Contains(BehaviorPropertyNames.HashOf("FloatValue").ToString(
            System.Globalization.CultureInfo.InvariantCulture), reference.ExampleXml);
    }

    /// The type id text names the constants the type id function uses: an empty name hashes to
    /// the basis, and one byte is one xor and one multiply by the prime.
    [Fact]
    public void TheTypeIdTextNamesTheHashTheTypeIdsUse()
    {
        SceneReference reference = Generate();
        string text = Schema(reference).Get("format")!.Get("typeIds")!.AsString();
        Assert.Equal(FnvOffsetBasis, TypeId.Of(string.Empty));
        ulong oneByte = FnvOffsetBasis;
        oneByte ^= (byte)'a';
        oneByte *= FnvPrime;
        Assert.Equal(oneByte, TypeId.Of("a"));
        Assert.Contains($"offset basis {FnvOffsetBasis}, prime {FnvPrime}", text);
    }

    [Fact]
    public void TheExampleLoadsThroughTheRealReaderAndSceneValidateFindsItValid()
    {
        // Physics enabled for the whole check: the example names its block.
        Type? contributed = ContributePhysics();
        try
        {
            SceneReference reference = Generate();
            Assert.NotEqual(string.Empty, reference.ExampleXml);

            // Through the real reader into the full composition, every record routed to a manager.
            Diligent.Core.IO.MemoryStream stream = new Diligent.Core.IO.MemoryStream();
            _ = stream.Write(System.Text.Encoding.UTF8.GetBytes(reference.ExampleXml));
            _ = stream.Seek(0, System.IO.SeekOrigin.Begin);
            using Scene loaded = new Scene("loaded");
            EngineSceneComposition.AddAllSceneManagers(loaded);
            SceneStreamReader reader = new SceneStreamReader();
            Assert.True(reader.Open(stream).TryGetValue(out Serializer? ar));
            SceneSerializer.SerializeScene(ar!, loaded, ScenePrefabMode.Referenced, true,
                reader.Encoding);
            Assert.True(ar!.IsOk);
            Assert.True(loaded.UnresolvedComponents.IsEmpty);

            // Root, Child, and one entity per serializable manager (the schema's components list).
            JsonValue components = Schema(reference).Get("components")!;
            Assert.Equal((uint)(2 + components.Count), loaded.EntityCount);
            for (int i = 0; i < components.Count; i++)
            {
                Assert.Null(components.At(i)!.Get("recorded"));
            }

            // Through the tool an agent loops on.
            McpServer server = new McpServer();
            ProjectSession session = new ProjectSession();
            SceneTools.Register(server, session,
                new BehaviorClassCatalog(new BehaviorRegistry()));
            JsonValue report = CallOk(server, "scene_validate",
                With(Obj(), "xml", reference.ExampleXml));
            Assert.True(report.Get("valid")!.AsBool());

            // The example's behaviour names a sample class no game declares: with no game code
            // here, the one warning says the classes went unchecked.
            JsonValue warnings = report.Get("warnings")!;
            Assert.Equal(1, warnings.Count);
            Assert.Contains("not checked", warnings.At(0)!.AsString(), StringComparison.Ordinal);
            Assert.Equal((int)loaded.EntityCount, report.Get("entityCount")!.AsInt());
        }
        finally
        {
            Withdraw(contributed);
        }
    }

    [Fact]
    public void TwoGenerationsAreByteIdenticalAndTheFormatNamesTheStream()
    {
        SceneReference first = Generate();
        SceneReference second = Generate();
        Assert.Equal(first.ExampleXml, second.ExampleXml);
        Assert.Equal(first.SchemaJson, second.SchemaJson);
        Assert.NotEqual(string.Empty, first.SchemaJson);

        // The format section names the stream as the writer lays it out.
        JsonValue format = Schema(first).Get("format")!;
        Assert.Equal(3, format.Get("version")!.AsNumber());
        JsonValue sections = format.Get("sections")!;
        Assert.True(sections.Count >= 6);
        Assert.Equal("magic", sections.At(0)!.Get("key")!.AsString());
        Assert.Equal("version", sections.At(1)!.Get("key")!.AsString());
        Assert.Equal("entities", sections.At(3)!.Get("key")!.AsString());
        Assert.Equal("components", sections.At(4)!.Get("key")!.AsString());
        Assert.Equal("systemSettings", sections.At(5)!.Get("key")!.AsString());
    }

    [Fact]
    public void EngineToolsServesBothGeneratedResourcesAndComponentSchema()
    {
        PipelineRegistration.RegisterPipelineTypes();
        BuilderRegistry builders = new BuilderRegistry();
        PipelineRegistration.RegisterAllBuilders(builders, DataRoot.FindDataRoot());
        ImporterRegistry importers = new ImporterRegistry();
        EditorLogBuffer logBuffer = new EditorLogBuffer();

        // The stdio host's shape: no project open.
        ProjectSession session = new ProjectSession();
        McpServer server = new McpServer();
        InlineProjectOperations operations = new InlineProjectOperations(session, builders,
            string.Empty);
        EngineTools.Register(server, session, builders, importers, new AssetCreatorRegistry(),
            logBuffer, new EngineToolPaths(), operations);

        JsonValue listed = Ask(server, """{"jsonrpc":"2.0","id":1,"method":"resources/list"}""");
        JsonValue resources = listed.Get("result")!.Get("resources")!;
        Assert.Equal("application/xml",
            Named(resources, "uri", SceneReference.ExampleUri)!.Get("mimeType")!.AsString());
        Assert.Equal("application/json",
            Named(resources, "uri", SceneReference.SchemaUri)!.Get("mimeType")!.AsString());

        // The served bytes are the generator's for this composition: deterministic, so a fresh
        // generation over the same registrations reproduces them.
        SceneReference expected = SceneReference.Generate(builders);
        Assert.Equal(expected.ExampleXml, Read(server, SceneReference.ExampleUri));
        string served = Read(server, SceneReference.SchemaUri);
        Assert.Equal(expected.SchemaJson, served);

        // And that host resolves asset types like any other: the join reads the composition.
        JsonValue parsed = JsonValue.Parse(served);
        Assert.Equal("StaticMeshAsset",
            Field(SceneReference.FindEntry(parsed, "mesh")!.Get("fields")!, "mesh")!.Get("ref")!
                .Get("asset")!.AsString());

        // component_schema("light") is the light's entry; an unknown name errs and lists what
        // exists.
        JsonValue light = CallOk(server, "component_schema", With(Obj(), "type", "light"));
        Assert.Equal("light", light.Get("wireName")!.AsString());
        Assert.Equal("LightComponent", light.Get("type")!.Get("name")!.AsString());
        Assert.True(light.Get("fields")!.Count > 0);
        Assert.Contains("light",
            CallErr(server, "component_schema", With(Obj(), "type", "no_such_component")));
    }

    /// The reference describes what is registered when it is read: a component contributed after
    /// the tools are registered (a plugin loading) is in component_schema and the schema, and
    /// gone again once its contribution is removed (the module unloading).
    [Fact]
    public void AComponentContributedAfterTheToolsIsServedAndLeavesWithItsContribution()
    {
        PipelineRegistration.RegisterPipelineTypes();
        BuilderRegistry builders = new BuilderRegistry();
        PipelineRegistration.RegisterAllBuilders(builders, DataRoot.FindDataRoot());
        ImporterRegistry importers = new ImporterRegistry();
        EditorLogBuffer logBuffer = new EditorLogBuffer();
        ProjectSession session = new ProjectSession();
        McpServer server = new McpServer();
        InlineProjectOperations operations = new InlineProjectOperations(session, builders,
            string.Empty);
        EngineTools.Register(server, session, builders, importers, new AssetCreatorRegistry(),
            logBuffer, new EngineToolPaths(), operations);

        SceneModuleContributions contributions = SceneModuleContributions.Global;
        Type probeType = typeof(ProbeManager);

        // The list is process wide: start without it.
        contributions.Remove(probeType);
        try
        {
            _ = CallErr(server, "component_schema", With(Obj(), "type", "test.Probe"));

            contributions.Add(new SceneModuleContribution
            {
                Id = "test.probe",
                Install = InstallProbe,
                SystemType = probeType,
            });

            JsonValue entry = CallOk(server, "component_schema",
                With(Obj(), "type", "test.Probe"));
            Assert.Equal("test.Probe", entry.Get("wireName")!.AsString());
            Assert.True(Field(entry.Get("fields")!, "rate") != null, "its fields recorded");
            Assert.Contains("test.Probe", Read(server, SceneReference.SchemaUri));
        }
        finally
        {
            contributions.Remove(probeType);
        }

        _ = CallErr(server, "component_schema", With(Obj(), "type", "test.Probe"));
    }

    /// The documented prefab instance record is the serializer's: a scene holding one instance
    /// writes exactly the documented keys, in the documented order, and the format section lists
    /// them.
    [Fact]
    public void ThePrefabInstanceRecordIsTheKeysTheSerializerWrites()
    {
        using Scene scene = new Scene("probe");

        // Parked: re-emitted verbatim on save.
        scene.AddPendingPrefabInstance(new PendingPrefabInstance
        {
            PrefabId = Guid.NewGuid(),
        });

        XmlSerializer xml = new XmlSerializer();
        SceneSerializer.SerializeScene(xml, scene, ScenePrefabMode.Referenced, true,
            SceneStreamEncoding.Text);
        Assert.True(xml.IsOk);
        string text = xml.GetOutput();

        // The record's own keys: the lines two tabs inside prefabInstances.
        int start = text.IndexOf("name=\"prefabInstances\"", StringComparison.Ordinal);
        Assert.True(start >= 0);
        List<string> keys = [];
        foreach (string raw in text[start..].Split('\n'))
        {
            string line = raw;
            if (line.StartsWith("\t</array>", StringComparison.Ordinal))
            {
                break;
            }

            if (!line.StartsWith("\t\t<", StringComparison.Ordinal)
                || line.StartsWith("\t\t\t", StringComparison.Ordinal)
                || line.StartsWith("\t\t</", StringComparison.Ordinal))
            {
                continue;
            }

            int at = line.IndexOf("name=\"", StringComparison.Ordinal);
            if (at < 0)
            {
                continue;
            }

            string rest = line[(at + 6)..];
            keys.Add(rest[..rest.IndexOf('"')]);
        }

        Assert.Equal(SceneReference.PrefabInstanceKeys.Length, keys.Count);
        for (int i = 0; i < keys.Count; i++)
        {
            Assert.Equal(SceneReference.PrefabInstanceKeys[i], keys[i]);
        }

        SceneReference reference = Generate();
        JsonValue schema = JsonValue.Parse(reference.SchemaJson);
        JsonValue fields = schema.Get("format")!.Get("prefabInstanceRecord")!.Get("fields")!;
        Assert.Equal(SceneReference.PrefabInstanceKeys.Length, fields.Count);
        for (int i = 0; i < fields.Count; i++)
        {
            Assert.Equal(SceneReference.PrefabInstanceKeys[i],
                fields.At(i)!.Get("key")!.AsString());
        }
    }

    private static void InstallProbe(Scene scene) => _ = scene.AddSystem<ProbeManager>();

    private static void InstallPhysicsScene(Scene scene) =>
        _ = scene.AddSystem<Diligent.Engine.Physics.PhysicsSceneSystem>();

    /// The physics block is the physics plugin's: its scene system arrives as the plugin's load
    /// contributes it. The contribution's system type, for its removal; null when it was there.
    private static Type? ContributePhysics()
    {
        Type type = typeof(Diligent.Engine.Physics.PhysicsSceneSystem);
        if (SceneModuleContributions.Global.Contains(type))
        {
            return null;
        }

        SceneModuleContributions.Global.Add(new SceneModuleContribution
        {
            Id = "physics.scene",
            Install = InstallPhysicsScene,
            SystemType = type,
        });
        return type;
    }

    private static void Withdraw(Type? contributed) =>
        SceneModuleContributions.Global.Remove(contributed);

    /// The builders (cooked form to asset type); the factory descriptions come from the engine
    /// composition, so nothing else is composed here.
    private static SceneReference Generate()
    {
        Type? contributed = ContributePhysics();
        try
        {
            PipelineRegistration.RegisterPipelineTypes();
            BuilderRegistry builders = new BuilderRegistry();
            PipelineRegistration.RegisterAllBuilders(builders, DataRoot.FindDataRoot());
            return SceneReference.Generate(builders);
        }
        finally
        {
            Withdraw(contributed);
        }
    }

    private static JsonValue? Field(JsonValue fields, string key) => Named(fields, "key", key);

    /// The generated schema, which a generation always has.
    private static JsonValue Schema(SceneReference reference)
    {
        Assert.NotNull(reference.Schema);
        return reference.Schema!;
    }

    private static bool HasName(List<Type> types, string name)
    {
        foreach (Type type in types)
        {
            if (type.Name == name)
            {
                return true;
            }
        }

        return false;
    }

    private static string PayloadKey(JsonValue kinds, string kindName)
    {
        JsonValue? kind = Named(kinds, "name", kindName);
        if ((kind == null) || (kind.Get("payload")!.Count == 0))
        {
            return string.Empty;
        }

        return kind.Get("payload")!.At(0)!.Get("key")!.AsString();
    }

    private static string Read(McpServer server, string uri)
    {
        JsonValue reply = Ask(server,
            $"{{\"jsonrpc\":\"2.0\",\"id\":7,\"method\":\"resources/read\",\"params\":{{\"uri\":\"{uri}\"}}}}");
        return reply.Get("result")!.Get("contents")!.At(0)!.Get("text")!.AsString();
    }
}

/// A component a plugin would contribute at run time.
[SerializableComponent("test.Probe")]
public partial struct ProbeComponent : ISerializable
{
    public float Rate = 2.0f;

    public ProbeComponent()
    {
    }

    public void Serialize(ISerializer ar) => Serializing.SerializeValue(ar, "rate", ref Rate);
}

public sealed class ProbeManager : SerializableComponentManager<ProbeComponent>
{
}
