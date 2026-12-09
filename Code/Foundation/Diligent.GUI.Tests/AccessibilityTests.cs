using System;
using System.Collections.Generic;
using Xunit;

namespace Diligent.GUI.Tests;

/// The accessibility model: the roles and their names, the state and action bits, an item's id, and
/// the deep copies a node and an update make.
///
/// NOT THE BEEF'S CASES. Its AccessibilityTests and ItemAccessibilityTests, twelve between them,
/// build a real scene out of Button, Label, SceneRoot, StyleManager, EventDispatcher and ItemView,
/// every one of them in the cycle, so neither can come over yet. What is here is the half of the
/// file that stands alone: the model, its tables and its copying, which is what landed. The Beef's
/// two suites come with the widgets they need.
public class AccessibilityTests
{
    /// The roles whose parts are no nodes of their own, exactly as the Beef listed them.
    private static readonly AccessRole[] LeafRoles =
    [
        AccessRole.Label, AccessRole.Button, AccessRole.CheckBox, AccessRole.RadioButton,
        AccessRole.Switch, AccessRole.Slider, AccessRole.ProgressIndicator,
        AccessRole.SpinButton, AccessRole.TextInput, AccessRole.MultilineTextInput,
        AccessRole.ComboBox, AccessRole.Tab, AccessRole.MenuItem, AccessRole.Separator,
        AccessRole.Image, AccessRole.Row, AccessRole.ScrollBar,
    ];

    /// The Beef sized the name table by AccessRole.Count, so ITS COMPILER refused a role without a
    /// name. C# carries no such bound, so this is that check: every role names itself, no two share
    /// a name, and every name finds its way back.
    [Fact]
    public void EveryRoleHasAName()
    {
        HashSet<string> seen = [];
        for (int i = 0; i < (int)AccessRole.Count; i++)
        {
            AccessRole role = (AccessRole)i;
            string name = Accessibility.AccessRoleName(role);

            Assert.False(string.IsNullOrEmpty(name));
            Assert.Equal(name.ToLowerInvariant(), name);
            Assert.True(seen.Add(name), $"two roles share the name {name}");

            Assert.True(Accessibility.AccessRoleNamed(name, out AccessRole found));
            Assert.Equal(role, found);
        }

        Assert.Equal((int)AccessRole.Count, seen.Count);

        // A name that is no role is none, and says so.
        Assert.False(Accessibility.AccessRoleNamed("marquee", out AccessRole missing));
        Assert.Equal(AccessRole.None, missing);
    }

    [Fact]
    public void ALeafRoleIsReadWholeAndAContainerIsNot()
    {
        foreach (AccessRole role in LeafRoles)
        {
            Assert.True(Accessibility.IsLeafRole(role), $"{role} should read whole");
        }

        // Everything else has parts of its own, including the two item roles, which hold a label
        // and may hold more.
        for (int i = 0; i < (int)AccessRole.Count; i++)
        {
            AccessRole role = (AccessRole)i;
            if (Array.IndexOf(LeafRoles, role) < 0)
            {
                Assert.False(Accessibility.IsLeafRole(role), $"{role} should not read whole");
            }
        }

        Assert.False(Accessibility.IsLeafRole(AccessRole.ListItem));
        Assert.False(Accessibility.IsLeafRole(AccessRole.TreeItem));
        Assert.False(Accessibility.IsLeafRole(AccessRole.None));
    }

    [Fact]
    public void EachActionHasItsOwnBitAndTakesReadsThem()
    {
        uint all = 0;
        foreach (AccessAction action in Enum.GetValues<AccessAction>())
        {
            uint bit = Accessibility.AccessActionBit(action);

            // One bit, and one no other action has.
            Assert.NotEqual(0u, bit);
            Assert.Equal(0u, bit & (bit - 1));
            Assert.Equal(0u, all & bit);
            all |= bit;
        }

        AccessNode node = new AccessNode
        {
            Actions = Accessibility.AccessActionBit(AccessAction.Focus)
                | Accessibility.AccessActionBit(AccessAction.Activate),
        };

        Assert.True(node.Takes(AccessAction.Focus));
        Assert.True(node.Takes(AccessAction.Activate));
        Assert.False(node.Takes(AccessAction.SetValue));
        Assert.False(node.Takes(AccessAction.Collapse));
    }

    [Fact]
    public void TheStateBitsAreDistinctAndHasReadsThem()
    {
        uint[] states =
        [
            Accessibility.AccessFocusable, Accessibility.AccessFocused,
            Accessibility.AccessDisabled, Accessibility.AccessChecked,
            Accessibility.AccessMixed, Accessibility.AccessSelected,
            Accessibility.AccessExpanded, Accessibility.AccessCollapsed,
            Accessibility.AccessEditable, Accessibility.AccessOffscreen,
        ];

        uint all = 0;
        foreach (uint state in states)
        {
            Assert.Equal(0u, state & (state - 1));
            Assert.Equal(0u, all & state);
            all |= state;
        }

        AccessNode node = new AccessNode
        {
            States = Accessibility.AccessFocusable | Accessibility.AccessChecked,
        };

        Assert.True(node.Has(Accessibility.AccessFocusable));
        Assert.True(node.Has(Accessibility.AccessChecked));
        Assert.False(node.Has(Accessibility.AccessDisabled));
        Assert.False(node.Has(Accessibility.AccessOffscreen));
    }

    [Fact]
    public void AnItemIdCarriesItsBitWhereAnElementHandleDoesNot()
    {
        // An element handle never sets the top bit, so a node's own id is not an item's.
        Assert.False(Accessibility.IsAccessItemId(0));
        Assert.False(Accessibility.IsAccessItemId(1));
        Assert.False(Accessibility.IsAccessItemId(ulong.MaxValue >> 1));

        Assert.True(Accessibility.IsAccessItemId(Accessibility.AccessItemIdBit));
        Assert.True(Accessibility.IsAccessItemId(Accessibility.AccessItemIdBit | 42));
        Assert.True(Accessibility.IsAccessItemId(ulong.MaxValue));
    }

    [Fact]
    public void ANodesSetCopiesItsTextAndItsListsRatherThanSharingThem()
    {
        AccessNode source = new AccessNode
        {
            Id = 7,
            Role = AccessRole.Slider,
            Name = "Volume",
            Description = "how loud it is",
            Value = "40%",
            HasNumber = true,
            Number = 40.0,
            Min = 0.0,
            Max = 100.0,
            Step = 5.0,
            Bounds = new Rect(1.0f, 2.0f, 30.0f, 4.0f),
            PositionInSet = 2,
            SetSize = 5,
            Level = 1,
            RowCount = 3,
            ColumnCount = 4,
            RowIndex = 2,
            States = Accessibility.AccessFocusable,
            Actions = Accessibility.AccessActionBit(AccessAction.Increment),
        };
        source.Children.Add(11);
        source.LabelledBy.Add(12);
        source.DescribedBy.Add(13);
        source.Controls.Add(14);

        AccessNode copy = new AccessNode();
        copy.Set(source);

        Assert.Equal(7u, copy.Id);
        Assert.Equal(AccessRole.Slider, copy.Role);
        Assert.Equal("Volume", copy.Name);
        Assert.Equal("how loud it is", copy.Description);
        Assert.Equal("40%", copy.Value);
        Assert.True(copy.HasNumber);
        Assert.Equal(40.0, copy.Number);
        Assert.Equal(0.0, copy.Min);
        Assert.Equal(100.0, copy.Max);
        Assert.Equal(5.0, copy.Step);
        Assert.Equal(30.0f, copy.Bounds.Width);
        Assert.Equal(2, copy.PositionInSet);
        Assert.Equal(5, copy.SetSize);
        Assert.Equal(1, copy.Level);
        Assert.Equal(3, copy.RowCount);
        Assert.Equal(4, copy.ColumnCount);
        Assert.Equal(2, copy.RowIndex);
        Assert.True(copy.Has(Accessibility.AccessFocusable));
        Assert.True(copy.Takes(AccessAction.Increment));
        Assert.Equal([11ul], copy.Children);
        Assert.Equal([12ul], copy.LabelledBy);
        Assert.Equal([13ul], copy.DescribedBy);
        Assert.Equal([14ul], copy.Controls);

        // The lists are the copy's own: the source moving on leaves it alone.
        source.Children.Add(99);
        source.LabelledBy.Clear();
        Assert.Single(copy.Children);
        Assert.Single(copy.LabelledBy);

        // Copying from itself changes nothing and loses nothing.
        copy.Set(copy);
        Assert.Single(copy.Children);
        Assert.Equal("Volume", copy.Name);
    }

    [Fact]
    public void AnUpdatesSetCopiesEveryNodeAndFindLooksThemUp()
    {
        AccessTreeUpdate source = new AccessTreeUpdate
        {
            Root = 1,
            Full = true,
            Focus = 3,
        };
        source.Nodes.Add(new AccessNode { Id = 1, Role = AccessRole.Window, Name = "Window" });
        source.Nodes.Add(new AccessNode { Id = 3, Role = AccessRole.Button, Name = "Open" });

        AccessTreeUpdate copy = new AccessTreeUpdate();
        copy.Set(source);

        Assert.Equal(1u, copy.Root);
        Assert.True(copy.Full);
        Assert.Equal(3u, copy.Focus);
        Assert.Equal(2, copy.Nodes.Count);

        AccessNode? found = copy.Find(3);
        Assert.NotNull(found);
        Assert.Equal("Open", found.Name);
        Assert.Equal(AccessRole.Button, found.Role);
        Assert.Null(copy.Find(99));

        // Each node is a copy, not the source's: renaming one there leaves the update alone.
        Assert.NotSame(source.Nodes[1], copy.Nodes[1]);
        source.Nodes[1].Name = "Shut";
        Assert.Equal("Open", copy.Find(3)!.Name);

        // And the node list is its own.
        source.Nodes.Clear();
        Assert.Equal(2, copy.Nodes.Count);

        copy.Set(copy);
        Assert.Equal(2, copy.Nodes.Count);
    }

    [Fact]
    public void ARequestsSetCopiesIt()
    {
        AccessActionRequest source = new AccessActionRequest
        {
            Target = Accessibility.AccessItemIdBit | 5,
            Action = AccessAction.SetValue,
            Text = "typed",
            HasNumber = true,
            Number = 12.5,
        };

        AccessActionRequest copy = new AccessActionRequest();
        copy.Set(source);

        Assert.Equal(source.Target, copy.Target);
        Assert.True(Accessibility.IsAccessItemId(copy.Target));
        Assert.Equal(AccessAction.SetValue, copy.Action);
        Assert.Equal("typed", copy.Text);
        Assert.True(copy.HasNumber);
        Assert.Equal(12.5, copy.Number);

        // A fresh request asks for focus and carries no number, which is what a platform that says
        // nothing means.
        AccessActionRequest fresh = new AccessActionRequest();
        Assert.Equal(AccessAction.Focus, fresh.Action);
        Assert.False(fresh.HasNumber);
        Assert.Empty(fresh.Text);
    }
}
