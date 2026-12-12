using System;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Input.Pipeline;

namespace Diligent.Editor.Input;

/// The input editor's composition: the asset serializables and its page.
public static class InputEditor
{
    /// A page asks `services` (borrowed: the editor's, or a test's, which outlives the context) for
    /// its services when it is made (the window exists by then).
    public static void Register(EditorContext context, AssetPageServicesSource services)
    {
        ArgumentNullException.ThrowIfNull(context);

        InputPipeline.RegisterAll();
        _ = context.Pages.Register(new InputMapPageFactory(services));
    }
}
