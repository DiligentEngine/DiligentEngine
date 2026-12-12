using System.Collections.Generic;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Xunit;

namespace Diligent.Editor.Generic.Tests;

/// Headless: the serialize-driven scan and patch machinery is pure over any ISerializable,
/// covered with the probe asset. The page over it is GenericPageTests'.
public class AssetFormTests
{
    [Fact]
    public void ScanRecordsEveryFieldKindIncludingVersionGatedAndArrayElements()
    {
        FormProbeAsset asset = new FormProbeAsset();
        asset.Weights.Add(0.25f);
        asset.Weights.Add(0.75f);

        List<AssetFormField> fields = [];
        Assert.True(AssetForm.Scan(asset, fields).IsOk);

        int friction = AssetForm.IndexOf(fields, "friction");
        Assert.True(friction >= 0);
        Assert.Equal(AssetFormFieldKind.Scalar, fields[friction].Kind);
        Assert.True(Near(fields[friction].FloatValue, 0.5));

        int note = AssetForm.IndexOf(fields, "note");
        Assert.True(note >= 0);
        Assert.Equal("hello", fields[note].TextValue);

        int mesh = AssetForm.IndexOf(fields, "mesh");
        Assert.True(mesh >= 0);
        Assert.Equal(AssetFormFieldKind.Guid, fields[mesh].Kind);
        Assert.Equal(asset.Mesh, fields[mesh].GuidValue);

        // Unkeyed array elements label as weights[i].
        Assert.True(AssetForm.IndexOf(fields, "weights[0]") >= 0);
        Assert.True(AssetForm.IndexOf(fields, "weights[1]") >= 0);

        int blob = AssetForm.IndexOf(fields, "blob");
        Assert.True(blob >= 0);
        Assert.Equal(AssetFormFieldKind.Blob, fields[blob].Kind);
        Assert.Equal(4, fields[blob].BlobValue.Count);
        Assert.False(fields[blob].Editable);

        // The version-gated field appears: the envelope carries the current data version.
        Assert.True(AssetForm.IndexOf(fields, "gated") >= 0);

        // The value-conditional field does not, HasExtra being false.
        Assert.True(AssetForm.IndexOf(fields, "extra") < 0);

        // The envelope's own entries are structural, never editable.
        int version = AssetForm.IndexOf(fields, "version");
        Assert.True(version >= 0);
        Assert.False(fields[version].Editable);
    }

    [Fact]
    public void APatchChangesExactlyTheTargetField()
    {
        FormProbeAsset asset = new FormProbeAsset();
        asset.Weights.Add(0.25f);

        List<AssetFormField> fields = [];
        Assert.True(AssetForm.Scan(asset, fields).IsOk);

        int friction = AssetForm.IndexOf(fields, "friction");
        Assert.True(friction >= 0);

        AssetFormField patch = new AssetFormField();
        fields[friction].CopyTo(patch);
        patch.FloatValue = 0.9;
        Assert.True(AssetForm.ApplyField(asset, fields, friction, patch).IsOk);

        Assert.True(Near(asset.Friction, 0.9), "patched");
        Assert.Equal(3, asset.Group);
        Assert.True(asset.Enabled);
        Assert.Equal("hello", asset.Note);
        Assert.Single(asset.Weights);
        Assert.True(Near(asset.Weights[0], 0.25));
        Assert.True(Near(asset.Gated, 7.0));
        Assert.Equal(3, asset.Blob[2]);
    }

    [Fact]
    public void AConditionalBranchPatchChangesTheShapeAndTheRescanDetectsIt()
    {
        FormProbeAsset asset = new FormProbeAsset();
        List<AssetFormField> fields = [];
        Assert.True(AssetForm.Scan(asset, fields).IsOk);

        int hasExtra = AssetForm.IndexOf(fields, "hasExtra");
        Assert.True(hasExtra >= 0);

        AssetFormField patch = new AssetFormField();
        fields[hasExtra].CopyTo(patch);

        // True: Serialize now includes extra.
        patch.IntValue = 1;
        _ = AssetForm.ApplyField(asset, fields, hasExtra, patch);
        Assert.True(asset.HasExtra);

        List<AssetFormField> rescanned = [];
        Assert.True(AssetForm.Scan(asset, rescanned).IsOk);
        Assert.False(AssetForm.ShapeEquals(fields, rescanned), "extra appeared");
        Assert.True(AssetForm.IndexOf(rescanned, "extra") >= 0);
    }

    [Fact]
    public void TheFallbackFactoryRoutesAnySerializableAndBespokePagesWin()
    {
        // No services: the registration only, before the context it outlives.
        AssetPageServicesSource none = new AssetPageServicesSource();
        EditorContext context = new EditorContext();
        GenericAssetPageFactory.Register(context, none);

        // The probe type routes to the fallback via its object base.
        IEditorPageFactory? found = context.Pages.FindFactory(typeof(FormProbeAsset));
        Assert.NotNull(found);
        Assert.Equal(typeof(object), found.PrimaryType);
    }

    /// Fields inside an array carry the outermost array key as their category, which the grid
    /// groups under a default-collapsed expander; top-level fields carry none.
    [Fact]
    public void ArrayElementsCarryTheArrayKeyAsTheirCategory()
    {
        FormProbeAsset asset = new FormProbeAsset();
        asset.Weights.Add(1.0f);
        asset.Weights.Add(2.0f);

        List<AssetFormField> fields = [];
        Assert.True(AssetForm.Scan(asset, fields).IsOk);

        int top = AssetForm.IndexOf(fields, "friction");
        Assert.True(top >= 0);
        Assert.Equal(string.Empty, fields[top].Category);

        int w0 = AssetForm.IndexOf(fields, "weights[0]");
        int w1 = AssetForm.IndexOf(fields, "weights[1]");
        Assert.True(w0 >= 0);
        Assert.True(w1 >= 0);
        Assert.Equal("weights", fields[w0].Category);
        Assert.Equal("weights", fields[w1].Category);
    }

    private static bool Near(double a, double b) => System.Math.Abs(a - b) < 1e-5;
}
