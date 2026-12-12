using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Editor.Core;
using Diligent.GUI;
using Xunit;

namespace Diligent.Editor.App.Tests;

/// Types to ask for a glyph: one with an icon of its own and a category, one taking the generic.
///
/// The Beef marked these `[AlwaysInclude]` so its linker kept their type data; a C# type the test
/// names is referenced and its metadata is there to read.
[Category("Rendering")]
public class SlotGlyphAsset
{
}

public class SlotPlainAsset
{
}

/// The asset slot: a verb shows once wired (open, reveal and clear only with something
/// referenced), an empty slot says None, each verb runs once per click, a click on the slot picks,
/// and a dragged asset of a type it takes is dropped on it while one it does not take, or several,
/// is refused, saying why. Then open, reveal and clear unwired over a value, the empty look coming
/// back, a slot with no drop callback no target, another payload not refused, the any-asset
/// wildcard, the glyph following the type, and the kept helpers (Accepts and RejectionText) for an
/// owner's own checks and toasts.
public class AssetPickerSlotTests
{
    private static readonly Guid Wood = new Guid(0x1234, 0x5678, 0, [0, 0, 0, 0, 0, 0, 0, 0]);

    private static readonly Guid Oak = new Guid(9, 9, 0, [0, 0, 0, 0, 0, 0, 0, 0]);

    [Fact]
    public void TheVerbsShowOnceWiredOpenRevealAndClearOnlyWithSomethingReferencedEmptySaysNone()
    {
        AssetPickerSlot slot = new AssetPickerSlot();
        Assert.Equal("Not set", slot.ShownName);
        Assert.True(slot.HasClass("empty"));
        Assert.False(slot.HasValue);
        Assert.False(slot.PickButton.Displayed);

        int picks = 0;
        int opens = 0;
        int reveals = 0;
        int clears = 0;
        slot.SetOnPick(() => picks++);
        slot.SetOnOpen(() => opens++);
        slot.SetOnReveal(() => reveals++);
        slot.SetOnClear(() => clears++);
        Assert.True(slot.PickButton.Displayed);
        Assert.False(slot.OpenButton.Displayed);
        Assert.False(slot.RevealButton.Displayed);
        Assert.False(slot.ClearButton.Displayed);

        slot.SetValue("Wood");
        Assert.False(slot.HasClass("empty"));
        Assert.True(slot.HasValue);
        Assert.Equal("Wood", slot.ShownName);
        Assert.True(slot.OpenButton.Displayed);
        Assert.True(slot.RevealButton.Displayed);
        Assert.True(slot.ClearButton.Displayed);

        Assert.True(slot.PickButton.HandleActivate());
        Assert.True(slot.OpenButton.HandleActivate());
        Assert.True(slot.RevealButton.HandleActivate());
        Assert.True(slot.ClearButton.HandleActivate());
        Assert.Equal(1, picks);
        Assert.Equal(1, opens);
        Assert.Equal(1, reveals);
        Assert.Equal(1, clears);
    }

    /// Something referenced is not enough: open, reveal and clear wait for their owner too.
    [Fact]
    public void OpenRevealAndClearUnwiredStayHiddenOverAValue()
    {
        AssetPickerSlot slot = new AssetPickerSlot();
        slot.SetValue("Wood");
        Assert.False(slot.PickButton.Displayed);
        Assert.False(slot.OpenButton.Displayed);
        Assert.False(slot.RevealButton.Displayed);
        Assert.False(slot.ClearButton.Displayed);

        slot.SetOnOpen(() => { });
        Assert.True(slot.OpenButton.Displayed);
        Assert.False(slot.RevealButton.Displayed);
        Assert.False(slot.ClearButton.Displayed);

        slot.SetOnReveal(() => { });
        Assert.True(slot.RevealButton.Displayed);
        Assert.False(slot.ClearButton.Displayed);

        slot.SetOnClear(() => { });
        Assert.True(slot.ClearButton.Displayed);
    }

    /// Cleared, it says None again, looks empty and hides open, reveal and clear.
    [Fact]
    public void ClearedItSaysNoneAgainAndHidesOpenRevealAndClear()
    {
        AssetPickerSlot slot = new AssetPickerSlot();
        slot.SetOnPick(() => { });
        slot.SetOnOpen(() => { });
        slot.SetOnReveal(() => { });
        slot.SetOnClear(() => { });
        slot.SetValue("Wood");
        slot.SetValue(string.Empty);
        Assert.Equal("Not set", slot.ShownName);
        Assert.True(slot.HasClass("empty"));
        Assert.False(slot.HasValue);
        Assert.True(slot.PickButton.Displayed, "an empty slot keeps pick");
        Assert.False(slot.OpenButton.Displayed);
        Assert.False(slot.RevealButton.Displayed);
        Assert.False(slot.ClearButton.Displayed);
    }

    /// A click on the slot itself (its name lets the pointer through) picks; unwired, it is not
    /// taken.
    [Fact]
    public void AClickOnTheSlotPicks()
    {
        SlotBed bed = new SlotBed();
        int picks = 0;
        bed.Slot.SetOnPick(() => picks++);
        bed.Slot.SetValue("Wood");
        bed.Root.UpdateLayout();
        Assert.Same(bed.Slot, bed.Root.OverFind(bed.Far));

        bed.D.InjectMouseDown(bed.Far, MouseButton.Left);
        bed.D.InjectMouseUp(bed.Far, MouseButton.Left);
        Assert.Equal(1, picks);

        // A right click is not a pick.
        bed.D.InjectMouseDown(bed.Far, MouseButton.Right);
        bed.D.InjectMouseUp(bed.Far, MouseButton.Right);
        Assert.Equal(1, picks);
    }

    [Fact]
    public void ADraggedAssetOfATypeItTakesDropsOnItAnotherTypeIsRefusedSayingWhy()
    {
        SlotBed bed = new SlotBed();
        bed.Slot.SetAcceptedTypes(new[] { "MaterialAsset" });

        int dropped = 0;
        Guid assigned = Guid.Empty;
        bed.Slot.SetOnDropped(id =>
        {
            dropped++;
            assigned = id;
        });

        bed.Root.UpdateLayout();

        bed.DragAsset(Wood, "MaterialAsset", "Wood");
        Assert.Same(bed.Slot, bed.D.DropTarget);
        Assert.Equal(DropEffect.Link, bed.D.DropEffect);
        Assert.Equal("Use Wood", bed.D.DropReason);
        bed.Release();
        Assert.Equal(1, dropped);
        Assert.Equal(Wood, assigned);

        // Full or short, the type matches as AssetTypeNames.Matches has it.
        bed.DragAsset(Wood, "Diligent.Materials.MaterialAsset", "Wood");
        Assert.Same(bed.Slot, bed.D.DropTarget);
        bed.Release();
        Assert.Equal(2, dropped);

        bed.DragAsset(Oak, "TextureAsset", "Brick");
        Assert.Null(bed.D.DropTarget);
        Assert.Equal("Brick is a TextureAsset, not one this takes", bed.D.DropReason);
        bed.Release();
        Assert.Equal(2, dropped);
    }

    /// A slot holds one asset: several are refused, saying it takes one, even of a type it takes;
    /// a run of one drops as the one.
    [Fact]
    public void SeveralDraggedAssetsAreRefusedSayingItTakesOne()
    {
        SlotBed bed = new SlotBed();
        bed.Slot.SetAcceptedTypes(new[] { "MaterialAsset" });

        int dropped = 0;
        Guid assigned = Guid.Empty;
        bed.Slot.SetOnDropped(id =>
        {
            dropped++;
            assigned = id;
        });

        bed.Root.UpdateLayout();

        bed.DragAssets([
            new AssetDrag(Wood, "MaterialAsset", "Wood"),
            new AssetDrag(Oak, "MaterialAsset", "Oak"),
        ]);

        Assert.Null(bed.D.DropTarget);
        Assert.Equal("This takes one asset", bed.D.DropReason);
        bed.Release();
        Assert.Equal(0, dropped);

        bed.DragAssets([new AssetDrag(Wood, "MaterialAsset", "Wood")]);
        Assert.Same(bed.Slot, bed.D.DropTarget);
        bed.Release();
        Assert.Equal(1, dropped);
        Assert.Equal(Wood, assigned);
    }

    /// Not a target with no one to assign a drop: an asset of any type passes it by, unrefused.
    [Fact]
    public void WithNoDropCallbackItIsNoDropTarget()
    {
        SlotBed bed = new SlotBed();
        bed.Slot.SetAcceptedTypes(new[] { "MaterialAsset" });
        bed.DragAsset(Wood, "MaterialAsset", "Wood");
        Assert.Null(bed.D.DropTarget);
        Assert.Equal(string.Empty, bed.D.DropReason);
        bed.D.CancelDrag();
    }

    /// What is not an asset is not the slot's to refuse: the walk goes on past it.
    [Fact]
    public void AnotherPayloadIsNotRefused()
    {
        SlotBed bed = new SlotBed();
        int dropped = 0;
        bed.Slot.SetOnDropped(id => dropped++);

        DragRequest request = new DragRequest();
        request.Payload.Type = "text";
        request.Payload.Value = "hello";
        bed.Start(request);
        Assert.Null(bed.D.DropTarget);
        Assert.Equal(string.Empty, bed.D.DropReason);
        bed.Release();
        Assert.Equal(0, dropped);
    }

    /// No types, or the wildcard among them, takes any asset.
    [Fact]
    public void NoTypesOrTheWildcardTakeAnyAsset()
    {
        SlotBed bed = new SlotBed();
        int dropped = 0;
        bed.Slot.SetOnDropped(id => dropped++);

        bed.DragAsset(Wood, "TextureAsset", "Brick");
        Assert.Same(bed.Slot, bed.D.DropTarget);
        bed.Release();
        Assert.Equal(1, dropped);

        bed.Slot.SetAcceptedTypes(new[] { "MaterialAsset", AssetPickerSlot.AnyAsset });
        bed.DragAsset(Wood, "TextureAsset", "Brick");
        Assert.Same(bed.Slot, bed.D.DropTarget);
        bed.Release();
        Assert.Equal(2, dropped);
    }

    /// The glyph is the referenced type's, as EditorIcons finds it: its icon and its category's
    /// class, the class before it taken off; shown only with something referenced.
    [Fact]
    public void TheGlyphFollowsTheType()
    {
        EditorIcons icons = new EditorIcons(path =>
            (path == "Editor/Icons/Types/SlotGlyphAsset.svg")
            || (path == "Editor/Icons/Types/Asset.svg"));

        AssetPickerSlot slot = new AssetPickerSlot();
        slot.SetGlyph(icons.For(typeof(SlotGlyphAsset), "Asset"));
        Assert.Equal("Editor/Icons/Types/SlotGlyphAsset.svg", slot.GlyphImage.Source);
        Assert.True(slot.GlyphImage.HasClass("cat-rendering"));
        Assert.False(slot.GlyphImage.Displayed, "nothing referenced: no glyph");

        slot.SetValue("Wood");
        Assert.True(slot.GlyphImage.Displayed);

        slot.SetGlyph(icons.For(typeof(SlotPlainAsset), "Asset"));
        Assert.Equal("Editor/Icons/Types/Asset.svg", slot.GlyphImage.Source);
        Assert.False(slot.GlyphImage.HasClass("cat-rendering"), "the old type's tint goes");
        Assert.True(slot.GlyphImage.HasClass("slot-glyph"));
        Assert.True(slot.GlyphImage.Displayed);

        slot.SetGlyph(string.Empty);
        Assert.False(slot.GlyphImage.Displayed, "no glyph to show");
    }

    /// The helpers an owner checks a type with and words a refusal's toast with: the wildcard
    /// takes any asset and reads as words; types match full or short; every type taken is named.
    [Fact]
    public void AcceptsAndRejectionTextNameTheTypesAndTheWildcard()
    {
        string[] materials = ["MaterialAsset"];
        Assert.True(AssetPickerSlot.Accepts(materials, "MaterialAsset"));
        Assert.True(AssetPickerSlot.Accepts(materials, "Diligent.Materials.MaterialAsset"));
        Assert.False(AssetPickerSlot.Accepts(materials, "TextureAsset"));

        string[] any = [AssetPickerSlot.AnyAsset];
        Assert.True(AssetPickerSlot.Accepts(any, "TextureAsset"));
        Assert.False(AssetPickerSlot.Accepts([], "TextureAsset"));

        string[] meshes = ["StaticMeshAsset", "SkinnedMeshAsset", AssetPickerSlot.AnyAsset];
        Assert.Equal(
            "brick is a TextureAsset - this field takes StaticMeshAsset, SkinnedMeshAsset or any asset",
            AssetPickerSlot.RejectionText("brick", "TextureAsset", meshes, "field"));
        Assert.Equal("boom is an AudioClipAsset - this list takes MaterialAsset",
            AssetPickerSlot.RejectionText("boom", "AudioClipAsset", materials, "list"));
        Assert.Equal("boom is an AudioClipAsset - this list takes no asset",
            AssetPickerSlot.RejectionText("boom", "AudioClipAsset", [], "list"));
    }

    /// What a slot takes is asked of the reference services (the builders': what makes a Material,
    /// a Texture), so a preview's slot takes every asset that cooks to it; none when they cannot
    /// say.
    [Fact]
    public void ItTakesTheTypesTheServicesSayMakeItsTarget()
    {
        AssetPickerSlot slot = new AssetPickerSlot();
        ResourceRefServices refs = new ResourceRefServices
        {
            AcceptedTypes = (target, outTypes) =>
            {
                if (target == typeof(string))
                {
                    outTypes.Add("TextureAsset");
                    outTypes.Add("RenderTextureAsset");
                }
            },
        };

        slot.AcceptTypesOf(refs, typeof(string));
        Assert.Equal(2, slot.AcceptedTypes.Count);
        Assert.Equal("TextureAsset", slot.AcceptedTypes[0]);
        Assert.Equal("RenderTextureAsset", slot.AcceptedTypes[1]);

        slot.AcceptTypesOf(null, typeof(string));
        Assert.Empty(slot.AcceptedTypes);
    }

    /// A slot in a GUI of its own, 400 by 200, its row 200 by 24, with a panel the drags start
    /// from.
    private sealed class SlotBed
    {
        internal SlotBed()
        {
            Root = GuiFixtures.NewScene(400.0f, 200.0f);
            Slot = new AssetPickerSlot();
            Slot.EditLayoutStyle(s =>
            {
                // The sheet's `.slot`, which the test loads none of.
                s.Direction = FlexDirection.Row;
                s.Width = LayoutLength.Px(200.0f);
                s.Height = LayoutLength.Px(24.0f);
            });

            Root.AddChild(Slot);
            Source = new Panel();
            Root.AddChild(Source);
            Root.UpdateLayout();
        }

        internal SceneRoot Root { get; }

        internal AssetPickerSlot Slot { get; }

        internal Panel Source { get; }

        internal EventDispatcher D => Root.EventDispatcher;

        /// A point on the slot, left of its verbs.
        internal Float2 Over
        {
            get
            {
                Rect at = Slot.ScreenBounds;
                return new Float2(at.X + 20.0f, at.Y + 12.0f);
            }
        }

        /// A point on the slot past its verbs, which sit at its start in the test's row.
        internal Float2 Far
        {
            get
            {
                Rect at = Slot.ScreenBounds;
                return new Float2(at.X + 190.0f, at.Y + 12.0f);
            }
        }

        /// Drags the asset from the source with the pointer over the slot, and asks there.
        internal void DragAsset(Guid id, string typeName, string name)
        {
            DragRequest request = new DragRequest();
            AssetDrag.Payload(id, typeName, name, request.Payload);
            Start(request);
        }

        /// Drags `assets` (a browser's selection) from the source with the pointer over the slot,
        /// and asks there.
        internal void DragAssets(ReadOnlySpan<AssetDrag> assets)
        {
            DragRequest request = new DragRequest();
            AssetDrag.Payload(assets, request.Payload);
            Start(request);
        }

        internal void Start(DragRequest request)
        {
            _ = D.InjectMouseMove(Over);
            D.StartDrag(Source, request);
            D.RequeryDrag();
        }

        internal void Release() => D.InjectMouseUp(Over, MouseButton.Left);
    }
}
