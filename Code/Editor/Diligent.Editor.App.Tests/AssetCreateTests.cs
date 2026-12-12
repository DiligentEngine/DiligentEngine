using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Content;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Editor.Project;
using Diligent.GUI;
using Xunit;
using KeyCode = Diligent.GUI.KeyCode;

namespace Diligent.Editor.App.Tests;

/// The asset type of Create Asset's project.
public class CreateTestAsset
{
}

/// The group picker, the rule a new asset's name keeps, and Create Asset over its markup
/// (Data/Editor/AssetCreate.xml): the groups in the tree's order, each by name and what holds it,
/// a key finding its group again; a name refused when empty, holding what a file cannot, spaced at
/// an end or taken, saying why; Create waiting while refused, the line under the name saying why
/// or what it makes, the groups a tree in it (every one open, the starting one chosen, a click
/// choosing another), and Create answering the group and the name, then closing. Then every
/// character a file cannot hold, each end's space and the end's dot, the group picker's row as it
/// shows (its glyph, the current one checked and lit), the refused line red and the made one not,
/// Create pressed while it waits making nothing, and Enter creating (or waiting) as Create does.
public class AssetCreateTests
{
    [Fact]
    public void GroupPickerTheGroupsATreeInItsOrderEachByNameAtItsDepthAKeyFindsItsGroupAgain()
    {
        using ProjectBed bed = new ProjectBed();
        PickerRequest request = GroupPicker.Request(bed.Sources, bed.Town);
        Assert.True(request.Tree);
        Assert.Equal(4, request.Items.Count);
        Assert.Equal("Content", request.Items[0].Name);
        Assert.Equal(0u, request.Items[0].Depth);
        Assert.Equal("Models", request.Items[1].Name);
        Assert.Equal(1u, request.Items[1].Depth);
        Assert.Equal("Town", request.Items[2].Name);
        Assert.Equal(2u, request.Items[2].Depth);
        Assert.Equal("Sounds", request.Items[3].Name);
        Assert.Equal(1u, request.Items[3].Depth);
        foreach (PickerItem item in request.Items)
        {
            Assert.Equal(string.Empty, item.Detail);
            Assert.Equal("Editor/Icons/folder.svg", item.Glyph);
            Assert.Equal(string.Empty, item.Section);
        }

        Assert.Equal("Content/Models/Town", request.Current);
        Assert.Equal("Search groups", request.Placeholder);

        // Each key finds its group again; one that names no group finds none.
        Assert.Equal("Content", request.Items[0].Key);
        Assert.Equal("Content/Models/Town", request.Items[2].Key);
        Assert.Same(bed.Town, GroupPicker.Find(bed.Sources, request.Items[2].Key));
        Assert.Same(bed.Models, GroupPicker.Find(bed.Sources, request.Items[1].Key));
        Assert.Same(bed.Sounds, GroupPicker.Find(bed.Sources, request.Items[3].Key));
        Assert.Same(bed.Top, GroupPicker.Find(bed.Sources, "Content"));
        Assert.Null(GroupPicker.Find(bed.Sources, "Content/Nowhere"));
        Assert.Null(GroupPicker.Find(bed.Sources, "Elsewhere"));
        Assert.Null(GroupPicker.Find(bed.Sources, "Contents/Models"));

        // A stray character after the top's word, though what follows names a real group.
        Assert.Null(GroupPicker.Find(bed.Sources, "Content#Models"));
        Assert.Equal("Content", GroupPicker.ShownName(bed.Top));
        Assert.Equal("Models/Town", GroupPicker.ShownName(bed.Town));
        Assert.Equal(string.Empty, GroupPicker.Request(bed.Sources, null).Current);

        // In the picker: the current group checked and lit, and only it.
        using SceneBed scene = new SceneBed();
        Assert.True(scene.Groups.Open(scene.Root, GroupPicker.Request(bed.Sources, bed.Town)));
        scene.Groups.List!.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(400.0f);
            s.Height = LayoutLength.Px(400.0f);
        });

        scene.Layout();
        Assert.Equal(4, scene.Groups.RowCount);
        Assert.Equal("Content/Models/Town", scene.Groups.LitKey);
        for (int i = 0; i < 4; i++)
        {
            ItemRow? row = scene.Groups.List.RowForItem(i);
            Assert.True(row != null, "realised");

            PickerRow? shown = row.Content as PickerRow;
            Assert.NotNull(shown);
            Assert.Equal(shown.ShownName == "Town", shown.ShowsCheck);
        }

        PickerRow town = (PickerRow)scene.Groups.List.RowForItem(2)!.Content!;
        Assert.Equal(2u, town.Indent);
        Assert.Equal(string.Empty, town.ShownDetail);
        Assert.Equal("Enter picks, Esc keeps Town", scene.Groups.Hint);

        scene.Groups.SetQuery("Models");
        Assert.Equal(2, scene.Groups.RowCount);
        Assert.True(scene.Groups.IsContext(0));
        Assert.False(scene.Groups.IsContext(1));
        Assert.Equal("Content/Models", scene.Groups.LitKey);
    }

    [Fact]
    public void AssetNamesRefusedWhenEmptyHoldingWhatAFileCannotSpacedAtAnEndOrTakenSayingWhy()
    {
        using ProjectBed bed = new ProjectBed();
        Assert.Equal("Enter a name.", Says(bed.Top, string.Empty));
        Assert.Equal("A name cannot hold /.", Says(bed.Top, "a/b"));
        Assert.Equal("A name cannot hold ?.", Says(bed.Top, "what?"));

        // Every character a file cannot hold.
        foreach (char c in AssetNames.Refused)
        {
            string name = string.Create(CultureInfo.InvariantCulture, $"Lamp{c}Post");
            Assert.Equal(string.Create(CultureInfo.InvariantCulture,
                $"A name cannot hold {c}."), Says(bed.Top, name));
        }

        Assert.Equal(9, AssetNames.Refused.Length);

        const string Ends = "A name cannot start or end with a space, or end with a dot.";
        Assert.Equal(Ends, Says(bed.Top, " Crate"));
        Assert.Equal(Ends, Says(bed.Top, "Lamp "));
        Assert.Equal(Ends, Says(bed.Top, "Crate."));
        Assert.Equal("Crate is already in Content.", Says(bed.Top, "Crate"));
        Assert.Equal("Barrel is already in Models/Town.", Says(bed.Town, "Barrel"));
        Assert.Equal(string.Empty, Says(bed.Town, "Crate"));

        // What the rule leaves be: a space or a dot inside, and a group's name.
        Assert.Equal(string.Empty, Says(bed.Top, "Old Crate.v2"));
        Assert.Equal(string.Empty, Says(bed.Top, "Models"));
    }

    /// A group's name refused as an asset's is, and when a group of that name is there.
    [Fact]
    public void AGroupsNameRefusedAsAnAssetsIsAndWhenAGroupOfThatNameIsThere()
    {
        using ProjectBed bed = new ProjectBed();
        Assert.Equal("Enter a name.", GroupSays(bed.Top, string.Empty));
        Assert.Equal("A name cannot hold :.", GroupSays(bed.Top, "a:b"));
        Assert.Equal("Content already has a group named Models.", GroupSays(bed.Top, "Models"));
        Assert.Equal(string.Empty, GroupSays(bed.Top, "Crate"));
        Assert.Equal(string.Empty, GroupSays(bed.Town, "Models"));
    }

    /// The name prompt: the name checked as it is typed, the line under it saying why or what it
    /// makes; accepting answers and closes.
    [Fact]
    public void TheNamePromptChecksTheNameAsItIsTypedAndAcceptingAnswersAndCloses()
    {
        using ProjectBed bed = new ProjectBed();
        using SceneBed scene = new SceneBed();

        string accepted = string.Empty;
        Group top = bed.Top;
        NameRequest request = new NameRequest
        {
            Title = "New Group in Content",
            Suggested = "Models",
            Accept = "Create",
            Refusal = (name, outWhy) => AssetNames.GroupRefusal(top, name, outWhy),
            Describe = (name, outText) => outText.Append(CultureInfo.InvariantCulture,
                $"Makes the group {name} in Content."),
            Accepted = name => accepted = name,
        };

        NamePrompt? prompt = NamePrompt.Open(scene.Root,
            MarkupFixtures.LoadMarkup(NamePrompt.MarkupPath), request);
        Assert.NotNull(prompt);
        scene.Layout();
        Assert.True(prompt.IsOpen);
        Assert.Equal("New Group in Content", prompt.Window.Title);

        TextField? name = prompt.Window.FindElement("name-prompt-name") as TextField;
        Label? why = prompt.Window.FindElement("name-prompt-why") as Label;
        Button? accept = prompt.Window.FindElement("name-prompt-accept") as Button;
        Assert.NotNull(name);
        Assert.NotNull(why);
        Assert.NotNull(accept);
        Assert.Equal("Create", accept.Text);
        Assert.Same(name, scene.Root.EventDispatcher.FocusNode);

        // The suggestion is taken: Create waits, saying why.
        Assert.False(accept.Enabled);
        Assert.Equal("Content already has a group named Models.", why.Text);
        Assert.True(why.HasClass("refused"));
        Assert.True(accept.HandleActivate());
        Assert.Equal(string.Empty, accepted);
        Assert.True(prompt.IsOpen);

        // Typed over (the suggestion is selected): free, and the line says what it makes.
        scene.Type(name, "Props");
        Assert.True(accept.Enabled);
        Assert.Equal("Makes the group Props in Content.", why.Text);
        Assert.False(why.HasClass("refused"));
        Assert.True(accept.HandleActivate());
        Assert.Equal("Props", accepted);
        Assert.False(prompt.IsOpen);
        Assert.Null(bed.Top.GetGroup("Props"));
        Assert.False(name.IsPassword, "a name shows as typed");

        // A secret (a keystore's password): the field masks it, and the accepted text is what was
        // typed.
        string typed = string.Empty;
        NameRequest secret = new NameRequest
        {
            Title = "Keystore Password",
            Accept = "Export",
            Secret = true,
            Refusal = (text, outWhy) =>
            {
                if (text.Length == 0)
                {
                    _ = outWhy.Append("Type the keystore's password.");
                }
            },
            Accepted = text => typed = text,
        };

        NamePrompt? asking = NamePrompt.Open(scene.Root,
            MarkupFixtures.LoadMarkup(NamePrompt.MarkupPath), secret);
        Assert.NotNull(asking);
        scene.Layout();

        TextField? field = asking.Window.FindElement("name-prompt-name") as TextField;
        Button? go = asking.Window.FindElement("name-prompt-accept") as Button;
        Assert.NotNull(field);
        Assert.NotNull(go);
        Assert.True(field.IsPassword);
        Assert.False(go.Enabled);
        scene.Type(field, "hunter2");
        Assert.True(go.Enabled);
        Assert.True(go.HandleActivate());
        Assert.Equal("hunter2", typed);

        // Markup without its parts opens nothing.
        Assert.Null(NamePrompt.Open(scene.Root, new Panel(), new NameRequest()));
        asking.CloseIfOpen();
        prompt.CloseIfOpen();
    }

    [Fact]
    public void CreateAssetTheGroupsATreeInItAClickChoosingOneCreateAnswersAndCloses()
    {
        using ProjectBed bed = new ProjectBed();
        using SceneBed scene = new SceneBed();
        AssetCreate dialog = scene.Open(bed, bed.Top, "Crate");
        Assert.True(dialog.IsOpen);
        Assert.Equal("New Asset", dialog.Window.Title);

        TextField name = Part<TextField>(dialog, "asset-create-name");
        Label why = Part<Label>(dialog, "asset-create-why");
        Button create = Part<Button>(dialog, "asset-create-create");
        TreeView tree = Part<TreeView>(dialog, "asset-create-groups");
        Assert.Equal("Crate", name.Text);
        Assert.Same(name, scene.Root.EventDispatcher.FocusNode);

        int town = -1;
        int chosen = -1;
        for (int item = 0; item < (int)tree.GetItemCount(); item++)
        {
            if (ItemTextOf(tree, item) == "Town")
            {
                town = item;
            }

            if (tree.IsItemSelected(item))
            {
                chosen = item;
            }
        }

        Assert.True(town >= 0, "every group shown, open");
        Assert.Equal("Content", ItemTextOf(tree, chosen));
        Assert.False(create.Enabled, "the suggestion is taken here");
        Assert.Equal("Crate is already in Content.", why.Text);
        Assert.True(why.HasClass("refused"), "red");

        // Pressed while it waits, Create makes nothing and stays.
        Assert.True(create.HandleActivate());
        Assert.Equal(0, scene.Made);
        Assert.True(dialog.IsOpen);

        // Another group, clicked in its tree: the same name is free there.
        scene.Layout();

        ItemRow? row = tree.RowForItem(town);
        Assert.True(row != null, "realised");

        Rect bounds = row.ScreenBounds;
        Float2 at = new Float2(bounds.X + (bounds.Width * 0.5f),
            bounds.Y + (bounds.Height * 0.5f));
        _ = scene.Root.EventDispatcher.InjectMouseMove(at);
        _ = scene.Root.EventDispatcher.InjectMouseDown(at, MouseButton.Left);
        _ = scene.Root.EventDispatcher.InjectMouseUp(at, MouseButton.Left);

        Assert.Same(bed.Town, dialog.TargetGroup);
        Assert.True(create.Enabled);
        Assert.Equal("Makes Crate in Models/Town.", why.Text);
        Assert.False(why.HasClass("refused"), "not red");

        // Taken in Town.
        scene.Type(name, "Barrel");
        Assert.Equal("Barrel", name.Text);
        Assert.False(create.Enabled);
        Assert.Equal("Barrel is already in Models/Town.", why.Text);
        Assert.True(why.HasClass("refused"));

        scene.Type(name, "Bar:rel");
        Assert.False(create.Enabled);
        Assert.Equal("A name cannot hold :.", why.Text);

        scene.Type(name, "Lamp");
        Assert.True(create.Enabled);
        Assert.Equal("Makes Lamp in Models/Town.", why.Text);
        Assert.True(create.HandleActivate());
        Assert.Equal(1, scene.Made);
        Assert.Same(bed.Town, scene.MadeIn);
        Assert.Equal("Lamp", scene.MadeName);
        Assert.False(dialog.IsOpen);
        Assert.Null(bed.Town.GetInstance("Lamp"));
    }

    [Fact]
    public void EnterCreatesAsCreateDoesAndWaitsWhileTheNameIsRefusedCancelMakesNothing()
    {
        using ProjectBed bed = new ProjectBed();
        using SceneBed scene = new SceneBed();
        AssetCreate dialog = scene.Open(bed, bed.Top, "Crate");

        TextField name = Part<TextField>(dialog, "asset-create-name");
        EventDispatcher d = scene.Root.EventDispatcher;
        name.RequestFocus();
        _ = d.InjectKeyDown((uint)KeyCode.Return, 0);
        Assert.True(dialog.IsOpen, "taken: Enter waits as Create does");
        Assert.Equal(0, scene.Made);

        scene.Type(name, "Lamp");
        _ = d.InjectKeyDown((uint)KeyCode.Return, 0);
        Assert.False(dialog.IsOpen);
        Assert.Equal(1, scene.Made);
        Assert.Same(bed.Top, scene.MadeIn);
        Assert.Equal("Lamp", scene.MadeName);

        // Cancel closes, making nothing.
        AssetCreate again = scene.Open(bed, bed.Models, "Lamp");
        Assert.True(again.IsOpen);
        Assert.Same(bed.Models, again.TargetGroup);
        Assert.True(Part<Button>(again, "asset-create-cancel").HandleActivate());
        Assert.False(again.IsOpen);
        Assert.Equal(1, scene.Made);

        // Markup without its parts opens nothing.
        Assert.Null(AssetCreate.Open(scene.Root, new Panel(), bed.Sources, bed.Top, "New Asset",
            "Lamp", (target, made) => { }));
        Assert.Null(AssetCreate.Open(scene.Root, null, bed.Sources, bed.Top, "New Asset", "Lamp",
            (target, made) => { }));
    }

    /// The text of tree item `item`, which the port writes into a builder.
    private static string ItemTextOf(TreeView tree, int item)
    {
        StringBuilder text = new StringBuilder();
        tree.GetItemText(item, text);
        return text.ToString();
    }

    private static T Part<T>(AssetCreate dialog, string id)
        where T : Node
    {
        T? found = dialog.Window.FindElement(id) as T;
        Assert.True(found != null, $"{id} is in the markup");
        return found;
    }

    /// What AssetNames says to `name` in `group`.
    private static string Says(Group group, string name)
    {
        StringBuilder why = new StringBuilder();
        AssetNames.Refusal(group, name, why);
        return why.ToString();
    }

    private static string GroupSays(Group parent, string name)
    {
        StringBuilder why = new StringBuilder();
        AssetNames.GroupRefusal(parent, name, why);
        return why.ToString();
    }

    /// A project of groups: Content (Crate), Models (Town (Barrel)), Sounds. Sounds is made before
    /// Models, so only the tree's order puts Models first.
    private sealed class ProjectBed : IDisposable
    {
        private const string Dir = "scratch_asset_create_project";

        internal ProjectBed()
        {
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
            Assert.True(EditorProject.Create(Dir, "Create").IsOk);

            EditorProject? project = EditorProject.Open(Dir);
            Assert.NotNull(project);
            Project = project;

            TypeName = typeof(CreateTestAsset).FullName!;
            Top = Project.SourceDb.RootGroup;
            Assert.NotNull(Top);
            Assert.NotNull(Top.CreateInstance("Crate", TypeName));

            Sounds = Top.CreateGroup("Sounds")!;
            Models = Top.CreateGroup("Models")!;
            Town = Models.CreateGroup("Town")!;
            Assert.NotNull(Sounds);
            Assert.NotNull(Models);
            Assert.NotNull(Town);
            Assert.NotNull(Town.CreateInstance("Barrel", TypeName));
        }

        internal EditorProject Project { get; }

        internal string TypeName { get; }

        internal Group Top { get; }

        internal Group Models { get; }

        internal Group Town { get; }

        internal Group Sounds { get; }

        internal ContentDatabase Sources => Project.SourceDb;

        public void Dispose()
        {
            Project.Dispose();
            _ = FileSystem.RemoveDirectoryRecursive(Dir);
        }
    }

    /// A GUI scene of 800 by 600, the picker on its markup, and what Create answered.
    private sealed class SceneBed : IDisposable
    {
        private readonly List<AssetCreate> m_opened = [];

        internal SceneBed()
        {
            Root = GuiFixtures.NewScene(800.0f, 600.0f);
            Groups = new Picker(MarkupFixtures.LoadMarkup(Picker.MarkupPath));
            Assert.NotNull(Groups.Content);
        }

        internal SceneRoot Root { get; }

        internal Picker Groups { get; }

        internal Group? MadeIn { get; private set; }

        internal string MadeName { get; private set; } = string.Empty;

        internal int Made { get; private set; }

        /// Create Asset in `group`, the name `suggested`, what it makes into Made; laid out.
        internal AssetCreate Open(ProjectBed project, Group group, string suggested)
        {
            AssetCreate? dialog = AssetCreate.Open(Root,
                MarkupFixtures.LoadMarkup(AssetCreate.MarkupPath), project.Sources, group,
                "New Asset", suggested, (target, name) =>
                {
                    MadeIn = target;
                    MadeName = name;
                    Made++;
                });

            Assert.NotNull(dialog);
            m_opened.Add(dialog);
            Layout();
            return dialog;
        }

        /// Twice: a popup is sized by what it holds, then what it holds is placed in it.
        internal void Layout()
        {
            Root.UpdateLayout();
            Root.UpdateLayout();
        }

        /// As the user types into `field`: over what is there.
        internal void Type(TextField field, string text)
        {
            field.RequestFocus();
            field.SelectAll();
            _ = Root.EventDispatcher.InjectText(text);
        }

        public void Dispose()
        {
            // Closed while the root is there.
            foreach (AssetCreate dialog in m_opened)
            {
                dialog.CloseIfOpen();
            }

            Groups.Detach();
        }
    }
}
