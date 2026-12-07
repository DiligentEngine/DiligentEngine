using Diligent.Core;
using Xunit;

namespace Diligent.PropertyAnimation.Tests;

/// Resolving a property path, and reading and writing through it.
public class PropertyBindingTests
{
    [Fact]
    public void ALeafPathIsOneLink()
    {
        PropertyBinding binding = new PropertyBinding();
        PropertyBindingResolver.Resolve(typeof(AnimComponent), "Position", binding);

        Assert.True(binding.IsResolved);
        Assert.Single(binding.Chain);
    }

    [Fact]
    public void ANestedPathIsOneLinkPerSegment()
    {
        PropertyBinding binding = new PropertyBinding();
        PropertyBindingResolver.Resolve(typeof(AnimComponent), "Light.Tint", binding);

        Assert.True(binding.IsResolved);
        Assert.Equal(2, binding.Chain.Count);
    }

    [Fact]
    public void AMissingSegmentDoesNotResolve()
    {
        PropertyBinding binding = new PropertyBinding();
        PropertyBindingResolver.Resolve(typeof(AnimComponent), "Missing", binding);
        Assert.False(binding.IsResolved);
    }

    [Fact]
    public void AnEmptyPathDoesNotResolve()
    {
        PropertyBinding binding = new PropertyBinding();
        PropertyBindingResolver.Resolve(typeof(AnimComponent), string.Empty, binding);
        Assert.False(binding.IsResolved);
    }

    /// A LEAF VALUE ends the path even though it has components of its own: a vector's parts are
    /// not separately animated, the whole vector is.
    [Fact]
    public void AValuePathCannotBeWalkedIntoFurther()
    {
        PropertyBinding binding = new PropertyBinding();
        PropertyBindingResolver.Resolve(typeof(AnimComponent), "Position.X", binding);
        Assert.False(binding.IsResolved);
    }

    [Fact]
    public void AMissingSegmentAfterAGoodOneDoesNotResolve()
    {
        PropertyBinding binding = new PropertyBinding();
        PropertyBindingResolver.Resolve(typeof(AnimComponent), "Light.Missing", binding);
        Assert.False(binding.IsResolved);
    }

    /// A resolve that fails leaves NOTHING behind, so a binding reused across paths never carries
    /// a half walked chain into its next use.
    [Fact]
    public void AFailedResolveClearsWhatItHadWalked()
    {
        PropertyBinding binding = new PropertyBinding();
        PropertyBindingResolver.Resolve(typeof(AnimComponent), "Light.Tint", binding);
        Assert.Equal(2, binding.Chain.Count);

        PropertyBindingResolver.Resolve(typeof(AnimComponent), "Light.Missing", binding);
        Assert.Empty(binding.Chain);
    }

    [Fact]
    public void AWriteReachesALeafProperty()
    {
        AnimComponent component = new AnimComponent();
        PropertyBinding binding = new PropertyBinding();
        PropertyBindingResolver.Resolve(typeof(AnimComponent), "Position", binding);

        Assert.True(PropertyBindingResolver.Write(binding, component,
            PropertyValue.FromFloat3(new Float3(1.0f, 2.0f, 3.0f))).IsOk);
        Assert.True(Near(component.Position.X, 1.0f));
        Assert.True(Near(component.Position.Y, 2.0f));
        Assert.True(Near(component.Position.Z, 3.0f));
    }

    /// The nested VALUE member is the case the write has to store back up the chain: setting Tint
    /// on the Light box mutates that box alone, so the box has to go back into the component.
    [Fact]
    public void AWriteReachesANestedProperty()
    {
        AnimComponent component = new AnimComponent();
        PropertyBinding binding = new PropertyBinding();
        PropertyBindingResolver.Resolve(typeof(AnimComponent), "Light.Tint", binding);

        Assert.True(PropertyBindingResolver.Write(binding, component,
            PropertyValue.FromColor(new Color(0.5f, 0.25f, 0.125f, 1.0f))).IsOk);
        Assert.True(Near(component.Light.Tint.R, 0.5f));
        Assert.True(Near(component.Light.Tint.G, 0.25f));
        Assert.True(Near(component.Light.Tint.B, 0.125f));
    }

    /// The nested sub object is re-derived on EVERY write rather than cached, so a second one
    /// lands just as squarely as the first.
    [Fact]
    public void ASecondWriteWalksTheChainAgain()
    {
        AnimComponent component = new AnimComponent();
        PropertyBinding binding = new PropertyBinding();
        PropertyBindingResolver.Resolve(typeof(AnimComponent), "Light.Tint", binding);

        Assert.True(PropertyBindingResolver.Write(binding, component,
            PropertyValue.FromColor(new Color(0.5f, 0.0f, 0.0f, 1.0f))).IsOk);
        Assert.True(PropertyBindingResolver.Write(binding, component,
            PropertyValue.FromColor(new Color(0.9f, 0.0f, 0.0f, 1.0f))).IsOk);
        Assert.True(Near(component.Light.Tint.R, 0.9f));
    }

    [Fact]
    public void AWriteThroughAnUnresolvedBindingFailsCleanly()
    {
        AnimComponent component = new AnimComponent();
        PropertyBinding binding = new PropertyBinding();
        PropertyBindingResolver.Resolve(typeof(AnimComponent), "Nope", binding);

        Assert.True(PropertyBindingResolver.Write(binding, component,
            PropertyValue.FromFloat(1.0f)).IsError);
    }

    /// A value of the wrong kind is REFUSED rather than written: the alternative is the wrong
    /// thing landing in the field.
    [Fact]
    public void AWriteOfTheWrongKindIsRefused()
    {
        AnimComponent component = new AnimComponent();
        PropertyBinding binding = new PropertyBinding();
        PropertyBindingResolver.Resolve(typeof(AnimComponent), "Position", binding);

        Assert.True(PropertyBindingResolver.Write(binding, component,
            PropertyValue.FromFloat(1.0f)).IsError);
        Assert.True(Near(component.Position.X, 0.0f));
    }

    [Fact]
    public void AWriteWithNoInstanceFailsCleanly()
    {
        PropertyBinding binding = new PropertyBinding();
        PropertyBindingResolver.Resolve(typeof(AnimComponent), "Position", binding);

        Assert.True(PropertyBindingResolver.Write(binding, null,
            PropertyValue.FromFloat3(new Float3(1.0f, 2.0f, 3.0f))).IsError);
    }

    [Fact]
    public void AReadAnswersTheLiveValue()
    {
        AnimComponent component = new AnimComponent
        {
            Position = new Float3(7.0f, 8.0f, 9.0f),
            Light = new AnimLight { Tint = new Color(0.2f, 0.3f, 0.4f, 1.0f) },
            Intensity = 2.5f,
        };

        PropertyBinding position = new PropertyBinding();
        PropertyBindingResolver.Resolve(typeof(AnimComponent), "Position", position);
        PropertyBinding tint = new PropertyBinding();
        PropertyBindingResolver.Resolve(typeof(AnimComponent), "Light.Tint", tint);
        PropertyBinding intensity = new PropertyBinding();
        PropertyBindingResolver.Resolve(typeof(AnimComponent), "Intensity", intensity);

        Assert.True(Near(PropertyBindingResolver.Read(position, component).Vector.X, 7.0f));
        Assert.True(Near(PropertyBindingResolver.Read(tint, component).Color.G, 0.3f));
        Assert.True(Near(PropertyBindingResolver.Read(intensity, component).Scalar, 2.5f));
    }

    /// A snapshot taken before a transient write RESTORES exactly, which is what an in scene
    /// preview relies on.
    [Fact]
    public void ASnapshotRestoresWhatWasThere()
    {
        AnimComponent component = new AnimComponent
        {
            Position = new Float3(7.0f, 8.0f, 9.0f),
        };

        PropertyBinding binding = new PropertyBinding();
        PropertyBindingResolver.Resolve(typeof(AnimComponent), "Position", binding);

        PropertyValue snapshot = PropertyBindingResolver.Read(binding, component);
        Assert.True(snapshot.HasValue);

        Assert.True(PropertyBindingResolver.Write(binding, component,
            PropertyValue.FromFloat3(new Float3(-1.0f, -1.0f, -1.0f))).IsOk);
        Assert.True(Near(component.Position.X, -1.0f));

        Assert.True(PropertyBindingResolver.Write(binding, component, snapshot).IsOk);
        Assert.True(Near(component.Position.X, 7.0f));
        Assert.True(Near(component.Position.Z, 9.0f));
    }

    [Fact]
    public void AReadThroughAnUnresolvedBindingIsEmpty()
    {
        AnimComponent component = new AnimComponent();
        PropertyBinding binding = new PropertyBinding();
        PropertyBindingResolver.Resolve(typeof(AnimComponent), "Nope", binding);

        Assert.False(PropertyBindingResolver.Read(binding, component).HasValue);
    }

    /// A leaf whose type is not one a track animates reads as nothing rather than as whichever
    /// kind happens to be first.
    [Fact]
    public void AReadOfAnUnanimatableLeafIsEmpty()
    {
        AnimComponent component = new AnimComponent();
        PropertyBinding binding = new PropertyBinding();
        PropertyBindingResolver.Resolve(typeof(AnimComponent), "Light", binding);

        Assert.True(binding.IsResolved);
        Assert.False(PropertyBindingResolver.Read(binding, component).HasValue);
    }

    [Fact]
    public void ARotationRoundTripsThroughItsBinding()
    {
        AnimComponent component = new AnimComponent();
        PropertyBinding binding = new PropertyBinding();
        PropertyBindingResolver.Resolve(typeof(AnimComponent), "Rotation", binding);

        Quaternion turn = Quaternion.FromAxisAngle(new Float3(0.0f, 1.0f, 0.0f), 1.0f);
        Assert.True(PropertyBindingResolver.Write(binding, component,
            PropertyValue.FromQuaternion(turn)).IsOk);

        Quaternion read = PropertyBindingResolver.Read(binding, component).Rotation;
        Assert.True(Near(read.Y, turn.Y));
        Assert.True(Near(read.W, turn.W));
    }

    private static bool Near(float a, float b, float epsilon = 0.001f) =>
        System.Math.Abs(a - b) <= epsilon;
}
