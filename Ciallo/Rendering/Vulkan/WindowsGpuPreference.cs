using System.Runtime.Versioning;
using Vortice.DXGI;

namespace Ciallo.Rendering.Vulkan;

[SupportedOSPlatform("windows")]
internal static class WindowsGpuPreference
{
    public static IReadOnlyList<ulong> GetAdapterLuids()
    {
        using var factory = DXGI.CreateDXGIFactory2<IDXGIFactory6>(false);
        var adapters = new List<ulong>();
        for (uint index = 0; ; index++)
        {
            var result = factory.EnumAdapterByGpuPreference<IDXGIAdapter1>(index,
                GpuPreference.HighPerformance, out var adapter);
            if (result == ResultCode.NotFound)
                break;
            result.CheckError();
            using (adapter!)
            {
                var description = adapter!.Description1;
                if ((description.Flags & AdapterFlags.Software) == 0)
                    adapters.Add(unchecked((ulong)(long)description.Luid));
            }
        }
        return adapters;
    }
}
