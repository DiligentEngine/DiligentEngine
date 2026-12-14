using System;
using System.Collections.Generic;
using System.Reflection;
using Diligent.Core;
using Diligent.Runtime;
using Diligent.Settings;
using Xunit;

namespace Dialogue.Tests;

/// The dialogue plugin's settings, as the project's entry for the plugin holds them and as Project
/// Settings shows them.
public class DialogueSettingsTests
{
    [Fact]
    public void AnEntryWithNoneGivesTheDefaults()
    {
        DialogueSettings settings = new DialogueSettings();
        Assert.True(EnabledPlugin.ReadSettings(default, settings).IsOk);
        Assert.Equal(Guid.Empty, settings.Cast);
        Assert.Equal(Guid.Empty, settings.Assets);
        Assert.Empty(settings.Commands);
        Assert.Empty(settings.ProvidedFlags);
        Assert.Equal("flag.", settings.FlagPrefix);
        Assert.False(settings.StockBox);
        Assert.Equal(40u, settings.TypingSpeed);
        Assert.Equal("Interact", settings.AdvanceAction);
        Assert.False(settings.PortraitOnRight);
        Assert.Equal(0.5f, settings.FadeSeconds, 1e-5f);
        Assert.Equal(1.0f, settings.FadeColor.W);
    }

    [Fact]
    public void TheyReadBackFromTheEntryAsTheyWereWritten()
    {
        DialogueSettings written = new DialogueSettings
        {
            FlagPrefix = "story.",
            StockBox = true,
            TypingSpeed = 60,
            AdvanceAction = "Confirm",
            PortraitOnRight = true,
            FadeSeconds = 1.25f,
            StockBoxSheet = new Guid(3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3),
            StockBoxDocument = new Guid(0x11, 0x22, 0, 0, 0, 0, 0, 0, 0, 0, 0),
            FadeColor = new Float4(1.0f, 1.0f, 1.0f, 1.0f),
            Cast = new Guid(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11),
            Assets = new Guid(11, 10, 9, 8, 7, 6, 5, 4, 3, 2, 1),
        };

        written.Commands.Add("move <who:entity> to <target:entity> [running] [and wait]");
        written.Commands.Add("fight <foe:list(foes)> leaves");
        written.ProvidedFlags.Add("seen_*");

        List<byte> entry = [];
        Assert.True(EnabledPlugin.WriteSettings(written, entry).IsOk);

        DialogueSettings read = new DialogueSettings();
        Assert.True(EnabledPlugin.ReadSettings(entry.ToArray(), read).IsOk);
        Assert.Equal(2, read.Commands.Count);
        Assert.Equal(written.Commands[0], read.Commands[0]);
        Assert.Equal(written.Commands[1], read.Commands[1]);
        Assert.Equal("seen_*", Assert.Single(read.ProvidedFlags));
        Assert.Equal("story.", read.FlagPrefix);
        Assert.True(read.StockBox);
        Assert.Equal(60u, read.TypingSpeed);
        Assert.Equal("Confirm", read.AdvanceAction);
        Assert.True(read.PortraitOnRight);
        Assert.Equal(1.25f, read.FadeSeconds, 1e-5f);
        Assert.Equal(1.0f, read.FadeColor.X);
        Assert.Equal(written.StockBoxSheet, read.StockBoxSheet);
        Assert.Equal(written.StockBoxDocument, read.StockBoxDocument);
        Assert.Equal(written.Cast, read.Cast);
        Assert.Equal(written.Assets, read.Assets);
    }

    [Fact]
    public void EverySettingHasALabelForProjectSettings()
    {
        int count = 0;
        foreach (FieldInfo field in typeof(DialogueSettings).GetFields())
        {
            if (!field.IsPublic || field.IsStatic)
            {
                continue;
            }

            count++;
            Assert.NotNull(field.GetCustomAttribute<SettingAttribute>());
        }

        Assert.Equal(13, count);
    }

    /// An entry written before the stock box took a document reads, the document unset.
    [Fact]
    public void AnEntryWrittenBeforeTheDocumentReadsWithNone()
    {
        DialogueSettings written = new DialogueSettings
        {
            StockBox = true,
            TypingSpeed = 30,
            StockBoxDocument = new Guid(0x11, 0x22, 0, 0, 0, 0, 0, 0, 0, 0, 0),
        };
        List<byte> entry = [];
        Assert.True(EnabledPlugin.WriteSettings(written, entry).IsOk);
        string text = System.Text.Encoding.UTF8.GetString(entry.ToArray());

        // As it was written before: no stockBoxDocument key.
        int key = text.IndexOf("name=\"stockBoxDocument\"", StringComparison.Ordinal);
        Assert.True(key >= 0, text);
        int start = text.LastIndexOf('<', key);
        int close = text.IndexOf('>', text.IndexOf("</", key, StringComparison.Ordinal));
        Assert.True((start >= 0) && (close > start), text);
        text = text.Remove(start, close + 1 - start);
        Assert.DoesNotContain("stockBoxDocument", text, StringComparison.Ordinal);

        DialogueSettings read = new DialogueSettings();
        Assert.True(EnabledPlugin.ReadSettings(System.Text.Encoding.UTF8.GetBytes(text), read).IsOk);
        Assert.True(read.StockBox);
        Assert.Equal(30u, read.TypingSpeed);
        Assert.Equal(Guid.Empty, read.StockBoxDocument);
    }
}
