using Silk.NET.Vulkan;

namespace Ciallo.Rendering.Vulkan;

internal sealed record VulkanAdapter(
    PhysicalDevice PhysicalDevice,
    string Name,
    PhysicalDeviceType DeviceType,
    ulong? Luid,
    uint QueueFamilyIndex,
    uint QueueCount,
    string[] Extensions)
{
    public static VulkanAdapter SelectByPreference(
        IReadOnlyList<VulkanAdapter> compatibleAdapters, IReadOnlyList<ulong> preferredLuids)
    {
        foreach (var luid in preferredLuids)
        foreach (var adapter in compatibleAdapters)
            if (adapter.Luid == luid)
                return adapter;

        throw new NotSupportedException(
            "No compatible Vulkan 1.4 GPU matches the Windows high-performance adapter list.");
    }

    public static VulkanAdapter SelectLinux(IReadOnlyList<VulkanAdapter> compatibleAdapters, bool useDriverOrder)
    {
        if (!useDriverOrder)
        {
            foreach (var adapter in compatibleAdapters)
                if (adapter.DeviceType == PhysicalDeviceType.DiscreteGpu)
                    return adapter;
        }

        return compatibleAdapters.FirstOrDefault()
            ?? throw new NotSupportedException("No compatible Vulkan 1.4 GPU is available.");
    }
}
