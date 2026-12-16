struct Material { visible:u32 }
@group(0) @binding(4) var<storage, read> materials: array<Material>;
struct View { size:vec2f, center:vec2f, scale:f32, time:f32, right:vec2f, down:vec2f, aa:u32 }
@group(0) @binding(0) var<uniform> view:View;
struct Vertex {
 @builtin(position) position:vec4f,
 @location(0) @interpolate(flat) color:vec4f,
 @location(1) coverage:f32,
 @location(2) @interpolate(flat) hint:u32,
}
fn rotate(p:vec2f)->vec2f { return vec2f(dot(p,view.right),dot(p,view.down)); }
@vertex fn vertexMain(@builtin(vertex_index) corner:u32,
 @location(0) a:vec2f,@location(1) b:vec2f,@location(2) c:vec2f,
 @location(3) color:vec4f,@location(4) flags:u32,
 @location(5) ja:vec3f,@location(6) jb:vec3f,@location(7) jc:vec3f,
    @location(8) materialIndex:u32)->Vertex {
    if (materials[materialIndex].visible == 0u) {
        return Vertex(vec4f(2.0,2.0,0.0,1.0), color, 0.0, 0u);
    }
 var p=a; var join=ja;
 let fringe=(flags & 2u)!=0u;
 let outer=fringe && corner>=2u;
 if(fringe){ if((corner & 1u)!=0u){p=b;join=jb;} }
 else if(corner==1u){p=b;join=jb;} else if(corner>=2u){p=c;join=jc;}
 // Both strips meeting a corner and every adjacent core triangle use this same inset.
 var offset=vec2f(0.0);
 if(view.aa!=0u){
   offset=join.xy*min(1.0,join.z*view.scale);
 }
 let pixel=rotate(p-view.center)*view.scale+rotate(select(-offset,offset,outer));
 var out:Vertex; out.position=vec4f(pixel*vec2f(2,-2)/view.size,0,1);
 out.coverage=select(1.0,0.0,outer);out.color=color;out.hint=flags & 1u;return out;
}
fn hintMark(world:vec2f)->f32 {
 let tile=fract(world*view.scale/64.0 + vec2f(0.4,-0.4)*view.time)-0.5;
 let uv=vec2f(tile.x+tile.y,tile.y-tile.x)*1.41421356/vec2f(0.033,0.4);
 return select(0.0,1.0,abs(uv.y)<0.1);
}
@fragment fn fragmentMain(in:Vertex)->@location(0) vec4f {
 // Lift partial coverage to soften seams between independently blended fills.
 // Weight by fill opacity; layer opacity is applied later during compositing.
 let c=in.coverage;
 let a=in.color.a;
 var alpha=a*(c+a*a*c*(1.0-c));
 if(in.hint!=0u){
   let delta=(in.position.xy-view.size*0.5)/view.scale;
   let world=view.center+(delta.x*view.right+delta.y*view.down);
   alpha*=hintMark(world);
 }
 return vec4f(in.color.rgb*alpha,alpha);
}

