using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Evergine.Bindings.Vulkan;
using Xunit;

namespace Diligent.RHI.Vulkan.Tests;

/// The rule the whole backend rests on, swept over every generated structure rather than trusted.
///
/// `Dependencies/Vulkan-Net` is a fork whose generator emits an `sType` initialiser, because the
/// backend never sets `sType` by hand (Beef ran a struct's field initialisers however the struct
/// was obtained, so it never had to). C# runs them only for `new`:
///
/// ```csharp
/// VkImageCreateInfo good = new VkImageCreateInfo();   // sType is IMAGE_CREATE_INFO
/// VkImageCreateInfo bad = default;                    // sType is 0, and the driver rejects it
/// ```
///
/// That makes `default` a hazard with no compile error behind it: it surfaces as a validation
/// error from inside the driver, which is the worst place to find anything. These tests hold the
/// two halves down. They are the acceptance test PORT_STATUS decision 6 asks for, over the whole
/// binding rather than over the types the backend happens to name today.
public class GeneratedStructureTests
{
    /// The structures the generator cannot give an initialiser to, and why.
    ///
    /// The first two take whatever `sType` the caller is reading or writing, so `vk.xml` gives
    /// them no one legal value and there is nothing to default them to. The other six are an
    /// asymmetry in upstream's generator that the fork's change exposed: it emits a platform
    /// gated STRUCTURE but not that platform's `VkStructureType` MEMBERS, so an initialiser would
    /// name a value the binding does not declare and would not compile. The backend touches none
    /// of the eight.
    private static readonly string[] NoInitialiser =
    [
        "VkBaseOutStructure",
        "VkBaseInStructure",
        "VkNativeBufferANDROID",
        "VkSwapchainImageCreateInfoANDROID",
        "VkPhysicalDevicePresentationPropertiesANDROID",
        "VkNativeBufferOHOS",
        "VkSwapchainImageCreateInfoOHOS",
        "VkPhysicalDevicePresentationPropertiesOHOS",
    ];

    /// Every structure the fork gave an initialiser also has the explicit parameterless
    /// constructor C# needs to RUN it. Without the constructor the initialiser is dead code: the
    /// binding would compile and every `new` would hand the driver a zero `sType`.
    [Fact]
    public void EverySTypeBearingStructureHasTheConstructorThatRunsItsInitialiser()
    {
        List<Type> withSType = STypeBearingStructures().ToList();

        // A floor rather than an equality: a deliberate spec bump may add structures, and the
        // count only has to be impossible to reach by losing the initialisers wholesale. It was
        // 1,303 structures at the commit that landed the fork, 1,295 of them initialised.
        Assert.True(withSType.Count >= 1303,
            $"only {withSType.Count} structures carry an sType; the binding looks truncated");

        List<string> missing = withSType
            .Where(t => t.GetConstructor(Type.EmptyTypes) is null)
            .Select(t => t.Name)
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToList();

        // Exactly the eight, no more and no fewer. One more means the generator lost an
        // initialiser; one fewer means a platform enum gained its members and the generator's
        // exception can go.
        Assert.Equal(
            NoInitialiser.OrderBy(n => n, StringComparer.Ordinal).ToList(),
            missing);
    }

    /// And the initialiser actually assigns something: a constructor that runs nothing would pass
    /// the test above and still hand the driver a zero.
    [Fact]
    public void NewRunsTheInitialiserAndDefaultDoesNot()
    {
        int initialised = 0;
        foreach (Type type in STypeBearingStructures())
        {
            if (type.GetConstructor(Type.EmptyTypes) is null)
            {
                continue;
            }

            FieldInfo field = type.GetField("sType", BindingFlags.Public | BindingFlags.Instance)!;
            uint made = Convert.ToUInt32(field.GetValue(Activator.CreateInstance(type)), null);

            // VkApplicationInfo is the one structure whose own legal value IS zero
            // (VK_STRUCTURE_TYPE_APPLICATION_INFO = 0), so `default` and `new` agree for it
            // alone and it is the exception rather than a failure.
            if (type.Name == "VkApplicationInfo")
            {
                Assert.Equal(0u, made);
                continue;
            }

            Assert.NotEqual(0u, made);
            initialised++;

            // The other half of the rule, read off the same structure: `default` leaves it zero.
            uint defaulted = Convert.ToUInt32(field.GetValue(DefaultOf(type)), null);
            Assert.Equal(0u, defaulted);
        }

        Assert.True(initialised >= 1294,
            $"only {initialised} structures set their sType from a constructor");
    }

    /// Spot checks with the names spelled out, on structures the backend really builds. The sweep
    /// above proves every structure sets SOMETHING; these prove it sets the RIGHT thing, which
    /// reflection cannot tell on its own without reimplementing the generator.
    [Fact]
    public void TheInitialiserIsTheStructuresOwnStructureType()
    {
        Assert.Equal(VkStructureType.VK_STRUCTURE_TYPE_IMAGE_CREATE_INFO,
            new VkImageCreateInfo().sType);
        Assert.Equal(VkStructureType.VK_STRUCTURE_TYPE_BUFFER_CREATE_INFO,
            new VkBufferCreateInfo().sType);
        Assert.Equal(VkStructureType.VK_STRUCTURE_TYPE_IMAGE_VIEW_CREATE_INFO,
            new VkImageViewCreateInfo().sType);
        Assert.Equal(VkStructureType.VK_STRUCTURE_TYPE_SAMPLER_CREATE_INFO,
            new VkSamplerCreateInfo().sType);
        Assert.Equal(VkStructureType.VK_STRUCTURE_TYPE_DEVICE_CREATE_INFO,
            new VkDeviceCreateInfo().sType);
        Assert.Equal(VkStructureType.VK_STRUCTURE_TYPE_SUBMIT_INFO_2,
            new VkSubmitInfo2().sType);
        Assert.Equal(VkStructureType.VK_STRUCTURE_TYPE_DEPENDENCY_INFO,
            new VkDependencyInfo().sType);
        Assert.Equal(VkStructureType.VK_STRUCTURE_TYPE_IMAGE_MEMORY_BARRIER_2,
            new VkImageMemoryBarrier2().sType);
        Assert.Equal(VkStructureType.VK_STRUCTURE_TYPE_BUFFER_MEMORY_BARRIER_2,
            new VkBufferMemoryBarrier2().sType);
        Assert.Equal(VkStructureType.VK_STRUCTURE_TYPE_WRITE_DESCRIPTOR_SET,
            new VkWriteDescriptorSet().sType);
        Assert.Equal(VkStructureType.VK_STRUCTURE_TYPE_RENDERING_INFO,
            new VkRenderingInfo().sType);
        Assert.Equal(VkStructureType.VK_STRUCTURE_TYPE_SWAPCHAIN_CREATE_INFO_KHR,
            new VkSwapchainCreateInfoKHR().sType);

        // And one the generator left alone, so the exception is a fact and not a story: `new`
        // gives it a zero sType, because there is no constructor and nothing to run.
        Assert.Null(typeof(VkBaseInStructure).GetConstructor(Type.EmptyTypes));
        Assert.Equal(0, (int)new VkBaseInStructure().sType);
    }

    /// Every structure in the binding with a public instance field named `sType`.
    private static IEnumerable<Type> STypeBearingStructures() =>
        typeof(VkImageCreateInfo).Assembly.GetTypes()
            .Where(t => t.IsValueType && !t.IsEnum && !t.IsGenericType
                && (t.GetField("sType", BindingFlags.Public | BindingFlags.Instance) is not null));

    /// `default(T)` for a type known only at run time, boxed. Activator.CreateInstance would run
    /// the constructor, which is the very thing being contrasted; a one element array is
    /// zero-initialised storage and runs nothing.
    private static object DefaultOf(Type type) => Array.CreateInstance(type, 1).GetValue(0)!;
}
