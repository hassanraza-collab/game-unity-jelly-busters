Shader "JellyBusters/SkateLit"
{
    // The original Skateboard mesh (Board / Wheels1 / Wheels2, Skateboard_DiffSpec texture) drawn inside the 2D renderer with
    // the same depth band trick as JellyLit, plus a soft key light so it reads as a 3D deck like the real one.
    Properties
    {
        _MainTex ("Tex", 2D) = "white" {}
        _DepthBias ("Depth Bias", Float) = 0.004
    }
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
            sampler2D _MainTex; float4 _MainTex_ST; float _DepthBias;
            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float3 n : TEXCOORD0; float2 uv : TEXCOORD1; };
            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                float3 vp = UnityObjectToViewPos(v.vertex.xyz);
                float3 vc = UnityObjectToViewPos(float3(0, 0, 0));
                float ndc = saturate(0.95 - (vp.z - vc.z) * 0.02 + _DepthBias);
                #if UNITY_REVERSED_Z
                    o.pos.z = (1.0 - ndc) * o.pos.w;
                #else
                    o.pos.z = (ndc * 2.0 - 1.0) * o.pos.w;
                #endif
                o.n = UnityObjectToWorldNormal(v.normal);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                float3 n = normalize(i.n);
                float3 L = normalize(float3(-0.38, 0.6, -0.7));
                float3 c = tex2D(_MainTex, i.uv).rgb * (0.82 + 0.3 * saturate(dot(n, L)));
                float3 H = normalize(L + float3(0, 0, -1));
                c += pow(saturate(dot(n, H)), 40.0) * 0.25;
                return fixed4(saturate(c), 1);
            }
            ENDCG
        }
    }
}
