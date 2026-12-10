namespace Ciallo.Rendering.Vulkan;

internal static class LinuxGpuPreference
{
    // These selectors are interpreted by the loader/layers before enumeration. Preserve
    // their final ordering instead of overriding an explicit choice with a device-type score.
    public static bool UseDriverOrder()
    {
        var mesaSelection = Environment.GetEnvironmentVariable("MESA_VK_DEVICE_SELECT");
        return IsSet("DRI_PRIME") || IsSet("VK_LOADER_DEVICE_SELECT") ||
            (!string.IsNullOrWhiteSpace(mesaSelection) && mesaSelection != "list") ||
            Environment.GetEnvironmentVariable("__NV_PRIME_RENDER_OFFLOAD") == "1" ||
            Environment.GetEnvironmentVariable("__VK_LAYER_NV_optimus") is "NVIDIA_only" or "non_NVIDIA_only" ||
            Environment.GetEnvironmentVariable("VK_LOADER_DISABLE_SELECT") == "1" ||
            Environment.GetEnvironmentVariable("MESA_VK_DEVICE_SELECT_FORCE_DEFAULT_DEVICE") == "1";
    }

    private static bool IsSet(string name) => !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(name));
}
