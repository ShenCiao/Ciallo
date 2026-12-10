using System.Text;
using Silk.NET.Vulkan;
using Silk.NET.Vulkan.Extensions.EXT;

namespace Ciallo.Rendering.Vulkan;

// Capture annotations, independent of whether a validation layer is loaded.
internal sealed unsafe class VulkanCaptureLabels(ExtDebugUtils utils, Device device)
{
    public void Name(ObjectType type, ulong handle, string name)
    {
        Span<byte> bytes = stackalloc byte[Encoding.UTF8.GetByteCount(name) + 1];
        bytes[Encoding.UTF8.GetBytes(name, bytes)] = 0;
        fixed (byte* text = bytes)
        {
            var info = new DebugUtilsObjectNameInfoEXT { SType = StructureType.DebugUtilsObjectNameInfoExt,
                ObjectType = type, ObjectHandle = handle, PObjectName = text };
            VulkanInstance.Check(utils.SetDebugUtilsObjectName(device, in info), "name GPU object");
        }
    }

    public void Begin(CommandBuffer command, string name)
    {
        Span<byte> bytes = stackalloc byte[Encoding.UTF8.GetByteCount(name) + 1];
        bytes[Encoding.UTF8.GetBytes(name, bytes)] = 0;
        fixed (byte* text = bytes)
        {
            var info = new DebugUtilsLabelEXT { SType = StructureType.DebugUtilsLabelExt, PLabelName = text };
            utils.CmdBeginDebugUtilsLabel(command, in info);
        }
    }
    public void End(CommandBuffer command) => utils.CmdEndDebugUtilsLabel(command);
}
