using System;
using System.Collections.Generic;

namespace Diligent.Behavior;

/// How an inspector shows a [BehaviorProperty] field: what its attributes say, read when the game
/// is compiled and written into its generated registration, so neither the editor nor the player
/// reflects to learn it.
public sealed class BehaviorFieldDisplay
{
    /// A field whose attributes say nothing: shown by its kind.
    public static BehaviorFieldDisplay Plain { get; } = new BehaviorFieldDisplay();

    /// What the property is for ([Description]); empty: nothing said.
    public string Description { get; init; } = string.Empty;

    /// The asset type it refers to, in full: a Ref&lt;T&gt;'s T, or what a Guid's [References]
    /// names. Empty for any other.
    public string AssetType { get; init; } = string.Empty;

    /// What its row says ([DisplayName]); empty: its name, spaced.
    public string DisplayName { get; init; } = string.Empty;

    /// The condition it shows under ([VisibleWhen]); empty: always.
    public string VisibleWhen { get; init; } = string.Empty;

    /// Never shown ([Hidden]).
    public bool Hidden { get; init; }

    /// Shown and not edited ([ReadOnly]).
    public bool ReadOnly { get; init; }

    /// A number kept between Min and Max ([Range]); Step 0 is the editor's own.
    public bool HasRange { get; init; }

    public float Min { get; init; }

    public float Max { get; init; }

    public float Step { get; init; }

    /// Four floats shown as one colour: all but a Float4 field with no [AsColor].
    public bool IsColor { get; init; } = true;

    /// The colour's alpha is edited.
    public bool ShowsAlpha { get; init; } = true;

    /// An enum's enumerators, as the code names them, and the value of each; empty for any other.
    public IReadOnlyList<string> ChoiceNames { get; init; } = Array.Empty<string>();

    public IReadOnlyList<long> ChoiceValues { get; init; } = Array.Empty<long>();

    /// The choices are bits, any of which may be set ([Flags]).
    public bool ChoicesAreFlags { get; init; }
}
