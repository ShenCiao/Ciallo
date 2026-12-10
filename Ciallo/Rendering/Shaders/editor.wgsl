@group(0) @binding(0) var ui:texture_2d<f32>;
@group(0) @binding(1) var art:texture_2d<f32>;
struct Frame { origin:vec2f,size:vec2f,clip:vec4f,center:vec2f,halfSize:vec2f,right:vec2f,stroke:f32,pad:f32 }
@group(0) @binding(2) var<uniform> frame:Frame;
@vertex fn vertexMain(@builtin(vertex_index) i:u32)->@builtin(position) vec4f {
 let p=array<vec2f,3>(vec2f(-1,-1),vec2f(3,-1),vec2f(-1,3));return vec4f(p[i],0,1);
}
@fragment fn fragmentMain(@builtin(position) p:vec4f)->@location(0) vec4f {
 let pixel=vec2i(p.xy);
 // A growing window can temporarily present the previous, smaller editor image.
 if(any(vec2u(pixel)>=textureDimensions(ui,0))){return vec4f(0,0,0,1);}
 let uiColor=textureLoad(ui,pixel,0); var rgb=uiColor.rgb;
 let at=p.xy-frame.origin;
 if(uiColor.a<1.0 && all(at>=vec2f(0)) && all(at<frame.size)) {rgb+=textureLoad(art,vec2i(at),0).rgb*(1.0-uiColor.a);}
 if(frame.stroke>0.0 && all(p.xy>=frame.clip.xy) && all(p.xy<frame.clip.zw)) {
   let d=p.xy-frame.center; let r=frame.right; let q=abs(vec2f(dot(d,r),dot(d,vec2f(-r.y,r.x))))-frame.halfSize;
   let distance=length(max(q,vec2f(0)))+min(max(q.x,q.y),0.0);
   let a=clamp(0.5+frame.stroke*0.5-abs(distance),0.0,1.0);rgb=mix(rgb,vec3f(1,0,0),a);
 }
 return vec4f(rgb,1);
}

