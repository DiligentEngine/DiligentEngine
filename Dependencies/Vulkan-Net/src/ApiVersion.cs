namespace Evergine.Bindings.Vulkan
{
    /// <summary>
    /// The version packing macros from vulkan_core.h, and the core version constants.
    /// </summary>
    /// <remarks>
    /// The fork's addition, and a gap rather than a decision upstream took: `vk.xml` does not
    /// declare them (they are C macros, not enumerants), upstream's generator therefore does not
    /// emit them, and its one sample writes the bit shifts out by hand. Bulkan declares them in
    /// its own handwritten half, so a consumer of either binding writes
    /// `VulkanNative.VK_API_VERSION_1_3` and means the same number.
    ///
    /// Handwritten rather than generated for the same reason VkBool32 is: there is nothing in the
    /// registry to generate them from.
    /// </remarks>
    public static partial class VulkanNative
    {
        public static uint VK_API_VERSION_VARIANT(uint version) => version >> 29;

        public static uint VK_API_VERSION_MAJOR(uint version) => (version >> 22) & 0x7FU;

        public static uint VK_API_VERSION_MINOR(uint version) => (version >> 12) & 0x3FFU;

        public static uint VK_API_VERSION_PATCH(uint version) => version & 0xFFFU;

        public static uint VK_MAKE_API_VERSION(uint variant, uint major, uint minor, uint patch)
            => (variant << 29) | (major << 22) | (minor << 12) | patch;

        public const uint VK_API_VERSION_1_0 = (1U << 22) | (0U << 12);
        public const uint VK_API_VERSION_1_1 = (1U << 22) | (1U << 12);
        public const uint VK_API_VERSION_1_2 = (1U << 22) | (2U << 12);
        public const uint VK_API_VERSION_1_3 = (1U << 22) | (3U << 12);
        public const uint VK_API_VERSION_1_4 = (1U << 22) | (4U << 12);
    }
}
