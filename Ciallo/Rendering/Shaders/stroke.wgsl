// Adapted from the Ciallo WebGPU renderer. See NOTICE.md.
struct Material { visible:u32 }
@group(0) @binding(4) var<storage, read> materials: array<Material>;
struct View { size:vec2f, center:vec2f, scale:f32, time:f32, right:vec2f, down:vec2f, aa:u32 }
struct Segment { start: vec2f, end: vec2f, radii: vec2f, pressure: vec2f, brush: u32, n0: f32, n1: f32, p2: u32 }
struct Brush { color: vec4f, density: f32, flags: u32, erase: u32, curveIndex: u32,
 kind:u32, stampFlags:u32, interval:f32, rotation:f32, noise:f32, dash:f32, gap:f32, speed:f32, screen:u32, minScreenZoom:f32, materialIndex:u32, pad2:u32 }
@group(0) @binding(0) var<uniform> view: View;
@group(0) @binding(1) var<storage, read> segments: array<Segment>;
@group(0) @binding(2) var<storage, read> brushes: array<Brush>;
@group(0) @binding(3) var<storage, read> curves: array<f32>;
@group(1) @binding(0) var stamp:texture_2d<f32>;
@group(1) @binding(1) var mask:texture_2d<f32>;
@group(1) @binding(3) var linear:sampler;
struct Vertex { @builtin(position) position: vec4f, @location(0) @interpolate(flat) segment: u32 }
// Half-width of the triangle filter in screen pixels.
const filterRadiusPx=1.5;
// Builds a quad that covers the segment's two end discs, padded by
// the filter radius. When the radii differ, the start and end
// edges get different heights so the quad hugs the taper. Segments that are
// extremely tapered (one disc almost inside the other) or smaller than 0.01 px
// are culled by moving them far off screen.
fn radiusScale(b:Brush)->f32 { return select(1.0,max(view.scale,b.minScreenZoom),b.screen!=0u); }
@vertex fn vertexMain(@builtin(vertex_index) vertex: u32, @builtin(instance_index) instance: u32) -> Vertex {
  let s = segments[instance];
    if (materials[brushes[s.brush].materialIndex].visible == 0u) {
        return Vertex(vec4f(2.0,2.0,0.0,1.0), instance);
    }
  let r = max(s.radii, vec2f(1e-7)) / radiusScale(brushes[s.brush]);
  let length = distance(s.start, s.end);
  let corner = vec2f(select(-1.0, 1.0, (vertex & 2u) != 0u), select(-1.0, 1.0, (vertex & 1u) != 0u));
  if (length == 0.0) {
    let pixel = project(s.start-view.center) + corner*(r.x*view.scale+filterRadiusPx);
    var dot:Vertex; dot.position=vec4f(pixel/view.size*vec2f(2,-2),0,1); dot.segment=instance; return dot;
  }
  let tangent = (s.end - s.start) / length;
  let normal = vec2f(-tangent.y, tangent.x);
  let c = (r.x-r.y) / length;
  let ratio = sqrt((1.0+c)/(1.0-c));
  let start = corner.x < 0.0;
  let extent = select(1.0 / ratio, ratio, start);
  let radius = select(r.y,r.x,start) + filterRadiusPx/view.scale;
  var relative = select(s.end,s.start,start)-view.center + corner.x*radius*tangent + corner.y*radius*normal*extent;
  if (extent > 10.0 || extent < 0.1 || max(r.x,r.y)*2.0*view.scale < 0.01) { relative = vec2f(1e12); }
  let pixel = project(relative);
  var out: Vertex;
  out.position = vec4f(pixel.x*2.0/view.size.x, -pixel.y*2.0/view.size.y, 0, 1);
  out.segment = instance;
  return out;
}
// u is one screen pixel in world units.
fn cdf(z:f32,u:f32)->f32 {
 let t=max(0.0,1.0-abs(z)/(filterRadiusPx*u)); let tail=0.5*t*t;
 return select(tail,1.0-tail,z>=0.0);
}
fn integral(z:f32,u:f32)->f32 {
 let a=filterRadiusPx*u; let t=max(0.0,1.0-abs(z)/a);
 return max(z,0.0)+a*(1.0/6.0)*t*t*t;
}
fn quantile(w:f32,u:f32)->f32 {
 return sign(w-0.5)*filterRadiusPx*u*(1.0-sqrt(2.0*min(w,1.0-w)));
}
// Looks up a brush curve at t in [0,1] with linear interpolation.
// Each brush stores three 512-sample tables: pressure->flow, airbrush falloff, stamp disk opacity
// (radial curves run from the center to the edge).
fn curve(brush:u32, which:u32, t:f32)->f32 {
 let x=clamp(t*512.0-0.5,0.0,511.0); let i=u32(x); let offset=brush*1536u+which*512u;
 return mix(curves[offset+i],curves[offset+min(i+1u,511u)],fract(x));
}
// Radius-normalized distance keeps stamp indices and dash phase continuous across segments.
fn x2n(x:f32,r:f32,c:f32)->f32 {
 if(abs(c)<1e-7){return x/r;} return -log(1.0-c*x/r)/c;
}
fn n2x(n:f32,r:f32,c:f32)->f32 {
 if(abs(c)<1e-7){return n*r;} return r*(1.0-exp(-c*n))/c;
}
fn dashGap(b:Brush,n:f32)->bool {
 let period=b.dash+select(b.dash,b.gap,b.gap>0.0);
 return fract((n-view.time*b.speed)/period)*period>b.dash;
}
fn diskCoverage(p:vec2f,r:f32,u:f32)->f32 {
 let d=length(p); return (cdf(r-d,u)-cdf(-r-d,u))*(cdf(r,u)-cdf(-r,u));
}
fn vanilla(p:vec2f,r:vec2f,len:f32,u:f32,coverage:f32,flow:f32)->f32 {
 // Adjacent segments own half the transmittance of each shared end disk.
 let start=min(coverage,diskCoverage(p,r.x,u)); let end=min(coverage,diskCoverage(p-vec2f(len,0),r.y,u));
 var keep=sqrt((1.0-flow*start)*(1.0-flow*end));
 if(flow>=0.999 && len<r.x+r.y){keep/=max(1.0-flow*min(start,end),1e-7);}
 return clamp(1.0-(1.0-flow*coverage)/max(keep,1e-7),0.0,1.0);
}
fn stampAlpha(b:Brush,index:f32,p:vec2f,r:f32,dxLocal:vec2f,dyLocal:vec2f,flow:f32)->f32 {
 var angle=b.rotation;
 if((b.stampFlags&4u)!=0u){angle+=(fract(sin(floor(index)*127.1+311.7)*43758.5453123)*2.0-1.0)*b.noise;}
 let sample=vec2f(dot(p,vec2f(cos(angle),sin(angle))),dot(p,vec2f(-sin(angle),cos(angle))))/r;
 let radius=length(sample); if(radius>1.0){return 0.0;}
 let uv=0.5*(sample+1.0); var alpha=flow;
 let axis=vec2f(cos(angle),sin(angle)); let ortho=vec2f(-axis.y,axis.x);
 let dx=vec2f(dot(dxLocal,axis),dot(dxLocal,ortho))*0.5/r; let dy=vec2f(dot(dyLocal,axis),dot(dyLocal,ortho))*0.5/r;
 if((b.stampFlags&1u)!=0u){alpha*=textureSampleGrad(stamp,linear,uv,dx,dy).r;}
 if((b.stampFlags&2u)!=0u){alpha*=textureSampleGrad(mask,linear,uv,dx,dy).r;}
 if((b.stampFlags&8u)!=0u){alpha*=curve(b.curveIndex,2u,radius);}
 return clamp(alpha,0.0,1.0);
}
fn stamps(b:Brush,p:vec2f,r:f32,c:f32,a:f32,len:f32,n:vec2f,dx:vec2f,dy:vec2f,flow:f32)->f32 {
 let atX=r-c*p.x; let disc=atX*atX-a*p.y*p.y; if(disc<=0.0){return 0.0;}
 let mid=p.x-c*atX/a; let extent=sqrt(disc)/a; let left=mid-extent; let right=mid+extent;
 if(right<=0.0 || left>=len){return 0.0;}
 let first=ceil((n.x+x2n(max(left,0.0),r,c))/b.interval);
 var end=n.y/b.interval; if(right<=len){end=(n.x+x2n(right,r,c))/b.interval;}
 var alpha=0.0;
 for(var i=0u;i<128u;i++){let idx=first+f32(i); if(idx>=end){break;}
   let x=n2x(idx*b.interval-n.x,r,c); let v=stampAlpha(b,idx,p-vec2f(x,0),r-c*x,dx,dy,flow);
   alpha=v+alpha*(1.0-v);
 }
 return alpha;
}
// Outline of the math, in segment-local coordinates p (x along the segment from
// its start, y across it):
//   weight   how much of the pixel filter lands inside the stroke's width.
//   y        a representative cross-section position (the filter's median there).
//   extent   half the length of the chord the swept disc cuts along x at that y.
//   fraction the filtered share of that chord inside this segment's interval.
//   depth    radius-normalized chord integral x density x flow x falloff.
// Transmittance is exp(-depth * fraction) at full filter coverage. Partial
// coverage mixes 1 and exp(-depth) by weight before raising to fraction.
// Alpha is one minus that transmittance.
@fragment fn fragmentMain(in:Vertex)->@location(0) vec4f {
 let s=segments[in.segment]; let b=brushes[s.brush]; let scale=radiusScale(b); let r=max(s.radii,vec2f(1e-7))/scale;
 let len=distance(s.start,s.end);
 let delta=unproject(in.position.xy-view.size*0.5)-(s.start-view.center);
 if(len==0.0){
   if(s.radii.x<=0.0 || ((b.flags&2u)!=0u && dashGap(b,0.0))){discard;}
   var flow=b.color.a;
   if((b.flags&1u)!=0u){flow*=curve(b.curveIndex,0u,clamp(s.pressure.x,0.0,1.0));}
   let u=1.0/view.scale; var alpha:f32;
   if(b.kind==1u){alpha=stampAlpha(b,0.0,delta,r.x,view.right*u,view.down*u,flow);}
   else {
     let coverage=diskCoverage(delta,r.x,u);
     if(b.kind==2u){
       // A stationary airbrush dab deposits the initial 1%-of-radius travel used for a single sample.
       let depth=0.01*b.density*flow*curve(b.curveIndex,1u,clamp(length(delta)/r.x,0.0,1.0));
       alpha=coverage*(1.0-exp(-depth));
     }else{alpha=coverage*flow;}
   }
   return vec4f(b.color.rgb*alpha,alpha);
 }
 let tangent=(s.end-s.start)/len; let normal=vec2f(-tangent.y,tangent.x);
 let p=vec2f(dot(delta,tangent),dot(delta,normal));
 let c=(r.x-r.y)/len; let a=1.0-c*c; let sinTheta=sqrt(a); let u=1.0/view.scale;
 let n=vec2f(s.n0,s.n1)*scale;
 if(b.kind!=2u){
   let center=clamp(p.x-abs(p.y)*c/sinTheta,0.0,len); let offset=p-vec2f(center,0); let d=distance(offset,vec2f(0)); let rad=max(r.x-c*center,1e-7);
   let begin=cdf(-rad-d,u); let end=cdf(rad-d,u);
   let coverage=(end-begin)*(cdf(len+r.y-p.x,u)-cdf(-r.x-p.x,u)); if(coverage<=0.0){discard;}
   let sample=vec2f(center,0)+offset*(clamp(d+quantile(0.5*(begin+end),u),-rad,rad)/max(d,1e-7));
   if((b.flags&2u)!=0u && dashGap(b,n.x+x2n(sample.x,r.x,c))){discard;}
   var flow=b.color.a;
   if((b.flags&1u)!=0u){let x=sample.x-abs(sample.y)*c/sinTheta; flow*=curve(b.curveIndex,0u,clamp(mix(s.pressure.x,s.pressure.y,x/len),0.0,1.0));}
   var alpha:f32;
   if(b.kind==0u){alpha=vanilla(p,r,len,u,coverage,flow);}else{let xDir=view.right*u; let yDir=view.down*u;
     alpha=coverage*stamps(b,sample,r.x,c,a,len,n,vec2f(dot(xDir,tangent),dot(xDir,normal)),vec2f(dot(yDir,tangent),dot(yDir,normal)),flow);}
   return vec4f(b.color.rgb*alpha,alpha);
 }
 if((b.flags&2u)!=0u && dashGap(b,n.x+x2n(p.x,r.x,c))){discard;}
 let radius=max(r.x-c*p.x,1e-7); let halfWidth=radius/sinTheta;
 let begin=cdf(-halfWidth-p.y,u); let end=cdf(halfWidth-p.y,u); let weight=end-begin;
 if(weight<=0.0){discard;}
 let y=clamp(p.y+quantile(0.5*(begin+end),u),-halfWidth,halfWidth);
 let extent=sqrt(max(radius*radius-a*y*y,0.0))/a;
 let midpoint=p.x-c*radius/a; let left=midpoint-extent; let right=midpoint+extent;
 if(right<=-filterRadiusPx*u || left>=len+filterRadiusPx*u){discard;}
 let fullLength=2.0*extent;
 let before=integral(-left,u)-integral(-right,u);
 let after=integral(right-len,u)-integral(left-len,u);
 let fraction=clamp((fullLength-before-after)/max(fullLength,1e-7),0.0,1.0);
 var fullN=fullLength/radius;
 if(abs(c)>=1e-3){
   let leftR=radius-c*(-c*radius/a-extent); let rightR=radius-c*(-c*radius/a+extent);
   fullN=log(leftR/rightR)/c;
 }
 var flow=b.color.a;
 if((b.flags&1u)!=0u){flow*=curve(b.curveIndex,0u,clamp(mix(s.pressure.x,s.pressure.y,clamp(p.x,0.0,len)/len),0.0,1.0));}
 let depth=fullN*b.density*flow*curve(b.curveIndex,1u,abs(y)/halfWidth);
 var keep=exp(-depth*fraction);
 if(weight<1.0){keep=pow(mix(1.0,exp(-depth),weight),fraction);}
 let alpha=1.0-keep;
 return vec4f(b.color.rgb*alpha,alpha);
}

fn project(delta:vec2f)->vec2f { return vec2f(dot(delta,view.right),dot(delta,view.down))*view.scale; }
fn unproject(delta:vec2f)->vec2f { return (delta.x*view.right+delta.y*view.down)/view.scale; }
