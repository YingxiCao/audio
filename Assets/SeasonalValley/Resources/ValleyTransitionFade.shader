Shader "Seasonal Valley/Transition Fade"
{
    Properties { _Opacity ("Opacity", Range(0, 1)) = 0 }
    SubShader
    {
        Tags { "Queue" = "Overlay+500" "RenderType" = "Transparent" "DisableBatching" = "True" }
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            half _Opacity;
            struct Attributes { float4 position : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 position : SV_POSITION; UNITY_VERTEX_OUTPUT_STEREO };
            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.position = float4(v.position.xy, UNITY_NEAR_CLIP_VALUE, 1);
                return o;
            }
            half4 frag(Varyings i) : SV_Target { return half4(0, 0, 0, _Opacity); }
            ENDHLSL
        }
    }
}
