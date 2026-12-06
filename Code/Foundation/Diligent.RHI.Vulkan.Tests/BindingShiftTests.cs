using Diligent.RHI;
using Diligent.RHI.Vulkan;
using Xunit;

namespace Diligent.RHI.Vulkan.Tests;

/// How HLSL's four register classes are pushed apart into Vulkan's one binding space. Pure; no
/// device.
public class BindingShiftTests
{
    [Fact]
    public void TheBindingShiftsSeparateTheRegisterClasses()
    {
        BindingShifts shifts = BindingShifts.Standard;

        Assert.Equal(0u, shifts.Apply(BindingType.UniformBuffer, 0)); // b0 stays at zero
        Assert.Equal(100u, shifts.Apply(BindingType.SampledTexture, 0)); // t0 to the SRV space
        Assert.Equal(200u, shifts.Apply(BindingType.StorageBufferReadWrite, 0)); // u0 to the UAV
        Assert.Equal(300u, shifts.Apply(BindingType.Sampler, 0)); // s0 to the sampler space

        // A read only structured buffer is a `t` register in HLSL, so it takes the SRV
        // shift, unlike its read write twin. Classifying it as a UAV would point the layout
        // at a binding DXC never used.
        Assert.Equal(100u, shifts.Apply(BindingType.StorageBufferReadOnly, 0));
        Assert.Equal(200u, shifts.Apply(BindingType.StorageBufferReadWrite, 0));

        // An acceleration structure is also read through a `t` register.
        Assert.Equal(100u, shifts.Apply(BindingType.AccelerationStructure, 0));

        // And the offset within a class is preserved.
        Assert.Equal(105u, shifts.Apply(BindingType.SampledTexture, 5));
    }

    /// The Beef's switch was exhaustive over the declared values, so a value outside the
    /// enumeration could not arise and needed no answer. C# makes that case reachable and
    /// requires one; this pins what it is, which is Raptor's: the binding unshifted, so a
    /// binding type the engine grows later lands somewhere defined rather than at a shift
    /// borrowed from whichever class happened to be listed first.
    [Fact]
    public void ABindingTypeOutsideTheEnumerationIsLeftUnshifted()
    {
        BindingShifts shifts = BindingShifts.Standard;
        Assert.Equal(7u, shifts.Apply((BindingType)9999, 7));
    }
}
