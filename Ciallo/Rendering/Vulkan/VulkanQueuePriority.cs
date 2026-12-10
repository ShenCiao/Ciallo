using Silk.NET.Vulkan;

namespace Ciallo.Rendering.Vulkan;

internal sealed record VulkanQueuePriority(QueueGlobalPriority Requested, string Reason)
{
    public static unsafe VulkanQueuePriority Query(VulkanInstance instance, VulkanAdapter adapter)
    {
        uint count = 0;
        instance.Api.GetPhysicalDeviceQueueFamilyProperties2(adapter.PhysicalDevice, ref count, null);
        var families = new QueueFamilyProperties2[count];
        var priorities = new QueueFamilyGlobalPriorityProperties
        {
            SType = StructureType.QueueFamilyGlobalPriorityProperties
        };
        for (var index = 0; index < families.Length; index++)
            families[index].SType = StructureType.QueueFamilyProperties2;
        families[adapter.QueueFamilyIndex].PNext = &priorities;
        fixed (QueueFamilyProperties2* pointer = families)
            instance.Api.GetPhysicalDeviceQueueFamilyProperties2(adapter.PhysicalDevice, ref count, pointer);

        var supportsHigh = priorities.Priorities.AsSpan()[..(int)priorities.PriorityCount]
            .Contains(QueueGlobalPriority.High);
        return new(supportsHigh ? QueueGlobalPriority.High : QueueGlobalPriority.Medium,
            supportsHigh ? "High reported by the queue family" : "queue family does not support High");
    }
}
