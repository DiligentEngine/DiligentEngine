// The HAND WRITTEN half of this binding, beside the generated half in Generated/.
//
// Win32-Beef is generated plus its own src/Support.bf, and this is that file's counterpart:
// the D3D12 helper constructors that the C++ headers declare as methods on the structures
// (d3d12.h's D3D12_RESOURCE_DESC::Buffer and the rest). They are C++ inline code, not API
// metadata, so no generator reads them and CsWin32 never will. Sedulous.RHI.DX12 calls them
// at 80 sites, so without them the backend would be rewritten rather than translated.
//
// Only what the backend uses is here. Support.bf carries more (FOURCC, AutoResetEvent,
// HRESULT_FROM_WIN32, the WIN32_ERROR conversion); the DX12 backend names none of it, and a
// binding that declares what no one calls is a binding whose mistakes nothing finds.
//
// Beef wrote these as `extension`, which adds members to an existing type. CsWin32 emits every
// structure `partial`, so a partial declaration here is the same thing, and that is why these
// read as the Beef does.

using System;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dxgi.Common;

namespace Windows.Win32.Graphics.Dxgi.Common
{
    internal partial struct DXGI_SAMPLE_DESC
    {
        internal DXGI_SAMPLE_DESC(uint count, uint quality)
        {
            Count = count;
            Quality = quality;
        }
    }
}

namespace Windows.Win32.Graphics.Direct3D12
{
    internal partial struct D3D12_RESOURCE_DESC
    {
        /// Every field, which the four below are spelled in terms of.
        internal D3D12_RESOURCE_DESC(D3D12_RESOURCE_DIMENSION dimension, ulong alignment, ulong width,
            int height, ushort depthOrArraySize, ushort mipLevels, DXGI_FORMAT format, int sampleCount,
            int sampleQuality, D3D12_TEXTURE_LAYOUT layout, D3D12_RESOURCE_FLAGS flags)
        {
            Dimension = dimension;
            Alignment = alignment;
            Width = width;
            Height = (uint)height;
            DepthOrArraySize = depthOrArraySize;
            MipLevels = mipLevels;
            Format = format;
            SampleDesc = new DXGI_SAMPLE_DESC((uint)sampleCount, (uint)sampleQuality);
            Layout = layout;
            Flags = flags;
        }

        /// A buffer sized and aligned as the device asked for it.
        internal static D3D12_RESOURCE_DESC Buffer(D3D12_RESOURCE_ALLOCATION_INFO allocation,
            D3D12_RESOURCE_FLAGS flags = D3D12_RESOURCE_FLAGS.D3D12_RESOURCE_FLAG_NONE) =>
            new D3D12_RESOURCE_DESC(D3D12_RESOURCE_DIMENSION.D3D12_RESOURCE_DIMENSION_BUFFER,
                allocation.Alignment, allocation.SizeInBytes, 1, 1, 1, DXGI_FORMAT.DXGI_FORMAT_UNKNOWN,
                1, 0, D3D12_TEXTURE_LAYOUT.D3D12_TEXTURE_LAYOUT_ROW_MAJOR, flags);

        /// A buffer of a given size. Alignment 0 means the device picks it.
        internal static D3D12_RESOURCE_DESC Buffer(ulong width,
            D3D12_RESOURCE_FLAGS flags = D3D12_RESOURCE_FLAGS.D3D12_RESOURCE_FLAG_NONE,
            ulong alignment = 0UL) =>
            new D3D12_RESOURCE_DESC(D3D12_RESOURCE_DIMENSION.D3D12_RESOURCE_DIMENSION_BUFFER,
                alignment, width, 1, 1, 1, DXGI_FORMAT.DXGI_FORMAT_UNKNOWN, 1, 0,
                D3D12_TEXTURE_LAYOUT.D3D12_TEXTURE_LAYOUT_ROW_MAJOR, flags);

        /// mipLevels 0 means every level down to 1x1.
        internal static D3D12_RESOURCE_DESC Texture1D(DXGI_FORMAT format, ulong width,
            ushort arraySize = 1, ushort mipLevels = 0,
            D3D12_RESOURCE_FLAGS flags = D3D12_RESOURCE_FLAGS.D3D12_RESOURCE_FLAG_NONE,
            D3D12_TEXTURE_LAYOUT layout = D3D12_TEXTURE_LAYOUT.D3D12_TEXTURE_LAYOUT_UNKNOWN,
            ulong alignment = 0UL) =>
            new D3D12_RESOURCE_DESC(D3D12_RESOURCE_DIMENSION.D3D12_RESOURCE_DIMENSION_TEXTURE1D,
                alignment, width, 1, arraySize, mipLevels, format, 1, 0, layout, flags);

        internal static D3D12_RESOURCE_DESC Texture2D(DXGI_FORMAT format, ulong width, int height,
            ushort arraySize = 1, ushort mipLevels = 0, int sampleCount = 1, int sampleQuality = 0,
            D3D12_RESOURCE_FLAGS flags = D3D12_RESOURCE_FLAGS.D3D12_RESOURCE_FLAG_NONE,
            D3D12_TEXTURE_LAYOUT layout = D3D12_TEXTURE_LAYOUT.D3D12_TEXTURE_LAYOUT_UNKNOWN,
            ulong alignment = 0UL) =>
            new D3D12_RESOURCE_DESC(D3D12_RESOURCE_DIMENSION.D3D12_RESOURCE_DIMENSION_TEXTURE2D,
                alignment, width, height, arraySize, mipLevels, format, sampleCount, sampleQuality,
                layout, flags);

        /// A 3D texture's depth takes depthOrArraySize, there being no array of them.
        internal static D3D12_RESOURCE_DESC Texture3D(DXGI_FORMAT format, ulong width, int height,
            ushort depth, ushort mipLevels = 0,
            D3D12_RESOURCE_FLAGS flags = D3D12_RESOURCE_FLAGS.D3D12_RESOURCE_FLAG_NONE,
            D3D12_TEXTURE_LAYOUT layout = D3D12_TEXTURE_LAYOUT.D3D12_TEXTURE_LAYOUT_UNKNOWN,
            ulong alignment = 0UL) =>
            new D3D12_RESOURCE_DESC(D3D12_RESOURCE_DIMENSION.D3D12_RESOURCE_DIMENSION_TEXTURE3D,
                alignment, width, height, depth, mipLevels, format, 1, 0, layout, flags);
    }

    internal partial struct D3D12_RESOURCE_TRANSITION_BARRIER
    {
        /// Subresource -1 is every subresource at once, which is why it is an int here and a
        /// uint in the structure.
        internal unsafe D3D12_RESOURCE_TRANSITION_BARRIER(ID3D12Resource* resource,
            D3D12_RESOURCE_STATES stateBefore, D3D12_RESOURCE_STATES stateAfter,
            int subresource = -1)
        {
            pResource = resource;
            Subresource = (uint)subresource;
            StateBefore = stateBefore;
            StateAfter = stateAfter;
        }
    }

    internal partial struct D3D12_RESOURCE_UAV_BARRIER
    {
        internal unsafe D3D12_RESOURCE_UAV_BARRIER(ID3D12Resource* resource) => pResource = resource;
    }

    internal partial struct D3D12_RESOURCE_BARRIER
    {
        /// A transition. The union is reached through Anonymous, which Beef did not have: Beef put
        /// [Union] on the structure and its members sat directly on it, where CsWin32 nests the
        /// anonymous union as the metadata declares it. These constructors are what keeps that out
        /// of the backend's 9 barrier sites.
        internal D3D12_RESOURCE_BARRIER(D3D12_RESOURCE_TRANSITION_BARRIER transition,
            D3D12_RESOURCE_BARRIER_FLAGS flags = D3D12_RESOURCE_BARRIER_FLAGS.D3D12_RESOURCE_BARRIER_FLAG_NONE)
        {
            Type = D3D12_RESOURCE_BARRIER_TYPE.D3D12_RESOURCE_BARRIER_TYPE_TRANSITION;
            Flags = flags;
            Anonymous.Transition = transition;
        }

        /// An unordered access view barrier, which takes no flags: the one flag pair is begin and
        /// end of a split transition.
        internal D3D12_RESOURCE_BARRIER(D3D12_RESOURCE_UAV_BARRIER unorderedAccessView)
        {
            Type = D3D12_RESOURCE_BARRIER_TYPE.D3D12_RESOURCE_BARRIER_TYPE_UAV;
            Flags = D3D12_RESOURCE_BARRIER_FLAGS.D3D12_RESOURCE_BARRIER_FLAG_NONE;
            Anonymous.UAV = unorderedAccessView;
        }
    }

    internal partial struct D3D12_TEXTURE_COPY_LOCATION
    {
        internal unsafe D3D12_TEXTURE_COPY_LOCATION(ID3D12Resource* resource,
            int subresourceIndex = 0)
        {
            Type = D3D12_TEXTURE_COPY_TYPE.D3D12_TEXTURE_COPY_TYPE_SUBRESOURCE_INDEX;
            pResource = resource;
            Anonymous.SubresourceIndex = (uint)subresourceIndex;
        }

        internal unsafe D3D12_TEXTURE_COPY_LOCATION(ID3D12Resource* resource,
            D3D12_PLACED_SUBRESOURCE_FOOTPRINT placedFootprint)
        {
            Type = D3D12_TEXTURE_COPY_TYPE.D3D12_TEXTURE_COPY_TYPE_PLACED_FOOTPRINT;
            pResource = resource;
            Anonymous.PlacedFootprint = placedFootprint;
        }
    }

    internal partial struct D3D12_DESCRIPTOR_RANGE
    {
        /// -1 for the offset means "append to the table", which is what every caller wants.
        internal D3D12_DESCRIPTOR_RANGE(D3D12_DESCRIPTOR_RANGE_TYPE rangeType, int numDescriptors,
            int baseShaderRegister, int registerSpace = 0, int offsetInDescriptorsFromTableStart = -1)
        {
            RangeType = rangeType;
            NumDescriptors = (uint)numDescriptors;
            BaseShaderRegister = (uint)baseShaderRegister;
            RegisterSpace = (uint)registerSpace;
            OffsetInDescriptorsFromTableStart = (uint)offsetInDescriptorsFromTableStart;
        }

        // Support.bf has a second constructor here, narrowing a version 1.1 D3D12_DESCRIPTOR_RANGE1
        // to this one. It is NOT carried: the backend never names that type, so the type is not in
        // NativeMethods.txt either, and a convenience no one calls is a convenience whose mistakes
        // nothing finds. Add both together if a caller appears.
    }

    internal partial struct D3D12_ROOT_DESCRIPTOR_TABLE
    {
        /// BORROWED: the ranges stay the caller's, and must outlive every use of this table.
        /// Beef's `params D3D12_DESCRIPTOR_RANGE[]` kept the array's pointer the same way.
        internal unsafe D3D12_ROOT_DESCRIPTOR_TABLE(D3D12_DESCRIPTOR_RANGE* ranges, int count)
        {
            NumDescriptorRanges = (uint)count;
            pDescriptorRanges = ranges;
        }
    }

    internal partial struct D3D12_ROOT_PARAMETER
    {
        internal D3D12_ROOT_PARAMETER(D3D12_ROOT_DESCRIPTOR_TABLE descriptorTable,
            D3D12_SHADER_VISIBILITY visibility)
        {
            ParameterType = D3D12_ROOT_PARAMETER_TYPE.D3D12_ROOT_PARAMETER_TYPE_DESCRIPTOR_TABLE;
            Anonymous.DescriptorTable = descriptorTable;
            ShaderVisibility = visibility;
        }
    }

    internal partial struct D3D12_ROOT_SIGNATURE_DESC
    {
        /// BORROWED, both arrays: they stay the caller's until the signature is serialised.
        internal unsafe D3D12_ROOT_SIGNATURE_DESC(D3D12_ROOT_SIGNATURE_FLAGS flags,
            D3D12_ROOT_PARAMETER* parameters = null, int parameterCount = 0,
            D3D12_STATIC_SAMPLER_DESC* samplers = null, int samplerCount = 0)
        {
            NumParameters = (uint)parameterCount;
            pParameters = parameters;
            NumStaticSamplers = (uint)samplerCount;
            pStaticSamplers = samplers;
            Flags = flags;
        }
    }

    internal partial struct D3D12_INPUT_ELEMENT_DESC
    {
        /// BORROWED: the semantic name stays the caller's, and D3D12 reads it while the pipeline
        /// is being created. Beef took a String and called CStr() on it, which leaned on the
        /// String outliving the call; C# has no such thing to lean on, so the caller passes the
        /// pointer it owns and keeps alive.
        internal D3D12_INPUT_ELEMENT_DESC(PCSTR semanticName, int semanticIndex, DXGI_FORMAT format,
            int offset, int slot, D3D12_INPUT_CLASSIFICATION slotClass, int stepRate)
        {
            SemanticName = semanticName;
            SemanticIndex = (uint)semanticIndex;
            Format = format;
            InputSlot = (uint)slot;
            AlignedByteOffset = (uint)offset;
            InputSlotClass = slotClass;
            InstanceDataStepRate = (uint)stepRate;
        }
    }

    internal partial struct D3D12_BOX
    {
        internal D3D12_BOX(uint left, uint top, uint front, uint right, uint bottom, uint back)
        {
            this.left = left;
            this.top = top;
            this.front = front;
            this.right = right;
            this.bottom = bottom;
            this.back = back;
        }
    }

    internal partial struct D3D12_STATE_SUBOBJECT
    {
        /// BORROWED: the description stays the caller's for as long as the state object is built
        /// from it.
        internal unsafe D3D12_STATE_SUBOBJECT(D3D12_STATE_SUBOBJECT_TYPE type, void* description)
        {
            Type = type;
            pDesc = description;
        }
    }
}
