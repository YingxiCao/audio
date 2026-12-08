Shader "Seasonal Valley/Alpine Sky" {
Properties { _Horizon("Horizon",Color)=(.73,.86,.89,1) _Zenith("Zenith",Color)=(.26,.57,.76,1) _Sun("Sunlight",Color)=(1,.84,.64,1) _SunDir("Sun direction",Vector)=(.6,.3,.5,0) }
SubShader { Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" } Cull Off ZWrite Off
Pass { HLSLPROGRAM
#pragma vertex vert
#pragma fragment frag
#pragma multi_compile_instancing
#include "UnityCG.cginc"
fixed4 _Horizon,_Zenith,_Sun; float4 _SunDir;
struct Attributes {float4 vertex:POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID};
struct Varyings {float4 pos:SV_POSITION;float3 dir:TEXCOORD0;UNITY_VERTEX_OUTPUT_STEREO};
Varyings vert(Attributes v){Varyings o; UNITY_SETUP_INSTANCE_ID(v);UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);o.pos=UnityObjectToClipPos(v.vertex);o.dir=v.vertex.xyz;return o;}
half4 frag(Varyings i):SV_Target {float3 d=normalize(i.dir);float t=pow(saturate(d.y),.57);float k=saturate(dot(d,normalize(_SunDir.xyz)));float3 c=lerp(_Horizon.rgb,_Zenith.rgb,t);c=lerp(c,_Sun.rgb,.24*pow(k,18)+.22*pow(k,130));c=lerp(c,_Sun.rgb,smoothstep(.99945,.99972,k));return half4(c,1);}
ENDHLSL } } }
