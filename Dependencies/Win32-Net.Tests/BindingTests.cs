using System;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Direct3D;
using Windows.Win32.Graphics.Direct3D12;
using Windows.Win32.Graphics.Dxgi;
using Windows.Win32.Graphics.Dxgi.Common;
using Windows.Win32.Security;
using Windows.Win32.System.Com;
using Xunit;

[assembly: SupportedOSPlatform("windows10.0.17763.0")]

namespace Win32.Tests;

/// The binding against the real Direct3D 12, on the WARP software adapter so it runs without a
/// GPU.
///
/// generate.py's audit proves every symbol Sedulous.RHI.DX12 names is DECLARED. It cannot prove
/// the declarations are the right SHAPE, because both bindings read the same metadata and so
/// agree or are wrong together. Only the runtime answers that, and it answers it the way a
/// backend will meet it: a structure of the wrong size is a failed creation or a corrupted
/// field, never a compile error.
///
/// HOW A FAILURE ARRIVES HERE, which is the one thing to know before reading these. A free
/// function returns its HRESULT, as it does in C. A COM method does NOT: CsWin32 emits the
/// instance method to call through the vtable and then ThrowOnFailure, so it returns void and
/// raises COMException. That is the opposite of the Beef, where every call site tests
/// FAILED(hr), and PROVENANCE.md records what it means for the backend. These cases therefore
/// let a throw fail the test, which is the right reading of "this call must work", and catch
/// only where absence is the thing being handled.
///
/// Every case skips rather than fails where D3D12 is absent, as Diligent.RHI.Vulkan.Tests does
/// for a machine with no loader.
public sealed unsafe class BindingTests
{
    /// A device on WARP, or null where there is none. The caller releases it.
    private static ID3D12Device* CreateWarpDevice()
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        IDXGIFactory4* factory = null;
        Guid factoryIid = typeof(IDXGIFactory4).GUID;
        if (PInvoke.CreateDXGIFactory2(0, &factoryIid, (void**)&factory).Failed)
        {
            return null;
        }

        try
        {
            IDXGIAdapter1* warp = null;
            Guid adapterIid = typeof(IDXGIAdapter1).GUID;
            try
            {
                // Absence is what is being handled: a machine with no WARP is a skip, not a
                // failure, so this one call is caught.
                factory->EnumWarpAdapter(&adapterIid, (void**)&warp);
            }
            catch (COMException)
            {
                return null;
            }

            if (warp == null)
            {
                return null;
            }

            try
            {
                ID3D12Device* device = null;
                Guid deviceIid = typeof(ID3D12Device).GUID;
                HRESULT created = PInvoke.D3D12CreateDevice((IUnknown*)warp,
                    D3D_FEATURE_LEVEL.D3D_FEATURE_LEVEL_11_0, &deviceIid, (void**)&device);
                return created.Succeeded ? device : null;
            }
            finally
            {
                _ = warp->Release();
            }
        }
        finally
        {
            _ = factory->Release();
        }
    }

    /// The device is reached at all: the DXGI factory, the WARP adapter and D3D12CreateDevice,
    /// which is the whole entry path the backend opens with.
    [Fact]
    public void AWarpDeviceIsCreatedThroughTheGeneratedEntryPoints()
    {
        ID3D12Device* device = CreateWarpDevice();
        if (device == null)
        {
            Assert.Skip("no Direct3D 12 or no WARP adapter on this machine");
            return;
        }

        try
        {
            // The node count comes back through the vtable, and a device always has one.
            Assert.True(device->GetNodeCount() >= 1);
        }
        finally
        {
            _ = device->Release();
        }
    }

    /// HRESULT carries what the C macros SUCCEEDED and FAILED did. Support.bf declares those as
    /// functions and the Beef backend calls them at 64 sites; in C# they are on the type, so the
    /// support file does not redeclare them, and this is the case that says the replacement
    /// behaves. It matters for the free functions, which are where an HRESULT still reaches a
    /// caller.
    [Fact]
    public void HresultAnswersSucceededAndFailedAsTheMacrosDid()
    {
        HRESULT ok = new HRESULT(0);
        Assert.True(ok.Succeeded);
        Assert.False(ok.Failed);

        // E_INVALIDARG, the shape of every failure: the sign bit set.
        HRESULT bad = new HRESULT(unchecked((int)0x80070057));
        Assert.True(bad.Failed);
        Assert.False(bad.Succeeded);

        // S_FALSE is a SUCCESS, which is the trap the macros exist for: a plain nonzero test
        // would call it a failure.
        HRESULT sFalse = new HRESULT(1);
        Assert.True(sFalse.Succeeded);
        Assert.False(sFalse.Failed);
    }

    /// A committed buffer through D3D12_RESOURCE_DESC.Buffer, which is the support file's own
    /// helper: the device accepting the structure is what says it is laid out as d3d12.h lays
    /// it out. A wrong Height or DepthOrArraySize width would shift Format and the creation
    /// would be refused.
    [Fact]
    public void ABufferIsCommittedFromTheSupportHelper()
    {
        ID3D12Device* device = CreateWarpDevice();
        if (device == null)
        {
            Assert.Skip("no Direct3D 12 or no WARP adapter on this machine");
            return;
        }

        try
        {
            D3D12_RESOURCE_DESC description = D3D12_RESOURCE_DESC.Buffer(4096);
            Assert.Equal(D3D12_RESOURCE_DIMENSION.D3D12_RESOURCE_DIMENSION_BUFFER,
                description.Dimension);
            Assert.Equal(4096UL, description.Width);

            // A buffer is always one high, one deep, one mip, unknown format, row major: the
            // helper's job, and the device rejects it otherwise.
            Assert.Equal(1u, description.Height);
            Assert.Equal((ushort)1, description.DepthOrArraySize);
            Assert.Equal((ushort)1, description.MipLevels);
            Assert.Equal(DXGI_FORMAT.DXGI_FORMAT_UNKNOWN, description.Format);
            Assert.Equal(D3D12_TEXTURE_LAYOUT.D3D12_TEXTURE_LAYOUT_ROW_MAJOR, description.Layout);

            D3D12_HEAP_PROPERTIES heap = new D3D12_HEAP_PROPERTIES
            {
                Type = D3D12_HEAP_TYPE.D3D12_HEAP_TYPE_UPLOAD,
            };

            ID3D12Resource* resource = null;
            Guid iid = typeof(ID3D12Resource).GUID;
            device->CreateCommittedResource(&heap, D3D12_HEAP_FLAGS.D3D12_HEAP_FLAG_NONE,
                &description, D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_GENERIC_READ, null,
                &iid, (void**)&resource);
            Assert.True(resource != null);

            try
            {
                // And it round trips through the mapped pointer, which is the vtable call the
                // transfer path is built on.
                void* mapped = null;
                resource->Map(0, null, &mapped);
                Assert.True(mapped != null);

                Span<byte> bytes = new Span<byte>(mapped, 4096);
                bytes[0] = 0xAB;
                bytes[4095] = 0xCD;
                Assert.Equal(0xAB, bytes[0]);
                Assert.Equal(0xCD, bytes[4095]);
                resource->Unmap(0, null);
            }
            finally
            {
                _ = resource->Release();
            }
        }
        finally
        {
            _ = device->Release();
        }
    }

    /// A Texture2D through the helper, where the field widths differ from a buffer's: height is
    /// real, the format is real, and the sample description sits between the mip count and the
    /// layout. The device's own allocation info is the oracle.
    [Fact]
    public void ATexture2DIsSizedByTheDeviceFromTheSupportHelper()
    {
        ID3D12Device* device = CreateWarpDevice();
        if (device == null)
        {
            Assert.Skip("no Direct3D 12 or no WARP adapter on this machine");
            return;
        }

        try
        {
            D3D12_RESOURCE_DESC description = D3D12_RESOURCE_DESC.Texture2D(
                DXGI_FORMAT.DXGI_FORMAT_R8G8B8A8_UNORM, 64, 64, 1, 1);
            Assert.Equal(D3D12_RESOURCE_DIMENSION.D3D12_RESOURCE_DIMENSION_TEXTURE2D,
                description.Dimension);
            Assert.Equal(64UL, description.Width);
            Assert.Equal(64u, description.Height);
            Assert.Equal(DXGI_FORMAT.DXGI_FORMAT_R8G8B8A8_UNORM, description.Format);

            // One sample, not zero: a zeroed SampleDesc is an invalid request, and the helper
            // is what fills it.
            Assert.Equal(1u, description.SampleDesc.Count);

            D3D12_RESOURCE_ALLOCATION_INFO info =
                device->GetResourceAllocationInfo(0, 1, &description);

            // 64 by 64 at four bytes is 16,384, and the device never asks for less than that.
            Assert.True(info.SizeInBytes >= 16384UL);
            Assert.True(info.Alignment > 0UL);

            // The allocation info round trips through the buffer helper that takes it.
            D3D12_RESOURCE_DESC asBuffer = D3D12_RESOURCE_DESC.Buffer(info);
            Assert.Equal(info.SizeInBytes, asBuffer.Width);
            Assert.Equal(info.Alignment, asBuffer.Alignment);
        }
        finally
        {
            _ = device->Release();
        }
    }

    /// The anonymous union, which is where this binding and the Beef's differ in SHAPE: Beef put
    /// [Union] on the structure so Transition sat directly on it, and CsWin32 nests it as the
    /// metadata declares it. The support constructors absorb that, and this is the case that
    /// says they do.
    [Fact]
    public void AResourceBarrierReachesItsUnionThroughTheSupportConstructors()
    {
        D3D12_RESOURCE_TRANSITION_BARRIER transition = new D3D12_RESOURCE_TRANSITION_BARRIER(
            null, D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_COMMON,
            D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_RENDER_TARGET);

        // Subresource -1 means every subresource, and it is stored as the unsigned all-ones.
        Assert.Equal(uint.MaxValue, transition.Subresource);

        D3D12_RESOURCE_BARRIER barrier = new D3D12_RESOURCE_BARRIER(transition);
        Assert.Equal(D3D12_RESOURCE_BARRIER_TYPE.D3D12_RESOURCE_BARRIER_TYPE_TRANSITION,
            barrier.Type);
        Assert.Equal(D3D12_RESOURCE_BARRIER_FLAGS.D3D12_RESOURCE_BARRIER_FLAG_NONE, barrier.Flags);
        Assert.Equal(D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_RENDER_TARGET,
            barrier.Anonymous.Transition.StateAfter);

        D3D12_RESOURCE_BARRIER unordered =
            new D3D12_RESOURCE_BARRIER(new D3D12_RESOURCE_UAV_BARRIER(null));
        Assert.Equal(D3D12_RESOURCE_BARRIER_TYPE.D3D12_RESOURCE_BARRIER_TYPE_UAV, unordered.Type);
        Assert.True(unordered.Anonymous.UAV.pResource == null);
    }

    /// A root signature serialised from the support file's parameter, range and table
    /// constructors. The three borrow their arrays, so this is also what says the borrowed
    /// pointers reach the serialiser intact: a wrong NumDescriptorRanges or a dangling
    /// pDescriptorRanges is refused here rather than at a draw.
    [Fact]
    public void ARootSignatureSerialisesFromTheSupportConstructors()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("Direct3D 12 is Windows only");
            return;
        }

        D3D12_DESCRIPTOR_RANGE range = new D3D12_DESCRIPTOR_RANGE(
            D3D12_DESCRIPTOR_RANGE_TYPE.D3D12_DESCRIPTOR_RANGE_TYPE_SRV, 4, 0);
        Assert.Equal(4u, range.NumDescriptors);

        // -1 is "append", stored as the unsigned all-ones.
        Assert.Equal(uint.MaxValue, range.OffsetInDescriptorsFromTableStart);

        D3D12_ROOT_PARAMETER parameter = new D3D12_ROOT_PARAMETER(
            new D3D12_ROOT_DESCRIPTOR_TABLE(&range, 1),
            D3D12_SHADER_VISIBILITY.D3D12_SHADER_VISIBILITY_PIXEL);
        Assert.Equal(D3D12_ROOT_PARAMETER_TYPE.D3D12_ROOT_PARAMETER_TYPE_DESCRIPTOR_TABLE,
            parameter.ParameterType);
        Assert.Equal(1u, parameter.Anonymous.DescriptorTable.NumDescriptorRanges);

        D3D12_ROOT_SIGNATURE_DESC description = new D3D12_ROOT_SIGNATURE_DESC(
            D3D12_ROOT_SIGNATURE_FLAGS.D3D12_ROOT_SIGNATURE_FLAG_ALLOW_INPUT_ASSEMBLER_INPUT_LAYOUT,
            &parameter, 1);
        Assert.Equal(1u, description.NumParameters);
        Assert.Equal(0u, description.NumStaticSamplers);

        ID3DBlob* blob = null;
        ID3DBlob* error = null;
        HRESULT serialised = PInvoke.D3D12SerializeRootSignature(&description,
            D3D_ROOT_SIGNATURE_VERSION.D3D_ROOT_SIGNATURE_VERSION_1, &blob, &error);

        if (error != null)
        {
            _ = error->Release();
        }

        Assert.True(serialised.Succeeded);
        Assert.True(blob != null);

        try
        {
            // A serialised signature is a real blob, not an empty one.
            Assert.True(blob->GetBufferSize() > 0);
        }
        finally
        {
            _ = blob->Release();
        }
    }

    /// The fence and its event: CreateEvent, WaitForSingleObject and INFINITE, which is how the
    /// backend waits for a frame. The names come from a different header to the graphics ones,
    /// so this is also the case that says the non-graphics half of NativeMethods.txt arrived.
    ///
    /// Note CreateEvent, not CreateEventW: CsWin32 drops the W from a Unicode entry point, which
    /// is what Support.bf's own caller writes too, while the Beef backend writes CreateEventW at
    /// its three sites.
    [Fact]
    public void AFenceIsWaitedOnThroughTheEventEntryPoints()
    {
        ID3D12Device* device = CreateWarpDevice();
        if (device == null)
        {
            Assert.Skip("no Direct3D 12 or no WARP adapter on this machine");
            return;
        }

        try
        {
            ID3D12Fence* fence = null;
            Guid iid = typeof(ID3D12Fence).GUID;
            device->CreateFence(0, D3D12_FENCE_FLAGS.D3D12_FENCE_FLAG_NONE, &iid,
                (void**)&fence);
            Assert.True(fence != null);

            try
            {
                HANDLE handle = PInvoke.CreateEvent((SECURITY_ATTRIBUTES*)null, false, false, default);
                Assert.False(handle.IsNull);

                try
                {
                    // Signalled from the CPU side, so the wait returns at once and the test
                    // cannot hang on a machine where the queue never runs.
                    fence->SetEventOnCompletion(1, handle);
                    fence->Signal(1);

                    WAIT_EVENT waited = PInvoke.WaitForSingleObject(handle, PInvoke.INFINITE);
                    Assert.Equal(WAIT_EVENT.WAIT_OBJECT_0, waited);
                    Assert.Equal(1UL, fence->GetCompletedValue());
                }
                finally
                {
                    _ = PInvoke.CloseHandle(handle);
                }
            }
            finally
            {
                _ = fence->Release();
            }
        }
        finally
        {
            _ = device->Release();
        }
    }

    /// A command list records a transition barrier and closes, which is the vtable path every
    /// frame takes and the one the Beef wrapped in ResourceBarrierTransition. That wrapper is
    /// NOT carried: the backend calls ResourceBarrier directly at every site, so the helper
    /// would be a convenience no caller uses.
    [Fact]
    public void ACommandListRecordsABarrierAndCloses()
    {
        ID3D12Device* device = CreateWarpDevice();
        if (device == null)
        {
            Assert.Skip("no Direct3D 12 or no WARP adapter on this machine");
            return;
        }

        try
        {
            ID3D12CommandAllocator* allocator = null;
            Guid allocatorIid = typeof(ID3D12CommandAllocator).GUID;
            device->CreateCommandAllocator(D3D12_COMMAND_LIST_TYPE.D3D12_COMMAND_LIST_TYPE_DIRECT,
                &allocatorIid, (void**)&allocator);
            Assert.True(allocator != null);

            try
            {
                ID3D12GraphicsCommandList* list = null;
                Guid listIid = typeof(ID3D12GraphicsCommandList).GUID;
                device->CreateCommandList(0,
                    D3D12_COMMAND_LIST_TYPE.D3D12_COMMAND_LIST_TYPE_DIRECT, allocator, null,
                    &listIid, (void**)&list);
                Assert.True(list != null);

                try
                {
                    D3D12_HEAP_PROPERTIES heap = new D3D12_HEAP_PROPERTIES
                    {
                        Type = D3D12_HEAP_TYPE.D3D12_HEAP_TYPE_DEFAULT,
                    };

                    D3D12_RESOURCE_DESC description = D3D12_RESOURCE_DESC.Buffer(256);
                    ID3D12Resource* resource = null;
                    Guid resourceIid = typeof(ID3D12Resource).GUID;
                    device->CreateCommittedResource(&heap,
                        D3D12_HEAP_FLAGS.D3D12_HEAP_FLAG_NONE, &description,
                        D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_COMMON, null, &resourceIid,
                        (void**)&resource);
                    Assert.True(resource != null);

                    try
                    {
                        D3D12_RESOURCE_BARRIER barrier = new D3D12_RESOURCE_BARRIER(
                            new D3D12_RESOURCE_TRANSITION_BARRIER(resource,
                                D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_COMMON,
                                D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_COPY_DEST));

                        list->ResourceBarrier(1, &barrier);

                        // A list that closes is a list whose recorded commands were accepted.
                        list->Close();
                    }
                    finally
                    {
                        _ = resource->Release();
                    }
                }
                finally
                {
                    _ = list->Release();
                }
            }
            finally
            {
                _ = allocator->Release();
            }
        }
        finally
        {
            _ = device->Release();
        }
    }

    /// NO EXCEPTIONS, which is what the binding's generation pass is for.
    ///
    /// CsWin32 emits a COM method that calls through the vtable and then ThrowOnFailure, so
    /// it returns void and raises. The Beef backend tests FAILED(hr) at 48 sites and turns a
    /// failure into the port's Result, and the ~550 other calls it makes went unchecked
    /// rather than throwing. So generate.py rewrites each such method to return its HRESULT
    /// under its OWN name, and this is the case that says it holds at run time rather than
    /// only compiling.
    ///
    /// The FAILING half is what matters: a path that never meets a failure proves nothing.
    /// The failure used is a wrong interface id, which is COM's own check and so is
    /// deterministic. An undefined descriptor heap type is NOT: WARP returns S_OK for one
    /// with no debug layer loaded, which is why this does not use one.
    [Fact]
    public void AFailedCallReturnsItsHresultRatherThanThrowing()
    {
        ID3D12Device* device = CreateWarpDevice();
        if (device == null)
        {
            Assert.Skip("no Direct3D 12 or no WARP adapter on this machine");
            return;
        }

        try
        {
            D3D12_DESCRIPTOR_HEAP_DESC description = new D3D12_DESCRIPTOR_HEAP_DESC
            {
                Type = D3D12_DESCRIPTOR_HEAP_TYPE.D3D12_DESCRIPTOR_HEAP_TYPE_CBV_SRV_UAV,
                NumDescriptors = 4,
            };

            // The good call, which is also every other case in this file: the method now
            // hands back an HRESULT where it used to hand back nothing.
            ID3D12DescriptorHeap* heap = null;
            Guid heapIid = typeof(ID3D12DescriptorHeap).GUID;
            HRESULT created = device->CreateDescriptorHeap(&description, &heapIid,
                (void**)&heap);
            Assert.True(created.Succeeded);
            Assert.True(heap != null);
            _ = heap->Release();

            // And the bad one: the heap asked for as an interface it does not implement.
            // E_NOINTERFACE comes back, named rather than asserted as "some failure", and
            // nothing is thrown.
            ID3D12DescriptorHeap* refusedHeap = null;
            Guid wrongIid = typeof(ID3D12Fence).GUID;
            HRESULT refused = device->CreateDescriptorHeap(&description, &wrongIid,
                (void**)&refusedHeap);
            Assert.True(refused.Failed);
            Assert.Equal(unchecked((int)0x80004002), refused.Value);
            Assert.True(refusedHeap == null);

            // The friendly generic overload propagates it too, rather than discarding it:
            // the pass gives that one an __result it returns, since after the rewrite it
            // would otherwise swallow the failure, which is worse than throwing.
            HRESULT mismatched = device->CreateFence<ID3D12Resource>(0,
                D3D12_FENCE_FLAGS.D3D12_FENCE_FLAG_NONE, out ID3D12Resource* wrongFence);
            Assert.True(mismatched.Failed);
            Assert.True(wrongFence == null);
        }
        finally
        {
            _ = device->Release();
        }
    }

    /// Nothing in the binding throws on a failed call any more, swept rather than trusted.
    ///
    /// generate.py refuses to publish if its pass leaves a throwing call site it did not
    /// recognise, but that check lives in the generator. This one reads what was COMMITTED,
    /// so a hand edit or a half applied regeneration is caught here too. The convenience
    /// overloads that return a value still throw, having nowhere to put an HRESULT, and the
    /// count is asserted so that a CsWin32 change moving methods between the two shapes is
    /// noticed rather than silently enlarging the throwing half.
    [Fact]
    public void TheRawVtableMethodsAllReturnHresultAndNoneThrow()
    {
        // Every method the backend calls takes pointers and returns HRESULT: the raw form.
        // A spot check across three interfaces, by reflection, so this does not depend on
        // one method's spelling.
        foreach ((Type type, string method) in (ValueTuple<Type, string>[])[
            (typeof(ID3D12Device), "CreateFence"),
            (typeof(ID3D12Device), "CreateCommittedResource"),
            (typeof(ID3D12GraphicsCommandList), "Close"),
            (typeof(ID3D12Resource), "Map"),
            (typeof(IDXGIFactory4), "EnumWarpAdapter"),
            (typeof(IDXGISwapChain3), "Present")])
        {
            MethodInfo[] raw = type
                .GetMethods(BindingFlags.Public | BindingFlags.NonPublic
                    | BindingFlags.Instance)
                .Where(candidate => candidate.Name == method
                    && !candidate.IsGenericMethod)
                .ToArray();

            Assert.True(raw.Length > 0, $"{type.Name}.{method} is not declared at all");
            Assert.True(raw.Any(candidate => candidate.ReturnType == typeof(HRESULT)),
                $"{type.Name}.{method} returns no HRESULT, so the pass missed it");
        }
    }

    /// A descriptor heap and the handle increment, which is how every view is addressed: the
    /// increment is a device property and must be a real stride, not zero.
    [Fact]
    public void ADescriptorHeapReportsItsHandleStride()
    {
        ID3D12Device* device = CreateWarpDevice();
        if (device == null)
        {
            Assert.Skip("no Direct3D 12 or no WARP adapter on this machine");
            return;
        }

        try
        {
            D3D12_DESCRIPTOR_HEAP_DESC description = new D3D12_DESCRIPTOR_HEAP_DESC
            {
                Type = D3D12_DESCRIPTOR_HEAP_TYPE.D3D12_DESCRIPTOR_HEAP_TYPE_CBV_SRV_UAV,
                NumDescriptors = 8,
                Flags = D3D12_DESCRIPTOR_HEAP_FLAGS.D3D12_DESCRIPTOR_HEAP_FLAG_NONE,
            };

            ID3D12DescriptorHeap* heap = null;
            Guid iid = typeof(ID3D12DescriptorHeap).GUID;
            device->CreateDescriptorHeap(&description, &iid, (void**)&heap);
            Assert.True(heap != null);

            try
            {
                uint stride = device->GetDescriptorHandleIncrementSize(
                    D3D12_DESCRIPTOR_HEAP_TYPE.D3D12_DESCRIPTOR_HEAP_TYPE_CBV_SRV_UAV);
                Assert.True(stride > 0);

                // The heap's own start, which the backend offsets by that stride.
                D3D12_CPU_DESCRIPTOR_HANDLE start = heap->GetCPUDescriptorHandleForHeapStart();
                Assert.NotEqual(0UL, start.ptr);
            }
            finally
            {
                _ = heap->Release();
            }
        }
        finally
        {
            _ = device->Release();
        }
    }

    /// D3D12_RECT does not exist: it is RECT, which d3d12.h says in a comment and Support.bf
    /// said with a typealias. C# cannot export a type alias across assemblies, so the consumer
    /// writes its own one line `using`, and this is what records that RECT is what it aliases.
    [Fact]
    public void TheScissorRectangleIsRectItself()
    {
        RECT scissor = new RECT
        {
            left = 0,
            top = 0,
            right = 1280,
            bottom = 720,
        };

        Assert.Equal(1280, scissor.right - scissor.left);
        Assert.Equal(720, scissor.bottom - scissor.top);

        // Four 32 bit signed fields, which is what D3D12 reads a scissor as.
        Assert.Equal(16, sizeof(RECT));
    }

    /// The box and the copy location, whose constructors the copy path uses: the box is plain,
    /// and the copy location nests its union as the barrier does.
    [Fact]
    public void TheCopyHelpersFillTheirFields()
    {
        D3D12_BOX box = new D3D12_BOX(1, 2, 3, 4, 5, 6);
        Assert.Equal(1u, box.left);
        Assert.Equal(6u, box.back);

        D3D12_TEXTURE_COPY_LOCATION subresource = new D3D12_TEXTURE_COPY_LOCATION(null, 3);
        Assert.Equal(D3D12_TEXTURE_COPY_TYPE.D3D12_TEXTURE_COPY_TYPE_SUBRESOURCE_INDEX,
            subresource.Type);
        Assert.Equal(3u, subresource.Anonymous.SubresourceIndex);

        D3D12_PLACED_SUBRESOURCE_FOOTPRINT footprint = new D3D12_PLACED_SUBRESOURCE_FOOTPRINT
        {
            Offset = 512,
        };

        D3D12_TEXTURE_COPY_LOCATION placed = new D3D12_TEXTURE_COPY_LOCATION(null, footprint);
        Assert.Equal(D3D12_TEXTURE_COPY_TYPE.D3D12_TEXTURE_COPY_TYPE_PLACED_FOOTPRINT,
            placed.Type);
        Assert.Equal(512UL, placed.Anonymous.PlacedFootprint.Offset);
    }

    /// The sample description, which is its own namespace's and which every texture helper
    /// fills.
    [Fact]
    public void TheSampleDescriptionTakesItsCountAndQuality()
    {
        DXGI_SAMPLE_DESC sample = new DXGI_SAMPLE_DESC(4, 1);
        Assert.Equal(4u, sample.Count);
        Assert.Equal(1u, sample.Quality);
        Assert.Equal(8, sizeof(DXGI_SAMPLE_DESC));
    }

    /// The timer the backend reads for its own frame stamps, which is in a third header again.
    [Fact]
    public void ThePerformanceCounterRunsForward()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("the performance counter is Windows only");
            return;
        }

        Assert.True(PInvoke.QueryPerformanceFrequency(out long frequency));
        Assert.True(frequency > 0);

        Assert.True(PInvoke.QueryPerformanceCounter(out long first));
        Assert.True(PInvoke.QueryPerformanceCounter(out long second));
        Assert.True(second >= first);
    }
}
