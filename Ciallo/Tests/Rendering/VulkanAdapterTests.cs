using Ciallo.Rendering.Vulkan;
using Silk.NET.Vulkan;

namespace Ciallo.Tests.Rendering;

public sealed class VulkanAdapterTests
{
    [Fact]
    public void SelectsTheFirstCompatibleSystemChoiceEvenIfItIsIntegrated()
    {
        var discrete = Adapter("Discrete GPU", 10);
        var integrated = Adapter("Integrated GPU", 20, PhysicalDeviceType.IntegratedGpu);

        Assert.Same(integrated, VulkanAdapter.SelectByPreference([discrete, integrated], [30, 20, 10]));
    }

    [Fact]
    public void LinuxPreservesExplicitDriverSelectionOfAnIntegratedGpu()
    {
        var integrated = Adapter("Selected GPU", 10, PhysicalDeviceType.IntegratedGpu);
        var discrete = Adapter("Discrete GPU", 20);

        Assert.Same(integrated, VulkanAdapter.SelectLinux([integrated, discrete], useDriverOrder: true));
    }

    [Fact]
    public void LinuxPrefersTheFirstCompatibleDiscreteGpuWithoutAnOverride()
    {
        var integrated = Adapter("Integrated GPU", 10, PhysicalDeviceType.IntegratedGpu);
        var firstDiscrete = Adapter("First discrete GPU", 20);
        var secondDiscrete = Adapter("Second discrete GPU", 30);

        Assert.Same(firstDiscrete,
            VulkanAdapter.SelectLinux([integrated, firstDiscrete, secondDiscrete], useDriverOrder: false));
        Assert.Same(integrated, VulkanAdapter.SelectLinux([integrated], useDriverOrder: false));
        Assert.Throws<NotSupportedException>(() => VulkanAdapter.SelectLinux([], useDriverOrder: false));
    }

    private static VulkanAdapter Adapter(string name, ulong? luid,
        PhysicalDeviceType deviceType = PhysicalDeviceType.DiscreteGpu) => new(default, name, deviceType, luid, 0, 1, []);
}
