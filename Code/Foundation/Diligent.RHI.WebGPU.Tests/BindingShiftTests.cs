using System;
using Wgpu;
using Xunit;

namespace Diligent.RHI.WebGPU.Tests;

/// The register space shift, end to end.
///
/// The shift is the one piece of this backend that silently binds the WRONG resource when it is
/// wrong: DXC bakes the numbers into the SPIR-V, so a layout that declares different ones does
/// not fail, it feeds the shader whatever sits at the number it did declare. So these go
/// through real WebGPU validation rather than asserting the arithmetic against itself.
///
/// It takes the shared collection: WebGpuDiagnostics counts uncaptured errors PROCESS
/// WIDE, so a suite that deliberately provokes a refusal must not run beside one that
/// reads the count. Beef's runner was single threaded and needed none of this.
[Collection(SharedGlobals.Name)]
public sealed unsafe class BindingShiftTests
{
    /// Each register class lands where the table says. Read off the conversion rather than off
    /// a copy of the numbers, so the table itself is what is under test.
    [Fact]
    public void EachRegisterClassShiftsToItsOwnSpace()
    {
        // A constant buffer does not move; everything else does, and the classes must not
        // collide at the same source binding.
        Assert.Equal(0u, WebGpuConversions.ShiftedBinding(BindingType.UniformBuffer, 0));
        Assert.Equal(100u, WebGpuConversions.ShiftedBinding(BindingType.SampledTexture, 0));
        Assert.Equal(200u,
            WebGpuConversions.ShiftedBinding(BindingType.StorageBufferReadWrite, 0));
        Assert.Equal(300u, WebGpuConversions.ShiftedBinding(BindingType.Sampler, 0));

        // A StructuredBuffer is an SRV in HLSL terms, so a READ ONLY storage buffer shifts
        // with the sampled textures rather than with the writable ones. Getting this one
        // backwards is the subtle failure.
        Assert.Equal(100u,
            WebGpuConversions.ShiftedBinding(BindingType.StorageBufferReadOnly, 0));
        Assert.Equal(200u,
            WebGpuConversions.ShiftedBinding(BindingType.StorageTextureReadOnly, 0));
        Assert.Equal(300u,
            WebGpuConversions.ShiftedBinding(BindingType.ComparisonSampler, 0));

        // The shift is an offset, not a replacement.
        Assert.Equal(107u, WebGpuConversions.ShiftedBinding(BindingType.SampledTexture, 7));

        // Bindless never reaches a WebGPU layout, so it is left where it is.
        Assert.Equal(5u, WebGpuConversions.ShiftedBinding(BindingType.BindlessTextures, 5));
    }

    /// The layout ACCEPTS the shifted numbers. WebGPU validates binding indices against
    /// maxBindingsPerBindGroup, which a browser caps at a thousand, and this is what says the
    /// compact profile fits inside that.
    [Fact]
    public void AShiftedLayoutIsAcceptedByWebGpu()
    {
        WebGpuBackend backend = new WebGpuBackend();
        WGPUDevice* device = RawDevice.Request(backend);
        if (device == null)
        {
            Assert.Skip("no usable WebGPU adapter on this machine");
            return;
        }

        try
        {
            BindGroupLayoutEntry[] entries =
            [
                new BindGroupLayoutEntry
                {
                    Binding = 0,
                    Type = BindingType.UniformBuffer,
                    Visibility = ShaderStage.Vertex,
                },
                new BindGroupLayoutEntry
                {
                    Binding = 0,
                    Type = BindingType.SampledTexture,
                    Visibility = ShaderStage.Fragment,
                    TextureDimension = TextureViewDimension.Texture2D,
                    TextureSampleType = TextureSampleType.Float,
                },
                new BindGroupLayoutEntry
                {
                    Binding = 0,
                    Type = BindingType.Sampler,
                    Visibility = ShaderStage.Fragment,
                },
            ];

            WebGpuBindGroupLayout layout = new WebGpuBindGroupLayout();
            BindGroupLayoutDesc desc = new BindGroupLayoutDesc
            {
                Entries = entries,
                Label = "shifted",
            };

            Assert.False(layout.Initialize(device, desc).IsError,
                "three classes at source binding zero coexist once shifted");

            // And the layout kept the UNSHIFTED entries, which is what the bind group
            // replays to reach the same numbers.
            Assert.Equal(3, layout.Entries.Length);
            foreach (BindGroupLayoutEntry entry in layout.Entries)
            {
                Assert.Equal(0u, entry.Binding);
            }

            layout.Destroy();
        }
        finally
        {
            WgpuNative.wgpuDeviceRelease(device);
            backend.Destroy();
        }
    }

    /// A binding ARRAY has no core WebGPU shape, so the layout refuses it rather than creating
    /// something that silently binds one element.
    [Fact]
    public void ABindingArrayIsRefused()
    {
        WebGpuBackend backend = new WebGpuBackend();
        WGPUDevice* device = RawDevice.Request(backend);
        if (device == null)
        {
            Assert.Skip("no usable WebGPU adapter on this machine");
            return;
        }

        try
        {
            BindGroupLayoutEntry[] entries =
            [
                new BindGroupLayoutEntry
                {
                    Binding = 0,
                    Type = BindingType.SampledTexture,
                    Visibility = ShaderStage.Fragment,
                    TextureDimension = TextureViewDimension.Texture2D,
                    TextureSampleType = TextureSampleType.Float,
                    Count = 8,
                },
            ];

            WebGpuBindGroupLayout layout = new WebGpuBindGroupLayout();
            BindGroupLayoutDesc desc = new BindGroupLayoutDesc { Entries = entries };
            Assert.True(layout.Initialize(device, desc).IsError,
                "a count above one is refused");
        }
        finally
        {
            WgpuNative.wgpuDeviceRelease(device);
            backend.Destroy();
        }
    }

    /// Bindless has no WebGPU shape either, and its refusal is what makes the bind group's
    /// UpdateBindless a safe no-op.
    [Fact]
    public void ABindlessEntryIsRefused()
    {
        WebGpuBackend backend = new WebGpuBackend();
        WGPUDevice* device = RawDevice.Request(backend);
        if (device == null)
        {
            Assert.Skip("no usable WebGPU adapter on this machine");
            return;
        }

        try
        {
            BindGroupLayoutEntry[] entries =
            [
                new BindGroupLayoutEntry
                {
                    Binding = 0,
                    Type = BindingType.BindlessTextures,
                    Visibility = ShaderStage.Fragment,
                },
            ];

            WebGpuBindGroupLayout layout = new WebGpuBindGroupLayout();
            BindGroupLayoutDesc desc = new BindGroupLayoutDesc { Entries = entries };
            Assert.True(layout.Initialize(device, desc).IsError);
        }
        finally
        {
            WgpuNative.wgpuDeviceRelease(device);
            backend.Destroy();
        }
    }
}
