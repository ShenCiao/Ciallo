"""Build the DX11 shaders from the same SPIR-V as the other paint backends (Windows SDK + spirv-cross)."""
import ctypes as C
import pathlib, subprocess, re

root = pathlib.Path(__file__).resolve().parent
out = root / 'dx11'
out.mkdir(exist_ok=True)
compile_shader = C.WinDLL('d3dcompiler_47').D3DCompile

def blob(p):
    table = C.cast(p, C.POINTER(C.POINTER(C.c_void_p)))[0]
    addr = C.WINFUNCTYPE(C.c_void_p,C.c_void_p)(table[3])(p)
    size = C.WINFUNCTYPE(C.c_size_t,C.c_void_p)(table[4])(p)
    return C.string_at(addr,size)

for name in ['stroke','fill','image','composite','present','editor']:
    for stage, entry in [('vert','vertexMain'),('frag','fragmentMain')] + ([('frag','sourceMain')] if name=='composite' else []):
        hlsl = subprocess.check_output(['spirv-cross',str(root/(name+'.spv')),'--hlsl','--shader-model','50','--flip-vert-y','--stage',stage,'--entry',entry]).decode()
        # Flatten Vulkan descriptor set 1 into its own SRV slots. SV_InstanceID on D3D11
        # does not include the base instance used by the paint buffers.
        if name=='stroke':
            hlsl=re.sub(r'(Texture2D<float4> \w+ : register\(t)([01])',lambda m:m[1]+str(4+int(m[2])),hlsl)
            if stage=='vert':hlsl='cbuffer DrawRange:register(b6){uint firstInstance;}\n'+hlsl.replace('int(stage_input.gl_InstanceIndex)','int(stage_input.gl_InstanceIndex + firstInstance)')
        hlsl=re.sub(r'(?m)^(cbuffer \w+)\r?$',r'\1 : register(b5)',hlsl)
        code=hlsl.encode();p=C.c_void_p();err=C.c_void_p();profile=b'vs_5_0' if stage=='vert' else b'ps_5_0'
        hr=compile_shader(code,C.c_size_t(len(code)),None,None,None,b'main',profile,1<<15,0,C.byref(p),C.byref(err))
        if hr<0:raise RuntimeError((name,entry,blob(err).decode()))
        (out/(name+'.'+entry+'.cso')).write_bytes(blob(p))
source=(root/'window-dx11.hlsl').read_bytes();p=C.c_void_p();err=C.c_void_p()
hr=compile_shader(source,C.c_size_t(len(source)),None,None,None,b'main',b'ps_5_0',1<<15,0,C.byref(p),C.byref(err))
if hr<0:raise RuntimeError(blob(err).decode())
(out/'window.fragmentMain.cso').write_bytes(blob(p))
