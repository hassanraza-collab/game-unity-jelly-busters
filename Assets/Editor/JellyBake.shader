Shader "Hidden/JellyBake"
{
    Properties { _Color ("Color", Color) = (1,1,1,1) _Spec ("Spec", Float) = 0.8 _Gloss ("Gloss", Float) = 40 _Flat ("Flat", Float) = 0 }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Cull Back ZWrite On ZTest LEqual
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            fixed4 _Color; float _Spec, _Gloss, _Flat;
            struct v2f { float4 pos : SV_POSITION; float3 n : TEXCOORD0; };
            v2f vert(appdata_base v)
            {
                v2f o; o.pos = UnityObjectToClipPos(v.vertex);
                o.n = UnityObjectToWorldNormal(v.normal);
                return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                float3 n = normalize(i.n);
                float3 L = normalize(float3(-0.38, 0.6, -0.7));
                float3 V = float3(0,0,-1);
                float d = saturate(dot(n, L));
                float3 c = _Color.rgb * (0.30 + 0.85 * d);
                float3 H = normalize(L + V);
                float s = pow(saturate(dot(n, H)), _Gloss) * _Spec;
                float rim = pow(1.0 - saturate(dot(n, V)), 2.5) * 0.30;
                c += s.xxx + _Color.rgb * rim;
                c = lerp(c, _Color.rgb, _Flat);
                return fixed4(c, 1);
            }
            ENDCG
        }
    }
}
