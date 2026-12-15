using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Diligent.Core;
using Xunit;

namespace Diligent.Runtime.Tests;

/// The fixture packages' manifests, as their parts carry them.
///
/// The envelope's type id is interpolated rather than written as a literal, because it is the
/// hash of the current type's qualified name; PluginManifestTests pins where it comes from.
internal static class ProbeManifests
{
    public static string ProbeBase => $$"""
        <root>
        	<array name="dataVersions" count="1">
        		<u64 name="type">{{PluginManifest.StableTypeId}}</u64>
        		<u32 name="version">1</u32>
        	</array>
        	<object>
        		<string name="id">probe_base</string>
        		<string name="name">Probe Base</string>
        		<string name="version">0.1.0</string>
        		<string name="engineVersion">0.1</string>
        		<array name="dependsOn" count="0"/>
        		<array name="provides" count="0"/>
        		<array name="parts" count="1">
        			<object>
        				<string name="kind">Engine</string>
        			</object>
        		</array>
        		<array name="platforms" count="3">
        			<object>
        				<string name="platform">Linux64</string>
        				<array name="deploy" count="0"/>
        			</object>
        			<object>
        				<string name="platform">Win64</string>
        				<array name="deploy" count="0"/>
        			</object>
        			<object>
        				<string name="platform">Web</string>
        				<array name="deploy" count="0"/>
        			</object>
        		</array>
        	</object>
        </root>
        """;

    public static string Probe => $$"""
        <root>
        	<array name="dataVersions" count="1">
        		<u64 name="type">{{PluginManifest.StableTypeId}}</u64>
        		<u32 name="version">1</u32>
        	</array>
        	<object>
        		<string name="id">probe</string>
        		<string name="name">Probe</string>
        		<string name="version">0.1.0</string>
        		<string name="engineVersion">0.1</string>
        		<array name="dependsOn" count="1">
        			<object>
        				<string name="id">probe_base</string>
        				<string name="version">0.1</string>
        			</object>
        		</array>
        		<array name="provides" count="0"/>
        		<array name="parts" count="3">
        			<object>
        				<string name="kind">Engine</string>
        			</object>
        			<object>
        				<string name="kind">Pipeline</string>
        			</object>
        			<object>
        				<string name="kind">Editor</string>
        			</object>
        		</array>
        		<array name="platforms" count="3">
        			<object>
        				<string name="platform">Linux64</string>
        				<array name="deploy" count="0"/>
        			</object>
        			<object>
        				<string name="platform">Win64</string>
        				<array name="deploy" count="0"/>
        			</object>
        			<object>
        				<string name="platform">Web</string>
        				<array name="deploy" count="0"/>
        			</object>
        		</array>
        	</object>
        </root>
        """;
}

/// A fixture part: counts its loads.
internal abstract class ProbePart : PluginPart
{
    public int Loads { get; private set; }

    public override void Load(PluginContext context) => Loads++;

    public override void Unload(PluginContext context) => Loads--;

    /// The registered part of <paramref name="id"/> and <paramref name="kind"/>, or null.
    public static ProbePart? Of(string id, PluginPartKind kind)
    {
        foreach (PluginPart part in PluginRegistry.Parts)
        {
            if (part.PluginId == id && part.Kind == kind)
            {
                return part as ProbePart;
            }
        }

        return null;
    }
}

internal sealed class ProbeBaseEnginePart : ProbePart
{
    public override string PluginId => "probe_base";

    public override PluginPartKind Kind => PluginPartKind.Engine;

    public override string ManifestXml => ProbeManifests.ProbeBase;
}

internal sealed class ProbeEnginePart : ProbePart
{
    public override string PluginId => "probe";

    public override PluginPartKind Kind => PluginPartKind.Engine;

    public override string ManifestXml => ProbeManifests.Probe;
}

internal sealed class ProbePipelinePart : ProbePart
{
    public override string PluginId => "probe";

    public override PluginPartKind Kind => PluginPartKind.Pipeline;

    public override string ManifestXml => ProbeManifests.Probe;
}

internal sealed class ProbeEditorPart : ProbePart
{
    public override string PluginId => "probe";

    public override PluginPartKind Kind => PluginPartKind.Editor;

    public override string ManifestXml => ProbeManifests.Probe;
}

/// A part (not registered) whose manifest is not one.
internal sealed class UnreadablePart : PluginPart
{
    public override string PluginId => "unreadable";

    public override PluginPartKind Kind => PluginPartKind.Engine;

    public override string ManifestXml => "<root>no";

    public override void Load(PluginContext context)
    {
    }
}

/// The parts compiled into a binary register themselves: this project holds two fixture packages,
/// probe (Engine, Pipeline, Editor) and the probe_base it depends on. The host reads their carried
/// manifests, sorts what registered, and enables the parts its role takes through the parts
/// themselves; a registered part does nothing until enabled.
///
/// The Beef registered each part from its static constructor, which [AlwaysInclude] made sure
/// ran. A C# static constructor runs only when its type is first touched, so a real part
/// registers from a [ModuleInitializer]; these fixtures register in the fixture's constructor
/// instead, so the registry holds exactly this set while these tests run and is put back after.
[Collection("Runtime")]
public class PluginRegistryTests : IDisposable
{
    public PluginRegistryTests()
    {
        PluginRegistry.Clear();
        PluginRegistry.Register(new ProbeBaseEnginePart());
        PluginRegistry.Register(new ProbeEnginePart());
        PluginRegistry.Register(new ProbePipelinePart());
        PluginRegistry.Register(new ProbeEditorPart());
    }

    public void Dispose()
    {
        PluginRegistry.Clear();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public void EachPartCompiledInRegisteredItselfOnce()
    {
        Assert.Equal(1, CountOf("probe_base"));
        Assert.Equal(3, CountOf("probe")); // Engine, Pipeline and Editor
        Assert.NotNull(ProbePart.Of("probe_base", PluginPartKind.Engine));
        Assert.NotNull(ProbePart.Of("probe", PluginPartKind.Engine));
        Assert.NotNull(ProbePart.Of("probe", PluginPartKind.Pipeline));
        Assert.NotNull(ProbePart.Of("probe", PluginPartKind.Editor));
        Assert.Null(ProbePart.Of("probe", PluginPartKind.Tooling));

        // Each part's carried manifest is its own plugin's.
        foreach (PluginPart part in PluginRegistry.Parts)
        {
            PluginManifest manifest = new PluginManifest();
            Assert.True(PluginManifest.Read(part.ManifestXml, manifest).IsOk);
            Assert.Equal(part.PluginId, manifest.Id);
            Assert.True(manifest.HasPart(part.Kind));
        }
    }

    /// A project's own parts come with its code and go before it unloads: exactly those the test
    /// picks, the rest left registered.
    [Fact]
    public void ForgettingTakesOutOnlyThePartsPicked()
    {
        TestPart own = new TestPart("own");
        int before = PluginRegistry.Parts.Length;
        PluginRegistry.Register(own);

        Assert.Equal(1, PluginRegistry.Forget(part => ReferenceEquals(part, own)));
        Assert.Equal(before, PluginRegistry.Parts.Length);
        Assert.NotNull(ProbePart.Of("probe", PluginPartKind.Engine));
        Assert.Equal(0, PluginRegistry.Forget(part => ReferenceEquals(part, own)));
    }

    /// A part registered from a collectible context (a project's own code loaded by the editor, or
    /// described by the cook) leaves the registry as that context unloads, so the registry never
    /// keeps the context alive. The part here is this suite's own TestPart, from a second copy of
    /// this assembly loaded into a collectible context that shares everything else.
    [Fact]
    public void APartFromACollectibleContextLeavesAsItUnloads()
    {
        int before = PluginRegistry.Parts.Length;
        WeakReference alive = RegisterFromCollectible(before);

        for (int attempt = 0; (attempt < 10) && alive.IsAlive; ++attempt)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        Assert.Equal(before, PluginRegistry.Parts.Length);
        Assert.False(alive.IsAlive);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference RegisterFromCollectible(int before)
    {
        SharingContext context = new SharingContext();
        Assembly copy = context.LoadFromAssemblyPath(typeof(PluginRegistryTests).Assembly.Location);
        Type partType = copy.GetType("Diligent.Runtime.Tests.TestPart", throwOnError: true)!;
        PluginRegistry.Register((PluginPart)Activator.CreateInstance(partType, "collectible")!);
        Assert.True(PluginRegistry.Parts.Length > before);

        // The registry lets go here, as the context's Unloading event is raised.
        context.Unload();
        return new WeakReference(context);
    }

    /// Collectible, and taking nothing but the assembly it is asked to load: the engine's types
    /// stay the default context's, as the editor's load of a project's code keeps them.
    private sealed class SharingContext : AssemblyLoadContext
    {
        public SharingContext()
            : base(isCollectible: true)
        {
        }

        protected override Assembly? Load(AssemblyName assemblyName) => null;
    }

    /// The plugins linked, once each however many parts they have, sorted by id with the version
    /// their manifest names: a player's --plugins.
    [Fact]
    public void TheLinkedListNamesEachPluginOnceWithItsVersionSorted()
    {
        string lines = PluginRegistry.Linked();

        PluginManifest probe = new PluginManifest();
        Assert.True(PluginManifest.Read(
            ProbePart.Of("probe", PluginPartKind.Engine)!.ManifestXml, probe).IsOk);

        PluginManifest probeBase = new PluginManifest();
        Assert.True(PluginManifest.Read(
            ProbePart.Of("probe_base", PluginPartKind.Engine)!.ManifestXml, probeBase).IsOk);

        string probeLine = $"probe|{probe.Version}\n";
        string baseLine = $"probe_base|{probeBase.Version}\n";
        Assert.Contains(probeLine, lines, StringComparison.Ordinal);
        Assert.Contains(baseLine, lines, StringComparison.Ordinal);

        int at = lines.IndexOf(probeLine, StringComparison.Ordinal);
        Assert.True(at < lines.IndexOf(baseLine, StringComparison.Ordinal)); // sorted by id

        // Once, for three parts.
        Assert.Equal(-1, lines.IndexOf(probeLine, at + 1, StringComparison.Ordinal));

        foreach (string line in lines.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            Assert.Contains('|', line);
        }
    }

    [Fact]
    public void TheHostReadsTheCarriedManifestsAndEnablesTheRolesPartsThroughThem()
    {
        ProbePart probeBase = ProbePart.Of("probe_base", PluginPartKind.Engine)!;
        ProbePart probeEngine = ProbePart.Of("probe", PluginPartKind.Engine)!;
        ProbePart probePipeline = ProbePart.Of("probe", PluginPartKind.Pipeline)!;
        ProbePart probeEditor = ProbePart.Of("probe", PluginPartKind.Editor)!;

        using SubsystemManager subsystems = new SubsystemManager();
        {
            using PluginHost host = new PluginHost(subsystems, HostRole.Cook, "0.1.0");
            Assert.True(host.AddRegistered().IsOk);
            Assert.True(host.Knows("probe"));
            Assert.True(host.Knows("probe_base"));
            Assert.Equal(0, probeEngine.Loads); // registered, not enabled: nothing ran

            PluginLoadReport report = new PluginLoadReport();
            host.Load(["probe", "probe_base"], report);
            Assert.Empty(report.Refused);
            Assert.Equal(2, report.Loaded.Count);
            Assert.Equal("probe_base", report.Loaded[0]); // dependencies first
            Assert.Equal(1, probeBase.Loads);
            Assert.Equal(1, probeEngine.Loads);
            Assert.Equal(1, probePipeline.Loads);
            Assert.Equal(0, probeEditor.Loads); // a cook does not take an Editor part
        }

        // The host's disposal unloaded everything.
        Assert.Equal(0, probeEngine.Loads);
        Assert.Equal(0, probePipeline.Loads);
        Assert.Equal(0, probeBase.Loads);
    }

    /// What registered is sorted before anything is enabled: the parts' order in the registry
    /// changes nothing.
    [Fact]
    public void TheRegistrationOrderChangesNothing()
    {
        List<PluginPart> forward = [.. PluginRegistry.Parts];
        List<PluginPart> backward = [.. forward];
        backward.Reverse();

        using SubsystemManager subsystems = new SubsystemManager();

        PluginLoadReport firstReport = new PluginLoadReport();
        string firstKnown;
        using (PluginHost first = new PluginHost(subsystems, HostRole.Editor, "0.1.0"))
        {
            Assert.True(first.AddParts(forward.ToArray()).IsOk);
            first.Load(["probe", "probe_base"], firstReport);
            first.Unload();
            firstKnown = first.KnownIds();
        }

        PluginLoadReport secondReport = new PluginLoadReport();
        string secondKnown;
        using (PluginHost second = new PluginHost(subsystems, HostRole.Editor, "0.1.0"))
        {
            Assert.True(second.AddParts(backward.ToArray()).IsOk);
            second.Load(["probe", "probe_base"], secondReport);
            second.Unload();
            secondKnown = second.KnownIds();
        }

        Assert.Equal(firstReport.Loaded, secondReport.Loaded);
        Assert.Equal(firstKnown, secondKnown);
        Assert.Equal("probe,probe_base", firstKnown); // sorted by id
    }

    /// A part with no manifest, or one that does not read, is a build defect: nothing of the set
    /// is added.
    [Fact]
    public void APartWithoutAReadableManifestAddsNothing()
    {
        PluginPart[] parts =
        [
            ProbePart.Of("probe_base", PluginPartKind.Engine)!,
            new UnreadablePart(),
        ];

        using SubsystemManager subsystems = new SubsystemManager();
        using PluginHost host = new PluginHost(subsystems, HostRole.Player, "0.1.0");

        Assert.Equal(ErrorCode.Internal, host.AddParts(parts).Error);
        Assert.False(host.Knows("probe_base"));
    }

    private static int CountOf(string id)
    {
        int count = 0;
        foreach (PluginPart part in PluginRegistry.Parts)
        {
            if (part.PluginId == id)
            {
                count++;
            }
        }

        return count;
    }
}
