using Xunit;

namespace Diligent.GUI.Tests;

/// A widget from outside the GUI's core (as a toolkit or a game kit adds one): reflected with a
/// creator and registered under a tag of its own.
[GuiReflect(true, "game:HealthBar")]
public partial class HealthBar : UIWidget
{
    public float Health { get; set; } = 1.0f;
}

/// Reflected but with no creator: not an element type.
[GuiReflect]
public partial class Uncreatable : UIWidget
{
}

/// A second type claiming a tag the GUI's Label holds.
[GuiReflect(true, "Label")]
public partial class Impostor : UIWidget
{
}

/// Elements: the element registry any library adds to, and the element set one GUI may create
/// from, a node adding children by tag through it.
///
/// ALL EIGHT CASES OF THE BEEF SUITE. The four that turn on a slot freed when a node ends land
/// with Node's disposal, which is the port's verb for what the Beef's last ReleaseRef did; the
/// script handle's own case is the element reference's, TakeScriptWeak having been retired.
public class ElementTests
{
    [Fact]
    public void TheRegistryTakesALibrarysWidgetsAndRefusesWhatIsNotAnElement()
    {
        ElementTypes.RegisterGuiElements();
        Assert.Same(Button.StaticGuiType, ElementTypes.Find("Button"));
        Assert.Same(Panel.StaticGuiType, ElementTypes.Find("Panel"));

        // A library's widget under its namespaced tag.
        Assert.True(ElementTypes.Register(HealthBar.StaticGuiType));
        Assert.Equal("game:HealthBar", ElementTypes.TagOf(HealthBar.StaticGuiType));
        Assert.Same(HealthBar.StaticGuiType, ElementTypes.Find("game:HealthBar"));

        // Again: already there, fine.
        Assert.True(ElementTypes.Register(HealthBar.StaticGuiType));

        // No creator, or another type's tag: refused, and the tag keeps its type.
        Assert.False(ElementTypes.Register(Uncreatable.StaticGuiType));
        Assert.Null(ElementTypes.Find("Uncreatable"));
        Assert.False(ElementTypes.Register(Impostor.StaticGuiType));
        Assert.Same(Label.StaticGuiType, ElementTypes.Find("Label"));

        // A library unloading takes its widgets out.
        ElementTypes.Unregister(HealthBar.StaticGuiType);
        Assert.Null(ElementTypes.Find("game:HealthBar"));
    }

    [Fact]
    public void ANodeAddsChildrenByTagThroughItsGUIsSet()
    {
        ElementTypes.RegisterGuiElements();
        SceneRoot gui = SceneFixtures.NewScene();
        ElementSet buttonsOnly = ElementSet.None();
        buttonsOnly.Allow("Button");
        gui.Context.ElementSet = buttonsOnly;

        // Not in this GUI's set.
        Assert.Null(gui.AddElement("Label"));
        Assert.Equal(0, gui.ChildCount);

        Node? added = gui.AddElement("Button");
        Assert.IsType<Button>(added);
        Assert.Same(gui, added.Parent);

        // A detached node has no GUI and no set: nothing is created.
        Label loose = new Label();
        Assert.Null(loose.AddElement("Button"));
        Assert.Equal(0, loose.ChildCount);
    }

    [Fact]
    public void AGUIsElementSetDecidesWhatItsMarkupMayCreate()
    {
        ElementTypes.RegisterGuiElements();
        Assert.True(ElementTypes.Register(HealthBar.StaticGuiType));
        try
        {
            string markup = "<Panel><Label text=\"hp\"/><game:HealthBar/><Hp/></Panel>";

            // Everything registered, a library's widget included; an unknown tag is left out.
            {
                ElementSet all = new ElementSet();
                MarkupLoader loader = new MarkupLoader(all);
                Node? root = loader.LoadFromString(markup);
                Assert.NotNull(root);
                Assert.Equal(2, root.ChildCount);
                Assert.IsType<HealthBar>(root.GetChildAt(1));
            }

            // Only what the set allows, under its own aliases.
            {
                ElementSet limited = ElementSet.None();
                limited.Allow("Panel");
                limited.Allow("game:HealthBar");
                limited.Alias("Hp", "game:HealthBar");
                MarkupLoader loader = new MarkupLoader(limited);
                Node? root = loader.LoadFromString(markup);
                Assert.NotNull(root);

                // The Label is not allowed; Hp is a HealthBar.
                Assert.Equal(2, root.ChildCount);
                Assert.IsType<HealthBar>(root.GetChildAt(0));
                Assert.IsType<HealthBar>(root.GetChildAt(1));
            }
        }
        finally
        {
            ElementTypes.Unregister(HealthBar.StaticGuiType);
        }
    }

    [Fact]
    public void AWidgetBuiltOfPartsAddsByTagIntoItsContentAndTheChildLivesInTheTree()
    {
        ElementTypes.RegisterGuiElements();
        SceneRoot gui = SceneFixtures.NewScene();
        Expander expander = new Expander();
        gui.AddChild(expander);

        Node? added = expander.AddElement("Button");
        Assert.IsType<Button>(added);

        // Where markup's children go.
        Assert.Same(expander.Content, added.Parent);

        // WHERE THE BEEF READ RefCount == 1 HERE, the tree's hold after the maker let its own go,
        // the port has no reference count: the tree simply holds it. Its handle is an ElementRef,
        // which is what TakeScriptWeak became.
        Node.ElementRef handle = added.TakeElementRef();
        Assert.Same(added, handle.Resolve());

        // Found by id from anywhere above it, the node itself included.
        ((Button)added).Id = "ok";
        Assert.Same(added, gui.FindElement("ok"));
        Assert.Same(added, added.FindElement("ok"));
        Assert.Null(gui.FindElement("missing"));
    }

    [Fact]
    public void AFreedSlotTakenByANewElementDoesNotAnswerToTheOldReference()
    {
        SceneRoot gui = SceneFixtures.NewScene();
        Label first = new Label();
        gui.AddChild(first);
        Element<Label> old = new Element<Label>(first);
        Node.ElementRef firstRef = first.TakeElementRef();

        // WHERE THE BEEF DROPPED ITS LAST REFERENCE, which removed it and freed its slot in one,
        // this says it: Dispose takes it out of the tree and frees the slot there and then.
        first.Dispose();

        Label second = new Label();
        gui.AddChild(second);
        Element<Label> fresh = new Element<Label>(second);
        Node.ElementRef secondRef = second.TakeElementRef();

        // The slot is reused, under a new generation.
        Assert.Equal(firstRef.Slot, secondRef.Slot);
        Assert.NotEqual(firstRef.Generation, secondRef.Generation);
        Assert.False(old.IsValid);
        Assert.Same(second, fresh.Get());
    }

    [Fact]
    public void TwoGUIsKeepTheirOwnTablesAndAGUIGoingLeavesItsReferencesGone()
    {
        SceneRoot a = SceneFixtures.NewScene();
        SceneRoot b = SceneFixtures.NewScene();
        Assert.NotSame(b.ElementTable, a.ElementTable);
        Label inA = new Label();
        Label inB = new Label();
        a.AddChild(inA);
        b.AddChild(inB);
        Element<Label> weakA = new Element<Label>(inA);
        Element<Label> weakB = new Element<Label>(inB);
        Assert.Same(a.ElementTable, inA.TakeElementRef().Table);
        Assert.Same(b.ElementTable, inB.TakeElementRef().Table);

        // A's GUI goes. WHERE THE BEEF DROPPED THE ROOT'S LAST REFERENCE, whose destructor let the
        // context go, the verb here is the context's own Dispose, which disposes its roots and
        // closes its table. The handle holds the table, closed, so it reads as gone rather than
        // reaching anything; B is untouched.
        a.Context.Dispose();
        Assert.False(weakA.IsValid);
        Assert.Same(inB, weakB.Get());
    }

    [Fact]
    public void AWeakReferenceResolvesWhileTheElementLivesAndNotAfter()
    {
        SceneRoot gui = SceneFixtures.NewScene();
        Button button = new Button();

        // Detached, an element has no GUI a reference could resolve through.
        Assert.False(new Element<Button>(button).IsValid);
        gui.AddChild(button);
        Element<Button> weak = new Element<Button>(button);
        Assert.True(weak.IsValid);
        Assert.Same(button, weak.Get());

        // Out of the tree is not gone: this one is still itself, and could be added elsewhere.
        button.RemoveFromParent();
        Assert.True(weak.IsValid);

        // Disposed: gone, and nothing of it is reached again.
        button.Dispose();
        Assert.False(weak.IsValid);
    }

    [Fact]
    public void AHandleResolvesToItsNodeAndReadsNullOnceItOrItsGUIIsGone()
    {
        SceneRoot gui = SceneFixtures.NewScene();
        Label detached = new Label();

        // In no GUI: no table to resolve through.
        Assert.True(detached.TakeElementRef().IsEmpty);

        Label label = new Label();
        gui.AddChild(label);
        Node.ElementRef handle = label.TakeElementRef();
        Assert.False(handle.IsEmpty);
        Assert.Same(label, handle.Resolve());

        // One slot, taken once: asking again gives the same handle. The Beef's SameAs, which was a
        // method on its script handle, is this comparison.
        Node.ElementRef again = label.TakeElementRef();
        Assert.Same(handle.Table, again.Table);
        Assert.Equal(handle.Slot, again.Slot);
        Assert.Equal(handle.Generation, again.Generation);

        // Disposed: null, and the handle still answers rather than reaching anything.
        label.Dispose();
        Assert.Null(handle.Resolve());

        // A handle into a GUI that goes: the handle holds the table, closed, so it reads null
        // though its node is alive in this method still. WHERE THE BEEF HELD THE TABLE BY HAND
        // (AddRef, ReleaseRef), the handle's own reference is that hold.
        Label other = new Label();
        gui.AddChild(other);
        Node.ElementRef otherHandle = other.TakeElementRef();
        Assert.Same(other, otherHandle.Resolve());
        gui.Context.Dispose();
        Assert.Null(otherHandle.Resolve());
        Assert.True(otherHandle.Table!.IsClosed);
    }
}
