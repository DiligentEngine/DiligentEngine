using Evergine.Bindings.Vulkan;

namespace Diligent.RHI.Vulkan;

/// The pipeline stages and access kinds one resource state implies.
///
/// A barrier is expressed in Vulkan as a stage and an access mask on each side, not as a
/// state, so a state has to be translated into both before it can be submitted.
///
/// The Beef gave both fields `= 0` and an explicit parameterless constructor to run them. Both
/// are dropped here: zero is what C# gives a field of an unassigned struct anyway, so `default`
/// and `new StageAccess()` agree, and there is nothing for an initialiser to add. Where a
/// generated Vulkan structure has a NON-zero initialiser (its `sType`), the two do NOT agree,
/// which is the rule the sweep test holds down.
public struct StageAccess
{
    public VkPipelineStageFlags2 StageMask;
    public VkAccessFlags2 AccessMask;
}
