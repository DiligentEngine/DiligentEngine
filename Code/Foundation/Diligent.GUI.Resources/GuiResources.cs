using System;
using Diligent.Content;
using Diligent.Core.Serialization;
using Diligent.Resource;

namespace Diligent.GUI.Resources;

// Cooked GUI documents and style sheets.
//
// Each payload is VALIDATED TEXT: the cook (GUI.Pipeline) parses a `.xml` document with the GUI's
// markup loader and a `.css` sheet with its CSS parser, fails on what cannot be read, and ships
// the source text; whatever hosts the GUI parses it again (a document is a template: each use
// builds its own tree from it). Free of the GUI framework, so a headless tool reads them. Nothing
// is embedded: a sheet or a document names an image, a vector image, a font or another document by
// its asset guid, which the host's resource provider answers, so an icon is cooked once however
// many sheets draw it.

/// Cooked GUI document: validated `.xml` markup.
[Serialized(1)]
public sealed partial class GuiDocumentSource
{
    public string Markup = string.Empty;
}

/// The runtime product: the document's markup, a template each use builds a tree from.
public sealed class GuiDocument
{
    public string Markup { get; set; } = string.Empty;
}

/// Cooked GUI style sheet: validated `.css`.
[Serialized(1)]
public sealed partial class GuiStyleSheetSource
{
    public string Css = string.Empty;
}

/// The runtime product: the sheet's CSS, for whatever styles a GUI with it.
public sealed class GuiStyleSheet
{
    public string Css { get; set; } = string.Empty;
}

/// Makes a document from its cooked markup.
public sealed class GuiDocumentFactory : IResourceFactory
{
    public ulong ProductTypeId => ResourceManager.ProductTypeIdOf<GuiDocument>();

    public Type CookedType => typeof(GuiDocumentSource);

    /// A string copy out of the stored record: nothing global is touched and no device is needed,
    /// so it runs entirely on a worker.
    public bool SupportsAsync => true;

    public object? Create(ResourceManager manager, Instance instance) => Build(instance);

    public object? DecodeStage(Instance instance) => Build(instance);

    public object? FinalizeStage(ResourceManager manager, object decoded) => decoded;

    private static GuiDocument? Build(Instance instance)
    {
        ArgumentNullException.ThrowIfNull(instance);

        return (instance.ReadObject() is GuiDocumentSource source)
            ? new GuiDocument { Markup = source.Markup }
            : null;
    }
}

/// Makes a style sheet from its cooked CSS.
public sealed class GuiStyleSheetFactory : IResourceFactory
{
    public ulong ProductTypeId => ResourceManager.ProductTypeIdOf<GuiStyleSheet>();

    public Type CookedType => typeof(GuiStyleSheetSource);

    public bool SupportsAsync => true;

    public object? Create(ResourceManager manager, Instance instance) => Build(instance);

    public object? DecodeStage(Instance instance) => Build(instance);

    public object? FinalizeStage(ResourceManager manager, object decoded) => decoded;

    private static GuiStyleSheet? Build(Instance instance)
    {
        ArgumentNullException.ThrowIfNull(instance);

        return (instance.ReadObject() is GuiStyleSheetSource source)
            ? new GuiStyleSheet { Css = source.Css }
            : null;
    }
}

/// Registration for the GUI resource types.
[SerializableRegistry]
public static partial class GuiResources
{
    private static ResourceModule? s_module;

    /// The GUI resource module: the module the engine composition takes this library's factories
    /// from, built on first use so no static initialisation order matters.
    public static ResourceModule Module => s_module ??= new ResourceModule("gui",
        () => RegisterAll(),
        [
            ResourceFactoryDesc.ByDefault<GuiDocument, GuiDocumentSource, GuiDocumentFactory>(),
            ResourceFactoryDesc
                .ByDefault<GuiStyleSheet, GuiStyleSheetSource, GuiStyleSheetFactory>(),
        ]);
}
