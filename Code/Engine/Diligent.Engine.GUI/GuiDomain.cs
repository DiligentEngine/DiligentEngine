using Diligent.Engine.Domain;
using Diligent.Fonts.Resource;
using Diligent.GUI.Resources;
using Diligent.VG.Resource;

namespace Diligent.Engine.GUI;

/// The gui domain's declaration for the engine composition: its scene content, the resource
/// libraries it brings, beside the ui domain's while both live, and the catalog that describes its
/// three scene components. Built on first use, so no static initialisation order matters.
public static class GuiDomain
{
    private static DomainModule? s_module;

    public static DomainModule Module => s_module ??= new DomainModule(
        "gui",
        GuiScene.AddGuiSceneManagers,
        [
            // The documents and the sheets the components name.
            GuiResources.Module,

            // Vector images: what a sheet's icons are cooked from.
            VGResources.Module,

            FontResources.Module,
        ],
        GuiComponentReflection.RegisterAll);
}
