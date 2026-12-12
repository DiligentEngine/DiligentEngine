using System;
using System.Collections;
using Sedulous.Core;
using Sedulous.Core.IO;
using Sedulous.Content;
using Sedulous.Graphics;
using Sedulous.Run;
using Sedulous.Runtime;
using Sedulous.Runtime.Client;
using Sedulous.Settings;
using Sedulous.Shell;
using Sedulous.Scene;
using Sedulous.Scene.Resource;
using Sedulous.Engine.Scene;
using Sedulous.Engine.Render; // LightComponent, InstanceMemberComponent
using Sedulous.Engine.Composition; // the full scene composition
using Sedulous.Engine.Physics;
using Sedulous.Engine.Behavior;
using Sedulous.Script.Resource;
using Sedulous.GUI;
using Sedulous.Editor.Core;
using Sedulous.Editor.Project;
using Sedulous.Editor.App;
using Sedulous.Editor.Scene;
using Sedulous.Editor.Camera;
using Sedulous.Editor.ViewportTools;
using Sedulous.Render; // DebugDraw
using Sedulous.PropertyAnimation;
using Sedulous.PropertyAnimation.Pipeline;
using Sedulous.Editor.PropertyAnimation;
using Sedulous.Engine.Animation; // PropertyAnimatorComponent (New Clip gives it the clip)
using Sedulous.Sequence.Resource; // SequenceResources (the track kinds)
using Sedulous.Sequence.Pipeline; // SequenceCreators
using Sedulous.Editor.Sequence; // the sequence panel
using Sedulous.Engine.Sequence; // SequenceComponent (Edit Sequence casts from it)

namespace Sedulous.Editor.Scene.Tests;

/// The scene page on the GUI, headless: a scratch project,
/// a runtime context with a scene subsystem and no renderer, the page's own markup. It opens its
/// scene into a scene of its own with the viewport in its pane; its bar's Save follows its own
/// page; a scene that did not load says so on the page and is not saved over; a prefab is marked
/// and refused a second root; Simulate locks the edits and gives the scene back; where the scene
/// was left (the camera, the selection, the panes, the overlays) comes back when it opens again.
/// And the parts: the panes' weights against the prefs' nested ratios, and a prefab's own instance
/// refused. And its hierarchy: the scene its top row, its entities nesting, what opens; the
/// selection both ways; the search; a rename; drops; the menus and the add button as the scene's
/// actions. And its inspector: nothing selected says so; an entity's head and sections;
/// Add Component; a transform's and a component's edits, each one undo step; several entities
/// edited at once; a header's verbs; read only while the page simulates; an entity reference's
/// slot; a component's extras (a rigid body's notice, a zone's Bake); a behavior component's
/// behaviours; the scene's settings with the scene selected, the physics block's collision groups
/// and the level script's properties. And its bar's editing controls: the page's actions,
/// Select, the space's icon, Snap and its increments. Its HUD: the chips, the stats, the
/// view gizmo, the zoom readout and the tool's status. Its viewport tools: each an action, on the bar
/// by category, the active one's panel under the chips, moved, kept and put back. A reference set
/// in the inspector binds at once. Its scene's file changed outside the editor reloads a clean page
/// and warns a dirty one; deleted, the page stays and its save writes the file back; its own save
/// is never taken for an outside change, and a prefab's reloads its loaded prefab.
class ScenePageTests
{
	/// A host whose subsystem manager has the scene and script subsystems and nothing else: no
	/// renderer, no window.
	class SceneHost : IApplicationHost
	{
		public SubsystemManager Subsystems { get; } = new .() ~ delete _;

		public this()
		{
			// The engine's full composition, so a scene's entities take its components.
			Subsystems.AddSubsystem<SceneSubsystem>().SetComposition(EngineSceneComposition.Build());
			Subsystems.AddSubsystem<BehaviorSubsystem>(); // binds a scene's behaviours to its run's host
			Subsystems.Startup();
		}

		public ~this()
		{
			Subsystems.Shutdown();
		}

		public IShell Shell => null;
		public GraphicsDevice Graphics => null;
		public RenderWindow MainRenderWindow => null;

		public RenderWindow OpenWindow(WindowSettings windowSettings, RenderWindowDesc renderDesc) => null;
		public void CloseWindow(RenderWindow window) {}
		public void RequestExit(int code = 0) {}
	}

	/// The repository's Data, found up from the working directory.
	static bool DataRoot(String outPath)
	{
		var dir = GetCurrentDirectory(.. scope .());
		for (int i < 8)
		{
			let data = PathJoin(dir, "Data", .. scope .());
			if (DirectoryExists(PathJoin(data, "Editor", .. scope .())))
			{
				outPath.Set(data);
				return true;
			}
			let parent = PathParent(dir, .. scope .());
			if (parent == dir)
				break;
			dir.Set(parent);
		}
		return false;
	}

	/// Markup under the data root: a node with one reference, the caller's.
	static Node LoadMarkup(StringView relative)
	{
		let data = scope String();
		Test.Assert(DataRoot(data));
		let text = scope String();
		Test.Assert(System.IO.File.ReadAllText(PathJoin(data, relative, .. scope .()), text) case .Ok);
		RegisterGuiElements();
		RegisterToolkitElements();
		let elements = ElementSet.All();
		defer delete elements;
		let loader = scope MarkupLoader(elements);
		return loader.LoadFromString(text);
	}

	static T FindId<T>(Node node, StringView id) where T : Node
	{
		if (let widget = node as UIWidget)
		{
			if (widget.Id == id)
				return node as T;
		}
		for (int i < node.ChildCount)
		{
			if (let found = FindId<T>(node.GetChildAt(i), id))
				return found;
		}
		return null;
	}

	/// A project with a scene ("Level", a Crate in it), a prefab ("Barrel") and a scene whose
	/// source is not a scene ("Broken").
	class Bed
	{
		public String Dir = PathJoin(GetCurrentDirectory(.. scope .()), "scratch_scene_page_project", .. new .()) ~ delete _;
		public EditorProject Project ~ delete _;
		/// The project's editor settings.
		public Settings Store = new .() ~ delete _;
		public EditorContext Context = new .() ~ delete _;
		public SceneHost Host = new .() ~ delete _;
		public Instance Level;
		public Instance Barrel;
		public Instance Broken;
		public Guid Crate;
		public const String cJunk = "this is not a scene";

		public this()
		{
			RemoveDirectoryRecursive(Dir);
			Test.Assert(EditorProject.Create(Dir, "P") case .Ok);
			Project = EditorProject.Open(Dir);
			Test.Assert(Project != null);
			Context.SetProject(Project);
			SceneResources.RegisterAll();
			SceneEditorSerializables.RegisterAll();
			Context.ProjectEditorSettings = Store;
			SceneActions.Register(Context);
			// The bar's Save, Undo and Redo, as the editor registers them.
			let file = new FileActions();
			file.Save = new (page) => { page.Save().IgnoreError(); };
			EditorAppActions.RegisterFileActions(Context.Actions, file);
			EditorAppActions.RegisterEditActions(Context.Actions, new EditActions());
			let top = Project.SourceDb.RootGroup;
			Level = top.CreateInstance("Level", typeof(SceneDocument).GetFullName(.. scope .()));
			Barrel = top.CreateInstance("Barrel", typeof(PrefabDocument).GetFullName(.. scope .()));
			Broken = top.CreateInstance("Broken", typeof(SceneDocument).GetFullName(.. scope .()));
			Test.Assert((Level != null) && (Barrel != null) && (Broken != null));
			{
				let authored = scope Sedulous.Scene.Scene("authored");
				let e = authored.CreateEntity("Crate");
				Crate = authored.GetEntityId(e);
				Test.Assert(SceneStorage.SaveScene(authored, Level) case .Ok);
			}
			Test.Assert(Broken.WriteData("scene", Span<uint8>((uint8*)cJunk.Ptr, cJunk.Length), .Text) case .Ok);
		}

		public ~this()
		{
			Context.ProjectEditorSettings = null;
			Context.SetProject(null);
			DeleteAndNullify!(Project);
			RemoveDirectoryRecursive(Dir);
		}

		/// The page over `instance`; the caller's.
		/// What the page last asked its picker to show; the bed's.
		public PickerRequest Picked = null ~ delete _;

		public SceneEditorPage Open(Instance instance, RunRegistry runs = null)
		{
			let services = new SceneEditorPageServices();
			services.Host = Host;
			services.Runs = runs;
			services.LoadMarkup = new (path) => LoadMarkup(path);
			services.Pick = new [=this] (request) =>
				{
					delete Picked;
					Picked = request;
				};
			return new SceneEditorPage(Context, services, instance);
		}
	}

	/// The page laid out in a GUI of its own under the editor's sheet, for its hierarchy's rows to
	/// be pressed where they show.
	class Shown
	{
		public SceneRoot Root;
		private Node mContent;
		private EditorResources mResources ~ delete _;
		private StyleManager mStyles ~ delete _;

		public this(SceneEditorPage page)
		{
			let data = scope String();
			Test.Assert(DataRoot(data));
			mResources = new .(data, EditorWindow.cEditorFolder); // the editor's folder alone, as the window watches
			let look = scope EditorLook();
			look.Density.Set("default");
			let text = EditorWindow.SheetFor(mResources, look, .. scope String());
			let sheet = scope StyleSheet();
			CSSParser.Parse(text, EditorWindow.cSheetPath, sheet);
			mStyles = new .(sheet);
			mStyles.ResourceProvider = mResources;
			let context = new GUIContext();
			Root = new SceneRoot(context);
			context.ReleaseRef(); // the root's keeps it
			Root.Size = .(1200.0f, 700.0f);
			mContent = page.Content;
			Root.AddChild(mContent);
			mStyles.ApplyTree(Root);
			Root.UpdateLayout();
		}

		/// The sheet over the tree again, for nodes added after it was applied.
		public void Restyle() => mStyles.ApplyTree(Root);

		public ~this()
		{
			Root.RemoveChild(mContent);
			Root.ReleaseRef();
		}

		/// A press and release in the middle of `node`.
		public void Click(Node node)
		{
			Root.UpdateLayout();
			let bounds = node.ScreenBounds;
			let at = Float2(bounds.X + bounds.Width * 0.5f, bounds.Y + bounds.Height * 0.5f);
			Root.EventDispatcher.InjectMouseMove(at);
			Root.EventDispatcher.InjectMouseDown(at, .Left);
			Root.EventDispatcher.InjectMouseUp(at, .Left);
		}

		/// A press and release in the middle of the row showing `item`.
		public void Click(TreeView tree, int32 item, uint32 modifiers = 0)
		{
			Root.UpdateLayout();
			let row = tree.RowForItem(item);
			Test.Assert(row != null, "realised");
			let bounds = row.ScreenBounds;
			let at = Float2(bounds.X + bounds.Width * 0.5f, bounds.Y + bounds.Height * 0.5f);
			Root.EventDispatcher.InjectMouseMove(at);
			Root.EventDispatcher.InjectMouseDown(at, .Left, modifiers);
			Root.EventDispatcher.InjectMouseUp(at, .Left, modifiers);
		}

		/// A key pressed on what has the focus.
		public void Key(Sedulous.GUI.KeyCode key) => Root.EventDispatcher.InjectKeyDown((uint32)key);

		private Float2 mHeld;

		/// Presses row `item`, drags it past the threshold and over row `onto` at `down` of its
		/// height (0 its top edge, 0.5 its middle), and leaves it held there for the test to look
		/// at before Release.
		public void Drag(TreeView tree, int32 item, int32 onto, float down)
		{
			Root.UpdateLayout();
			let from = tree.RowForItem(item);
			let to = tree.RowForItem(onto);
			Test.Assert((from != null) && (to != null), "realised");
			let a = from.ScreenBounds;
			let b = to.ScreenBounds;
			let press = Float2(a.X + a.Width * 0.5f, a.Y + a.Height * 0.5f);
			mHeld = Float2(b.X + b.Width * 0.5f, b.Y + b.Height * down);
			Root.EventDispatcher.InjectMouseMove(press);
			Root.EventDispatcher.InjectMouseDown(press, .Left);
			Root.EventDispatcher.InjectMouseMove(.(press.X + 12.0f, press.Y + 4.0f));
			Root.EventDispatcher.InjectMouseMove(mHeld);
		}

		public void Release() => Root.EventDispatcher.InjectMouseUp(mHeld, .Left);
	}

	/// The scene's light on `entity`.
	static LightComponent* LightOf(SceneEditorPage page, Guid entity)
	{
		let manager = page.EditContext.FindManager(typeof(LightComponent));
		Test.Assert(manager != null);
		return (LightComponent*)manager.GetComponentAddress(page.ScenePtr.FindEntity(entity));
	}

	// A mesh for any instance: what the inspector's mesh slot binds to.
	class AnyMesh : Sedulous.Resource.IResourceFactory
	{
		public uint64 ProductTypeId => Sedulous.Resource.ResourceManager.ProductTypeIdOf<Sedulous.Geometry.StaticMesh>();
		public Type CookedType => typeof(Sedulous.Geometry.StaticMesh);
		public Object Create(Sedulous.Resource.ResourceManager manager, Instance instance) => new Sedulous.Geometry.StaticMesh();
	}

	[Test]
	public static void InspectorAReferenceSetInTheGridBindsAtOnceItsUndoLetsItGo()
	{
		let bed = scope Bed();
		let factory = scope AnyMesh();
		let resources = scope Sedulous.Resource.ResourceManager(bed.Project.SourceDb);
		resources.AddFactory(factory);
		bed.Context.Resources = resources;
		defer { bed.Context.Resources = null; }
		let rock = bed.Project.SourceDb.RootGroup.CreateInstance("Rock", typeof(SceneDocument).GetFullName(.. scope .()));
		Test.Assert(rock != null);
		let page = bed.Open(bed.Level);
		defer delete page;
		let inspector = page.Inspector;
		page.EditContext.AddComponent(bed.Crate, typeof(MeshComponent));
		page.EditContext.EntitySelection.Set(bed.Crate);
		page.OnUpdate(bed.Host, 1.0f / 60.0f);
		let meshes = page.ScenePtr.GetSystem<MeshComponentManager>();
		Test.Assert(meshes != null);
		MeshComponent* Mesh() => meshes.Get(page.ScenePtr.FindEntity(bed.Crate));
		Test.Assert(Mesh().Mesh.Get == null);

		let path = inspector.PathOf("Mesh", "Mesh", .. scope String());
		Test.Assert(!path.IsEmpty);
		let id = rock.Id.ToString(.. scope String());
		inspector.Sections.BeginEdit(path);
		inspector.Sections.CommitEdit(path, PropertyWrite(Sedulous.GUI.Variant(id)));
		Test.Assert(Mesh().Mesh.Id == rock.Id);
		Test.Assert(Mesh().Mesh.Get != null); // bound now: it draws without a reopen
		page.Commands.Undo();
		Test.Assert(Mesh().Mesh.Id.IsNil);
		Test.Assert(Mesh().Mesh.Get == null); // and let go on undo
		page.OnClose();
	}

	[Test]
	public static void InspectorAddComponentsPickerListsEachComponentByItsDisplayNameUnderItsCategoryTheCategoriesTogether()
	{
		let bed = scope Bed();
		let page = bed.Open(bed.Level);
		defer delete page;
		page.EditContext.EntitySelection.Set(bed.Crate);
		page.OnUpdate(bed.Host, 1.0f / 60.0f);
		page.Inspector.OpenAddComponent();
		Test.Assert((bed.Picked != null) && !bed.Picked.Items.IsEmpty);
		let items = bed.Picked.Items;
		PickerItem light = null;
		for (let item in items)
		{
			if (item.Key == "LightComponent")
				light = item;
		}
		Test.Assert(light != null);
		Test.Assert(light.Name == "Light"); // its display name, not its type's name
		Test.Assert(light.Section == "Rendering"); // its category
		Test.Assert(!light.Description.IsEmpty); // its description, for the foot while lit
		Test.Assert(light.Detail.IsEmpty); // not on its row, where a sentence overran the name
		// Each category's rows together, so a section shows once.
		for (int i = 2; i < items.Count; i++)
		{
			if (items[i].Section == items[i - 1].Section)
				continue;
			for (int j = 0; j + 1 < i; j++)
				Test.Assert(items[j].Section != items[i].Section);
		}
		page.OnClose();
	}

	// The first `T` in `node`'s tree, itself first.
	static T FirstOf<T>(Node node) where T : Node
	{
		// One return: with T as Node itself the node always matches, and an early return would
		// leave the loop unreachable in that instance.
		T found = node as T;
		for (int i = 0; (found == null) && (i < node.ChildCount); i++)
			found = FirstOf<T>(node.GetChildAt(i));
		return found;
	}

	[Test]
	public static void InspectorAValueTypedIntoTheGridStaysFramesOnNotPutBack()
	{
		let bed = scope Bed();
		let page = bed.Open(bed.Level);
		defer delete page;
		let inspector = page.Inspector;
		let shown = scope Shown(page);
		page.EditContext.AddComponent(bed.Crate, typeof(LightComponent));
		page.EditContext.EntitySelection.Set(bed.Crate);
		page.OnUpdate(bed.Host, 1.0f / 60.0f);
		shown.Restyle();
		shown.Root.UpdateLayout();

		let grid = inspector.Grid;
		Test.Assert(grid != null);
		let path = inspector.PathOf("Light", "Intensity", .. scope String());
		let item = grid.FindRow(path);
		Test.Assert(item >= 0);
		grid.ScrollToItem(item);
		shown.Root.UpdateLayout();
		let row = grid.RowForItem(item);
		Test.Assert(row != null);
		let field = FirstOf<NumberField>(row);
		Test.Assert(field != null);

		// Typed: click into it, select all, type, Return; then frames go by.
		let d = shown.Root.EventDispatcher;
		let bounds = field.ScreenBounds;
		let at = Float2(bounds.X + bounds.Width * 0.5f, bounds.Y + bounds.Height * 0.5f);
		d.InjectMouseMove(at);
		d.InjectMouseDown(at, .Left);
		d.InjectMouseUp(at, .Left);
		page.OnUpdate(bed.Host, 1.0f / 60.0f);
		d.InjectKeyDown((uint32)Sedulous.GUI.KeyCode.A, KeyModCtrl);
		d.InjectText("7.5");
		page.OnUpdate(bed.Host, 1.0f / 60.0f);
		d.InjectKeyDown((uint32)Sedulous.GUI.KeyCode.Return);
		for (int i < 5)
		{
			page.OnUpdate(bed.Host, 1.0f / 60.0f);
			shown.Root.UpdateLayout();
		}
		Test.Assert(LightOf(page, bed.Crate).Intensity == 7.5f);
		page.OnClose();
	}

	[Test]
	public static void CameraPreviewTheSelectedCamerasViewTitledWithItsNameAtItsAspectAPinKeepsItAStalePinClears()
	{
		let bed = scope Bed();
		let page = bed.Open(bed.Level);
		defer delete page;
		let preview = page.CameraPreview;
		Test.Assert(preview != null);
		page.OnUpdate(bed.Host, 1.0f / 60.0f);
		Test.Assert(!preview.IsShown, "no camera selected");

		// A camera selected: shown, titled with it, at its aspect.
		let eye = page.EditContext.CreateEntity("Eye");
		page.EditContext.EntitySelection.Set(eye);
		page.OnUpdate(bed.Host, 1.0f / 60.0f);
		Test.Assert(page.Inspector.AddComponent("CameraComponent"));
		page.OnUpdate(bed.Host, 1.0f / 60.0f);
		Test.Assert(preview.IsShown);
		Test.Assert(preview.Target == eye);
		Test.Assert(preview.Title == "Eye");
		Test.Assert(preview.PictureSize.X == SceneCameraPreview.cPictureWidth);
		Test.Assert(preview.PictureSize.Y == 109.0f, "16:9");
		let scene = page.ScenePtr;
		let cameras = scene.GetSystem<CameraComponentManager>();
		Test.Assert(cameras != null);
		cameras.Get(scene.FindEntity(eye)).Aspect = 1.0f;
		page.OnUpdate(bed.Host, 1.0f / 60.0f);
		Test.Assert(preview.PictureSize.Y == SceneCameraPreview.cPictureWidth, "square");

		// Another entity selected: hidden, unless the camera is pinned.
		page.EditContext.EntitySelection.Set(bed.Crate);
		page.OnUpdate(bed.Host, 1.0f / 60.0f);
		Test.Assert(!preview.IsShown);
		page.EditContext.EntitySelection.Set(eye);
		page.OnUpdate(bed.Host, 1.0f / 60.0f);
		preview.TogglePin();
		Test.Assert(preview.Pinned == eye);
		page.EditContext.EntitySelection.Set(bed.Crate);
		page.OnUpdate(bed.Host, 1.0f / 60.0f);
		Test.Assert(preview.IsShown);
		Test.Assert(preview.Target == eye);
		preview.TogglePin(); // unpinned: the selection's again
		Test.Assert(preview.Pinned.IsNil);
		Test.Assert(!preview.IsShown);
		page.EditContext.EntitySelection.Set(eye);
		page.OnUpdate(bed.Host, 1.0f / 60.0f);
		preview.TogglePin();

		// The pinned camera deleted: the pin clears and the preview goes.
		page.EditContext.DestroyEntity(eye);
		page.OnUpdate(bed.Host, 1.0f / 60.0f);
		Test.Assert(preview.Pinned.IsNil);
		Test.Assert(!preview.IsShown);
		page.OnClose();
	}

	/// A gizmo for a component a plugin owns.
	private class PluginGizmo : IGizmoRenderer
	{
		public Type ComponentType => typeof(PluginGizmo);
		public void Draw(void* component, EntityHandle owner, GizmoContext ctx) {}
	}

	private static void AddPluginGizmo(GizmoRendererRegistry registry)
	{
		registry.Register(new PluginGizmo());
	}

	/// A scene page opened while a plugin's gizmo provider is registered draws its gizmos beside
	/// the built-in ones; one opened after it is removed does not.
	[Test]
	public static void AScenePageDrawsTheGizmosAPluginProvides()
	{
		let bed = scope Bed();
		GizmoRendererProviders.Register(=> AddPluginGizmo);
		let page = bed.Open(bed.Level);
		GizmoRendererProviders.Unregister(=> AddPluginGizmo);
		Test.Assert(page.ComponentGizmos.Find(typeof(PluginGizmo)) != null);
		Test.Assert(page.ComponentGizmos.Find(typeof(LightComponent)) != null, "and the built-in ones");
		page.OnClose();
		delete page;
		let later = bed.Open(bed.Level);
		defer delete later;
		Test.Assert(later.ComponentGizmos.Find(typeof(PluginGizmo)) == null);
		later.OnClose();
	}

	[Test]
	public static void SceneBarSimulatePauseAndStopAreThePagesActionsItsStateNamedBesideThemWhileItRuns()
	{
		let bed = scope Bed();
		let page = bed.Open(bed.Level);
		defer delete page;
		let shown = scope Shown(page);
		let bar = page.Bar;
		Test.Assert(bar != null);
		page.OnUpdate(bed.Host, 1.0f / 60.0f);
		let simulate = FindId<ButtonBase>(page.Content, "scene-simulate");
		let pause = FindId<ButtonBase>(page.Content, "scene-pause");
		let stop = FindId<ButtonBase>(page.Content, "scene-stop");
		Test.Assert((simulate != null) && (pause != null) && (stop != null));
		Test.Assert(simulate.TooltipText.StartsWith("Simulate"));
		Test.Assert(simulate.Enabled);
		Test.Assert(!pause.Enabled);
		Test.Assert(!stop.Enabled);
		Test.Assert(bar.State.IsEmpty);
		// Stopped, the label says nothing and has no colour, but is never hidden: the toolbar sets
		// its items' visibility itself, and would show a hidden one again on its next layout.
		let state = FindId<Label>(page.Content, "scene-simulate-state");
		Test.Assert((state != null) && state.Visible && !state.HasClass("playing"));
		// The buttons are centred beside the state: it keeps its place and one width whatever it
		// says, so they never move as the scene starts, pauses or stops.
		float PauseAt()
		{
			shown.Root.UpdateLayout();
			return pause.ScreenBounds.X;
		}
		let resting = PauseAt();

		shown.Click(simulate);
		page.OnUpdate(bed.Host, 1.0f / 60.0f);
		Test.Assert(page.IsSimulating);
		Test.Assert(bar.State == "Simulating");
		Test.Assert(!simulate.Enabled);
		Test.Assert(stop.Enabled);
		Test.Assert(Math.Abs(PauseAt() - resting) < 1e-3f);
		shown.Click(pause);
		page.OnUpdate(bed.Host, 1.0f / 60.0f);
		Test.Assert(page.IsPaused);
		Test.Assert(bar.State == "Paused");
		Test.Assert(pause.Checked);
		Test.Assert(Math.Abs(PauseAt() - resting) < 1e-3f);
		shown.Click(stop);
		page.OnUpdate(bed.Host, 1.0f / 60.0f);
		Test.Assert(!page.IsSimulating);
		Test.Assert(bar.State.IsEmpty);
		Test.Assert(state.Visible && !state.HasClass("paused") && !state.HasClass("playing"));
		Test.Assert(Math.Abs(PauseAt() - resting) < 1e-3f);
		page.OnClose();
	}

	/// A keyboard holding the key it is given.
	private class HeldKeys : IKeyboard
	{
		public Sedulous.Shell.KeyCode Held = .Unknown;
		public bool IsKeyDown(Sedulous.Shell.KeyCode key) => key == Held;
		public bool IsKeyPressed(Sedulous.Shell.KeyCode key) => false;
		public bool IsKeyReleased(Sedulous.Shell.KeyCode key) => false;
		public KeyModifiers Modifiers => .None;
	}

	[Test]
	public static void ShiftIsReadWithThePointerSoABrushsShiftWheelWorksWhileItsPanelHasTheKeys()
	{
		let device = scope HeldKeys();
		device.Held = .LeftShift;
		let focusedUp = scope HeldKeys(); // the view focused, Shift not held
		// The view focused: its own keyboard says.
		Test.Assert(SceneViewport.ShiftHeldOver(device, device, false));
		Test.Assert(!SceneViewport.ShiftHeldOver(focusedUp, device, true));
		// Not focused (the brush's panel has the keys): the device's Shift while the pointer is over it.
		Test.Assert(SceneViewport.ShiftHeldOver(null, device, true));
		Test.Assert(!SceneViewport.ShiftHeldOver(null, device, false)); // the pointer elsewhere
		device.Held = .RightShift;
		Test.Assert(SceneViewport.ShiftHeldOver(null, device, true));
		Test.Assert(!SceneViewport.ShiftHeldOver(null, null, true));
	}

	/// The add groups were never locked, and consecutive groups of one type coalesce: add X then add
	/// Y was one step, and Undo took both away.
	[Test]
	public static void TwoComponentsAddedOneAfterTheOtherAreTwoUndoSteps()
	{
		let bed = scope Bed();
		let page = bed.Open(bed.Level);
		defer delete page;
		let inspector = page.Inspector;
		page.EditContext.EntitySelection.Set(bed.Crate);
		page.OnUpdate(bed.Host, 1.0f / 60.0f);
		let names = scope List<String>();
		defer { ClearAndDeleteItems!(names); }
		inspector.AddableComponents(names);
		String other = null;
		for (let name in names)
		{
			if ((other == null) && (name != "LightComponent"))
				other = name;
		}
		Test.Assert(other != null);
		Test.Assert(inspector.AddComponent("LightComponent"));
		Test.Assert(inspector.AddComponent(other));
		page.OnUpdate(bed.Host, 1.0f / 60.0f);
		let both = inspector.SectionTitles(.. scope .());
		page.Commands.Undo();
		page.OnUpdate(bed.Host, 1.0f / 60.0f);
		let after = inspector.SectionTitles(.. scope .());
		Test.Assert(after.Contains("Light"), after);
		Test.Assert(after.Length < both.Length, scope $"'{after}' after '{both}'");
		page.OnClose();
	}

	private static EntityHandle Named(Sedulous.Scene.Scene scene, StringView name)
	{
		var found = EntityHandle.Invalid;
		scene.ForEachEntity(scope [&] (e) => { if (scene.GetEntityName(e) == name) found = e; });
		return found;
	}

	/// Both wrote around the command stack: Revert could not be undone, and Apply left the page clean
	/// though its scene had changed.
	[Test]
	public static void PrefabRevertAndApplyAreOneUndoStepEachAndApplyLeavesThePageDirty()
	{
		let bed = scope Bed();
		let page = bed.Open(bed.Level);
		defer delete page;
		let edit = page.EditContext;
		let scene = page.ScenePtr;
		let boxEntity = edit.CreateEntity("Box");
		edit.CreateEntity("Lid", boxEntity);
		let services = new PrefabFlowServices();
		services.Context = bed.Context;
		services.Edit = edit;
		let level = bed.Level.Id;
		services.PageAsset = new () => level;
		services.Later = new (work) => { work(); delete work; };
		services.Confirm = new (title, text, verb, yes) => { yes(); delete yes; };
		let flows = scope PrefabFlows(services);
		flows.CreateFromEntity(boxEntity);
		var root = Guid();
		var prefabId = Guid();
		scene.ForEachPrefabInstance(scope [&] (state) => { root = state.RootEntityId; prefabId = state.PrefabId; });
		Test.Assert(!root.IsNil);
		Test.Assert(Named(scene, "Lid").IsAssigned);

		// An override: the lid moved.
		float LidX() => scene.GetLocalTransform(Named(scene, "Lid")).Position.X;
		var moved = scene.GetLocalTransform(Named(scene, "Lid"));
		moved.Position.X = 5.0f;
		edit.SetLocalTransform(scene.GetEntityId(Named(scene, "Lid")), moved);
		Test.Assert(Math.Abs(LidX() - 5.0f) < 1e-4f);

		flows.Revert(root);
		Test.Assert(Math.Abs(LidX()) < 1e-4f);
		page.Commands.Undo();
		Test.Assert(Math.Abs(LidX() - 5.0f) < 1e-4f, "the override is back");
		Test.Assert(scene.FindPrefabInstanceByRoot(root) != null);
		page.Commands.Redo();
		Test.Assert(Math.Abs(LidX()) < 1e-4f);
		page.Commands.Undo();

		// Apply: the prefab takes the moved lid; Undo writes the prefab as it was.
		let prefab = bed.Project.SourceDb.GetInstance(prefabId);
		Test.Assert(prefab != null);
		void Payload(String outText)
		{
			let stream = prefab.ReadData("scene");
			Test.Assert(stream != null);
			defer delete stream;
			let bytes = scope List<uint8>();
			PrefabFlows.ReadAll(stream, bytes);
			outText.Append(StringView((char8*)bytes.Ptr, bytes.Count));
		}
		let before = Payload(.. scope .());
		Test.Assert(page.Save() case .Ok);
		Test.Assert(!page.IsDirty);
		flows.Apply(root);
		Test.Assert(Payload(.. scope .()) != before);
		Test.Assert(page.IsDirty);
		Test.Assert(Math.Abs(LidX() - 5.0f) < 1e-4f);
		page.Commands.Undo();
		Test.Assert(Payload(.. scope .()) == before);
		Test.Assert(Math.Abs(LidX() - 5.0f) < 1e-4f, "the scene as it was: the override over the old prefab");
		Test.Assert(!page.IsDirty);
		page.Commands.Redo();
		Test.Assert(Payload(.. scope .()) != before);
		page.OnClose();
	}

	/// The scene's ambient as the page's scene has it.
	private static float Ambient(Sedulous.Scene.Scene scene)
	{
		let target = scope TrackTarget();
		TrackTargets.Resolve(scene, PropertyTargetSources.cSettings, "environment", "AmbientIntensity", target);
		return TrackTargets.Read(scene, target, .Invalid).Scalar;
	}

	/// A sequence keys the scene's settings on no part: offered with no part cast and labelled for
	/// the scene, keyed first with what the scene shows, posed, saved as it is, put back on close.
	[Test]
	public static void ASequenceKeysTheScenesSettingsOnNoPartPosedSavedAsItIsPutBackOnClose()
	{
		let bed = scope Bed();
		SequenceResources.RegisterAll();
		SequencePipeline.RegisterAll();
		let asset = SequenceCreators.CreateSequence(bed.Project.SourceDb.RootGroup, "Dusk");
		Test.Assert(asset != null);
		let page = bed.Open(bed.Level);
		defer delete page;
		let panel = page.SequencePanelView;
		Test.Assert(panel != null);
		page.SetSequencePanelShown(true);
		page.EditSequence(asset.Id, .Empty);
		let before = Ambient(page.ScenePtr);

		{
			let offers = scope List<SequenceTrackOffer>();
			defer { ClearAndDeleteItems!(offers); }
			panel.OfferedTracks(offers);
			SequenceTrackOffer ambient = null;
			for (let offer in offers)
			{
				if (offer.Property && (offer.Target.Source == PropertyTargetSources.cSettings) && (offer.Target.Target == "environment")
					&& (offer.Target.PropertyPath == "AmbientIntensity"))
					ambient = offer;
			}
			Test.Assert(ambient != null);
			Test.Assert(ambient.Binding == -1);
			Test.Assert(ambient.Label == "Scene: environment.AmbientIntensity");
			panel.AddTrack(ambient);
		}
		Test.Assert(panel.Document.Sequence.Tracks.Count == 1);
		Test.Assert(panel.Document.Sequence.Tracks[0].Binding == -1);
		// Its first key is what the scene shows; moving it poses the scene.
		Test.Assert(Math.Abs(panel.Document.Sequence.Tracks[0].KeyCurve(0).Keys[0].Value - before) < 1e-3f);
		panel.Document.Edit("test", scope [&] (s) => { s.Tracks[0].KeyCurve(0).Keys[0].Value = before + 2.0f; });
		page.OnUpdate(bed.Host, 1.0f / 60.0f);
		Test.Assert(Math.Abs(Ambient(page.ScenePtr) - (before + 2.0f)) < 1e-3f);

		// Saving writes the scene's settings as they are, not as posed.
		page.EditContext.CreateEntity("Barrel");
		Test.Assert(page.Save() case .Ok);
		{
			let stored = scope Sedulous.Scene.Scene("stored");
			let composition = EngineSceneComposition.Build();
			defer delete composition;
			composition.Instantiate(stored);
			Test.Assert(SceneStorage.LoadScene(bed.Level, stored) case .Ok);
			Test.Assert(Math.Abs(Ambient(stored) - before) < 1e-3f);
		}

		// Closing the panel puts the light back.
		Test.Assert(panel.RequestClose != null);
		panel.RequestClose();
		page.OnUpdate(bed.Host, 1.0f / 60.0f);
		Test.Assert(Math.Abs(Ambient(page.ScenePtr) - before) < 1e-3f);
		page.OnClose();
	}

	/// An entity's clip keys the scene's settings, posed and put back.
	[Test]
	public static void AnEntitysClipKeysTheScenesSettingsPosedAndPutBack()
	{
		let bed = scope Bed();
		PropertyAnimationPipeline.RegisterAll();
		let clip = PropertyAnimationCreators.CreateClip(bed.Project.SourceDb.RootGroup, "Flicker");
		Test.Assert(clip != null);
		let page = bed.Open(bed.Level);
		defer delete page;
		let panel = page.AnimationPanel;
		Test.Assert(panel != null);
		page.EditAnimationClip(clip.Id, bed.Crate);
		let before = Ambient(page.ScenePtr);
		{
			let offered = scope List<AnimatablePropertyInfo>();
			defer { ClearAndDeleteItems!(offered); }
			panel.OfferedTracks(offered);
			AnimatablePropertyInfo ambient = null;
			for (let seed in offered)
			{
				if ((seed.Source == PropertyTargetSources.cSettings) && (seed.Target == "environment") && (seed.PropertyPath == "AmbientIntensity"))
					ambient = seed;
			}
			Test.Assert(ambient != null);
			panel.AddTrack(ambient);
		}
		panel.Document.Edit("test", scope [&] (c) => { c.Tracks[0].Channels[0].Keys[0].Value = before + 1.5f; });
		page.OnUpdate(bed.Host, 1.0f / 60.0f);
		Test.Assert(Math.Abs(Ambient(page.ScenePtr) - (before + 1.5f)) < 1e-3f);

		page.SetAnimationPanelShown(false); // hiding the panel ends its preview
		page.OnUpdate(bed.Host, 1.0f / 60.0f);
		Test.Assert(Math.Abs(Ambient(page.ScenePtr) - before) < 1e-3f);
		page.OnClose();
	}
}
