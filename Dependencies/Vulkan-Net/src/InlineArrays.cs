using System;
using System.Runtime.InteropServices;

namespace Evergine.Bindings.Vulkan
{
    /// <summary>
    /// Span accessors for the fixed length arrays the generator expands into numbered fields.
    /// </summary>
    /// <remarks>
    /// A C# `fixed` buffer may only hold a primitive type, so an array of STRUCTURES in a Vulkan
    /// structure cannot be one. Upstream's generator answers that by emitting one field per
    /// element: `memoryTypes_0` through `memoryTypes_31`. That is correct and has the right
    /// layout, but it cannot be indexed, and a loop over the device's memory types is exactly
    /// what picking a memory type is. Bulkan emitted real Beef arrays, so the Beef wrote
    /// `memoryTypes[i]`.
    ///
    /// Only arrays of structures are affected. An array of a PRIMITIVE is a real `fixed` buffer
    /// and indexes as one, so `heapBudget[i]` and `maxComputeWorkGroupSize[i]` need nothing
    /// here.
    ///
    /// The generated structures are `partial`, so the fork adds the accessor beside them rather
    /// than changing the generator: the numbered fields are laid out sequentially and
    /// contiguously, so a span from the first over the count is the array. Added per structure as
    /// the engine needs one, not for all 1,303.
    ///
    /// CAUTION, and the reason these are methods rather than properties: the span aliases the
    /// structure's own storage. Call one on a variable that outlives the span (a local, a field),
    /// never on a temporary such as `adapter.Properties.limits`, which is a copy that the span
    /// would outlive. Where the index is a constant, the numbered field is clearer anyway.
    /// </remarks>
    public static class VulkanInlineArrays
    {
        /// The device's memory types, memoryTypeCount of which are filled in.
        public static Span<VkMemoryType> MemoryTypes(
            ref this VkPhysicalDeviceMemoryProperties properties) =>
            MemoryMarshal.CreateSpan(ref properties.memoryTypes_0, 32);

        /// The device's memory heaps, memoryHeapCount of which are filled in.
        public static Span<VkMemoryHeap> MemoryHeaps(
            ref this VkPhysicalDeviceMemoryProperties properties) =>
            MemoryMarshal.CreateSpan(ref properties.memoryHeaps_0, 16);
    }
}
