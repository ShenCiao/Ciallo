#import <Foundation/Foundation.h>
#import <Metal/Metal.h>
#include <stddef.h>
#include <string.h>


// C ABI used by MetalCanvas.cs. Apple Silicon and .NET use the same scalar alignment here.
typedef struct { int op,target,first,count,source,backdrop; float opacity; float bounds[4]; int edited,page; } Step;
typedef struct { float width,height,x,y,zoom,time,rightX,rightY,downX,downY; uint32_t fillAA, padding; } View;
_Static_assert(sizeof(View) == 48 && offsetof(View, fillAA) == 40, "View ABI");
typedef struct { float opacity; uint32_t tint; float bounds[4]; } Blend;
_Static_assert(sizeof(Step) == 52 && offsetof(Step, bounds) == 28, "PaintStep ABI");
enum { DrawRange = -1, Clear, Stroke, Erase, Fill, Composite, Image, Over, Add, DestinationIn, DestinationOut, ClipOver, ClipAdd, ClipMultiply, Present };

@interface PaintMaterial : NSObject
@property(nonatomic,strong) id<MTLRenderPipelineState> pipeline;
@end
@implementation PaintMaterial
@end

@interface PaintGeometry : NSObject
@property(nonatomic,strong) NSArray<id<MTLBuffer>> *lines;
@property(nonatomic,strong) NSArray<id<MTLBuffer>> *fills;
@property(nonatomic,strong) NSArray<id<MTLBuffer>> *buffers;
@property(nonatomic,strong) id<MTLBuffer> images;
@property(nonatomic,strong) NSArray<id<MTLTexture>> *textures;
@property(nonatomic,strong) NSArray<id<MTLTexture>> *rawTextures;
@property(nonatomic,strong) NSData *brushPairs;
@property(nonatomic,strong) id<MTLSamplerState> sampler;
@end
@implementation PaintGeometry
@end

@interface PaintImageEdit : NSObject { @public uint8_t parameters[48]; }
@property(nonatomic,strong) id<MTLTexture> replacement;
@end
@implementation PaintImageEdit
@end

enum { Segments, FillPatches, Brushes, Ranges, Materials, EditBufferCount };
enum { BufferCopies = 3 };
@interface PaintPass : NSObject { @public
    id<MTLBuffer> edited[EditBufferCount], storage[EditBufferCount][BufferCopies];
    id<MTLCommandBuffer> readers[EditBufferCount][BufferCopies];
    int activeBuffer[EditBufferCount];
}
@property(nonatomic,strong) NSMutableDictionary<NSNumber *, PaintImageEdit *> *images;
@property(nonatomic,strong) NSMutableArray<id<MTLTexture>> *targets;
@end
@implementation PaintPass
@end

@interface PaintSurface : NSObject
@property(nonatomic,strong) id<MTLTexture> output;
@property(nonatomic,strong) id<MTLBuffer> readback;
@property(nonatomic,strong) id<MTLCommandBuffer> pending;
@property(nonatomic,strong) id<MTLCommandBuffer> encoded;
@end
@implementation PaintSurface
@end

static void *keep(id object) { return (__bridge_retained void *)object; }
// Only failures cross this ABI with retained ownership. No allocation or string formatting on success.
const char *paintErrorDomain(NSError *error) { return error.domain.UTF8String; }
long paintErrorCode(NSError *error) { return error.code; }
// localizedDescription may be autoreleased. Return an owned copy to the managed caller.
char *paintErrorDescription(NSError *error) { return strdup(error.localizedDescription.UTF8String); }
void paintRelease(void *object) { if (object) CFRelease(object); }
typedef struct { int format, offset; } FillAttribute;
void *paintFunction(id<MTLDevice> device, const char *source, const char *entry, char *error, int capacity) {
    @autoreleasepool {
        NSError *failure = nil;
        id<MTLLibrary> library = [device newLibraryWithSource:@(source) options:nil error:&failure];
        id<MTLFunction> function = [library newFunctionWithName:@(entry)];
        if (!function) { snprintf(error, capacity, "%s: %s", entry, failure.localizedDescription.UTF8String ?: "entry not found"); return NULL; }
        return keep(function);
    }
}
void *paintMaterial(id<MTLDevice> device, id<MTLFunction> vs, id<MTLFunction> fs, int op,
                    const FillAttribute *attributes, int count, int stride, char *error, int capacity) {
    @autoreleasepool {
        NSError *failure = nil;
        MTLRenderPipelineDescriptor *p = [MTLRenderPipelineDescriptor new];
        p.vertexFunction = vs; p.fragmentFunction = fs;
        MTLRenderPipelineColorAttachmentDescriptor *color = p.colorAttachments[0];
        color.pixelFormat = op == Present ? MTLPixelFormatRGBA8Unorm : MTLPixelFormatRGBA16Float;
        color.blendingEnabled = op != Composite && op != Present;
        color.sourceRGBBlendFactor = color.sourceAlphaBlendFactor = (op == Erase || op == DestinationOut) ? MTLBlendFactorZero : MTLBlendFactorOne;
        color.destinationRGBBlendFactor = color.destinationAlphaBlendFactor = MTLBlendFactorOneMinusSourceAlpha;
        if (op == DestinationIn) {
            color.sourceRGBBlendFactor = color.sourceAlphaBlendFactor = MTLBlendFactorZero;
            color.destinationRGBBlendFactor = color.destinationAlphaBlendFactor = MTLBlendFactorSourceAlpha;
        }
        if (op == Add || op == ClipAdd) color.destinationRGBBlendFactor = MTLBlendFactorOne;
        if (op == ClipOver || op == ClipAdd) color.sourceRGBBlendFactor = MTLBlendFactorDestinationAlpha;
        if (op == ClipMultiply) color.sourceRGBBlendFactor = MTLBlendFactorDestinationColor;
        if (op >= ClipOver && op <= ClipMultiply) color.writeMask = MTLColorWriteMaskRed | MTLColorWriteMaskGreen | MTLColorWriteMaskBlue;
        if (op == Fill) {
            MTLVertexDescriptor *v = [MTLVertexDescriptor new];
            const MTLVertexFormat formats[] = { MTLVertexFormatFloat2, MTLVertexFormatFloat3, MTLVertexFormatFloat4, MTLVertexFormatUInt };
            for (int i = 0; i < count; i++) {
                v.attributes[i].format = formats[attributes[i].format];
                v.attributes[i].offset = attributes[i].offset; v.attributes[i].bufferIndex = 5;
            }
            v.layouts[5].stride = stride; v.layouts[5].stepFunction = MTLVertexStepFunctionPerInstance;
            p.vertexDescriptor = v;
        }
        id<MTLRenderPipelineState> pipeline = [device newRenderPipelineStateWithDescriptor:p error:&failure];
        if (!pipeline) { snprintf(error,capacity,"%s",failure.localizedDescription.UTF8String); return NULL; }
        PaintMaterial *material = [PaintMaterial new]; material.pipeline = pipeline; return keep(material);
    }
}
void *paintImage(id<MTLDevice> device, id<MTLCommandQueue> queue, int width, int height, const void *pixels) {
    MTLTextureDescriptor *desc = [MTLTextureDescriptor texture2DDescriptorWithPixelFormat:MTLPixelFormatRGBA8Unorm width:width height:height mipmapped:YES];
    desc.usage = MTLTextureUsageShaderRead | MTLTextureUsagePixelFormatView; desc.storageMode = MTLStorageModeShared;
    id<MTLTexture> texture = [device newTextureWithDescriptor:desc];
    [texture replaceRegion:MTLRegionMake2D(0,0,width,height) mipmapLevel:0 withBytes:pixels bytesPerRow:width*4];
    if (texture.mipmapLevelCount > 1) {
        id<MTLCommandBuffer> cmd = [queue commandBuffer]; id<MTLBlitCommandEncoder> enc = [cmd blitCommandEncoder];
        [enc generateMipmapsForTexture:texture]; [enc endEncoding]; [cmd commit];
    }
    return keep(texture);
}
void *paintPage(id<MTLDevice> device, const void *data, size_t length) {
    return keep(length ? [device newBufferWithBytes:data length:length options:MTLResourceStorageModeShared] : [device newBufferWithLength:64 options:MTLResourceStorageModeShared]);
}
void *paintGeometry(id<MTLDevice> device, void **lines, int lineCount, void **fills, int fillCount, const void **data, const size_t *lengths, const void *images, int imageCount, void **textures, int textureCount, const int *brushPairs, int pairCount) {
    @autoreleasepool {
        NSMutableArray *buffers = [NSMutableArray new];
        for (int i = 0; i < 2; i++) {
            id<MTLBuffer> buffer = lengths[i] ? [device newBufferWithBytes:data[i] length:lengths[i] options:MTLResourceStorageModeShared] : [device newBufferWithLength:64 options:MTLResourceStorageModeShared];
            if (!buffer) return NULL;
            [buffers addObject:buffer];
        }
        PaintGeometry *geometry = [PaintGeometry new]; geometry.buffers = buffers;
        NSMutableArray *linePages = [NSMutableArray arrayWithCapacity:lineCount], *fillPages = [NSMutableArray arrayWithCapacity:fillCount];
        for (int i=0; i<lineCount; i++) [linePages addObject:(__bridge id)lines[i]];
        for (int i=0; i<fillCount; i++) [fillPages addObject:(__bridge id)fills[i]];
        geometry.lines = linePages; geometry.fills = fillPages;
        NSMutableArray *sources = [NSMutableArray arrayWithCapacity:textureCount];
        for (int i=0; i<textureCount; i++) [sources addObject:(__bridge id)textures[i]];
        geometry.rawTextures = sources;
        NSMutableArray *colors = [NSMutableArray arrayWithCapacity:textureCount];
        for (id<MTLTexture> tex in sources) [colors addObject:[tex newTextureViewWithPixelFormat:MTLPixelFormatRGBA8Unorm_sRGB]];
        geometry.textures = colors;
        geometry.brushPairs = [NSData dataWithBytes:brushPairs length:(NSUInteger)pairCount*2*sizeof(int)];
        MTLSamplerDescriptor *sampler = [MTLSamplerDescriptor new];
        sampler.minFilter = sampler.magFilter = MTLSamplerMinMagFilterLinear; sampler.mipFilter = MTLSamplerMipFilterLinear;
        geometry.sampler = [device newSamplerStateWithDescriptor:sampler];
        if (imageCount) {
            geometry.images = [device newBufferWithBytes:images length:(NSUInteger)imageCount*48 options:MTLResourceStorageModeShared];
            if (!geometry.images) return NULL;
        }
        return keep(geometry);
    }
}
void *paintSurface(id<MTLDevice> device,int width,int height,int mips) {
    PaintSurface *s = [PaintSurface new];
    MTLTextureDescriptor *desc = [MTLTextureDescriptor texture2DDescriptorWithPixelFormat:MTLPixelFormatRGBA8Unorm width:width height:height mipmapped:mips != 0];
    desc.usage = MTLTextureUsageRenderTarget | MTLTextureUsageShaderRead | MTLTextureUsagePixelFormatView;
    desc.storageMode = MTLStorageModePrivate;
    s.output = [device newTextureWithDescriptor:desc];
    s.output.label = @"Canvas output";
    return s.output ? keep(s) : NULL;
}
void *paintKeepOutput(PaintSurface *s) { return keep(s.output); }
void *paintOutput(PaintSurface *s) { return (__bridge void *)s.output; }
static id<MTLRenderCommandEncoder> start(id<MTLCommandBuffer> cmd, id<MTLTexture> image, MTLLoadAction load) {
    MTLRenderPassDescriptor *p = [MTLRenderPassDescriptor renderPassDescriptor];
    p.colorAttachments[0].texture = image; p.colorAttachments[0].loadAction = load;
    p.colorAttachments[0].storeAction = MTLStoreActionStore;
    p.colorAttachments[0].clearColor = MTLClearColorMake(0,0,0,0);
    return [cmd renderCommandEncoderWithDescriptor:p];
}
void *paintCreatePass(void) {
    PaintPass *s = [PaintPass new]; s.images = [NSMutableDictionary new];
    s.targets = [NSMutableArray new];
    return keep(s);
}
void paintResetEditedBuffers(PaintPass *s) {
    for (int k=0; k<EditBufferCount; k++) {
        s->edited[k] = nil;
        for (int i=0; i<BufferCopies; i++) { s->storage[k][i] = nil; s->readers[k][i] = nil; }
    }
    [s.images removeAllObjects];
}
void *paintMapBuffer(id<MTLDevice> device, PaintPass *s, int kind, size_t bytes, int *slot, int *fresh, void **error) {
    *error = NULL;
    // Reuse the most recent copy when it is free. Under load rotate; wait only if all copies are in flight.
    int first = s->activeBuffer[kind], i = first;
    for (int n=0; n<BufferCopies; n++) {
        i = (first+n)%BufferCopies;
        if (!s->readers[kind][i] || s->readers[kind][i].status >= MTLCommandBufferStatusCompleted) break;
        if (n == BufferCopies-1) { i = (first+1)%BufferCopies; [s->readers[kind][i] waitUntilCompleted]; }
    }
    if (s->readers[kind][i].status == MTLCommandBufferStatusError) { *error = keep(s->readers[kind][i].error); return NULL; }
    *slot = i; *fresh = s->storage[kind][i].length < bytes;
    if (*fresh) s->storage[kind][i] = [device newBufferWithLength:bytes options:MTLResourceStorageModeShared];
    s->activeBuffer[kind] = i; s->edited[kind] = s->storage[kind][i];
    return s->edited[kind].contents;
}
void paintEditImage(PaintPass *s, int slot, const void *draw, id<MTLTexture> replacement) {
    PaintImageEdit *edit = s.images[@(slot)];
    if (!edit) { edit = [PaintImageEdit new]; s.images[@(slot)] = edit; }
    memcpy(edit->parameters, draw, sizeof(edit->parameters));
    if (replacement) edit.replacement = [replacement newTextureViewWithPixelFormat:MTLPixelFormatRGBA8Unorm_sRGB];
}
typedef struct { void *state, *geometry, *insertState, *insertGeometry; const Step *steps, *draws, *insertDraws; int count, slots, output; } Pass;
_Static_assert(sizeof(Pass) == 72 && offsetof(Pass, count) == 56, "Pass ABI");
static id<MTLTexture> encodePass(NSString *role, id<MTLCommandBuffer> cmd, id<MTLDevice> device, const Pass *pass, void **materials, const View *view) {
    PaintPass *s = (__bridge PaintPass *)pass->state;
    PaintPass *input = s;
    PaintGeometry *g = (__bridge PaintGeometry *)pass->geometry;
    int boundInput = 0;
    int slots = pass->slots;
    if (s.targets.count < slots) {
        MTLTextureDescriptor *desc = [MTLTextureDescriptor texture2DDescriptorWithPixelFormat:MTLPixelFormatRGBA16Float width:(NSUInteger)view->width height:(NSUInteger)view->height mipmapped:NO];
        desc.usage = MTLTextureUsageRenderTarget | MTLTextureUsageShaderRead; desc.storageMode = MTLStorageModePrivate;
        while (s.targets.count < slots) {
            id<MTLTexture> texture = [device newTextureWithDescriptor:desc];
            if (!texture) return nil;
            texture.label = [NSString stringWithFormat:@"%@ target %lu", role, (unsigned long)s.targets.count];
            [s.targets addObject:texture];
        }
    }
    id<MTLRenderCommandEncoder> enc = nil;
    int active = -1;
    BOOL geometryBound = NO;
    id<MTLBuffer> boundLines = nil, boundFills = nil;
    id<MTLBuffer> styles = input->edited[Brushes] ?: g.buffers[0];
    for (int i=0;i<pass->count;i++) {
        Step command = pass->steps[i];
        if (command.target != active || command.op == Clear || command.op == Composite) {
            [enc endEncoding]; active = command.target;
            enc = start(cmd,s.targets[active], command.op == Clear || command.op == Composite ? MTLLoadActionClear : MTLLoadActionLoad);
            enc.label = role;
            geometryBound = NO;
        }
        if (command.op == Clear) continue;
        const Step *items = &command;
        int count = 1;
        if (command.op == DrawRange) {
            if (command.source != boundInput) {
                boundInput = command.source;
                input = (__bridge PaintPass *)(boundInput ? pass->insertState : pass->state);
                g = (__bridge PaintGeometry *)(boundInput ? pass->insertGeometry : pass->geometry);
                styles = input->edited[Brushes] ?: g.buffers[0];
                geometryBound = NO;
            }
            items = (boundInput ? pass->insertDraws : pass->draws) + command.first;
            count = command.count;
        }
        for (int j = 0; j < count; j++) {
            Step step = items[j];
            [enc setRenderPipelineState:((__bridge PaintMaterial*)materials[step.op]).pipeline];
            if (step.op==Image) {
                PaintImageEdit *edit = input.images[@(step.first)];
                if (edit) {
                    [enc setVertexBytes:edit->parameters length:48 atIndex:1]; [enc setFragmentBytes:edit->parameters length:48 atIndex:1];
                } else {
                    [enc setVertexBuffer:g.images offset:(NSUInteger)step.first*48 atIndex:1];
                    [enc setFragmentBuffer:g.images offset:(NSUInteger)step.first*48 atIndex:1];
                }
                [enc setVertexBytes:view length:sizeof(View) atIndex:2]; [enc setFragmentBytes:view length:sizeof(View) atIndex:2];
                [enc setFragmentTexture:(edit.replacement ?: g.textures[step.source]) atIndex:0];
                [enc setFragmentSamplerState:g.sampler atIndex:3];
                [enc drawPrimitives:MTLPrimitiveTypeTriangleStrip vertexStart:0 vertexCount:4];
                geometryBound = NO;
            } else if (step.op==Composite || (step.op>=Over && step.op<=ClipMultiply)) {
                Blend blend = { step.opacity,(uint32_t)step.first };
                if (step.bounds[2]<step.bounds[0]) continue;
                memcpy(blend.bounds,step.bounds,sizeof(blend.bounds));
                [enc setVertexBytes:&blend length:sizeof(blend) atIndex:0];
                [enc setVertexBytes:view length:sizeof(View) atIndex:2];
                [enc setFragmentBytes:&blend length:sizeof(blend) atIndex:0];
                [enc setFragmentTexture:s.targets[step.source] atIndex:0];
                if (step.op==Composite) [enc setFragmentTexture:s.targets[step.backdrop] atIndex:1];
                [enc drawPrimitives:MTLPrimitiveTypeTriangleStrip vertexStart:0 vertexCount:4];
                geometryBound = NO; // Blend replaced the geometry camera/buffer slots.
            } else {
                if (!step.count && !step.edited) continue;
                id<MTLBuffer> lines = step.op == Fill ? g.lines[0] : step.edited ? input->edited[Segments] : g.lines[step.page];
                id<MTLBuffer> fills = step.op != Fill ? g.fills[0] : step.edited ? input->edited[FillPatches] : g.fills[step.page];
                if (!geometryBound || boundLines != lines || boundFills != fills) {
                    boundLines = lines; boundFills = fills;
                    [enc setVertexBytes:view length:sizeof(View) atIndex:0];
                    [enc setVertexBuffer:lines offset:0 atIndex:1];
                    [enc setVertexBuffer:input->edited[Materials] offset:0 atIndex:4];
                    [enc setVertexBuffer:fills offset:0 atIndex:5];
                    [enc setFragmentBuffer:lines offset:0 atIndex:1];
                    [enc setVertexBuffer:styles offset:0 atIndex:2]; [enc setFragmentBuffer:styles offset:0 atIndex:2];
                    [enc setFragmentBuffer:g.buffers[1] offset:0 atIndex:3];
                    [enc setFragmentBytes:view length:sizeof(View) atIndex:0];
                    geometryBound = YES;
                }
                if (step.op==Stroke || step.op==Erase) {
                    const int *pair = (const int *)g.brushPairs.bytes + step.source*2;
                    [enc setFragmentTexture:g.rawTextures[pair[0]] atIndex:0]; [enc setFragmentTexture:g.rawTextures[pair[1]] atIndex:1];
                    [enc setFragmentSamplerState:g.sampler atIndex:3];
                }
                if (step.edited) [enc drawPrimitives:MTLPrimitiveTypeTriangleStrip indirectBuffer:input->edited[Ranges] indirectBufferOffset:(NSUInteger)(step.edited-1)*sizeof(MTLDrawPrimitivesIndirectArguments)];
                else [enc drawPrimitives:MTLPrimitiveTypeTriangleStrip vertexStart:0 vertexCount:4 instanceCount:step.count baseInstance:step.first];
            }
        }
    }
    [enc endEncoding];
    for (int i = 0; i < (pass->insertState ? 2 : 1); i++) {
        PaintPass *state = (__bridge PaintPass *)(i ? pass->insertState : pass->state);
        for (int k=0; k<EditBufferCount; k++) if (state->edited[k]) state->readers[k][state->activeBuffer[k]] = cmd;
    }
    return s.targets[pass->output];
}
int paintEncode(PaintSurface *s, id<MTLCommandQueue> queue, void **materials, const View *view,
                const Pass *content, const Pass *overlay, const Pass *underlay, void **error) {
    *error = NULL;
    @autoreleasepool {
        if (s.pending.status == MTLCommandBufferStatusError) { *error = keep(s.pending.error); return -1; }
        id<MTLCommandBuffer> cmd = [queue commandBuffer];
        cmd.label = @"Canvas draw";
        id<MTLTexture> back = underlay->state ? encodePass(@"Underlay", cmd, s.output.device, underlay, materials, view) : nil;
        if (underlay->state && !back) return -1;
        id<MTLTexture> paint = encodePass(@"Content", cmd, s.output.device, content, materials, view);
        if (!paint) return -1;
        id<MTLTexture> front = overlay->state ? encodePass(@"Overlay", cmd, s.output.device, overlay, materials, view) : nil;
        if (overlay->state && !front) return -1;
        id<MTLRenderCommandEncoder> enc = start(cmd,s.output,MTLLoadActionDontCare);
        enc.label = @"Canvas output";
        [enc setRenderPipelineState:((__bridge PaintMaterial*)materials[Present]).pipeline];
        [enc setFragmentTexture:paint atIndex:0];
        [enc setFragmentTexture:(front ?: paint) atIndex:1];
        [enc setFragmentTexture:(back ?: paint) atIndex:3];
        uint32_t outParams[] = { front != nil, back != nil };
        [enc setFragmentBytes:&outParams length:sizeof(outParams) atIndex:0]; [enc drawPrimitives:MTLPrimitiveTypeTriangle vertexStart:0 vertexCount:3];
        [enc endEncoding];
        if (s.output.mipmapLevelCount > 1) {
            id<MTLBlitCommandEncoder> blit = [cmd blitCommandEncoder];
            [blit generateMipmapsForTexture:s.output]; [blit endEncoding];
        }
        s.encoded = cmd; return 1;
    }
}
void paintCommit(PaintSurface *s) { [s.encoded commit]; s.pending = s.encoded; s.encoded = nil; }

// Standalone export uses the same paint encoder and shaders as the interactive surface.
void *paintExportDevice(void) { return keep(MTLCreateSystemDefaultDevice()); }
void *paintExportQueue(id<MTLDevice> device) { return keep([device newCommandQueue]); }
double paintWaitTime(PaintSurface *s, void **error) {
    *error = NULL;
    [s.pending waitUntilCompleted];
    if (s.pending.status != MTLCommandBufferStatusCompleted) { *error = keep(s.pending.error); return -1; }
    return (s.pending.GPUEndTime-s.pending.GPUStartTime)*1000;
}
static NSUInteger readStride(id<MTLTexture> texture) { return (texture.width*4+255)&~(NSUInteger)255; }
static void copyTexture(id<MTLCommandBuffer> cmd, id<MTLTexture> texture, id<MTLBuffer> bytes) {
    NSUInteger w = texture.width, h = texture.height, stride = readStride(texture);
    id<MTLBlitCommandEncoder> b = [cmd blitCommandEncoder];
    b.label = @"Readback";
    [b copyFromTexture:texture sourceSlice:0 sourceLevel:0 sourceOrigin:MTLOriginMake(0,0,0) sourceSize:MTLSizeMake(w,h,1)
        toBuffer:bytes destinationOffset:0 destinationBytesPerRow:stride destinationBytesPerImage:stride*h];
    [b endEncoding];
}
static void unpack(id<MTLTexture> texture, id<MTLBuffer> bytes, void *out) {
    NSUInteger w = texture.width, h = texture.height, stride = readStride(texture);
    for (NSUInteger y=0; y<h; y++) memcpy((char*)out+y*w*4,(char*)bytes.contents+y*stride,w*4);
}
int paintPrepareReadback(PaintSurface *s) {
    if (!s.readback) s.readback = [s.output.device newBufferWithLength:readStride(s.output)*s.output.height options:MTLResourceStorageModeShared];
    if (!s.readback) return 0;
    copyTexture(s.encoded,s.output,s.readback); return 1;
}
int paintCopyReadback(PaintSurface *s, void *out, void **error) {
    *error = NULL;
    [s.pending waitUntilCompleted]; if (s.pending.status != MTLCommandBufferStatusCompleted) { *error = keep(s.pending.error); return 0; }
    unpack(s.output,s.readback,out); return 1;
}
int paintReadPixels(id<MTLTexture> texture, id<MTLCommandQueue> queue, void *out, void **error) {
    *error = NULL;
    @autoreleasepool {
        id<MTLBuffer> bytes = [texture.device newBufferWithLength:readStride(texture)*texture.height options:MTLResourceStorageModeShared];
        id<MTLCommandBuffer> cmd = [queue commandBuffer]; copyTexture(cmd, texture, bytes);
        [cmd commit]; [cmd waitUntilCompleted]; if (cmd.status != MTLCommandBufferStatusCompleted) { *error = keep(cmd.error); return 0; }
        unpack(texture,bytes,out); return 1;
    }
}
