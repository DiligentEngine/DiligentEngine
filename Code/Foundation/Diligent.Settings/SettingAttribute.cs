using System;
using Diligent.Core.Reflection;

namespace Diligent.Settings;

/// A field a settings editor offers: its label and, for an asset setting (a guid or a list of
/// them), the asset type it takes and what unset means. The Project Settings dialog builds its
/// rows from these and the MCP tools their arguments, so a field added with one is offered by both
/// rather than by whichever hand list remembered it. A count's or a number's bounds are its Range;
/// a colour is a Float4 marked AsColor; a choice's enum reflects its cases, the names it is
/// offered by. The category names the group it shows in (the dialog's tab); none is General.
///
/// The Beef carried [AttributeUsage(.Field, .ReflectAttribute, ReflectUser = .Type |
/// .NonStaticFields)], which is how Beef opts a type into reflection at all. C# reflection is not
/// opt-in, so the reflection flags have no counterpart. [NeedsAccessors] is what stands in for
/// them: a type with a field carrying this gets generated field accessors, which carry this and
/// the field's other attributes, so a settings editor reads its fields without reflection.
[AttributeUsage(AttributeTargets.Field, AllowMultiple = false)]
[NeedsAccessors]
public sealed class SettingAttribute : Attribute
{
    public SettingAttribute(string label)
    {
        Label = label;
    }

    public SettingAttribute(string label, string category)
    {
        Label = label;
        Category = category;
    }

    public SettingAttribute(string label, string assetType, string emptyText,
        string? category = null)
    {
        Label = label;
        AssetType = assetType;
        EmptyText = emptyText;
        Category = category;
    }

    public string Label { get; }

    /// The asset type a guid takes ("SceneDocument"), as the asset picker filters by; null for a
    /// setting that is not an asset.
    public string? AssetType { get; }

    /// What an unset asset setting means: "(none)", "(built-in)".
    public string? EmptyText { get; }

    /// The group it shows in ("Display"); null is the default category (General).
    public string? Category { get; }
}

/// A setting the project's page sums the project up with: the short label it shows there ("Input
/// map" for the default input map). Which settings the page shows is the settings' own to say, as
/// their label and category are for the settings dialog.
[AttributeUsage(AttributeTargets.Field, AllowMultiple = false)]
public sealed class SettingSummaryAttribute : Attribute
{
    public SettingSummaryAttribute(string label)
    {
        Label = label;
    }

    public string Label { get; }
}
