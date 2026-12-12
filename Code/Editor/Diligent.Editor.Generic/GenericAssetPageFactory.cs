using System;
using Diligent.Content;
using Diligent.Editor.App;
using Diligent.Editor.Core;

namespace Diligent.Editor.Generic;

/// The fallback factory. Registered against `object`, the root every asset derives from, so
/// nearest-base dispatch lets every bespoke page, a concrete type at distance zero, win. A page
/// asks for its services when it is made (the window exists by then).
public sealed class GenericAssetPageFactory : IEditorPageFactory
{
    /// Borrowed: the editor's (or a test's), which outlives it.
    private readonly AssetPageServicesSource m_services;

    /// `services` is borrowed and outlives it.
    public GenericAssetPageFactory(AssetPageServicesSource services) => m_services = services;

    public Type PrimaryType => typeof(object);

    public EditorPage CreatePage(EditorContext context, Instance instance) =>
        new GenericAssetEditorPage(context, m_services.Make(), instance);

    /// Registers the fallback, replacing the hard "No editor registered" failure. `services` is
    /// borrowed: the editor's, or a test's, which outlives the context.
    public static void Register(EditorContext context, AssetPageServicesSource services)
    {
        ArgumentNullException.ThrowIfNull(context);
        _ = context.Pages.Register(new GenericAssetPageFactory(services));
    }
}
