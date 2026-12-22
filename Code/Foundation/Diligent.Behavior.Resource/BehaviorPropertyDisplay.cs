using System;
using System.Collections.Generic;
using Diligent.Core.Serialization;

namespace Diligent.Behavior.Resource;

/// How an inspector shows a behaviour's property: what its field's attributes say, as a
/// component's field's do. A property declared in code says none of it, and shows by its kind.
[Serialized]
public sealed partial class BehaviorPropertyDisplay
{
    /// What its row says ([DisplayName]); empty: its name, spaced.
    public string DisplayName = string.Empty;

    /// The condition it shows under ([VisibleWhen]), naming another property of the class; empty:
    /// always.
    public string VisibleWhen = string.Empty;

    /// Never shown ([Hidden]).
    public bool Hidden;

    /// Shown and not edited ([ReadOnly]).
    public bool ReadOnly;

    /// A number kept between Min and Max ([Range]).
    public bool HasRange;
    public float Min;
    public float Max;

    /// 0: the editor's own.
    public float Step;

    /// Four floats shown as one colour rather than as x, y, z and w: all but a Float4 field with no
    /// [AsColor].
    public bool IsColor = true;

    /// The colour's alpha is edited.
    public bool ShowsAlpha = true;

    /// An enum's enumerators, as the code names them, and the value of each; empty for any other
    /// property.
    public List<string> ChoiceNames = [];
    public List<long> ChoiceValues = [];

    /// The choices are bits, any of which may be set ([Flags]).
    public bool ChoicesAreFlags;

    /// What a field's generated registration says of how it shows.
    public static BehaviorPropertyDisplay From(BehaviorFieldDisplay shown)
    {
        ArgumentNullException.ThrowIfNull(shown);
        BehaviorPropertyDisplay display = new BehaviorPropertyDisplay
        {
            DisplayName = shown.DisplayName,
            VisibleWhen = shown.VisibleWhen,
            Hidden = shown.Hidden,
            ReadOnly = shown.ReadOnly,
            HasRange = shown.HasRange,
            Min = shown.Min,
            Max = shown.Max,
            Step = shown.Step,
            IsColor = shown.IsColor,
            ShowsAlpha = shown.ShowsAlpha,
            ChoicesAreFlags = shown.ChoicesAreFlags,
        };
        display.ChoiceNames.AddRange(shown.ChoiceNames);
        display.ChoiceValues.AddRange(shown.ChoiceValues);
        return display;
    }
}
