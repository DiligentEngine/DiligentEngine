using System;
using System.Collections.Generic;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.VFS;
using Xunit;

using IoPath = System.IO.Path;
using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.Core.Tests;

/// A plugin's preference section: its type is registered by hand, as a plugin's load would, not by
/// this project's registry (its own namespace keeps it out of that one).
[Serialized(1)]
public sealed partial class PluginPreferences
{
    public int Brush;
}

/// The editor's game audio preference: off by default (only the focused Game tab is heard), read
/// from the user store, and contributed to Preferences as its own category.
public sealed class GameAudioEditorSettingsTests
{
    [Fact]
    public void HearingEveryGameTabIsOffUntilTheUserTurnsItOn()
    {
        EditorContext context = new EditorContext();
        Assert.False(GameAudioEditorSettings.HearAllRunsPreference(context));

        SettingsStore store = new SettingsStore();
        context.UserEditorSettings = store;
        Assert.False(GameAudioEditorSettings.HearAllRunsPreference(context));

        GameAudioEditorSettings.Register(context);
        EditorSettingsContribution contribution =
            context.EditorSettingsContributions[context.EditorSettingsContributions.Count - 1];
        Assert.Equal("Game audio", contribution.Category);
        Assert.Single(contribution.Bools);

        // What the Preferences toggle does.
        contribution.Bools[0].Set(true);
        Assert.True(GameAudioEditorSettings.HearAllRunsPreference(context));
        Assert.True(store.Find<GameAudioEditorSettings>()!.HearAllInstances);
        Assert.True(contribution.Bools[0].Get());
        context.UserEditorSettings = null;
    }
}

/// A settings file the editor read before a plugin registered its preference section's type: the
/// section is read when the plugin first asks for it, rather than standing at defaults.
public sealed class LateSettingsSectionTests
{
    [Fact]
    public void APluginsSectionReadsAfterItsTypeRegisters()
    {
        using Scratch scratch = new Scratch("scratch_late_section");
        Assert.True(FileSystem.CreateDirectory(scratch.Path));
        NativeFileSystem fs = new NativeFileSystem(scratch.Path);

        GlobalSerializableRegistry.Current.Register(PluginPreferences.StableTypeId,
            () => new PluginPreferences());
        {
            SettingsStore store = new SettingsStore();
            store.Section<PluginPreferences>().Brush = 12;
            Assert.True(EditorSettingsStore.Save(fs, store).IsOk);
        }

        // The editor starts without the plugin.
        _ = GlobalSerializableRegistry.Current.Unregister(PluginPreferences.StableTypeId);

        SettingsStore loaded = new SettingsStore();
        Assert.True(EditorSettingsStore.Load(fs, loaded).IsOk);
        Assert.Equal(1, loaded.UnknownSectionCount);

        // The project opens.
        GlobalSerializableRegistry.Current.Register(PluginPreferences.StableTypeId,
            () => new PluginPreferences());
        try
        {
            PluginPreferences? found = loaded.Find<PluginPreferences>();
            Assert.NotNull(found);

            // The file's value, not the default.
            Assert.Equal(12, found.Brush);
            Assert.Equal(0, loaded.UnknownSectionCount);
        }
        finally
        {
            _ = GlobalSerializableRegistry.Current.Unregister(PluginPreferences.StableTypeId);
        }
    }

    private sealed class Scratch : IDisposable
    {
        public Scratch(string name)
        {
            Path = IoPath.Join(FileSystem.CurrentDirectory, name);
            _ = FileSystem.RemoveDirectoryRecursive(Path);
        }

        public string Path { get; }

        public void Dispose() => FileSystem.RemoveDirectoryRecursive(Path);
    }
}

/// The code editor preference: which commands it names, how a command splits into a program and its
/// arguments, and how a location fills its placeholders.
public sealed class CodeEditorSettingsTests
{
    [Fact]
    public void ACommandSplitsAtSpacesOutsideDoubleQuotes()
    {
        List<string> parts = [];
        CodeEditorCommands.Split("  \"C:/Program Files/Ed/ed.exe\"  -g \"{file}\":{line}\t{folder} ",
            parts);
        Assert.Equal(4, parts.Count);
        Assert.Equal("C:/Program Files/Ed/ed.exe", parts[0]);
        Assert.Equal("-g", parts[1]);
        Assert.Equal("{file}:{line}", parts[2]);
        Assert.Equal("{folder}", parts[3]);

        List<string> blank = [];
        CodeEditorCommands.Split("   ", blank);
        Assert.Empty(blank);

        // An empty quoted argument is still an argument.
        List<string> empty = [];
        CodeEditorCommands.Split("ed \"\"", empty);
        Assert.Equal(2, empty.Count);
        Assert.Equal(string.Empty, empty[1]);
    }

    [Fact]
    public void PlaceholdersFillEachArgumentAPathWithSpacesStayingOne()
    {
        List<string> parts = [];
        CodeEditorCommands.Expand("code {folder} --goto {file}:{line}:{column}",
            new CodeLocation("/home/me/My Game/Code/Scripts/Player.cs", 12, 5,
                "/home/me/My Game/Code"), parts);
        Assert.Equal(4, parts.Count);
        Assert.Equal("code", parts[0]);
        Assert.Equal("/home/me/My Game/Code", parts[1]);
        Assert.Equal("--goto", parts[2]);
        Assert.Equal("/home/me/My Game/Code/Scripts/Player.cs:12:5", parts[3]);

        // No line or column opens at the start; an unknown brace is left as written.
        List<string> plain = [];
        CodeEditorCommands.Expand("ed +{line}:{column} {file} {other}",
            new CodeLocation("a.luau", 0, 0, string.Empty), plain);
        Assert.Equal(4, plain.Count);
        Assert.Equal("+1:1", plain[1]);
        Assert.Equal("a.luau", plain[2]);
        Assert.Equal("{other}", plain[3]);
    }

    [Fact]
    public void ThePreferenceNamesAPresetsCommandsTheUsersOrNone()
    {
        Assert.False(CodeEditorCommands.Of(null, out _, out _));
        EditorCodeEditorSettings settings = new EditorCodeEditorSettings();

        // Built-in by default.
        Assert.False(CodeEditorCommands.Of(settings, out _, out _));

        settings.Editor = "vscode";
        Assert.True(CodeEditorCommands.Of(settings, out string file, out string folder));
        Assert.StartsWith("code ", file, StringComparison.Ordinal);
        Assert.Equal("code {folder}", folder);

        settings.Editor = "command";
        settings.FileCommand = "  zed {file}:{line}  ";
        Assert.True(CodeEditorCommands.Of(settings, out file, out folder));
        Assert.Equal("zed {file}:{line}", file);
        Assert.Equal(string.Empty, folder);

        // A command with nothing in it is the built-in page, as is an editor this build does not
        // know.
        settings.FileCommand = "   ";
        Assert.False(CodeEditorCommands.Of(settings, out _, out _));
        settings.Editor = "someday";
        Assert.False(CodeEditorCommands.Of(settings, out _, out _));
    }
}
