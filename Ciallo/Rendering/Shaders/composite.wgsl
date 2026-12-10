// Adapted from the Ciallo WebGPU renderer. See NOTICE.md.
struct Params { opacity:f32, tint:u32, minPoint:vec2f, maxPoint:vec2f }
@group(0) @binding(0) var source:texture_2d<f32>;
@group(0) @binding(1) var destination:texture_2d<f32>;
var<push_constant> params:Params;
struct View { size:vec2f, center:vec2f, scale:f32, time:f32, right:vec2f, down:vec2f, aa:u32 }
@group(0) @binding(2) var<uniform> view:View;
@vertex fn vertexMain(@builtin(vertex_index) i:u32)->@builtin(position) vec4f {
 if(params.minPoint.x < -3.0e38){return vec4f(select(-1.,1.,(i & 1u)!=0u),select(1.,-1.,(i & 2u)!=0u),0,1);}
 let middle=project((params.minPoint+params.maxPoint)*0.5-view.center);
 let half=(params.maxPoint-params.minPoint)*(0.5*view.scale);
 let extent=vec2f(dot(half,abs(view.right)),dot(half,abs(view.down)))+vec2f(3);
 let left=middle-extent; let right=middle+extent;
 let p=vec2f(select(left.x,right.x,(i & 1u) != 0u),select(left.y,right.y,(i & 2u) != 0u));
 return vec4f(2.0*p/view.size*vec2f(1,-1),0,1);
}
@fragment fn sourceMain(@builtin(position) pixel:vec4f)->@location(0) vec4f {
 let s=textureLoad(source,vec2i(pixel.xy),0)*params.opacity;
 if(params.tint==0u){return s;}
 if(s.a<0.001){return vec4f(0);}
 return vec4f(unpack4x8unorm(params.tint).rgb*s.a,s.a);
}
// Unclipped multiply on a translucent backdrop needs both source and destination alpha.
@fragment fn fragmentMain(@builtin(position) pixel:vec4f)->@location(0) vec4f {
 let p=vec2i(pixel.xy); let s=textureLoad(source,p,0)*params.opacity; let d=textureLoad(destination,p,0);
 return vec4f(s.rgb*(1.0-d.a)+d.rgb*(s.rgb+vec3f(1.0-s.a)),s.a+d.a*(1.0-s.a));
}

fn project(delta:vec2f)->vec2f { return vec2f(dot(delta,view.right),dot(delta,view.down))*view.scale; }
fn unproject(delta:vec2f)->vec2f { return (delta.x*view.right+delta.y*view.down)/view.scale; }
