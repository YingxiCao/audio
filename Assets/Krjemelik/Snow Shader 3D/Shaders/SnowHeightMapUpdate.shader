Shader "Custom/InteractiveSnow/SnowHeightMapUpdate"
{
    Properties
    {
        _DrawPosition("Draw Position", Vector) = (-1,-1,0,0)
        _DrawBrush("Brush", 2D) = "white" {}
        _DrawAngle("Draw Angle (Radians)", Float) = 0
        _Offset("Brush Size (Meters)", Float) = 0.35
        _TerrainSize("Terrain XZ Size", Vector) = (1,1,0,0)
        _BrushEdgeSoftness("Brush Edge Softness", Range(0,.24)) = .10
        _DrawEnabled("Draw Enabled", Float) = 0
    }
    SubShader
    {
        Lighting Off
        Blend One Zero
        Pass
        {
            CGPROGRAM
            #include "UnityCustomRenderTexture.cginc"
            #pragma vertex CustomRenderTextureVertexShader
            #pragma fragment frag
            #pragma target 3.0

            sampler2D _DrawBrush;
            float4 _DrawPosition;
            float _DrawAngle;
            float _Offset;
            float4 _TerrainSize;
            float _DrawEnabled;
            float _BrushEdgeSoftness;

            float4 frag(v2f_customrendertexture IN) : SV_Target
            {
                float2 uv = IN.localTexcoord.xy;
                float previous = tex2D(_SelfTexture2D, uv).r;
                if (_DrawEnabled < 0.5)
                    return float4(previous, previous, previous, 1.0);

                float2 pos = (uv - _DrawPosition.xy) * _TerrainSize.xy;
                float c = cos(_DrawAngle);
                float s = sin(_DrawAngle);
                float2x2 rot = float2x2(c, -s, s, c);
                pos = mul(rot, pos) / max(_Offset, 0.00001) + 0.5;

                // Never sample the brush outside its own footprint rectangle.
                if (any(pos < 0.0) || any(pos > 1.0))
                    return float4(previous, previous, previous, 1.0);

                // A bounded 3x3 filter softens internal tread edges as well as the outer stamp.
                float r = clamp(_BrushEdgeSoftness,0,.24);
                float brush = tex2D(_DrawBrush,pos).r * 4;
                brush += 2*(tex2D(_DrawBrush,saturate(pos+float2(r,0))).r
                          + tex2D(_DrawBrush,saturate(pos-float2(r,0))).r
                          + tex2D(_DrawBrush,saturate(pos+float2(0,r))).r
                          + tex2D(_DrawBrush,saturate(pos-float2(0,r))).r);
                brush += tex2D(_DrawBrush,saturate(pos+float2(r,r))).r
                       + tex2D(_DrawBrush,saturate(pos+float2(-r,r))).r
                       + tex2D(_DrawBrush,saturate(pos+float2(r,-r))).r
                       + tex2D(_DrawBrush,saturate(pos-float2(r,r))).r;
                brush /= 16;
                float edge = min(min(pos.x,pos.y),min(1-pos.x,1-pos.y));
                float envelope = r > .00001 ? smoothstep(0,r,edge) : 1;
                brush = 1 - (1-saturate(brush))*envelope;
                float height = min(previous, brush);
                return float4(height, height, height, 1.0);
            }
            ENDCG
        }
    }
}
