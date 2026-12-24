using System;
using Diligent.Content;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Shaders.Pipeline;

namespace Diligent.Editor.Shaders;

/// Opens a shader asset in the shader page; a page asks for its services when it is made.
public sealed class ShaderEditorPageFactory : IEditorPageFactory
{
    /// Borrowed: the editor's (or a test's), which outlives it.
    private readonly AssetPageServicesSource m_services;

    private readonly string m_shaderLibrary;

    /// `services` is borrowed and outlives it; `shaderLibrary`: the engine's Shaders/ folder under
    /// the data root.
    public ShaderEditorPageFactory(AssetPageServicesSource services, string shaderLibrary)
    {
        m_services = services;
        m_shaderLibrary = shaderLibrary;
    }

    public Type PrimaryType => typeof(ShaderAsset);

    /// The page reads the asset's fields by reflection; a factory is reached through the registry's
    /// interface, which cannot carry the attribute.
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Reaches ShaderEditorPage.ShaderEditorPage, which reflects; see open question 6. It cannot carry the annotation, and the editor and tools are not trimmed.")]
    public EditorPage CreatePage(EditorContext context, Instance instance) =>
        new ShaderEditorPage(context, m_services.Make(), instance, m_shaderLibrary);
}

/// The shader page's registration (from the editor's assembly). Its colours are the shared HLSL
/// definition's (Data/Editor/Code/hlsl.xml).
public static class ShaderEditor
{
    /// A page asks `services` (borrowed: the editor's, or a test's, which outlives the context) for
    /// its services when it is made; `shaderLibrary`: the engine's Shaders/ folder under the data
    /// root.
    public static void Register(EditorContext context, AssetPageServicesSource services,
        string shaderLibrary)
    {
        ArgumentNullException.ThrowIfNull(context);
        _ = context.Pages.Register(new ShaderEditorPageFactory(services, shaderLibrary));
    }
}
