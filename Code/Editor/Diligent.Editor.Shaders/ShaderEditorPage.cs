namespace Diligent.Editor.Shaders;

using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Engine.Render;
using Diligent.Geometry;
using Diligent.GUI;
using Diligent.Graphics;
using Diligent.Materials;
using Diligent.Materials.Pipeline;
using Diligent.Materials.Resource;
using Diligent.Runtime.Client;
using Diligent.Scenes;
using Diligent.Shaders;
using Diligent.Shaders.Pipeline;
using Diligent.Shaders.Resource;

/// A custom shader's page: its .hlsl on the GUI from its markup (Data/Editor/ShaderPage.xml), on
/// the code pages' base (the source file, the shared HLSL colours, one history, the problems list):
/// checked a moment after each edit (each stage's base variant), its file's errors on their lines
/// and an include's in the list; beside it a sphere drawn with the code being edited, its material
/// laid out by the properties block exactly as a cooked material is, over the asset's grid (its
/// name and entry points, each edit one undo step with the code's). While the code does not compile
/// the preview keeps the last version that did, and says so. Save writes the file and the asset and
/// recooks, which compiles every variant; the preview draws under a name of its own, so a scene
/// keeps the last cooked shader until then.
[System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA1001",
    Justification = "The compiler is let go in OnClose, which every page gets; the pages own no "
        + "IDisposable surface of their own.")]
public sealed class ShaderEditorPage : CodeAssetPage
{
    public const string MarkupPath = "Editor/ShaderPage.xml";

    private readonly string m_shaderLibrary;

    /// The preview's shader name, private to this page.
    private readonly string m_previewName;

    private readonly PreviewPane? m_pane;

    /// Borrowed: the markup's.
    private readonly Node? m_staleNote;

    /// The renderer's; borrowed, null without one (and once the page closed).
    private ShaderSystem? m_shaders;

    /// Reused by every check; null when DXC cannot load.
    private ShaderCompiler? m_compiler;

    /// The preview sphere entity, in the preview scene, BY ITS ID: a code reload restores the
    /// scene by rebuilding its entities, which keeps their ids and not their handles.
    private Guid m_sphereId;

    /// Its handle now, found by its id; invalid while there is none.
    private EntityHandle PreviewSphere =>
        PreviewScene?.FindEntity(m_sphereId) ?? EntityHandle.Invalid;

    /// Owned: runtime built, never an asset.
    private StaticMesh? m_previewMesh;

    /// Owned; the preview entity draws it directly.
    private Material? m_previewMaterial;

    private string m_kind = string.Empty;
    private int m_properties;

    /// The preview shows a version that compiled.
    private bool m_compiled;
    private bool m_stale;

    /// `shaderLibrary`: the engine's Shaders/ folder, the include path a check compiles with.
    public ShaderEditorPage(EditorContext context, AssetPageServices services, Instance instance,
        string shaderLibrary)
        : base(context, services, instance, typeof(ShaderAsset), MarkupPath)
    {
        ArgumentNullException.ThrowIfNull(instance);

        m_shaderLibrary = shaderLibrary;
        if (Services.Host != null)
        {
            RenderSubsystem? render = Services.Host.Subsystems.GetSubsystem<RenderSubsystem>();
            if (render != null)
            {
                m_shaders = render.Shaders;
            }
        }

        // A name of the page's own: the preview never replaces the cooked shader a scene draws.
        m_previewName = string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"editor.preview.{instance.Id}");

        if (Content != null)
        {
            m_pane = new PreviewPane(Content, Services, "shader.preview");
            m_pane.OnFrame = FramePreview;
            if (m_pane.Viewport != null)
            {
                // The scene's clock runs only while it simulates, and Time() reads it: a surface
                // that scrolls or a Vertex() that moves would stand still otherwise.
                m_pane.Viewport.Scene?.SetSimulationEnabled(true);
                m_pane.Viewport.Camera.Position = new Float3(0.0f, 0.9f, 2.6f);
                m_pane.Viewport.Camera.LookAt(new Float3(0.0f, 0.0f, 0.0f));
            }
        }

        m_staleNote = Find<Node>("shader-stale");
        BuildPreviewScene();

        // Checked at once: the page opens with the shader's state and its preview.
        OpenCode("hlsl");
    }

    // === For tests ===

    /// What the last check said the shader is ("Lit surface shader", "Low-level shader"), empty
    /// while it does not compile.
    public string Kind => m_kind;

    /// The properties block's count, as the last check that compiled read it.
    public int PropertyCount => m_properties;

    /// Whether the preview shows an older version than the code (the code does not compile).
    public bool PreviewStale => m_stale;

    public PreviewPane? Pane => m_pane;

    public Material? PreviewMaterial => m_previewMaterial;

    public string PreviewShaderName => m_previewName;

    private Scene? PreviewScene => m_pane?.Viewport?.Scene;

    public override void OnUpdate(IApplicationHost host, float dt)
    {
        base.OnUpdate(host, dt);
        m_pane?.Update(dt);
    }

    public override void OnRenderWindow(IApplicationHost host, ref FrameContext frame) =>
        m_pane?.Render(ref frame);

    public override void OnClose()
    {
        m_pane?.Close();
        RemovePreviewShader();

        // The editor's shutdown closes every page and then disposes the shader system: once
        // closed, the page does not reach the system again.
        m_shaders = null;

        // The Beef's destructor detached the preview and freed the compiler here; a C# page does it
        // where the page is let go.
        ClearPreviewOverrides();
        m_compiler?.Dispose();
        m_compiler = null;
    }

    protected override void CheckCode(string text, List<CodeProblem> outProblems)
    {
        ArgumentNullException.ThrowIfNull(outProblems);

        if (m_compiler == null)
        {
            m_compiler = new ShaderCompiler();
            if (m_compiler.Initialize().IsError)
            {
                m_compiler.Dispose();
                m_compiler = null;
            }
        }

        ShaderCheckOptions options = new ShaderCheckOptions();
        ShaderAsset? asset = ObjectAs<ShaderAsset>();
        if (asset != null)
        {
            options.VertexEntryPoint = asset.VertexEntryPoint;
            options.FragmentEntryPoint = asset.FragmentEntryPoint;
        }

        options.ShaderLibrary = m_shaderLibrary;
        options.Depth = ShaderCheckDepth.BaseVariants;
        options.Compiler = m_compiler;

        ShaderCheck check = new ShaderCheck();
        check.Run(text, SourceFileName, options);

        // This file's errors on their lines; an include's named by its file.
        foreach (ShaderDiagnostic d in check.Errors)
        {
            bool own = d.File == SourceFileName;
            outProblems.Add(new CodeProblem(CodeSeverity.Error, d.Message,
                own ? string.Empty : d.File,
                (d.Line > 0) ? d.Line - 1 : 0,
                (d.Column > 0) ? d.Column - 1 : 0,
                (d.Line > 0) && (d.Column > 0)));
        }

        if (check.IsOk)
        {
            m_kind = check.Surface switch
            {
                SurfaceModel.Lit => "Lit surface shader",
                SurfaceModel.Unlit => "Unlit surface shader",
                SurfaceModel.Distortion => "Distortion surface shader",
                _ => "Low-level shader",
            };

            m_properties = check.Block.Properties.Count;
            m_compiled = true;
            UpdatePreview(check);
        }
        else
        {
            m_kind = string.Empty;
        }

        // The preview keeps the last code that compiled, and says so while the code is not it.
        m_stale = !check.IsOk && m_compiled;
        if (m_staleNote != null)
        {
            m_staleNote.Displayed = m_stale;
        }

        if (m_pane != null)
        {
            if (m_compiled)
            {
                m_pane.Show();
            }
            else
            {
                m_pane.ShowEmpty("Nothing to preview yet", "It shows once the code compiles.");
            }
        }
    }

    /// An entry point changes what compiles.
    protected override void OnObjectChanged() => CheckNow();

    private void FramePreview() =>
        m_pane?.Viewport?.Frame(new Float3(0.0f, 0.0f, 0.0f), 1.0f);

    private void BuildPreviewScene()
    {
        Scene? scene = PreviewScene;
        if (scene == null)
        {
            return;
        }

        EntityHandle sphere = scene.CreateEntity("PreviewSphere");
        m_sphereId = scene.GetEntityId(sphere);
        m_previewMesh = Primitives.Sphere(1.0f, 48, 24);

        MeshComponentManager? meshes = scene.GetSystem<MeshComponentManager>();
        if (meshes != null)
        {
            ref MeshComponent mc = ref meshes.Add(sphere);

            // Runtime built, not an asset.
            mc.Mesh.SetDirect(m_previewMesh);
        }

        EntityHandle sun = scene.CreateEntity("Sun");
        Transform t = new Transform
        {
            Rotation = Quaternion.FromAxisAngle(new Float3(0, 1, 0), 0.35f)
                * Quaternion.FromAxisAngle(new Float3(1, 0, 0), -1.05f),
        };

        scene.SetLocalTransform(sun, t);

        LightComponentManager? lights = scene.GetSystem<LightComponentManager>();
        if (lights != null)
        {
            ref LightComponent light = ref lights.Add(sun);

            // A lone sphere has nothing to shadow.
            light.CastsShadows = false;
        }
    }

    private void UpdatePreview(ShaderCheck check)
    {
        Scene? scene = PreviewScene;
        if ((m_shaders == null) || (scene == null) || !PreviewSphere.IsAssigned)
        {
            return;
        }

        // The main program as the cook would ship it (a surface shader's forward program), under
        // the page's own name, with its entries and lattices.
        ShaderCheckProgram main = check.Programs[0];
        m_shaders.RegisterSource(m_previewName, ShaderStage.Vertex, main.Text,
            main.VertexEntryPoint, main.VertexMask);
        m_shaders.RegisterSource(m_previewName, ShaderStage.Fragment, main.Text,
            main.FragmentEntryPoint, main.FragmentMask);
        _ = m_shaders.InvalidateShader(m_previewName);

        // A material laid out by the block as a cooked material on this shader is, at its defaults.
        ShaderSource shader = new ShaderSource();
        shader.Name = m_previewName;
        shader.SetProperties(check.Block);

        MaterialSource authored = new MaterialSource();
        authored.Name = "preview";

        MaterialSource laidOut = new MaterialSource();
        MaterialShaderLayout.LayOut(authored, shader, laidOut);

        Material material = laidOut.ToMaterial(m_previewName);
        MeshComponentManager? meshes = scene.GetSystem<MeshComponentManager>();
        if ((meshes != null) && meshes.Has(PreviewSphere))
        {
            ref MeshComponent mc = ref meshes.Edit(PreviewSphere);
            mc.Materials?.Clear();
            mc.MaterialCache = null;
            mc.SetMaterial(material);
        }

        m_previewMaterial = material;
    }

    // The restore gave the preview sphere back without the mesh and material the page set on it
    // directly: both set again.
    public override void OnScenesRestored()
    {
        MeshComponentManager? meshes = PreviewScene?.GetSystem<MeshComponentManager>();
        if ((meshes == null) || !meshes.Has(PreviewSphere))
        {
            return;
        }

        ref MeshComponent mc = ref meshes.Edit(PreviewSphere);
        mc.Mesh.SetDirect(m_previewMesh);
        if (m_previewMaterial != null)
        {
            mc.SetMaterial(m_previewMaterial);
        }
    }

    /// The preview entity draws the page's mesh and material directly; detached before they go.
    private void ClearPreviewOverrides()
    {
        Scene? scene = PreviewScene;
        if ((scene == null) || !PreviewSphere.IsAssigned)
        {
            return;
        }

        MeshComponentManager? meshes = scene.GetSystem<MeshComponentManager>();
        if ((meshes != null) && meshes.Has(PreviewSphere))
        {
            ref MeshComponent mc = ref meshes.Edit(PreviewSphere);
            mc.Mesh.SetDirect(null);
            mc.Materials?.Clear();
            mc.MaterialCache = null;
        }
    }

    private void RemovePreviewShader()
    {
        if ((m_shaders != null) && (m_previewName.Length > 0))
        {
            m_shaders.RemoveSource(m_previewName);
            _ = m_shaders.InvalidateShader(m_previewName);
        }
    }
}
