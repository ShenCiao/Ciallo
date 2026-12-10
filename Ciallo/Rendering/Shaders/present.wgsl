// Adapted from the Ciallo WebGPU renderer. See NOTICE.md.
@group(0) @binding(0) var image:texture_2d<f32>;
@group(0) @binding(1) var overlay:texture_2d<f32>;
@group(0) @binding(3) var underlay:texture_2d<f32>;
@vertex fn vertexMain(@builtin(vertex_index) i:u32)->@builtin(position) vec4f {
 let p=array<vec2f,3>(vec2f(-1,-1),vec2f(3,-1),vec2f(-1,3)); return vec4f(p[i],0,1);
}
struct Output { hasOverlay:u32, hasUnderlay:u32 }
var<push_constant> output:Output;
fn srgb(c:vec3f)->vec3f {
 let v=clamp(c,vec3f(0),vec3f(1));
 return select(1.055*pow(v,vec3f(1.0/2.4))-0.055,12.92*v,v<=vec3f(0.0031308));
}
@fragment fn fragmentMain(@builtin(position) pixel:vec4f)->@location(0) vec4f {
 let coord=vec2i(pixel.xy);
 var c=vec4f(0);
 if(output.hasUnderlay!=0u){c=textureLoad(underlay,coord,0);}
 let art=textureLoad(image,coord,0); c=art+c*(1.0-art.a);
 if(output.hasOverlay!=0u){let guides=textureLoad(overlay,vec2i(pixel.xy),0); c=guides+c*(1.0-guides.a);}
 return vec4f(srgb(c.rgb/max(c.a,1e-8)),c.a);
}
