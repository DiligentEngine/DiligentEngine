using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using Diligent.Core;
using Diligent.Core.Serialization;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using Path = Diligent.Core.IO.Path;

namespace Diligent.Runtime.Tests;

/// The plugin manifest: its reader and writer, a manifest written by hand in the documented
/// shape, a package's Plugin.xml loaded from its folder, and the checks a host refuses a plugin
/// by.
[Collection("Runtime")]
public class PluginManifestTests
{
    /// The shape a plugin author writes by hand (and a part carries): the version envelope, then
    /// the fields, each record an object, an empty list a bare array.
    ///
    /// The envelope's type id is the hash of the type's QUALIFIED NAME, so it is interpolated
    /// rather than written as a literal: the Beef's manifests carry the hash of
    /// `Sedulous.Runtime.PluginManifest`, and this type is `Diligent.Runtime.PluginManifest`.
    /// TheEnvelopeIdIsTheHashOfTheTypesName pins where the number comes from, and
    /// AManifestTheBeefEngineWroteIsRefused pins that the old one does not read, which is what
    /// the port's clean break means.
    private static string HandWritten => $$"""
        <root>
        	<array name="dataVersions" count="1">
        		<u64 name="type">{{PluginManifest.StableTypeId}}</u64>
        		<u32 name="version">1</u32>
        	</array>
        	<object>
        		<string name="id">probe</string>
        		<string name="name">Probe</string>
        		<string name="version">0.2.0</string>
        		<string name="engineVersion">0.1</string>
        		<array name="dependsOn" count="1">
        			<object>
        				<string name="id">probe_base</string>
        				<string name="version">0.1</string>
        			</object>
        		</array>
        		<array name="provides" count="0"/>
        		<array name="parts" count="2">
        			<object>
        				<string name="kind">Engine</string>
        			</object>
        			<object>
        				<string name="kind">Editor</string>
        			</object>
        		</array>
        		<array name="platforms" count="1">
        			<object>
        				<string name="platform">Linux64</string>
        				<array name="deploy" count="0"/>
        			</object>
        		</array>
        	</object>
        </root>
        """;

    [Fact]
    public void WrittenAndReadBackEveryFieldSurvives()
    {
        PluginManifest written = new PluginManifest();
        Everything(written);

        Result<string> xml = written.Write();
        Assert.True(xml.IsOk);

        PluginManifest read = new PluginManifest();
        Assert.True(PluginManifest.Read(xml.Value, read).IsOk, xml.Value);

        Assert.Equal("everything", read.Id);
        Assert.Equal("Every Part", read.Name);
        Assert.Equal("1.2.3", read.Version);
        Assert.Equal("0.1", read.EngineVersion);
        Assert.Equal(3, read.DependsOn.Count);
        Assert.Equal("other_thing", read.DependsOn[1].Id);
        Assert.Equal("2.0.1", read.DependsOn[1].Version);
        Assert.False(read.DependsOn[1].IsSlot);
        Assert.True(read.DependsOn[2].IsSlot);
        Assert.Equal("physics.backend", read.DependsOn[2].Slot);
        Assert.Empty(read.DependsOn[2].Id);
        Assert.Single(read.Provides);
        Assert.Equal("online.backend", read.Provides[0]);

        for (int i = 0; i < PluginPartKinds.Count; i++)
        {
            Assert.True(read.HasPart((PluginPartKind)i));
        }

        Assert.NotNull(read.FindPlatform("Linux64"));
        Assert.Single(read.FindPlatform("Linux64")!.Deploy);
        Assert.Equal("ThirdParty/linux64/libthing.so", read.FindPlatform("Linux64")!.Deploy[0]);
        Assert.NotNull(read.FindPlatform("Web"));
        Assert.Empty(read.FindPlatform("Web")!.Deploy);
        Assert.Null(read.FindPlatform("Win64")); // not listed: unsupported
    }

    [Fact]
    public void AManifestWrittenByHandInTheDocumentedShapeReads()
    {
        PluginManifest read = new PluginManifest();
        Assert.True(PluginManifest.Read(HandWritten, read).IsOk);

        Assert.Equal("probe", read.Id);
        Assert.Equal("0.2.0", read.Version);
        Assert.Single(read.DependsOn);
        Assert.Equal("probe_base", read.DependsOn[0].Id);
        Assert.False(read.DependsOn[0].IsSlot,
            "a version 1 manifest, from before slots, names ids");
        Assert.Empty(read.Provides);
        Assert.True(read.HasPart(PluginPartKind.Engine));
        Assert.True(read.HasPart(PluginPartKind.Editor));
        Assert.False(read.HasPart(PluginPartKind.Pipeline));
        Assert.NotNull(read.FindPlatform("Linux64"));
        Assert.True(read.Check("0.1.0", new StringBuilder()));

        // What the writer writes for it reads back the same: one shape, by hand or by code.
        PluginManifest again = new PluginManifest();
        Assert.True(PluginManifest.Read(read.Write().Value, again).IsOk);
        Assert.Equal("probe", again.Id);
        Assert.Single(again.DependsOn);
        Assert.Equal(2, again.Parts.Count);
    }

    /// The envelope's type id is the hash of the type's qualified name and nothing else, which is
    /// why a payload written under another name needs a rename registered rather than an edit.
    [Fact]
    public void TheEnvelopeIdIsTheHashOfTheTypesName()
    {
        Assert.Equal(PluginManifest.StableTypeId, TypeId.Of("Diligent.Runtime.PluginManifest"));
        Assert.NotEqual(PluginManifest.StableTypeId,
            TypeId.Of("Sedulous.Runtime.PluginManifest"));
    }

    /// A manifest the Beef engine wrote carries the hash of `Sedulous.Runtime.PluginManifest`,
    /// so this build REFUSES it rather than guessing at its layout. The engine's own packages'
    /// files are re-stamped as each plugin's rows land (the case below); what this covers is a
    /// file from outside the tree, a plugin a game shipped against the Beef engine.
    ///
    /// That is the port's decision, not an oversight: a clean break, with the content re-cooked
    /// once the pipeline is ported, over carrying a rename table for every type that moved. Core
    /// has the other mechanism (SerializableRenames) should that ever be wanted; nothing here
    /// registers one.
    [Fact]
    public void AManifestTheBeefEngineWroteIsRefused()
    {
        string beefWritten = BeefWritten(HandWritten);

        PluginManifest refused = new PluginManifest();
        Assert.True(PluginManifest.Read(beefWritten, refused).IsError);

        // And the current one reads, so the refusal is about the stored name and nothing else.
        PluginManifest read = new PluginManifest();
        Assert.True(PluginManifest.Read(HandWritten, read).IsOk);
        Assert.Equal("probe", read.Id);
    }

    /// The engine's own packages' Plugin.xml files are RE-STAMPED with this build's envelope id
    /// as each plugin's rows land, so they read as they stand. A file still carrying the Beef's
    /// id is refused, and a host then answers Internal before any part of that plugin runs, which
    /// is what this guards: IMGUI'S WAS MISSED and the navigation rows found it, so Imgui's is the
    /// one embedded here.
    ///
    /// Beef read the file at COMPILE time (`Compiler.ReadText`), so a missing or moved file was a
    /// build error. The csproj embeds it as a resource, which fails the build the same way.
    [Fact]
    public void TheEnginesPackagesManifestsReadAsTheyStand()
    {
        string onDisk = EmbeddedManifest("Imgui");

        // The Beef's envelope id is gone from the file, which is what makes it readable.
        Assert.DoesNotContain(
            TypeId.Of("Sedulous.Runtime.PluginManifest").ToString(CultureInfo.InvariantCulture),
            onDisk, StringComparison.Ordinal);

        PluginManifest imgui = new PluginManifest();
        Assert.True(PluginManifest.Read(onDisk, imgui).IsOk);
        Assert.Equal("imgui", imgui.Id);
        Assert.True(imgui.HasPart(PluginPartKind.Engine));
        Assert.NotNull(imgui.FindPlatform("Linux64"));
        Assert.NotNull(imgui.FindPlatform("Win64"));
        Assert.NotNull(imgui.FindPlatform("Web"));

        StringBuilder whyNot = new StringBuilder();
        Assert.True(imgui.Check($"{imgui.EngineVersion}.0", whyNot), whyNot.ToString());
    }

    [Fact]
    public void APackagesManifestIsLoadedFromItsFolderNotFoundWithoutOne()
    {
        const string Dir = "scratch_plugin_manifest";
        _ = RemoveDirectoryRecursive(Dir);
        Assert.True(CreateDirectory(Dir));

        try
        {
            PluginManifest manifest = new PluginManifest();
            Everything(manifest);
            Assert.True(WriteFile(Path.Join(Dir, PluginManifest.FileName),
                Encoding.UTF8.GetBytes(manifest.Write().Value)).IsOk);

            PluginManifest loaded = new PluginManifest();
            Assert.True(PluginManifest.Load(Dir, loaded).IsOk);
            Assert.Equal("everything", loaded.Id);

            PluginManifest none = new PluginManifest();
            Assert.Equal(ErrorCode.NotFound,
                PluginManifest.Load("scratch_plugin_manifest_none", none).Error);
        }
        finally
        {
            _ = RemoveDirectoryRecursive(Dir);
        }
    }

    [Fact]
    public void VersionsAreMajorMinorOrMajorMinorPatch()
    {
        Result<PluginVersion> two = PluginVersion.Parse("0.1");
        Assert.True(two.IsOk);
        Assert.Equal(new PluginVersion(0, 1, 0), two.Value);

        Result<PluginVersion> three = PluginVersion.Parse("12.30.4");
        Assert.True(three.IsOk);
        Assert.Equal(new PluginVersion(12, 30, 4), three.Value);

        Assert.True(PluginVersion.Parse("4294967295.0").IsOk);

        string[] bad =
            ["", "1", "1.", ".1", "1..2", "1.2.3.4", "1.2-dev", "-1.2", "4294967296.0"];
        foreach (string text in bad)
        {
            Assert.True(PluginVersion.Parse(text).IsError, text);
        }
    }

    [Fact]
    public void TheEngineSatisfiesAPluginOfItsMajorAtOrBelowItsVersionBeforeOneOfItsMinor()
    {
        Assert.True(PluginVersion.EngineSatisfies(new PluginVersion(0, 1, 0),
            new PluginVersion(0, 1, 0)));
        Assert.True(PluginVersion.EngineSatisfies(new PluginVersion(0, 1, 4),
            new PluginVersion(0, 1, 2)));
        Assert.False(PluginVersion.EngineSatisfies(new PluginVersion(0, 1, 1),
            new PluginVersion(0, 1, 2)));

        // A 0.x minor may break plugins.
        Assert.False(PluginVersion.EngineSatisfies(new PluginVersion(0, 2, 0),
            new PluginVersion(0, 1, 0)));
        Assert.False(PluginVersion.EngineSatisfies(new PluginVersion(0, 1, 0),
            new PluginVersion(0, 2, 0)));

        // After 1.0 a newer minor keeps them.
        Assert.True(PluginVersion.EngineSatisfies(new PluginVersion(1, 3, 0),
            new PluginVersion(1, 2, 9)));
        Assert.False(PluginVersion.EngineSatisfies(new PluginVersion(1, 2, 0),
            new PluginVersion(1, 3, 0)));
        Assert.False(PluginVersion.EngineSatisfies(new PluginVersion(2, 0, 0),
            new PluginVersion(1, 0, 0)));
    }

    [Fact]
    public void IdsAreLowerCaseIdentifiers()
    {
        Assert.True(PluginManifest.IsValidId("steam"));
        Assert.True(PluginManifest.IsValidId("online_local2"));

        string[] bad = ["", "Steam", "2steam", "_steam", "steam-api", "steam.api"];
        foreach (string id in bad)
        {
            Assert.False(PluginManifest.IsValidId(id), id);
        }
    }

    /// The part kinds a manifest may name: each spelled exactly, and a number is not one.
    [Fact]
    public void PartKindsAreParsedExactly()
    {
        Assert.Equal(PluginPartKind.Engine, PluginPartKinds.Parse("Engine").Value);
        Assert.Equal(PluginPartKind.Editor, PluginPartKinds.Parse("Editor").Value);
        Assert.True(PluginPartKinds.Parse("engine").IsError); // case sensitive
        Assert.True(PluginPartKinds.Parse("Runtime").IsError);
        Assert.True(PluginPartKinds.Parse("0").IsError); // not a number
        Assert.True(PluginPartKinds.Parse("").IsError);
    }

    [Fact]
    public void AValidManifestPassesAndEachBrokenFieldIsRefusedWithItsReason()
    {
        {
            PluginManifest valid = new PluginManifest();
            Valid(valid);
            StringBuilder whyNot = new StringBuilder();
            Assert.True(valid.Check("0.1.0", whyNot));
            Assert.Equal(0, whyNot.Length);
        }

        {
            PluginManifest manifest = new PluginManifest();
            Valid(manifest);
            manifest.Id = "Steam API";
            Assert.True(Refuses(manifest, "0.1.0", "Steam API"));
        }

        {
            PluginManifest manifest = new PluginManifest();
            Valid(manifest);
            manifest.Parts.Add(Part("Runtime"));
            Assert.True(Refuses(manifest, "0.1.0", "unknown part kind 'Runtime'"));
        }

        {
            PluginManifest manifest = new PluginManifest();
            Valid(manifest);
            manifest.Parts.Add(Part("Engine"));
            Assert.True(Refuses(manifest, "0.1.0", "listed twice"));
        }

        {
            PluginManifest manifest = new PluginManifest();
            Valid(manifest);
            manifest.EngineVersion = "0.2";
            Assert.True(Refuses(manifest, "0.1.0", "needs engine 0.2"));
            Assert.True(Refuses(manifest, "0.1.0", "this engine is 0.1.0"));
        }

        {
            PluginManifest version = new PluginManifest();
            Valid(version);
            version.Version = "one";
            Assert.True(Refuses(version, "0.1.0", "version 'one'"));

            PluginManifest engine = new PluginManifest();
            Valid(engine);
            engine.EngineVersion = "latest";
            Assert.True(Refuses(engine, "0.1.0", "engineVersion 'latest'"));
        }

        {
            PluginManifest itself = new PluginManifest();
            Valid(itself);
            itself.DependsOn.Add(Dependency("steam", "0.1"));
            Assert.True(Refuses(itself, "0.1.0", "dependency 'steam'"));

            PluginManifest badId = new PluginManifest();
            Valid(badId);
            badId.DependsOn.Add(Dependency("On Line", "0.1"));
            Assert.True(Refuses(badId, "0.1.0", "dependency 'On Line'"));

            PluginManifest badVersion = new PluginManifest();
            Valid(badVersion);
            badVersion.DependsOn.Add(Dependency("online", "soon"));
            Assert.True(Refuses(badVersion, "0.1.0", "version 'soon'"));
        }

        {
            // A slot dependency is a slot's name alone, and not one the plugin provides.
            PluginManifest slot = new PluginManifest();
            Valid(slot);
            slot.DependsOn.Add(SlotDependency("physics.backend"));
            Assert.True(slot.Check("0.1.0", new StringBuilder()));

            PluginManifest both = new PluginManifest();
            Valid(both);
            both.DependsOn.Add(SlotDependency("physics.backend"));
            both.DependsOn[0].Id = "physics_jolt";
            Assert.True(Refuses(both, "0.1.0", "also names a plugin or a version"));

            PluginManifest versioned = new PluginManifest();
            Valid(versioned);
            versioned.DependsOn.Add(SlotDependency("physics.backend"));
            versioned.DependsOn[0].Version = "0.1";
            Assert.True(Refuses(versioned, "0.1.0", "also names a plugin or a version"));

            string[] badNames =
            [
                "Physics.Backend", "physics.", ".backend", "physics..backend", "physics backend",
            ];
            foreach (string name in badNames)
            {
                PluginManifest bad = new PluginManifest();
                Valid(bad);
                bad.DependsOn.Add(SlotDependency(name));
                Assert.True(Refuses(bad, "0.1.0", "is not dot-separated lower case names"), name);
            }

            Assert.True(PluginManifest.IsValidSlotName("online.backend"));
            Assert.True(PluginManifest.IsValidSlotName("physics"));

            PluginManifest own = new PluginManifest();
            Valid(own);
            own.Provides.Add("physics.backend");
            own.DependsOn.Add(SlotDependency("physics.backend"));
            Assert.True(Refuses(own, "0.1.0", "which it provides itself"));
        }
    }

    /// A manifest of every field, built in code.
    private static void Everything(PluginManifest manifest)
    {
        manifest.Id = "everything";
        manifest.Name = "Every Part";
        manifest.Version = "1.2.3";
        manifest.EngineVersion = "0.1";
        manifest.DependsOn.Add(Dependency("online", "0.1"));
        manifest.DependsOn.Add(Dependency("other_thing", "2.0.1"));
        manifest.DependsOn.Add(SlotDependency("physics.backend"));
        manifest.Provides.Add("online.backend");

        for (int i = 0; i < PluginPartKinds.Count; i++)
        {
            manifest.Parts.Add(Part(((PluginPartKind)i).ToString()));
        }

        PluginPlatform desktop = new PluginPlatform { Platform = "Linux64" };
        desktop.Deploy.Add("ThirdParty/linux64/libthing.so");
        manifest.Platforms.Add(desktop);

        manifest.Platforms.Add(new PluginPlatform { Platform = "Web" });
    }

    /// One that passes every check, for the refusal cases to break one field of.
    private static void Valid(PluginManifest manifest)
    {
        manifest.Id = "steam";
        manifest.Name = "Steam";
        manifest.Version = "0.1.0";
        manifest.EngineVersion = "0.1";
        manifest.Parts.Add(Part("Engine"));
    }

    private static PluginDependency Dependency(string id, string version) =>
        new PluginDependency { Id = id, Version = version };

    private static PluginDependency SlotDependency(string slot) =>
        new PluginDependency { Slot = slot };

    private static PluginManifestPart Part(string kind) =>
        new PluginManifestPart { Kind = kind };

    private static bool Refuses(PluginManifest manifest, string engineVersion, string expected)
    {
        StringBuilder whyNot = new StringBuilder();
        return !manifest.Check(engineVersion, whyNot)
            && whyNot.ToString().Contains(expected, StringComparison.Ordinal);
    }

    /// The same payload as the Beef engine wrote it: the envelope under the former type name.
    private static string BeefWritten(string current) => current.Replace(
        PluginManifest.StableTypeId.ToString(CultureInfo.InvariantCulture),
        TypeId.Of("Sedulous.Runtime.PluginManifest").ToString(CultureInfo.InvariantCulture),
        StringComparison.Ordinal);

    /// An engine package's Plugin.xml, embedded by the csproj.
    private static string EmbeddedManifest(string package)
    {
        string name = $"Diligent.Runtime.Tests.{package}.Plugin.xml";
        using Stream? stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
        Assert.NotNull(stream);

        using StreamReader reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }
}
