struct View { size:vec2f, center:vec2f, scale:f32, time:f32, right:vec2f, down:vec2f, aa:u32 }
struct ImageDraw { center:vec2f, axisX:vec2f, axisY:vec2f, screen:u32, disc:u32, tint:vec4f }
struct Vertex { @builtin(position) position:vec4f, @location(0) uv:vec2f }
@group(0) @binding(3) var linear:sampler;
@group(0) @binding(0) var image:texture_2d<f32>;
@group(0) @binding(2) var<uniform> view:View;
@group(0) @binding(1) var<uniform> draw:ImageDraw;
fn rotate(d:vec2f)->vec2f { return vec2f(dot(d,view.right),dot(d,view.down)); }
@vertex fn vertexMain(@builtin(vertex_index) i:u32)->Vertex {
 let uv=vec2f(f32(i & 1u), f32((i >> 1u) & 1u));
 let offset=draw.axisX*(uv.x-0.5)+draw.axisY*(uv.y-0.5);
 // A fixed-size marker inherits the canvas rotation, just not its zoom.
 let delta=rotate(offset)*select(view.scale,1.0,draw.screen!=0u);
 let p=rotate(draw.center-view.center)*view.scale+delta;
 var v:Vertex; v.position=vec4f(p/view.size*vec2f(2,-2),0,1); if(draw.screen==2u){v.position=vec4f(uv*vec2f(2,-2)+vec2f(-1,1),0,1);}
 v.uv=uv; return v;
}
@fragment fn fragmentMain(v:Vertex)->@location(0) vec4f {
 if(draw.disc==2u){
   let tile=vec2u(v.position.xy)/u32(draw.tint.z);
   return vec4f(vec3f(select(draw.tint.x,draw.tint.y,(tile.x+tile.y)%2u==0u)),1);
 }
 let sample=textureSampleGrad(image,linear,v.uv,dpdx(v.uv),dpdy(v.uv))*draw.tint;
 let c=vec4f(sample.rgb*sample.a,sample.a);
 if(draw.disc!=0u){let r=length(v.uv-0.5);return c*(1.0-smoothstep(0.5-fwidth(r),0.5,r));}
 return c;
}
