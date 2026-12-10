#include "bench.h"
#include <vulkan/vulkan.h>
namespace {
void vk(VkResult r) {
    if (r != VK_SUCCESS)
        throw std::runtime_error("VkResult=" + std::to_string(r));
}
constexpr VkFormat fmt = VK_FORMAT_R16G16B16A16_SFLOAT;
constexpr auto color = VK_IMAGE_LAYOUT_COLOR_ATTACHMENT_OPTIMAL,
               sampled = VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL;
constexpr auto write = VK_ACCESS_COLOR_ATTACHMENT_WRITE_BIT, readTex = VK_ACCESS_SHADER_READ_BIT;
constexpr auto output = VK_PIPELINE_STAGE_COLOR_ATTACHMENT_OUTPUT_BIT,
               frag = VK_PIPELINE_STAGE_FRAGMENT_SHADER_BIT;
constexpr VkImageSubresourceRange range{VK_IMAGE_ASPECT_COLOR_BIT, 0, 1, 0, 1};
struct Image {
    VkImage im{};
    VkImageView view{};
    VkDeviceMemory mem{};
};
struct Vulkan final : Bench {
    Config c;
    bool local;
    VkInstance inst{};
    VkPhysicalDevice gpu{};
    VkDevice dev{};
    VkQueue queue{};
    uint32_t family = 0, bits = 0;
    float period;
    VkCommandPool pool{};
    VkCommandBuffer cmd{};
    VkFence fence{};
    VkQueryPool times{};
    VkDescriptorPool descriptors{};
    VkDescriptorSetLayout layout{};
    VkDescriptorSet sets[2]{};
    VkPipelineLayout pl{};
    VkRenderPass pass{};
    VkFramebuffer fb[2]{};
    VkPipeline produce{}, mix{};
    Image images[3];
    VkBuffer staging{};
    VkDeviceMemory host{};
    VkRect2D rect;
    uint32_t memory(uint32_t mask, VkMemoryPropertyFlags flags, VkMemoryPropertyFlags prefer = 0) {
        VkPhysicalDeviceMemoryProperties p;
        vkGetPhysicalDeviceMemoryProperties(gpu, &p);
        for (auto want : {flags | prefer, flags})
            for (uint32_t i = 0; i < p.memoryTypeCount; i++)
                if ((mask & (1u << i)) && (p.memoryTypes[i].propertyFlags & want) == want)
                    return i;
        throw std::runtime_error("no compatible memory type");
    }
    VkDeviceMemory allocate(VkMemoryRequirements r, VkMemoryPropertyFlags flags,
                            VkMemoryPropertyFlags prefer = 0) {
        VkMemoryAllocateInfo a{VK_STRUCTURE_TYPE_MEMORY_ALLOCATE_INFO};
        a.allocationSize = r.size;
        a.memoryTypeIndex = memory(r.memoryTypeBits, flags, prefer);
        VkDeviceMemory m;
        vk(vkAllocateMemory(dev, &a, nullptr, &m));
        return m;
    }
    void makeImages() {
        for (int i = 0; i < 3; i++) {
            bool transient = local && i == 2;
            auto &t = images[i];
            VkImageCreateInfo d{VK_STRUCTURE_TYPE_IMAGE_CREATE_INFO};
            d.imageType = VK_IMAGE_TYPE_2D;
            d.format = fmt;
            d.extent = {uint32_t(c.w), uint32_t(c.h), 1};
            d.mipLevels = d.arrayLayers = 1;
            d.samples = VK_SAMPLE_COUNT_1_BIT;
            d.usage =
                VK_IMAGE_USAGE_COLOR_ATTACHMENT_BIT |
                (transient ? (VK_IMAGE_USAGE_TRANSIENT_ATTACHMENT_BIT | VK_IMAGE_USAGE_INPUT_ATTACHMENT_BIT)
                           : (VK_IMAGE_USAGE_SAMPLED_BIT | VK_IMAGE_USAGE_TRANSFER_SRC_BIT |
                              VK_IMAGE_USAGE_TRANSFER_DST_BIT));
            vk(vkCreateImage(dev, &d, nullptr, &t.im));
            VkMemoryRequirements r;
            vkGetImageMemoryRequirements(dev, t.im, &r);
            t.mem = allocate(r, VK_MEMORY_PROPERTY_DEVICE_LOCAL_BIT,
                             transient ? VK_MEMORY_PROPERTY_LAZILY_ALLOCATED_BIT : 0);
            vk(vkBindImageMemory(dev, t.im, t.mem, 0));
            VkImageViewCreateInfo v{VK_STRUCTURE_TYPE_IMAGE_VIEW_CREATE_INFO};
            v.image = t.im;
            v.format = fmt;
            v.viewType = VK_IMAGE_VIEW_TYPE_2D;
            v.subresourceRange = range;
            vk(vkCreateImageView(dev, &v, nullptr, &t.view));
        }
        VkBufferCreateInfo b{VK_STRUCTURE_TYPE_BUFFER_CREATE_INFO};
        b.size = sizeof(Tile);
        b.usage = VK_BUFFER_USAGE_TRANSFER_DST_BIT;
        vk(vkCreateBuffer(dev, &b, nullptr, &staging));
        VkMemoryRequirements r;
        vkGetBufferMemoryRequirements(dev, staging, &r);
        host = allocate(r, VK_MEMORY_PROPERTY_HOST_VISIBLE_BIT | VK_MEMORY_PROPERTY_HOST_COHERENT_BIT);
        vk(vkBindBufferMemory(dev, staging, host, 0));
    }
    void makePass() {
        VkAttachmentDescription att[2]{};
        for (auto &a : att) {
            a.format = fmt;
            a.samples = VK_SAMPLE_COUNT_1_BIT;
            a.loadOp = VK_ATTACHMENT_LOAD_OP_CLEAR;
            a.stencilLoadOp = VK_ATTACHMENT_LOAD_OP_DONT_CARE;
            a.stencilStoreOp = VK_ATTACHMENT_STORE_OP_DONT_CARE;
            a.initialLayout = VK_IMAGE_LAYOUT_UNDEFINED;
        }
        att[0].storeOp = VK_ATTACHMENT_STORE_OP_DONT_CARE;
        att[0].finalLayout = sampled;
        att[1].storeOp = VK_ATTACHMENT_STORE_OP_STORE;
        att[1].finalLayout = color;
        VkAttachmentReference src{0, color}, input{0, sampled}, dst{1, color};
        VkSubpassDescription sub[2]{};
        sub[0].colorAttachmentCount = sub[1].colorAttachmentCount = 1;
        sub[0].pColorAttachments = &src;
        sub[1].pColorAttachments = &dst;
        sub[1].inputAttachmentCount = 1;
        sub[1].pInputAttachments = &input;
        // DONT_CARE may still perform a store in the last subpass that used the input attachment.
        VkSubpassDependency deps[] = {
            {VK_SUBPASS_EXTERNAL, 0, frag | output, output, VK_ACCESS_INPUT_ATTACHMENT_READ_BIT | write,
             write, VK_DEPENDENCY_BY_REGION_BIT},
            {VK_SUBPASS_EXTERNAL, 1, frag | output, output, readTex | write, write,
             VK_DEPENDENCY_BY_REGION_BIT},
            {0, 1, output, frag | output, write, VK_ACCESS_INPUT_ATTACHMENT_READ_BIT | write,
             VK_DEPENDENCY_BY_REGION_BIT}};
        VkRenderPassCreateInfo rp{VK_STRUCTURE_TYPE_RENDER_PASS_CREATE_INFO};
        rp.attachmentCount = 2;
        rp.pAttachments = att;
        rp.subpassCount = 2;
        rp.pSubpasses = sub;
        rp.dependencyCount = 3;
        rp.pDependencies = deps;
        vk(vkCreateRenderPass(dev, &rp, nullptr, &pass));
        for (int i = 0; i < 2; i++) {
            VkImageView views[] = {images[2].view, images[i].view};
            VkFramebufferCreateInfo f{VK_STRUCTURE_TYPE_FRAMEBUFFER_CREATE_INFO};
            f.renderPass = pass;
            f.attachmentCount = 2;
            f.pAttachments = views;
            f.width = c.w;
            f.height = c.h;
            f.layers = 1;
            vk(vkCreateFramebuffer(dev, &f, nullptr, &fb[i]));
        }
    }
    void bindings() {
        auto srcType = local ? VK_DESCRIPTOR_TYPE_INPUT_ATTACHMENT : VK_DESCRIPTOR_TYPE_SAMPLED_IMAGE;
        VkDescriptorSetLayoutBinding bind[] = {
            {0, VK_DESCRIPTOR_TYPE_SAMPLED_IMAGE, 1, VK_SHADER_STAGE_FRAGMENT_BIT, nullptr},
            {1, srcType, 1, VK_SHADER_STAGE_FRAGMENT_BIT, nullptr}};
        VkDescriptorSetLayoutCreateInfo l{VK_STRUCTURE_TYPE_DESCRIPTOR_SET_LAYOUT_CREATE_INFO};
        l.bindingCount = 2;
        l.pBindings = bind;
        vk(vkCreateDescriptorSetLayout(dev, &l, nullptr, &layout));
        VkDescriptorPoolSize sizes[] = {{VK_DESCRIPTOR_TYPE_SAMPLED_IMAGE, local ? 2u : 4u},
                                        {VK_DESCRIPTOR_TYPE_INPUT_ATTACHMENT, 2}};
        VkDescriptorPoolCreateInfo p{VK_STRUCTURE_TYPE_DESCRIPTOR_POOL_CREATE_INFO};
        p.maxSets = 2;
        p.poolSizeCount = local ? 2 : 1;
        p.pPoolSizes = sizes;
        vk(vkCreateDescriptorPool(dev, &p, nullptr, &descriptors));
        for (int i = 0; i < 2; i++) {
            VkDescriptorSetAllocateInfo a{VK_STRUCTURE_TYPE_DESCRIPTOR_SET_ALLOCATE_INFO};
            a.descriptorPool = descriptors;
            a.descriptorSetCount = 1;
            a.pSetLayouts = &layout;
            vk(vkAllocateDescriptorSets(dev, &a, &sets[i]));
            for (int j = 0; j < 2; j++) {
                VkDescriptorImageInfo info{VK_NULL_HANDLE, images[j ? 2 : i].view, sampled};
                VkWriteDescriptorSet w{VK_STRUCTURE_TYPE_WRITE_DESCRIPTOR_SET};
                w.dstSet = sets[i];
                w.dstBinding = j;
                w.descriptorCount = 1;
                w.descriptorType = bind[j].descriptorType;
                w.pImageInfo = &info;
                vkUpdateDescriptorSets(dev, 1, &w, 0, nullptr);
            }
        }
        VkPipelineLayoutCreateInfo pi{VK_STRUCTURE_TYPE_PIPELINE_LAYOUT_CREATE_INFO};
        pi.setLayoutCount = 1;
        pi.pSetLayouts = &layout;
        vk(vkCreatePipelineLayout(dev, &pi, nullptr, &pl));
    }
    VkShaderModule module(std::string name) {
        std::ifstream f(name + ".spv", std::ios::binary | std::ios::ate);
        if (!f)
            throw std::runtime_error("missing shader: " + name);
        size_t n = f.tellg();
        std::vector<uint32_t> bytes(n / 4);
        f.seekg(0);
        f.read((char *)bytes.data(), n);
        VkShaderModuleCreateInfo m{VK_STRUCTURE_TYPE_SHADER_MODULE_CREATE_INFO};
        m.codeSize = n;
        m.pCode = bytes.data();
        VkShaderModule s;
        vk(vkCreateShaderModule(dev, &m, nullptr, &s));
        return s;
    }
    VkPipeline pipeline(bool composite) {
        auto vs = module("vs"), ps = module(!composite  ? "produce"
                                            : local     ? "local"
                                            : c.fused() ? "fused"
                                                        : "composite");
        VkPipelineShaderStageCreateInfo st[2]{};
        for (auto &s : st)
            s.sType = VK_STRUCTURE_TYPE_PIPELINE_SHADER_STAGE_CREATE_INFO;
        st[0].stage = VK_SHADER_STAGE_VERTEX_BIT;
        st[0].module = vs;
        st[0].pName = "vs";
        st[1].stage = VK_SHADER_STAGE_FRAGMENT_BIT;
        st[1].module = ps;
        st[1].pName = composite ? "composite" : "produce";
        VkPipelineVertexInputStateCreateInfo vi{VK_STRUCTURE_TYPE_PIPELINE_VERTEX_INPUT_STATE_CREATE_INFO};
        VkPipelineInputAssemblyStateCreateInfo ia{
            VK_STRUCTURE_TYPE_PIPELINE_INPUT_ASSEMBLY_STATE_CREATE_INFO};
        ia.topology = VK_PRIMITIVE_TOPOLOGY_TRIANGLE_LIST;
        VkViewport vp{0, 0, float(c.w), float(c.h), 0, 1};
        VkPipelineViewportStateCreateInfo view{VK_STRUCTURE_TYPE_PIPELINE_VIEWPORT_STATE_CREATE_INFO};
        view.viewportCount = view.scissorCount = 1;
        view.pViewports = &vp;
        view.pScissors = &rect;
        VkPipelineRasterizationStateCreateInfo rs{VK_STRUCTURE_TYPE_PIPELINE_RASTERIZATION_STATE_CREATE_INFO};
        rs.polygonMode = VK_POLYGON_MODE_FILL;
        rs.lineWidth = 1;
        VkPipelineMultisampleStateCreateInfo ms{VK_STRUCTURE_TYPE_PIPELINE_MULTISAMPLE_STATE_CREATE_INFO};
        ms.rasterizationSamples = VK_SAMPLE_COUNT_1_BIT;
        VkPipelineColorBlendAttachmentState ca{};
        ca.colorWriteMask = 15;
        VkPipelineColorBlendStateCreateInfo bs{VK_STRUCTURE_TYPE_PIPELINE_COLOR_BLEND_STATE_CREATE_INFO};
        bs.attachmentCount = 1;
        bs.pAttachments = &ca;
        VkPipelineRenderingCreateInfo dyn{VK_STRUCTURE_TYPE_PIPELINE_RENDERING_CREATE_INFO};
        dyn.colorAttachmentCount = 1;
        dyn.pColorAttachmentFormats = &fmt;
        VkGraphicsPipelineCreateInfo p{VK_STRUCTURE_TYPE_GRAPHICS_PIPELINE_CREATE_INFO};
        p.pNext = local ? nullptr : &dyn;
        p.stageCount = 2;
        p.pStages = st;
        p.pVertexInputState = &vi;
        p.pInputAssemblyState = &ia;
        p.pViewportState = &view;
        p.pRasterizationState = &rs;
        p.pMultisampleState = &ms;
        p.pColorBlendState = &bs;
        p.layout = pl;
        p.renderPass = pass;
        p.subpass = local && composite;
        VkPipeline result;
        vk(vkCreateGraphicsPipelines(dev, VK_NULL_HANDLE, 1, &p, nullptr, &result));
        vkDestroyShaderModule(dev, ps, nullptr);
        vkDestroyShaderModule(dev, vs, nullptr);
        return result;
    }
    void barrier(int i, VkImageLayout from, VkImageLayout to, VkPipelineStageFlags src, VkAccessFlags prev,
                 VkPipelineStageFlags dst, VkAccessFlags next) {
        VkImageMemoryBarrier b{VK_STRUCTURE_TYPE_IMAGE_MEMORY_BARRIER};
        b.srcAccessMask = prev;
        b.dstAccessMask = next;
        b.oldLayout = from;
        b.newLayout = to;
        b.srcQueueFamilyIndex = b.dstQueueFamilyIndex = VK_QUEUE_FAMILY_IGNORED;
        b.image = images[i].im;
        b.subresourceRange = range;
        vkCmdPipelineBarrier(cmd, src, dst, 0, 0, nullptr, 0, nullptr, 1, &b);
    }
    void draw(VkPipeline p) {
        vkCmdBindPipeline(cmd, VK_PIPELINE_BIND_POINT_GRAPHICS, p);
        vkCmdDraw(cmd, 3, 1, 0, 0);
    }
    void dynamicDraw(int i, VkPipeline p) {
        barrier(i, VK_IMAGE_LAYOUT_UNDEFINED, color, frag | output, readTex | write, output, write);
        VkRenderingAttachmentInfo a{VK_STRUCTURE_TYPE_RENDERING_ATTACHMENT_INFO};
        a.imageView = images[i].view;
        a.imageLayout = color;
        a.loadOp = VK_ATTACHMENT_LOAD_OP_CLEAR;
        a.storeOp = VK_ATTACHMENT_STORE_OP_STORE;
        VkRenderingInfo r{VK_STRUCTURE_TYPE_RENDERING_INFO};
        r.renderArea = rect;
        r.layerCount = r.colorAttachmentCount = 1;
        r.pColorAttachments = &a;
        vkCmdBeginRendering(cmd, &r);
        draw(p);
        vkCmdEndRendering(cmd);
        barrier(i, color, sampled, output, write, frag, readTex);
    }
    void begin() {
        VkCommandBufferBeginInfo b{VK_STRUCTURE_TYPE_COMMAND_BUFFER_BEGIN_INFO};
        vk(vkBeginCommandBuffer(cmd, &b));
    }
    void record() {
        begin();
        vkCmdResetQueryPool(cmd, times, 0, 2);
        vkCmdWriteTimestamp(cmd, VK_PIPELINE_STAGE_TOP_OF_PIPE_BIT, times, 0);
        barrier(0, VK_IMAGE_LAYOUT_UNDEFINED, VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL, frag | output,
                readTex | write, VK_PIPELINE_STAGE_TRANSFER_BIT, VK_ACCESS_TRANSFER_WRITE_BIT);
        VkClearColorValue bg{};
        memcpy(bg.float32, base, sizeof(base));
        vkCmdClearColorImage(cmd, images[0].im, VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL, &bg, 1, &range);
        barrier(0, VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL, sampled, VK_PIPELINE_STAGE_TRANSFER_BIT,
                VK_ACCESS_TRANSFER_WRITE_BIT, frag, readTex);
        for (int l = 0; l < c.layers; l++) {
            int dst = 1 - l % 2;
            vkCmdBindDescriptorSets(cmd, VK_PIPELINE_BIND_POINT_GRAPHICS, pl, 0, 1, &sets[l % 2], 0, nullptr);
            if (local) {
                VkClearValue clear[2]{};
                VkRenderPassBeginInfo r{VK_STRUCTURE_TYPE_RENDER_PASS_BEGIN_INFO};
                r.renderPass = pass;
                r.framebuffer = fb[dst];
                r.renderArea = rect;
                r.clearValueCount = 2;
                r.pClearValues = clear;
                vkCmdBeginRenderPass(cmd, &r, VK_SUBPASS_CONTENTS_INLINE);
                draw(produce);
                vkCmdNextSubpass(cmd, VK_SUBPASS_CONTENTS_INLINE);
                draw(mix);
                vkCmdEndRenderPass(cmd);
                barrier(dst, color, sampled, output, write, frag, readTex);
            } else {
                if (!c.fused())
                    dynamicDraw(2, produce);
                dynamicDraw(dst, mix);
            }
        }
        vkCmdWriteTimestamp(cmd, VK_PIPELINE_STAGE_BOTTOM_OF_PIPE_BIT, times, 1);
        vk(vkEndCommandBuffer(cmd));
    }
    Vulkan(Config config)
        : c(config), local(c.path == "vk-subpass"), rect{{0, 0}, {uint32_t(c.w), uint32_t(c.h)}} {
        VkApplicationInfo ai{VK_STRUCTURE_TYPE_APPLICATION_INFO};
        ai.pApplicationName = "LayerBlendBench";
        ai.apiVersion = VK_API_VERSION_1_3;
        VkInstanceCreateInfo ic{VK_STRUCTURE_TYPE_INSTANCE_CREATE_INFO};
        ic.pApplicationInfo = &ai;
        vk(vkCreateInstance(&ic, nullptr, &inst));
        uint32_t n;
        vk(vkEnumeratePhysicalDevices(inst, &n, nullptr));
        std::vector<VkPhysicalDevice> all(n);
        vk(vkEnumeratePhysicalDevices(inst, &n, all.data()));
        for (auto candidate : all) {
            VkPhysicalDeviceIDProperties id{VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_ID_PROPERTIES};
            VkPhysicalDeviceProperties2 p{VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PROPERTIES_2};
            p.pNext = &id;
            vkGetPhysicalDeviceProperties2(candidate, &p);
            if (id.deviceLUIDValid && memcmp(id.deviceLUID, &c.gpu.AdapterLuid, VK_LUID_SIZE) == 0) {
                gpu = candidate;
                period = p.properties.limits.timestampPeriod;
                std::cerr << p.properties.deviceName << " Vulkan driverVersion=" << p.properties.driverVersion
                          << '\n';
                if (!local && p.properties.apiVersion < VK_API_VERSION_1_3)
                    throw std::runtime_error("sampled baseline requires Vulkan 1.3 dynamic rendering");
                break;
            }
        }
        if (!gpu)
            throw std::runtime_error("no Vulkan device matching DXGI adapter LUID");
        vkGetPhysicalDeviceQueueFamilyProperties(gpu, &n, nullptr);
        std::vector<VkQueueFamilyProperties> props(n);
        vkGetPhysicalDeviceQueueFamilyProperties(gpu, &n, props.data());
        for (; family < n; family++)
            if ((props[family].queueFlags & VK_QUEUE_GRAPHICS_BIT) &&
                (bits = props[family].timestampValidBits))
                break;
        if (family == n)
            throw std::runtime_error("no graphics timestamp queue");
        float priority = 1;
        VkDeviceQueueCreateInfo q{VK_STRUCTURE_TYPE_DEVICE_QUEUE_CREATE_INFO};
        q.queueFamilyIndex = family;
        q.queueCount = 1;
        q.pQueuePriorities = &priority;
        VkPhysicalDeviceDynamicRenderingFeatures dynamic{
            VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_DYNAMIC_RENDERING_FEATURES};
        dynamic.dynamicRendering = VK_TRUE;
        VkDeviceCreateInfo d{VK_STRUCTURE_TYPE_DEVICE_CREATE_INFO};
        d.queueCreateInfoCount = 1;
        d.pQueueCreateInfos = &q;
        d.pNext = local ? nullptr : &dynamic;
        vk(vkCreateDevice(gpu, &d, nullptr, &dev));
        vkGetDeviceQueue(dev, family, 0, &queue);
        VkCommandPoolCreateInfo pc{VK_STRUCTURE_TYPE_COMMAND_POOL_CREATE_INFO};
        pc.queueFamilyIndex = family;
        pc.flags = VK_COMMAND_POOL_CREATE_RESET_COMMAND_BUFFER_BIT;
        vk(vkCreateCommandPool(dev, &pc, nullptr, &pool));
        VkCommandBufferAllocateInfo ca{VK_STRUCTURE_TYPE_COMMAND_BUFFER_ALLOCATE_INFO};
        ca.commandPool = pool;
        ca.commandBufferCount = 1;
        vk(vkAllocateCommandBuffers(dev, &ca, &cmd));
        VkFenceCreateInfo fi{VK_STRUCTURE_TYPE_FENCE_CREATE_INFO};
        vk(vkCreateFence(dev, &fi, nullptr, &fence));
        VkQueryPoolCreateInfo t{VK_STRUCTURE_TYPE_QUERY_POOL_CREATE_INFO};
        t.queryType = VK_QUERY_TYPE_TIMESTAMP;
        t.queryCount = 2;
        vk(vkCreateQueryPool(dev, &t, nullptr, &times));
        makeImages();
        if (local)
            makePass();
        bindings();
        produce = pipeline(false);
        mix = pipeline(true);
        record();
    }
    void submit() {
        VkSubmitInfo s{VK_STRUCTURE_TYPE_SUBMIT_INFO};
        s.commandBufferCount = 1;
        s.pCommandBuffers = &cmd;
        vk(vkResetFences(dev, 1, &fence));
        vk(vkQueueSubmit(queue, 1, &s, fence));
        vk(vkWaitForFences(dev, 1, &fence, VK_TRUE, UINT64_MAX));
    }
    double frame() override {
        submit();
        uint64_t t[2];
        vk(vkGetQueryPoolResults(dev, times, 0, 2, sizeof(t), t, 8, VK_QUERY_RESULT_64_BIT));
        return ((t[1] - t[0]) & (UINT64_MAX >> (64 - bits))) * double(period) / 1e6;
    }
    Tile read() override {
        vk(vkResetCommandBuffer(cmd, 0));
        begin();
        int i = c.layers % 2;
        barrier(i, sampled, VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL, output, write,
                VK_PIPELINE_STAGE_TRANSFER_BIT, VK_ACCESS_TRANSFER_READ_BIT);
        VkBufferImageCopy region{};
        region.imageSubresource = {VK_IMAGE_ASPECT_COLOR_BIT, 0, 0, 1};
        region.imageExtent = {8, 8, 1};
        vkCmdCopyImageToBuffer(cmd, images[i].im, VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL, staging, 1, &region);
        VkMemoryBarrier m{VK_STRUCTURE_TYPE_MEMORY_BARRIER};
        m.srcAccessMask = VK_ACCESS_TRANSFER_WRITE_BIT;
        m.dstAccessMask = VK_ACCESS_HOST_READ_BIT;
        vkCmdPipelineBarrier(cmd, VK_PIPELINE_STAGE_TRANSFER_BIT, VK_PIPELINE_STAGE_HOST_BIT, 0, 1, &m, 0,
                             nullptr, 0, nullptr);
        vk(vkEndCommandBuffer(cmd));
        submit();
        Tile t;
        void *p;
        vk(vkMapMemory(dev, host, 0, sizeof(t), 0, &p));
        memcpy(t.data(), p, sizeof(t));
        vkUnmapMemory(dev, host);
        return t;
    }
    ~Vulkan() {
        vkDestroyCommandPool(dev, pool, nullptr);
        vkDestroyFence(dev, fence, nullptr);
        vkDestroyQueryPool(dev, times, nullptr);
        vkDestroyPipeline(dev, produce, nullptr);
        vkDestroyPipeline(dev, mix, nullptr);
        vkDestroyPipelineLayout(dev, pl, nullptr);
        vkDestroyDescriptorPool(dev, descriptors, nullptr);
        vkDestroyDescriptorSetLayout(dev, layout, nullptr);
        for (auto f : fb)
            vkDestroyFramebuffer(dev, f, nullptr);
        vkDestroyRenderPass(dev, pass, nullptr);
        vkDestroyBuffer(dev, staging, nullptr);
        vkFreeMemory(dev, host, nullptr);
        for (auto &t : images) {
            vkDestroyImageView(dev, t.view, nullptr);
            vkDestroyImage(dev, t.im, nullptr);
            vkFreeMemory(dev, t.mem, nullptr);
        }
        vkDestroyDevice(dev, nullptr);
        vkDestroyInstance(inst, nullptr);
    }
};
} // namespace
std::unique_ptr<Bench> vulkan(const Config &c) { return std::make_unique<Vulkan>(c); }
