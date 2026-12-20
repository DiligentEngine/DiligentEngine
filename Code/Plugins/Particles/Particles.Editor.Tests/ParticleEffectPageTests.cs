using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Editor.Project;
using Diligent.GUI;
using Diligent.Pipeline.Core;
using Diligent.Runtime;
using Diligent.VFS;
using Xunit;
using CorePath = Diligent.Core.IO.Path;
using ItemId = System.UInt64;

namespace Particles.Tests;

/// The particle effect page over its markup (in the package's Data/Editor/ParticleEffectPage.xml)
/// and a scratch project, without a host (no preview): the default system the seed and Add System
/// share; the systems and their modules a tree; the chosen system's rows from its fields, each
/// shown where its render mode uses it, its modules added by type from what derives from the list's
/// base, a curve one value; a module chosen opening in place; each edit, a system added and a
/// module or a system removed one undo step; a system's sub-emitters; the preview started again
/// only when the modules or the systems change; and the creator.
public class ParticleEffectPageTests
{
    [Fact]
    public void TheDefaultSystemTheSeedAndAddSystemShare()
    {
        ParticleEffect fx = new ParticleEffect();
        ParticleCreators.SeedDefaultEffect(fx);
        Assert.Equal(1, fx.SystemCount);

        ParticleSystem added = ParticleCreators.AddDefaultSystem(fx);
        Assert.Equal(2, fx.SystemCount);
        Assert.Same(fx.GetSystem(1), added);
        Assert.Equal(EmissionMode.Continuous, added.Emitter.Mode);
        Assert.Equal(120.0f, added.Emitter.SpawnRate, 1e-4f);
        Assert.Equal(4, added.InitializerCount);
        Assert.Equal(1, added.BehaviorCount);
    }

    [Fact]
    public void TheSystemsAndTheirModulesATreeTheChosenSystemsRowsFromItsFields()
    {
        using Bed bed = new Bed("scratch_particle_page_tree");
        Assert.Equal(0, bed.Page.ChosenSystem);
        Assert.Equal(
            "Sparks\n  Emitter\n  Initializers\n    Lifetime\n    Velocity\n    Size\n    Color"
            + "\n  Behaviors\n    Gravity\n  Sub-emitters",
            bed.Page.Tree());
        Assert.Equal("1", bed.Page.Fact("Systems"));
        Assert.Equal("2000", bed.Page.Fact("Particle Budget"));

        // Its modes named; its texture shown for a billboard, its mesh not; as a mesh, the other
        // way.
        PropertyInfo? render = bed.Info(string.Empty, "RenderMode");
        Assert.NotNull(render);
        Assert.Equal(PropertyKind.Enum, render.Kind);
        Assert.Equal(7, render.Choices.Count);
        Assert.True(bed.Info(string.Empty, "TextureRef")!.Visible);
        Assert.Equal(PropertyKind.Reference, bed.Info(string.Empty, "TextureRef")!.Kind);
        Assert.False(bed.Info(string.Empty, "MeshRef")!.Visible);

        bed.Edit("RenderMode", new Variant(4L));
        Assert.Equal(ParticleRenderMode.Mesh, bed.Effect.GetSystem(0)!.RenderMode);
        Assert.False(bed.Info(string.Empty, "TextureRef")!.Visible);
        Assert.True(bed.Info(string.Empty, "MeshRef")!.Visible);

        Assert.NotNull(bed.Info(string.Empty, "MaxParticles"));

        // The modules' lists add by type, from what derives from their bases: no list in the page.
        PropertyInfo? behaviors = bed.Info(string.Empty, "m_behaviors");
        Assert.NotNull(behaviors);
        Assert.Equal(PropertyKind.List, behaviors.Kind);
        Assert.Contains("Size over Lifetime", behaviors.ElementTypes);
        Assert.True(behaviors.ElementTypes.Count >= 13);
    }

    [Fact]
    public void AModuleAddedByTypeItsCurveOneValueEachEditOneUndoStep()
    {
        using Bed bed = new Bed("scratch_particle_page_module");
        int restarts = bed.Page.PreviewRestarts;
        ListEdit add = new ListEdit(ListEdit.ListOp.Insert, 1)
        {
            ElementType = "Size over Lifetime",
        };

        Assert.True(bed.Page.SystemRows!.EditList("m_behaviors", add));
        Assert.Equal(2, bed.Effect.GetSystem(0)!.BehaviorCount);
        Assert.IsType<SizeOverLifetimeBehavior>(bed.Effect.GetSystem(0)!.GetBehavior(1));
        Assert.Contains("    Size over Lifetime", bed.Page.Tree());
        Assert.Equal(restarts + 1, bed.Page.PreviewRestarts);

        PropertyInfo? size = bed.Info("m_behaviors.1", "Size");
        Assert.NotNull(size);
        Assert.Equal(PropertyKind.Curve, size.Kind);
        Assert.Equal((uint)ParticleCurve.MaxKeys, size.MaxCount);

        // A value edited: the preview runs on (the same modules); undone, the value comes back.
        bed.Edit("Emitter.SpawnRate", new Variant(30.0));
        Assert.Equal(30.0f, bed.Effect.GetSystem(0)!.Emitter.SpawnRate, 1e-4f);
        Assert.Equal(restarts + 1, bed.Page.PreviewRestarts);
        bed.Page.Commands.Undo();
        Assert.Equal(120.0f, bed.Effect.GetSystem(0)!.Emitter.SpawnRate, 1e-4f);
        bed.Page.Commands.Undo();
        Assert.Equal(1, bed.Effect.GetSystem(0)!.BehaviorCount);
        Assert.DoesNotContain("Size over Lifetime", bed.Page.Tree());
    }

    [Fact]
    public void AModuleChosenIsRemovedAsOneStepASystemAddedAndRemovedAnEffectKeepingOne()
    {
        using Bed bed = new Bed("scratch_particle_page_remove");

        // Velocity.
        bed.Page.Choose(new ParticleTreeRow(ParticleRowKind.Initializer, 0, 1));
        Assert.True(bed.Page.RemoveChosen());
        Assert.Equal(3, bed.Effect.GetSystem(0)!.InitializerCount);
        Assert.Equal(
            "Sparks\n  Emitter\n  Initializers\n    Lifetime\n    Size\n    Color"
            + "\n  Behaviors\n    Gravity\n  Sub-emitters",
            bed.Page.Tree());
        bed.Page.Commands.Undo();
        Assert.Equal(4, bed.Effect.GetSystem(0)!.InitializerCount);

        // The one system stays.
        bed.Page.Choose(new ParticleTreeRow(ParticleRowKind.System, 0, -1));
        Assert.False(bed.Page.RemoveChosen());
        Assert.Equal(1, bed.Effect.SystemCount);

        bed.Page.AddSystem();
        Assert.Equal(2, bed.Effect.SystemCount);
        Assert.Equal(1, bed.Page.ChosenSystem);
        Assert.Equal("2", bed.Page.Fact("Systems"));
        Assert.Contains("\nSystem 2\n", bed.Page.Tree());

        // The chosen system's name edited reaches the tree.
        bed.Edit("Name", new Variant("Smoke"));
        Assert.Contains("\nSmoke\n", bed.Page.Tree());
        Assert.True(bed.Page.RemoveChosen());
        Assert.Equal(1, bed.Effect.SystemCount);
        Assert.Equal(0, bed.Page.ChosenSystem);

        // The system back, its name with it.
        bed.Page.Commands.Undo();
        Assert.Equal(2, bed.Effect.SystemCount);
        Assert.Equal("Smoke", bed.Effect.GetSystem(1)!.Name);
        bed.Page.Commands.Undo();
        bed.Page.Commands.Undo();
        Assert.Equal(1, bed.Effect.SystemCount);
        Assert.Equal(0, bed.Page.ChosenSystem);
    }

    [Fact]
    public void ASystemsSubEmittersEachIntoAnotherSystemChosenByNameInItsRowsAndItsTree()
    {
        using Bed bed = new Bed("scratch_particle_page_links");
        bed.Page.AddSystem();

        // The system added, chosen.
        bed.Edit("Name", new Variant("Smoke"));

        // Sparks spawns into Smoke.
        bed.Page.Choose(new ParticleTreeRow(ParticleRowKind.System, 0, -1));
        Assert.True(bed.Page.SystemRows!.EditList("SubEmitters",
            new ListEdit(ListEdit.ListOp.Insert, 0)));
        Assert.Single(bed.Effect.GetSystem(0)!.SubEmitters);
        Assert.Empty(bed.Effect.GetSystem(1)!.SubEmitters);

        // Where it spawns: the other systems by name, never itself.
        PropertyInfo? into = bed.Info("SubEmitters.0", "ChildSystemIndex");
        Assert.NotNull(into);
        Assert.Equal(PropertyKind.Enum, into.Kind);
        Assert.Equal(2, into.Choices.Count);
        Assert.Equal("Nothing", into.Choices[0].Name);
        Assert.Equal("Smoke", into.Choices[1].Name);
        bed.Edit("SubEmitters.0.ChildSystemIndex", new Variant(1L));
        Assert.Equal(1, bed.Effect.GetSystem(0)!.SubEmitters[0].ChildSystemIndex);
        Assert.Equal("On death into Smoke", bed.Info("SubEmitters", "0")!.DisplayName);

        // In the tree under the system that owns it, and chosen there, opened in place.
        Assert.Contains("  Sub-emitters\n    On death into Smoke\nSmoke", bed.Page.Tree());

        // A timed one is named by how often it fires; its Every row shows for it alone.
        Assert.False(bed.Info("SubEmitters.0", "Every")!.Visible);
        bed.Edit("SubEmitters.0.Trigger", new Variant((long)ParticleEventType.Distance));
        Assert.True(bed.Info("SubEmitters.0", "Every")!.Visible);
        bed.Edit("SubEmitters.0.Every", new Variant(0.5));
        Assert.Equal("Every 0.5 units into Smoke", bed.Info("SubEmitters", "0")!.DisplayName);
        bed.Edit("SubEmitters.0.Trigger", new Variant((long)ParticleEventType.OnDeath));
        bed.Page.Choose(new ParticleTreeRow(ParticleRowKind.SubEmitter, 0, 0));
        Assert.Equal(0, bed.Page.ChosenSystem);

        // The system it spawns into removed: it does nothing, until the removal is undone.
        bed.Page.Choose(new ParticleTreeRow(ParticleRowKind.System, 1, -1));
        Assert.True(bed.Page.RemoveChosen());
        Assert.Equal(-1, bed.Effect.GetSystem(0)!.SubEmitters[0].ChildSystemIndex);
        bed.Page.Commands.Undo();
        Assert.Equal(2, bed.Effect.SystemCount);
        Assert.Equal(1, bed.Effect.GetSystem(0)!.SubEmitters[0].ChildSystemIndex);

        // Taken away from the tree, as a module is.
        bed.Page.Choose(new ParticleTreeRow(ParticleRowKind.SubEmitter, 0, 0));
        Assert.True(bed.Page.RemoveChosen());
        Assert.Empty(bed.Effect.GetSystem(0)!.SubEmitters);
    }

    [Fact]
    public void TheAssetWrittenOutsideItShowsOnACleanPageUnsavedEditsAreKept()
    {
        using Bed bed = new Bed("scratch_particle_page_outside");

        // Written from outside: a second system, named.
        ParticleEffectAsset written = new ParticleEffectAsset();
        ParticleCreators.SeedDefaultEffect(written.Effect);
        written.Effect.GetSystem(0)!.Name = "Shells";
        ParticleCreators.AddDefaultSystem(written.Effect).Name = "Sparks";
        Assert.True(bed.Asset.WriteObject(written).IsOk);

        bed.Page.OnAssetExternallyModified();
        Assert.Equal(2, bed.Effect.SystemCount);
        Assert.Contains("\nSparks\n", bed.Page.Tree());
        Assert.StartsWith("Shells\n", bed.Page.Tree(), StringComparison.Ordinal);
        Assert.Equal("2", bed.Page.Fact("Systems"));

        // The rows are over the effect read, not the one it replaced.
        Assert.True(bed.Page.SystemRows!.EditList("SubEmitters",
            new ListEdit(ListEdit.ListOp.Insert, 0)));
        Assert.Single(bed.Effect.GetSystem(0)!.SubEmitters);

        // With unsaved edits, another write leaves the page as it is.
        Assert.True(bed.Page.IsDirty);
        ParticleEffectAsset again = new ParticleEffectAsset();
        ParticleCreators.SeedDefaultEffect(again.Effect);
        Assert.True(bed.Asset.WriteObject(again).IsOk);
        bed.Page.OnAssetExternallyModified();
        Assert.Equal(2, bed.Effect.SystemCount);
        Assert.Single(bed.Effect.GetSystem(0)!.SubEmitters);
    }

    [Fact]
    public void ASystemFoldedInTheTreeStaysFoldedWhenAnotherRowIsChosenOrTheEffectChanges()
    {
        using Bed bed = new Bed("scratch_particle_page_folded");
        TreeView? tree = bed.Page.Content.FindElement("particle-tree") as TreeView;
        Assert.NotNull(tree);
        Assert.True(tree.IsIdExpanded(0), "a system opens the first time it shows");

        tree.SetIdExpanded(0, false);
        bed.Page.Choose(new ParticleTreeRow(ParticleRowKind.Emitter, 0, -1));
        Assert.False(tree.IsIdExpanded(0));

        // An edit rebuilds the tree.
        bed.Edit("Emitter.SpawnRate", new Variant(30.0));
        Assert.False(tree.IsIdExpanded(0));
        bed.Page.AddSystem();
        Assert.False(tree.IsIdExpanded(0));

        // The new system's row opens.
        int added = 0;
        for (int node = 1; (node < 64) && (added == 0); node++)
        {
            if (tree.IsIdExpanded((ItemId)node))
            {
                added = node;
            }
        }

        Assert.True(added > 0);
    }

    [Fact]
    public void WithoutAPreviewTheTransportHasNothingToPlay()
    {
        using Bed bed = new Bed("scratch_particle_page_transport");
        Assert.False(bed.Page.CanPlay);

        // Nothing to stop: the effect untouched.
        bed.Page.StopPlayback();
        Assert.True(bed.Effect.GetSystem(0)!.Emitter.IsEmitting);
    }

    [Fact]
    public void TheDefaultSeedIsAOneSystemFountainWithTheCoreModules()
    {
        ParticleEffect fx = new ParticleEffect();
        ParticleCreators.SeedDefaultEffect(fx);
        Assert.Equal(1, fx.SystemCount);

        ParticleSystem? sys = fx.GetSystem(0);
        Assert.NotNull(sys);
        Assert.Equal(EmissionMode.Continuous, sys.Emitter.Mode);
        Assert.Equal(120.0f, sys.Emitter.SpawnRate, 1e-4f);

        LifetimeInitializer? life = null;
        VelocityInitializer? vel = null;
        SizeInitializer? size = null;
        ColorInitializer? color = null;
        for (int i = 0; i < sys.InitializerCount; i++)
        {
            switch (sys.GetInitializer(i))
            {
                case LifetimeInitializer p: life = p; break;
                case VelocityInitializer p: vel = p; break;
                case SizeInitializer p: size = p; break;
                case ColorInitializer p: color = p; break;
                default: break;
            }
        }

        Assert.NotNull(life);
        Assert.NotNull(vel);
        Assert.NotNull(size);
        Assert.NotNull(color);
        Assert.Equal(1.5f, life.Lifetime.Min, 1e-4f);
        Assert.Equal(2.5f, life.Lifetime.Max, 1e-4f);
        Assert.Equal(5.0f, vel.BaseVelocity.Y);

        GravityBehavior? grav = null;
        for (int i = 0; i < sys.BehaviorCount; i++)
        {
            if (sys.GetBehavior(i) is GravityBehavior p)
            {
                grav = p;
            }
        }

        Assert.NotNull(grav);
    }

    [Fact]
    public void ATreeRowsMenuAddsAModuleByTypeMovesOneDeletesItASystemRenamedInPlace()
    {
        using Bed bed = new Bed("scratch_particle_page_menu");
        // The root owns its nodes and lets them go with it (GuiFixtures' shape).
        SceneRoot root = new SceneRoot(new GUIContext());
        root.Size = new Float2(1200.0f, 800.0f);
        root.AddChild(bed.Page.Content);
        Node owner = bed.Page.Content;

        // A module's: Move Down, one step, still chosen where it went.
        bed.Page.ShowRowMenu(new ParticleTreeRow(ParticleRowKind.Initializer, 0, 0), owner,
            new Float2(40.0f, 80.0f));
        Assert.NotNull(bed.Page.RowMenu);
        MenuItem? down = ItemOf(bed.Page.RowMenu, "Move Down");
        Assert.NotNull(down);
        Assert.True(down.HandleActivate());
        Assert.Equal(
            "Sparks\n  Emitter\n  Initializers\n    Velocity\n    Lifetime\n    Size\n    Color"
            + "\n  Behaviors\n    Gravity\n  Sub-emitters",
            bed.Page.Tree());
        bed.Page.Commands.Undo();
        Assert.Contains("Initializers\n    Lifetime\n    Velocity", bed.Page.Tree());
        Assert.False(bed.Page.MoveModule(new ParticleTreeRow(ParticleRowKind.Initializer, 0, 0), -1),
            "the first goes no higher");

        // A folder's: its modules by type; one added at the end, chosen.
        bed.Page.ShowRowMenu(new ParticleTreeRow(ParticleRowKind.Behaviors, 0, -1), owner,
            new Float2(40.0f, 80.0f));
        Assert.NotNull(bed.Page.RowMenu);
        MenuItem? add = ItemOf(bed.Page.RowMenu, "Add Size over Lifetime");
        Assert.NotNull(add);
        Assert.True(add.HandleActivate());
        Assert.Equal(2, bed.Effect.GetSystem(0)!.BehaviorCount);
        Assert.IsType<SizeOverLifetimeBehavior>(bed.Effect.GetSystem(0)!.GetBehavior(1));

        // Delete on a module's menu.
        bed.Page.ShowRowMenu(new ParticleTreeRow(ParticleRowKind.Behavior, 0, 1), owner,
            new Float2(40.0f, 80.0f));
        Assert.NotNull(bed.Page.RowMenu);
        MenuItem? remove = ItemOf(bed.Page.RowMenu, "Delete");
        Assert.NotNull(remove);
        Assert.True(remove.HandleActivate());
        Assert.Equal(1, bed.Effect.GetSystem(0)!.BehaviorCount);

        // A system's: Delete off while it is the only one; renamed in place, one step.
        bed.Page.ShowRowMenu(new ParticleTreeRow(ParticleRowKind.System, 0, -1), owner,
            new Float2(40.0f, 80.0f));
        Assert.NotNull(bed.Page.RowMenu);
        MenuItem? deleteSystem = ItemOf(bed.Page.RowMenu, "Delete System");
        Assert.NotNull(deleteSystem);
        Assert.False(deleteSystem.Enabled);
        bed.Page.RowMenu!.Close();
        Assert.True(bed.Page.BeginRename(0));
        Assert.True(bed.Page.RenameSystem(0, "Embers"));
        Assert.Equal("Embers", bed.Effect.GetSystem(0)!.Name);
        Assert.Contains("Embers\n", bed.Page.Tree());
        bed.Page.Commands.Undo();
        Assert.Equal("Sparks", bed.Effect.GetSystem(0)!.Name);

        root.RemoveChild(bed.Page.Content);
    }

    [Fact]
    public void TheCreatorSeedsAnEffectUnderParticleEffects()
    {
        ParticleModules.RegisterModules();
        ParticlesPipeline.RegisterAll();
        string dir = CorePath.Join(FileSystem.CurrentDirectory,
            "scratch_editor_particle_creator_test");
        _ = FileSystem.RemoveDirectoryRecursive(dir);
        Assert.True(EditorProject.Create(dir, "P").IsOk);

        using (EditorProject? project = EditorProject.Open(dir))
        {
            Assert.NotNull(project);
            Assert.Null(Creator().Create(null, null, null));

            Instance? first = Creator().Create(null, project.SourceDb.RootGroup, null);
            Assert.NotNull(first);
            Assert.Equal("ParticleEffects/ParticleEffect", first.GetPath());
            Assert.True(AssetTypeNames.Matches(first.TypeName, "ParticleEffectAsset"));

            ParticleEffectAsset? asset = first.ReadObject() as ParticleEffectAsset;
            Assert.NotNull(asset);
            Assert.Equal(1, asset.Effect.SystemCount);
            Assert.Equal(4, asset.Effect.GetSystem(0)!.InitializerCount);

            Instance? second = Creator().Create(null, project.SourceDb.RootGroup, null);
            Assert.NotNull(second);
            Assert.Equal("ParticleEffects/ParticleEffect.2", second.GetPath());
        }

        _ = FileSystem.RemoveDirectoryRecursive(dir);
    }

    /// The domain's "Particle Effect" creator, as File > New runs it.
    private static AssetCreator Creator()
    {
        AssetCreatorRegistry creators = new AssetCreatorRegistry();
        ParticleCreators.Register(creators);
        return creators.FindByLabel("Particle Effect")!;
    }

    private static MenuItem? ItemOf(Node? menu, string text)
    {
        if (menu == null)
        {
            return null;
        }

        for (int i = 0; i < menu.ChildCount; i++)
        {
            Node node = menu.GetChildAt(i)!;
            if ((node is MenuItem item) && (item.Text == text))
            {
                return item;
            }

            MenuItem? found = ItemOf(node, text);
            if (found != null)
            {
                return found;
            }
        }

        return null;
    }

    /// Markup under the data root or in a plugin's package, with the elements the editor's window
    /// registers.
    private static Node? LoadMarkup(string relative)
    {
        string data = DataRoot.FindDataRoot();
        Assert.NotEqual(string.Empty, data);

        // In Data/, or in the plugin's package that holds it, as a host's data mount reads it.
        string path = PluginPackages.FindSourceDataFile(
            System.IO.Path.GetDirectoryName(data) ?? string.Empty, relative);
        List<byte> bytes = [];
        Assert.True(FileSystem.ReadFile(path, bytes).IsOk, relative);

        ElementTypes.RegisterGuiElements();
        Toolkit.RegisterToolkitElements();
        MarkupLoader loader = new MarkupLoader(ElementSet.All());
        return loader.LoadFromString(System.Text.Encoding.UTF8.GetString([.. bytes]));
    }

    /// A scratch project holding one effect: "Sparks", the default system, renamed, open in the
    /// page. Each case takes its own folder, since xunit runs classes and cases in parallel.
    private sealed class Bed : IDisposable
    {
        private readonly string m_dir;

        internal Bed(string dir)
        {
            m_dir = dir;
            ParticleModules.RegisterModules();
            ParticlesPipeline.RegisterAll();
            _ = FileSystem.RemoveDirectoryRecursive(m_dir);
            Assert.True(EditorProject.Create(m_dir, "P").IsOk);

            EditorProject? project = EditorProject.Open(m_dir);
            Assert.NotNull(project);
            Project = project;
            Context.SetProject(Project);

            Instance? instance = Project.SourceDb.RootGroup.CreateInstance("Fountain",
                typeof(ParticleEffectAsset).FullName!);
            Assert.NotNull(instance);
            Asset = instance;

            ParticleEffectAsset asset = new ParticleEffectAsset();
            ParticleCreators.SeedDefaultEffect(asset.Effect);
            asset.Effect.GetSystem(0)!.Name = "Sparks";
            Assert.True(instance.WriteObject(asset).IsOk);

            Page = new ParticleEffectEditorPage(Context,
                new AssetPageServices { LoadMarkup = LoadMarkup }, instance);
            Assert.False(Page.LoadFailed);
        }

        internal EditorProject Project { get; }

        internal EditorContext Context { get; } = new EditorContext();

        internal ParticleEffectEditorPage Page { get; }

        /// The project's: the database owns it.
        internal Instance Asset { get; }

        internal ParticleEffect Effect => Page.Effect!;

        /// The row named `name` under `parent` of the system's rows, or null.
        internal PropertyInfo? Info(string parent, string name)
        {
            List<PropertyInfo> found = [];
            Page.SystemRows!.GetProperties(parent, found);
            foreach (PropertyInfo info in found)
            {
                if (info.Name == name)
                {
                    return info;
                }
            }

            return null;
        }

        internal void Edit(string path, Variant value)
        {
            IPropertySource source = Page.SystemRows!;
            source.BeginEdit(path);
            source.CommitEdit(path, new PropertyWrite(value));
        }

        public void Dispose()
        {
            Page.OnClose();
            Context.SetProject(null);
            Project.Dispose();
            _ = FileSystem.RemoveDirectoryRecursive(m_dir);
        }
    }
}
