namespace Diligent.GUI;

/// A run of a `{{...}}` template: literal text, or a name. A class: it owns its text.
public partial class MarkupTemplatePart
{
}

/// An attribute an item view's row fills from its item (`text="{{item.Name}}"`). A class: it
/// owns its text and its parts; Set copies another deeply.
public partial class ItemBinding
{
}

public partial class MarkupLoader
{
}
