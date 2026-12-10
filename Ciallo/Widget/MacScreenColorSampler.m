#import <AppKit/AppKit.h>

void cialloSampleScreenColor(void (*completed)(int, float, float, float)) {
    NSColorSampler *sampler = [NSColorSampler new];
    [sampler showSamplerWithSelectionHandler:^(NSColor *color) {
        NSColor *rgb = [color colorUsingColorSpace:NSColorSpace.sRGBColorSpace];
        completed(rgb != nil, rgb.redComponent, rgb.greenComponent, rgb.blueComponent);
        (void)sampler; // keep the sampler alive until the selection completes
    }];
}
