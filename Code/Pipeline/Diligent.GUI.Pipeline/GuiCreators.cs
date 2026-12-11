using System;
using System.Text;
using Diligent.Content;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Pipeline.Core;

namespace Diligent.GUI.Pipeline;

/// The GUI's New Asset creators: a document and a style sheet, each a linked source file written
/// from starter text, as a script's is.
public static class GuiCreators
{
    public static void Register(AssetCreatorRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);

        _ = registry.Register(new AssetCreator("GUI Document", "GUI", typeof(GuiDocumentAsset),
            context => CreateWithStarterFile(context, "GuiDocument", ".xml",
                GuiPipeline.DocumentStarter, typeof(GuiDocumentAsset),
                new GuiDocumentAsset())));
        _ = registry.Register(new AssetCreator("GUI Style Sheet", "GUI",
            typeof(GuiStyleSheetAsset),
            context => CreateWithStarterFile(context, "GuiStyleSheet", ".css",
                GuiPipeline.StyleSheetStarter, typeof(GuiStyleSheetAsset),
                new GuiStyleSheetAsset())));
    }

    /// The starter text in the target group's folder under the sources, as the instance's name plus
    /// `suffix` (the next free name when another file has that one), and the asset pointing at it.
    /// Refused without a sources folder or for a name that is not one file name.
    ///
    /// The Beef made this generic to constrain the asset to an ISerializable Asset; here the
    /// parameter is an Asset, which already is one.
    private static Instance? CreateWithStarterFile(AssetCreationContext context, string baseName,
        string suffix, string starter, Type type, Asset asset)
    {
        Group? target = context.Target;
        if ((target == null) || (context.SourcesRoot.Length == 0))
        {
            return null;
        }

        string name = target.UniqueInstanceName(context.NameOr(baseName));
        if (!AssetCreator.FreeSourceFileName(context, target, name, suffix,
                out string fileName))
        {
            return null;
        }

        string path = context.FileOf(fileName);
        _ = FileSystem.CreateDirectory(Path.Parent(path).ToString());
        if (!FileSystem.WriteFile(path, Encoding.UTF8.GetBytes(starter)).IsOk)
        {
            return null;
        }

        Instance? instance = target.CreateInstance(name, type.FullName!);
        if (instance == null)
        {
            return null;
        }

        asset.FileName.Set(fileName);
        return instance.WriteObject((ISerializable)asset).IsOk ? instance : null;
    }
}
