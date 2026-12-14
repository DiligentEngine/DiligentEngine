using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Settings;
using static Diligent.Core.Serialization.Serializing;

namespace Dialogue;

/// The dialogue plugin's project settings, read from the project's entry for the plugin when it
/// loads (PluginContext.Settings&lt;T&gt;) and edited in Project Settings. Each field marked
/// [Setting] is a row there.
public sealed class DialogueSettings : ISerializable
{
    /// The cast (a DialogueCastAsset) a new dialogue file names; each file names its own.
    [Setting("Default cast", "DialogueCastAsset", "(none)", "Dialogue")]
    public Guid Cast;

    /// The dialogue assets (a DialogueAssetListAsset) a new dialogue file names; each file names
    /// its own.
    [Setting("Default dialogue assets", "DialogueAssetListAsset", "(none)", "Dialogue")]
    public Guid Assets;

    /// Where flags live in the run's save store: `&lt;prefix&gt;&lt;flag&gt;`.
    [Setting("Flag prefix", "Dialogue")]
    public string FlagPrefix = "flag.";

    /// The plugin's own dialogue box shows lines and choices.
    [Setting("Stock box", "Dialogue")]
    public bool StockBox;

    /// The stock box types a line out at this many characters a second; 0 shows it whole.
    [Setting("Typing speed", "Dialogue")]
    [Range(0, 200, 1)]
    public uint TypingSpeed = 40;

    /// The input map action that advances a line in the stock box.
    [Setting("Advance action", "Dialogue")]
    public string AdvanceAction = "Interact";

    /// A sheet (a GUI style sheet) that styles the stock box in place of the plugin's own.
    [Setting("Stock box sheet", "GuiStyleSheetAsset", "(the plugin's)", "Dialogue")]
    public Guid StockBoxSheet;

    /// A GUI document that lays the stock box out in place of the plugin's own (the dialogue
    /// plugin's content holds one to start from, DialogueBox): its element ids are the box's
    /// (dialogue-box, dialogue-portrait, dialogue-name, dialogue-text, dialogue-answers).
    [Setting("Stock box document", "GuiDocumentAsset", "(the plugin's own)", "Dialogue")]
    public Guid StockBoxDocument;

    /// The stock box shows the speaker's portrait on the right.
    [Setting("Portrait on the right", "Dialogue")]
    public bool PortraitOnRight;

    /// A `fade` that names no length takes this many seconds.
    [Setting("Fade length", "Dialogue")]
    [Range(0.0f, 10.0f, 0.1f)]
    public float FadeSeconds = 0.5f;

    /// A `fade` that names no colour fades to this one.
    [Setting("Fade colour", "Dialogue")]
    [AsColor]
    public Float4 FadeColor = new Float4(0.0f, 0.0f, 0.0f, 1.0f);

    /// The commands the game declares, each a form: literal words, `&lt;name:kind&gt;` arguments,
    /// `[optional parts]` and how it waits ("move &lt;who:entity&gt; to &lt;target:entity&gt; [and
    /// wait]").
    [Setting("Commands", "Dialogue")]
    public List<string> Commands = [];

    /// Flags provided from outside the conversations (set by the application's own code), so a
    /// conversation may read them though none sets them: a name, or a prefix ending in `*`
    /// ("seen_*").
    [Setting("Provided flags", "Dialogue")]
    public List<string> ProvidedFlags = [];

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        SerializeValue(ar, "cast", ref Cast);
        SerializeValue(ar, "assets", ref Assets);
        ar.Key("commands");
        SerializeList(ar, Commands);
        ar.Key("providedFlags");
        SerializeList(ar, ProvidedFlags);
        Serializing.Serialize(ar, "flagPrefix", ref FlagPrefix);
        SerializeValue(ar, "stockBox", ref StockBox);
        SerializeValue(ar, "typingSpeed", ref TypingSpeed);
        Serializing.Serialize(ar, "advanceAction", ref AdvanceAction);
        SerializeValue(ar, "portraitOnRight", ref PortraitOnRight);
        SerializeValue(ar, "stockBoxSheet", ref StockBoxSheet);

        // Added after settings were saved without it: one that has none keeps its default.
        if ((ar.Mode == SerializeMode.Write) || ar.HasKey("stockBoxDocument"))
        {
            SerializeValue(ar, "stockBoxDocument", ref StockBoxDocument);
        }

        SerializeValue(ar, "fadeSeconds", ref FadeSeconds);
        SerializeValue(ar, "fadeColor", ref FadeColor);
    }
}
