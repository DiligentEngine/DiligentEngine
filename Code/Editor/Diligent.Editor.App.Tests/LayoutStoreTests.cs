using System;
using System.Collections.Generic;
using System.Text;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.GUI;
using Diligent.Xml.Serialization;
using Xunit;
using CorePath = Diligent.Core.IO.Path;
using MemoryStream = Diligent.Core.IO.MemoryStream;
using SettingsStore = Diligent.Settings.Settings;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Editor.App.Tests;

/// The per-project store: the dock's layout through the file and back into a dock with the same
/// panels in the same places; with none captured the dock keeps its default; a capture is a copy,
/// adopted into a dock with a panel the layout names unregistered, which keeps its place; a
/// layout the dock refuses leaves it as it was; the old dock's tree (section version 1) reads
/// into the new layout (its splits each splitting their own region at their shares, its groups'
/// tabs in order with their chosen ones, a panel named twice placed once), read through to its
/// end, the open pages kept, and saves again as version 2.
public class LayoutStoreTests
{
    private const string SectionName = "Diligent.Editor.App.EditorDockLayoutSettings";

    /// The store as the old dock wrote it (a sample project's, cut down): its open pages, then
    /// its dock tree, a split (type 0) one over the other (direction 1) of the welcome page
    /// (70%) and a split side by side (0) of the assets (65%) and the console, each a tab group
    /// (type 1).
    ///
    /// The open pages' envelope carries THIS engine's type id, not the Beef's: that section's id
    /// is hashed from its qualified name, which the port's namespace changes (the dock layout's
    /// is a literal constant, so it is the Beef's). A store the Beef editor wrote is refused for
    /// that reason, which the ledger records; the layout half of it still reads, which is what
    /// this case is about.
    private const string VersionOneStore = """
        <root>
        	<array name="sections" count="2">
        		<object>
        			<string name="typeName">Diligent.Editor.App.EditorOpenPagesSettings</string>
        			<object name="payload">
        				<array name="dataVersions" count="1">
        					<u64 name="type">9029977905059943271</u64>
        					<u32 name="version">1</u32>
        				</array>
        				<object>
        					<array name="pages" count="1">
        						<string>7914f166-d579-454d-95d8-aba44565f196</string>
        					</array>
        					<string name="active">7914f166-d579-454d-95d8-aba44565f196</string>
        				</object>
        			</object>
        		</object>
        		<object>
        			<string name="typeName">Diligent.Editor.App.EditorDockLayoutSettings</string>
        			<object name="payload">
        				<array name="dataVersions" count="1">
        					<u64 name="type">3264330293309156222</u64>
        					<u32 name="version">1</u32>
        				</array>
        				<object>
        					<bool name="hasRoot">true</bool>
        					<object name="root">
        						<u8 name="type">0</u8>
        						<u8 name="direction">1</u8>
        						<f32 name="ratio">0.7</f32>
        						<i32 name="activeTab">0</i32>
        						<array name="panels" count="0"/>
        						<bool name="hasFirst">true</bool>
        						<bool name="hasSecond">true</bool>
        						<object name="first">
        							<u8 name="type">1</u8>
        							<u8 name="direction">0</u8>
        							<f32 name="ratio">0.5</f32>
        							<i32 name="activeTab">0</i32>
        							<array name="panels" count="1">
        								<string>welcome</string>
        							</array>
        							<bool name="hasFirst">false</bool>
        							<bool name="hasSecond">false</bool>
        						</object>
        						<object name="second">
        							<u8 name="type">0</u8>
        							<u8 name="direction">0</u8>
        							<f32 name="ratio">0.65</f32>
        							<i32 name="activeTab">0</i32>
        							<array name="panels" count="0"/>
        							<bool name="hasFirst">true</bool>
        							<bool name="hasSecond">true</bool>
        							<object name="first">
        								<u8 name="type">1</u8>
        								<u8 name="direction">0</u8>
        								<f32 name="ratio">0.5</f32>
        								<i32 name="activeTab">0</i32>
        								<array name="panels" count="1">
        									<string>assets</string>
        								</array>
        								<bool name="hasFirst">false</bool>
        								<bool name="hasSecond">false</bool>
        							</object>
        							<object name="second">
        								<u8 name="type">1</u8>
        								<u8 name="direction">0</u8>
        								<f32 name="ratio">0.5</f32>
        								<i32 name="activeTab">0</i32>
        								<array name="panels" count="1">
        									<string>console</string>
        								</array>
        								<bool name="hasFirst">false</bool>
        								<bool name="hasSecond">false</bool>
        							</object>
        						</object>
        					</object>
        				</object>
        			</object>
        		</object>
        	</array>
        </root>
        """;

    [Fact]
    public void TheDocksLayoutThroughTheFileAndBack()
    {
        EditorAppSerializables.RegisterEditorProjectSettingsTypes();
        string dir = Scratch("scratch_layout_store");
        try
        {
            DockController dock = new DockController();
            Register(dock, "assets");
            Register(dock, "console");
            Arrange(dock);

            SettingsStore store = new SettingsStore();

            // None captured: the default stands.
            Result applied = ProjectEditorSettings.ApplyDockLayout(dock, store);
            Assert.True(applied.IsError);
            Assert.Equal(ErrorCode.NotFound, applied.Error);

            ProjectEditorSettings.CaptureDockLayout(dock, store);
            Assert.True(ProjectEditorSettings.Save(store, dir).IsOk);

            SettingsStore loaded = new SettingsStore();
            Assert.True(ProjectEditorSettings.Load(loaded, dir).IsOk);

            EditorDockLayoutSettings? section = loaded.Find<EditorDockLayoutSettings>();
            Assert.NotNull(section);
            Assert.True(section.Captured);

            DockController restored = new DockController();
            Register(restored, "assets");
            Register(restored, "console");
            Assert.True(ProjectEditorSettings.ApplyDockLayout(restored, loaded).IsOk);

            DockLayout l = restored.Layout;
            Assert.Equal(l.CentralStack, l.StackOf("assets"));
            Assert.NotEqual(Docking.NoDock, l.StackOf("console"));
            Assert.NotEqual(l.StackOf("assets"), l.StackOf("console"));

            // The same panels in the same places, nothing lost on the way.
            Assert.Equal(LayoutText(dock.Layout), LayoutText(l));
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(dir);
        }
    }

    [Fact]
    public void ACaptureIsACopyAdoptedIntoAnotherDock()
    {
        EditorAppSerializables.RegisterEditorProjectSettingsTypes();
        DockController dock = new DockController();
        Register(dock, "assets");
        Register(dock, "console");
        Arrange(dock);
        string captured = LayoutText(dock.Layout);

        SettingsStore store = new SettingsStore();
        int changed = 0;
        string seen = string.Empty;
        void Heard(string name)
        {
            seen = name;
            changed++;
        }

        store.OnChanged += Heard;

        ProjectEditorSettings.CaptureDockLayout(dock, store);

        // The store told, so the session saves it.
        Assert.Equal(1, changed);
        Assert.Equal(SectionName, seen);

        // The dock changes on; the store keeps what it was given.
        Assert.True(dock.Close("console").Ok);
        Assert.Equal(Docking.NoDock, dock.Layout.StackOf("console"));
        Assert.Equal(captured,
            LayoutText(store.Find<EditorDockLayoutSettings>()!.Document.Layout));

        // Adopted back: the console where it was.
        Assert.True(ProjectEditorSettings.ApplyDockLayout(dock, store).IsOk);
        Assert.Equal(captured, LayoutText(dock.Layout));

        // Into a dock that has only the assets: the console, not registered, keeps its place.
        DockController other = new DockController();
        Register(other, "assets");
        Assert.True(ProjectEditorSettings.ApplyDockLayout(other, store).IsOk);
        Assert.Equal(other.Layout.CentralStack, other.Layout.StackOf("assets"));
        Assert.NotEqual(Docking.NoDock, other.Layout.StackOf("console"));
        Assert.Equal(captured, LayoutText(other.Layout));
        store.OnChanged -= Heard;
    }

    [Fact]
    public void ALayoutTheDockRefusesLeavesItAsItWas()
    {
        EditorAppSerializables.RegisterEditorProjectSettingsTypes();
        DockController dock = new DockController();
        Register(dock, "assets");
        Register(dock, "console");
        Arrange(dock);

        SettingsStore store = new SettingsStore();
        ProjectEditorSettings.CaptureDockLayout(dock, store);

        // The console docked twice, as a file edited by hand might have it.
        DockLayout read = store.Find<EditorDockLayoutSettings>()!.Document.Layout;
        read.FindNode(read.CentralStack)!.Panels.Add("console");
        Assert.True(dock.Close("console").Ok);
        string before = LayoutText(dock.Layout);

        Result applied = ProjectEditorSettings.ApplyDockLayout(dock, store);
        Assert.True(applied.IsError);
        Assert.Equal(ErrorCode.InvalidArgument, applied.Error);
        Assert.Equal(before, LayoutText(dock.Layout));
    }

    [Fact]
    public void TheOldDocksTreeReadsIntoTheNewLayout()
    {
        EditorAppSerializables.RegisterEditorProjectSettingsTypes();
        string dir = Scratch("scratch_layout_store_v1");
        try
        {
            string path = CorePath.Join(dir, ProjectEditorSettings.FileName);
            Assert.True(FileSystem.WriteFile(path,
                Encoding.UTF8.GetBytes(VersionOneStore)).IsOk);

            SettingsStore loaded = new SettingsStore();

            // The store reads whole.
            Assert.True(ProjectEditorSettings.Load(loaded, dir).IsOk);

            EditorDockLayoutSettings? section = loaded.Find<EditorDockLayoutSettings>();
            Assert.NotNull(section);
            Assert.True(section.Captured);

            // The open pages still reopen.
            List<Guid> pages = [];
            Assert.True(ProjectEditorSettings.ApplyOpenPages(loaded, pages, out Guid active)
                .IsOk);
            Assert.Single(pages);
            Assert.NotEqual(Guid.Empty, active);
            Assert.Equal(pages[0], active);

            // Into a dock arranged otherwise: the old tree's places.
            DockController dock = new DockController();
            Register(dock, "welcome");
            Register(dock, "assets");
            Register(dock, "console");
            Arrange(dock);
            Assert.True(ProjectEditorSettings.ApplyDockLayout(dock, loaded).IsOk);

            DockLayout l = dock.Layout;
            Assert.True(l.CheckInvariants());

            DockNodeId documents = l.CentralStack;
            Assert.True(TabsAre(l, documents, "welcome"));

            DockNodeId assets = l.StackOf("assets");
            DockNodeId console = l.StackOf("console");
            Assert.True(TabsAre(l, assets, "assets"));
            Assert.True(TabsAre(l, console, "console"));
            Assert.NotEqual(documents, assets);
            Assert.NotEqual(documents, console);
            Assert.NotEqual(assets, console);

            // The welcome over the pane (70% of the height), the pane's two side by side (the
            // assets 65% of it, first).
            DockNode? down = ParentOf(l, documents);
            Assert.NotNull(down);
            Assert.Equal(DockAxis.Vertical, down.Axis);
            Assert.Equal(documents, down.Children[0]);
            Assert.True(Near(FirstShare(down), 0.7f));

            DockNode? across = ParentOf(l, assets);
            Assert.NotNull(across);
            Assert.Same(across, ParentOf(l, console));
            Assert.Equal(down.Children[1], across.Id);
            Assert.Equal(DockAxis.Horizontal, across.Axis);
            Assert.Equal(assets, across.Children[0]);
            Assert.Equal(console, across.Children[1]);
            Assert.True(Near(FirstShare(across), 0.65f));

            // Saved again, the section is the new one, the pages with it.
            string before = LayoutText(l);
            ProjectEditorSettings.CaptureDockLayout(dock, loaded);
            Assert.True(ProjectEditorSettings.Save(loaded, dir).IsOk);

            string saved = ReadText(path);
            Assert.Contains("<bool name=\"captured\">true</bool>", saved,
                StringComparison.Ordinal);
            Assert.Contains("<u32 name=\"version\">2</u32>", saved, StringComparison.Ordinal);
            Assert.DoesNotContain("hasRoot", saved, StringComparison.Ordinal);
            Assert.Contains("7914f166-d579-454d-95d8-aba44565f196", saved,
                StringComparison.Ordinal);

            SettingsStore again = new SettingsStore();
            Assert.True(ProjectEditorSettings.Load(again, dir).IsOk);

            EditorDockLayoutSettings? readBack = again.Find<EditorDockLayoutSettings>();
            Assert.NotNull(readBack);
            Assert.True(readBack.Captured);
            Assert.Equal(before, LayoutText(readBack.Document.Layout));
        }
        finally
        {
            _ = FileSystem.RemoveDirectoryRecursive(dir);
        }
    }

    /// A split as the second half: the documents (70%) over a pane of the assets (65%) beside
    /// the console's group. Each stack keeps its tabs in order, the chosen one where the old
    /// group had it (not the last placed).
    [Fact]
    public void AnOldTreesNestedSplitsEachSplitTheirOwnRegionWithTheirShares()
    {
        LegacyDockNode root = Split(1, 0.7f, Group(0, "welcome", "page-a"),
            Split(0, 0.65f, Group(0, "assets"), Group(1, "console", "profiler", "log")));

        DockLayout layout = new DockLayout();
        Assert.True(layout.InsertTab("stale", layout.CentralStack).Ok);
        EditorDockLayoutSettings.LayoutFromLegacy(root, layout);
        Assert.True(layout.CheckInvariants());
        Assert.Equal(Docking.NoDock, layout.StackOf("stale"));
        Assert.Null(layout.FindHidden("stale"));

        DockNodeId documents = layout.CentralStack;
        Assert.True(TabsAre(layout, documents, "welcome", "page-a"));
        Assert.Equal(0u, layout.FindNode(documents)!.Active);

        DockNodeId assets = layout.StackOf("assets");
        DockNodeId console = layout.StackOf("console");
        Assert.True(TabsAre(layout, assets, "assets"));
        Assert.True(TabsAre(layout, console, "console", "profiler", "log"));
        Assert.Equal(1u, layout.FindNode(console)!.Active);

        DockNode? down = ParentOf(layout, documents);
        Assert.NotNull(down);
        Assert.Equal(DockAxis.Vertical, down.Axis);
        Assert.Equal(2, down.Children.Count);
        Assert.Equal(documents, down.Children[0]);
        Assert.True(Near(FirstShare(down), 0.7f));

        DockNode? across = ParentOf(layout, assets);
        Assert.NotNull(across);
        Assert.Equal(down.Children[1], across.Id);
        Assert.Same(across, ParentOf(layout, console));
        Assert.Equal(DockAxis.Horizontal, across.Axis);
        Assert.Equal(assets, across.Children[0]);
        Assert.Equal(console, across.Children[1]);
        Assert.True(Near(FirstShare(across), 0.65f));
    }

    /// A split as the first half: the assets and console (one over the other, the assets 60%)
    /// beside the welcome, the pair a quarter of the width. The second half is placed first, so
    /// the first half splits only the stack left to it, not the whole.
    [Fact]
    public void AnOldSplitsFirstHalfSplitsOnlyItsOwnRegion()
    {
        LegacyDockNode root = Split(0, 0.25f,
            Split(1, 0.6f, Group(0, "assets"), Group(0, "console")), Group(0, "welcome"));

        DockLayout layout = new DockLayout();
        EditorDockLayoutSettings.LayoutFromLegacy(root, layout);
        Assert.True(layout.CheckInvariants());

        DockNodeId assets = layout.StackOf("assets");
        DockNodeId console = layout.StackOf("console");
        DockNodeId welcome = layout.StackOf("welcome");
        Assert.Equal(layout.CentralStack, assets);
        Assert.NotEqual(Docking.NoDock, console);
        Assert.NotEqual(Docking.NoDock, welcome);
        Assert.NotEqual(assets, console);
        Assert.NotEqual(assets, welcome);
        Assert.NotEqual(console, welcome);

        DockNode? across = ParentOf(layout, welcome);
        Assert.NotNull(across);
        Assert.Equal(DockAxis.Horizontal, across.Axis);
        Assert.Equal(2, across.Children.Count);
        Assert.Equal(welcome, across.Children[1]);
        Assert.True(Near(FirstShare(across), 0.25f));

        DockNode? down = ParentOf(layout, assets);
        Assert.NotNull(down);
        Assert.Equal(across.Children[0], down.Id);
        Assert.Same(down, ParentOf(layout, console));
        Assert.Equal(DockAxis.Vertical, down.Axis);
        Assert.Equal(assets, down.Children[0]);
        Assert.Equal(console, down.Children[1]);
        Assert.True(Near(FirstShare(down), 0.6f));
    }

    /// A panel the old tree names twice (a file edited by hand) is placed once, the layout
    /// holding together: chosen only in the stack it went to, so another group naming it leaves
    /// that stack's choice as it was; a split whose second half begins with a panel placed
    /// already is its first half alone; a half with no panels gives way to the other.
    [Fact]
    public void APanelNamedTwiceIsPlacedOnce()
    {
        // The console in both halves, the second half's chosen tab: the first's choice stands.
        LegacyDockNode root = Split(0, 0.5f, Group(0, "assets", "console"),
            Group(1, "log", "console"));
        DockLayout layout = new DockLayout();
        EditorDockLayoutSettings.LayoutFromLegacy(root, layout);
        Assert.True(layout.CheckInvariants());

        DockNodeId central = layout.CentralStack;
        Assert.True(TabsAre(layout, central, "assets", "console"));
        Assert.Equal(0u, layout.FindNode(central)!.Active);

        DockNodeId log = layout.StackOf("log");
        Assert.NotEqual(Docking.NoDock, log);
        Assert.NotEqual(central, log);
        Assert.True(TabsAre(layout, log, "log"));

        // The outer split puts the log beside the assets first; the inner split, whose second
        // half begins with it, is then the assets alone.
        root = Split(0, 0.5f, Split(1, 0.5f, Group(0, "assets"), Group(0, "log")),
            Group(0, "log", "console"));
        layout = new DockLayout();
        EditorDockLayoutSettings.LayoutFromLegacy(root, layout);
        Assert.True(layout.CheckInvariants());

        central = layout.CentralStack;
        Assert.True(TabsAre(layout, central, "assets"));
        log = layout.StackOf("log");
        Assert.True(TabsAre(layout, log, "log", "console"));

        DockNode? across = ParentOf(layout, central);
        Assert.NotNull(across);
        Assert.Equal(DockAxis.Horizontal, across.Axis);
        Assert.Same(across, ParentOf(layout, log));
        Assert.Equal(3, layout.Nodes.Count);

        // A half with nothing in it: the other is the whole.
        root = Split(0, 0.3f, Group(0), Group(0, "assets"));
        layout = new DockLayout();
        EditorDockLayoutSettings.LayoutFromLegacy(root, layout);
        Assert.True(TabsAre(layout, layout.CentralStack, "assets"));
        Assert.Single(layout.Nodes);
    }

    /// Through a positional backend, where nothing marks a field's end, a version 1 payload is
    /// read to its last byte: what follows it reads as written.
    [Fact]
    public void AVersionOnePayloadIsReadThroughToItsEnd()
    {
        const uint After = 0xC0FFEE;
        MemoryStream buffer = new MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(buffer, SerializeMode.Write);
            VersionedPayload.Begin(writer, EditorDockLayoutSettings.TypeId, 1);
            writer.BeginObject();

            bool hasRoot = true;
            writer.Key("hasRoot");
            Serialize(writer, ref hasRoot);
            writer.Key("root");
            BeginLegacyNode(writer, 0, string.Empty, true);
            writer.Key("first");
            BeginLegacyNode(writer, 1, "welcome", false);
            writer.EndObject();
            writer.Key("second");
            BeginLegacyNode(writer, 0, string.Empty, true);
            writer.Key("first");
            BeginLegacyNode(writer, 1, "assets", false);
            writer.EndObject();
            writer.Key("second");
            BeginLegacyNode(writer, 1, "console", false);
            writer.EndObject();
            writer.EndObject();
            writer.EndObject();
            writer.EndObject();
            VersionedPayload.End(writer);

            uint after = After;
            Serialize(writer, ref after);
            Assert.True(writer.IsOk);
        }

        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);
        BinarySerializer reader = new BinarySerializer(buffer, SerializeMode.Read);
        EditorDockLayoutSettings section = new EditorDockLayoutSettings();

        // A reused section: version 1 replaces what it held.
        Assert.True(section.Document.Layout.InsertTab("stale",
            section.Document.Layout.CentralStack).Ok);
        section.Serialize(reader);

        uint read = 0;
        Serialize(reader, ref read);
        Assert.True(reader.IsOk);
        Assert.Equal(After, read);
        Assert.True(section.Captured);

        DockLayout layout = section.Document.Layout;
        Assert.Equal(Docking.NoDock, layout.StackOf("stale"));
        Assert.Equal(layout.CentralStack, layout.StackOf("welcome"));
        Assert.True(TabsAre(layout, layout.StackOf("assets"), "assets"));
        Assert.True(TabsAre(layout, layout.StackOf("console"), "console"));
        Assert.NotEqual(layout.StackOf("console"), layout.StackOf("assets"));
    }

    /// A version 1 tree that names no panel places none: the section reads as none captured (so
    /// ApplyDockLayout says NotFound and the dock keeps its default).
    [Fact]
    public void AnOldTreeNamingNoPanelLeavesNoneCaptured()
    {
        MemoryStream buffer = new MemoryStream();
        {
            BinarySerializer writer = new BinarySerializer(buffer, SerializeMode.Write);
            VersionedPayload.Begin(writer, EditorDockLayoutSettings.TypeId, 1);
            writer.BeginObject();

            bool hasRoot = true;
            writer.Key("hasRoot");
            Serialize(writer, ref hasRoot);
            writer.Key("root");
            BeginLegacyNode(writer, 1, string.Empty, false);
            writer.EndObject();
            writer.EndObject();
            VersionedPayload.End(writer);
            Assert.True(writer.IsOk);
        }

        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);
        BinarySerializer reader = new BinarySerializer(buffer, SerializeMode.Read);

        // A reused section.
        EditorDockLayoutSettings section = new EditorDockLayoutSettings { Captured = true };
        section.Serialize(reader);
        Assert.True(reader.IsOk);
        Assert.False(section.Captured);
    }

    /// What a restored layout names and nothing provides (a Game tab) is let go, docked or
    /// closed.
    [Fact]
    public void WhatARestoredLayoutNamesAndNothingProvidesIsLetGoDockedOrClosed()
    {
        DockController dock = new DockController();
        Register(dock, "assets");
        Register(dock, "game-page");
        Register(dock, "game-page-1");

        DockLayout layout = new DockLayout();
        Assert.True(layout.InsertTab("assets", layout.CentralStack).Ok);
        Assert.True(layout.InsertBeside("game-page", layout.StackOf("assets"), DockSide.End,
            0.5f).Ok);
        Assert.True(layout.InsertTab("game-page-1", layout.StackOf("game-page")).Ok);
        Assert.True(layout.Close("game-page-1").Ok);

        // The next session: the shared panels registered, no Game tab reopened.
        DockController restored = new DockController();
        Register(restored, "assets");
        Assert.True(restored.Adopt(layout).Ok);

        // A placeholder until let go.
        Assert.NotEqual(Docking.NoDock, restored.Layout.StackOf("game-page"));
        ProjectEditorSettings.ForgetUnprovidedPanels(restored);

        DockLayout kept = restored.Layout;
        Assert.NotEqual(Docking.NoDock, kept.StackOf("assets"));
        Assert.Equal(Docking.NoDock, kept.StackOf("game-page"));
        Assert.Null(kept.FindHidden("game-page"));
        Assert.Null(kept.FindHidden("game-page-1"));
        Assert.True(kept.CheckInvariants());
    }

    private static string Scratch(string name)
    {
        string path = CorePath.Join(FileSystem.CurrentDirectory, name);
        _ = FileSystem.RemoveDirectoryRecursive(path);
        Assert.True(FileSystem.CreateDirectory(path));
        return path;
    }

    private static void Register(DockController dock, string id) =>
        Assert.True(dock.Register(new DockPanelDescription
        {
            Id = id,
            Title = id,
        }));

    /// The assets in the central stack, the console in a stack of its own below it: an
    /// arrangement no panel's default makes (a default goes along the main surface's end).
    private static void Arrange(DockController dock)
    {
        DockLayout layout = new DockLayout();
        Assert.True(layout.InsertTab("assets", layout.CentralStack).Ok);
        Assert.True(layout.InsertBeside("console", layout.StackOf("assets"), DockSide.Bottom,
            0.3f).Ok);
        Assert.True(dock.Adopt(layout).Ok);
    }

    /// A layout as its document writes it, to compare two whole.
    private static string LayoutText(DockLayout layout)
    {
        DockLayoutDocument document = new DockLayoutDocument();
        document.Layout.Set(layout);

        XmlSerializer writer = new XmlSerializer();
        document.Serialize(writer);
        Assert.True(writer.IsOk);
        return writer.GetOutput();
    }

    private static string ReadText(string path)
    {
        List<byte> bytes = [];
        Assert.True(FileSystem.ReadFile(path, bytes).IsOk);
        return Encoding.UTF8.GetString([.. bytes]);
    }

    /// The split holding `node` in `layout`; null for a surface's root.
    private static DockNode? ParentOf(DockLayout layout, DockNodeId node)
    {
        DockNode? found = layout.FindNode(node);
        return (found != null) ? layout.FindNode(found.Parent) : null;
    }

    /// The first child's share of a split of two.
    private static float FirstShare(DockNode split)
    {
        Assert.Equal(2, split.Weights.Count);
        return split.Weights[0] / (split.Weights[0] + split.Weights[1]);
    }

    private static bool Near(float a, float b) => System.Math.Abs(a - b) < 0.01f;

    /// The panels of `stack` are `expected`, in tab order.
    private static bool TabsAre(DockLayout layout, DockNodeId stack, params string[] expected)
    {
        DockNode? node = layout.FindNode(stack);
        if ((node == null) || (node.Panels.Count != expected.Length))
        {
            return false;
        }

        for (int i = 0; i < expected.Length; i++)
        {
            if (node.Panels[i] != expected[i])
            {
                return false;
            }
        }

        return true;
    }

    /// A tab group of the old tree, its chosen tab `active`.
    private static LegacyDockNode Group(int active, params string[] panels)
    {
        LegacyDockNode node = new LegacyDockNode { ActiveTab = active };
        foreach (string panel in panels)
        {
            node.Panels.Add(panel);
        }

        return node;
    }

    /// A split of the old tree, `ratio` the first's share, side by side (`direction` 0) or one
    /// over the other (1).
    private static LegacyDockNode Split(byte direction, float ratio, LegacyDockNode first,
        LegacyDockNode second) =>
        new LegacyDockNode
        {
            Direction = direction,
            Ratio = ratio,
            First = first,
            Second = second,
        };

    /// A version 1 node as the old dock wrote it, up to its children: `type` 0 a split, 1 a tab
    /// group; the caller writes the children and ends it.
    private static void BeginLegacyNode(ISerializer ar, byte type, string panel, bool split)
    {
        ar.BeginObject();

        byte nodeType = type;
        byte direction = 1;
        float ratio = 0.7f;
        int activeTab = 0;
        List<string> panels = [];
        if (panel.Length != 0)
        {
            panels.Add(panel);
        }

        ar.Key("type");
        Serialize(ar, ref nodeType);
        ar.Key("direction");
        Serialize(ar, ref direction);
        ar.Key("ratio");
        Serialize(ar, ref ratio);
        ar.Key("activeTab");
        Serialize(ar, ref activeTab);
        ar.Key("panels");
        SerializeList(ar, panels);

        bool hasFirst = split;
        bool hasSecond = split;
        ar.Key("hasFirst");
        Serialize(ar, ref hasFirst);
        ar.Key("hasSecond");
        Serialize(ar, ref hasSecond);
    }
}
