using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Xunit;

using static Wgpu.WgpuConstants;

namespace Wgpu.Tests;

/// The binding against the real wgpu-native, and the sweep that holds down the one hazard
/// the port introduces.
///
/// generate.py's audit proves every declaration wgpu-Beef has is here under the same name.
/// It cannot prove the SHAPES: both generators parse the same header text, so a parse that
/// is wrong the same way in both passes. These call the library for that.
public sealed unsafe class BindingTests
{
    /// Every structure the generator gave a default also has the explicit parameterless
    /// constructor C# needs to RUN it, and `new` really differs from a zeroed value.
    ///
    /// This is the hazard Vulkan-Net carries too. Beef ran a struct's field initialisers
    /// however the struct was obtained, so `.()` could not go wrong. C# runs them only for
    /// `new`, and several wgpu fields default to a sentinel rather than to zero, so a
    /// `default` is a different and usually invalid request that no compile error catches.
    [Fact]
    public void EveryDefaultBearingStructureRunsItsInitialisersUnderNewAndNotUnderDefault()
    {
        List<Type> defaulted = DefaultBearingStructures().ToList();

        // A floor rather than an equality: a wgpu-native bump may add structures, and the
        // count only has to be impossible to reach by losing the initialisers wholesale.
        // It was 46 at the commit that landed this binding, the generator having pruned
        // the four whose only default nested a type that defaults to nothing.
        Assert.True(defaulted.Count >= 46,
            $"only {defaulted.Count} structures carry a default; the binding looks truncated");

        List<string> inert = [];
        foreach (Type type in defaulted)
        {
            // GetUninitializedObject boxes the type with its storage zeroed and runs NO
            // constructor, which is exactly what `default` gives; Activator runs the
            // explicit parameterless one, which is what `new` gives.
            object constructed = Activator.CreateInstance(type)!;
            object zeroed = RuntimeHelpers.GetUninitializedObject(type);

            if (Flatten(type, constructed).SequenceEqual(Flatten(type, zeroed)))
            {
                inert.Add(type.Name);
            }
        }

        Assert.True(inert.Count == 0,
            "these structures declare a constructor whose initialisers change nothing, so "
            + "`new` and `default` agree and the default is dead: "
            + string.Join(", ", inert));
    }

    /// The three the header's own documentation calls out, spelled by name rather than
    /// swept: a colour attachment's depth slice, a colour target's write mask and a
    /// sampler's anisotropy. Each is a field whose zero is a DIFFERENT, invalid request.
    [Fact]
    public void TheNamedSentinelsAreWhatTheHeaderSaysTheyAre()
    {
        // A depth slice of 0 is a real slice, and on a 2D view it is a validation error.
        WGPURenderPassColorAttachment attachment = new WGPURenderPassColorAttachment();
        Assert.Equal(WGPU_DEPTH_SLICE_UNDEFINED, attachment.depthSlice);
        Assert.Equal(uint.MaxValue, attachment.depthSlice);

        // A write mask of 0 writes nothing, which is not what "I did not set this" means.
        WGPUColorTargetState target = new WGPUColorTargetState();
        Assert.Equal(WGPUColorWriteMask.WGPUColorWriteMask_All, target.writeMask);

        // maxAnisotropy 0 is invalid outright, and lodMaxClamp 0 clamps every sample to
        // the top mip.
        WGPUSamplerDescriptor sampler = new WGPUSamplerDescriptor();
        Assert.Equal((ushort)1, sampler.maxAnisotropy);
        Assert.Equal(32.0f, sampler.lodMaxClamp);

        // And a multisample state of count 0 will not build a pipeline.
        WGPUMultisampleState multisample = new WGPUMultisampleState();
        Assert.Equal(1u, multisample.count);
        Assert.Equal(0xFFFFFFFFu, multisample.mask);
    }

    /// `default` really does skip them, which is the other half of the rule and the one a
    /// caller gets wrong. If this ever passes by accident the sweep above is meaningless.
    [Fact]
    public void DefaultSkipsTheInitialisersWhereNewRunsThem()
    {
        WGPURenderPassColorAttachment zeroed = default;
        Assert.Equal(0u, zeroed.depthSlice);
        Assert.NotEqual(WGPU_DEPTH_SLICE_UNDEFINED, zeroed.depthSlice);

        WGPUMultisampleState zeroedMultisample = default;
        Assert.Equal(0u, zeroedMultisample.count);

        WGPUSamplerDescriptor zeroedSampler = default;
        Assert.Equal((ushort)0, zeroedSampler.maxAnisotropy);
    }

    /// A NESTED default, which is the case the generator spells out rather than leaving
    /// implicit: a struct field carrying no initialiser of its own is zero filled, so the
    /// nested struct's own defaults would be lost. The generator emits `new WGPUX()` for it.
    [Fact]
    public void ANestedStructureDefaultCarriesItsOwnInitialisers()
    {
        // The render pipeline descriptor's multisample state is a nested INIT in the
        // header, and its count must arrive as 1 rather than 0.
        WGPURenderPipelineDescriptor pipeline = new WGPURenderPipelineDescriptor();
        Assert.Equal(1u, pipeline.multisample.count);
        Assert.Equal(0xFFFFFFFFu, pipeline.multisample.mask);

        // And through `default` the whole chain is zero, which is what would not build.
        WGPURenderPipelineDescriptor zeroed = default;
        Assert.Equal(0u, zeroed.multisample.count);
    }

    /// A flag set is an enum over ulong here, where Beef had a typealias to WGPUFlags and
    /// loose constants. Same eight bytes, so the ABI is unchanged, and the compiler now
    /// knows which constants belong to which field.
    [Fact]
    public void AFlagSetIsEightBytesAsWGPUFlagsWas()
    {
        Assert.Equal(sizeof(ulong), sizeof(WGPUBufferUsage));
        Assert.Equal(sizeof(ulong), sizeof(WGPUColorWriteMask));
        Assert.Equal(typeof(ulong), Enum.GetUnderlyingType(typeof(WGPUBufferUsage)));

        // The values are the header's own, and they compose.
        WGPUBufferUsage usage = WGPUBufferUsage.WGPUBufferUsage_Vertex
            | WGPUBufferUsage.WGPUBufferUsage_CopyDst;
        Assert.True(usage.HasFlag(WGPUBufferUsage.WGPUBufferUsage_Vertex));
        Assert.False(usage.HasFlag(WGPUBufferUsage.WGPUBufferUsage_Index));

        // A plain enum stays four bytes, as the C does.
        Assert.Equal(sizeof(int), sizeof(WGPUBufferMapState));
        Assert.Equal(typeof(int), Enum.GetUnderlyingType(typeof(WGPUBufferMapState)));
    }

    /// The one anonymous union in these headers, which Beef flattened with [Union] and C#
    /// names and lays out explicitly: every member sits at offset 0, so writing one writes
    /// the others.
    [Fact]
    public void TheDisplayHandleUnionOverlapsItsMembers()
    {
        WGPUNativeDisplayHandle handle = default;
        handle.data.xlib.display = (void*)0x1234;

        // The same storage, read as another member.
        Assert.True(handle.data.xcb.connection == (void*)0x1234);

        // And the union is as wide as its widest member, not their sum.
        Assert.Equal(sizeof(WGPUNativeDisplayHandle.DataUnion),
            sizeof(WGPUXlibDisplayHandle));
    }

    /// An opaque handle is a pointer to an empty struct, so it is one address wide and two
    /// different handles are different types. The Beef made each a void* typealias, where
    /// any handle stood for any other.
    [Fact]
    public void AnOpaqueHandleIsOnePointerAndItsOwnType()
    {
        Assert.Equal(sizeof(nint), sizeof(WGPUDevice*));
        Assert.Equal(sizeof(nint), sizeof(WGPUBuffer*));
        Assert.NotEqual(typeof(WGPUDevice), typeof(WGPUBuffer));

        // Empty, so nothing is ever read THROUGH one: it is an address and no more.
        Assert.Empty(typeof(WGPUDevice).GetFields(
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance));
    }

    /// The library loads and answers, which is what says the entry points are reachable
    /// under the name the binding gives them and that the vendored binary is beside the
    /// test. wgpuGetVersion takes nothing and returns the packed version, so it exercises
    /// the loader without constructing anything.
    [Fact]
    public void TheLibraryLoadsAndReportsItsVersion()
    {
        uint version;
        try
        {
            version = WgpuNative.wgpuGetVersion();
        }
        catch (DllNotFoundException)
        {
            Assert.Skip("wgpu_native is not beside the test on this machine");
            return;
        }

        // v29.0.1.1, packed a byte per component, so the major byte is 29.
        Assert.NotEqual(0u, version);
        Assert.Equal(29u, version >> 24);
    }

    /// An instance is created and released through the real library: the descriptor's shape
    /// has to be right for this to come back non-null, so it is the first real ABI check.
    [Fact]
    public void AnInstanceIsCreatedAndReleased()
    {
        WGPUInstance* instance;
        try
        {
            // A null descriptor is legal and means "the defaults".
            instance = WgpuNative.wgpuCreateInstance(null);
        }
        catch (DllNotFoundException)
        {
            Assert.Skip("wgpu_native is not beside the test on this machine");
            return;
        }

        Assert.True(instance != null);
        WgpuNative.wgpuInstanceRelease(instance);
    }

    /// The same, from a descriptor the test fills, which is what puts WGPUInstanceDescriptor
    /// and the chained-struct head through the ABI rather than passing null past them.
    [Fact]
    public void AnInstanceIsCreatedFromADescriptor()
    {
        WGPUInstanceDescriptor description = new WGPUInstanceDescriptor();

        WGPUInstance* instance;
        try
        {
            instance = WgpuNative.wgpuCreateInstance(&description);
        }
        catch (DllNotFoundException)
        {
            Assert.Skip("wgpu_native is not beside the test on this machine");
            return;
        }

        Assert.True(instance != null);
        WgpuNative.wgpuInstanceRelease(instance);
    }

    /// Every structure that declares an explicit parameterless constructor, which the
    /// generator emits exactly where a field carries a non-zero default.
    private static IEnumerable<Type> DefaultBearingStructures() =>
        typeof(WGPUMultisampleState).Assembly.GetTypes()
            .Where(type => type.IsValueType && !type.IsEnum && !type.IsPointer
                && type.Namespace == "Wgpu"
                && type.GetConstructor(Type.EmptyTypes) != null);

    /// One structure's primitive and enum field values, in declaration order, walking
    /// nested structures.
    ///
    /// Only these: a pointer field reads back as a Pointer that compares by identity, and
    /// every non-zero default the generator emits lands on a primitive, an enum, or a
    /// nested structure holding one.
    private static List<object?> Flatten(Type type, object value, int depth = 0)
    {
        List<object?> flat = [];
        if (depth > 4)
        {
            return flat;
        }

        foreach (FieldInfo field in type.GetFields(
            BindingFlags.Public | BindingFlags.Instance))
        {
            Type kind = field.FieldType;
            if (kind.IsPointer || kind.IsFunctionPointer)
            {
                continue;
            }

            if (kind.IsPrimitive || kind.IsEnum)
            {
                flat.Add(field.GetValue(value));
                continue;
            }

            if (kind.IsValueType)
            {
                object? nested = field.GetValue(value);
                if (nested != null)
                {
                    flat.AddRange(Flatten(kind, nested, depth + 1));
                }
            }
        }

        return flat;
    }
}
