Shader "JellyBusters/JellyLit"
{
    // Lit jelly for the original's ShooterDemon mesh, drawn inside the 2D renderer.
    // Depth trick: each mesh writes depth only inside a narrow band near the far plane (relative to its own centre),
    // so the mesh occludes itself correctly while every sprite drawn after it (numbers, popups) stays on top.
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _Dim ("Dim", Range(0,1)) = 1
        _Spec ("Spec", Float) = 0.5
        _Gloss ("Gloss", Float) = 22
        _DepthBias ("Depth Bias", Float) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Cull [_Cull] ZWrite On ZTest LEqual
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            fixed4 _Color; float _Spec, _Gloss, _Dim, _DepthBias;
            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float3 n : TEXCOORD0; };
            v2f vert(appdata v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                float3 vp = UnityObjectToViewPos(v.vertex.xyz);
                float3 vc = UnityObjectToViewPos(float3(0, 0, 0));
                float closer = vp.z - vc.z;                 // view space looks down -z: larger z = closer to the camera
                float ndc = saturate(0.95 - closer * 0.02 + _DepthBias);   // + bias = further away
                #if UNITY_REVERSED_Z
                    o.pos.z = (1.0 - ndc) * o.pos.w;
                #else
                    o.pos.z = (ndc * 2.0 - 1.0) * o.pos.w;
                #endif
                o.n = UnityObjectToWorldNormal(v.normal);
                return o;
            }
            // candy look (reference captures): light glowing centre, edges deepening to a rich saturated shade, a crisp white
            // gloss highlight top-left on top of a broad soft sheen
            fixed4 frag(v2f i) : SV_Target
            {
                float3 n = normalize(i.n);
                float3 L = normalize(float3(-0.38, 0.6, -0.7));
                float3 V = float3(0, 0, -1);
                float ndv = saturate(dot(n, V));
                float d = saturate(dot(n, L));
                float3 col = _Color.rgb;
                float lum = dot(col, float3(0.3, 0.59, 0.11));
                float3 deep = saturate(lerp(lum.xxx, col, 1.3) * 0.74);          // richer, darker toward the silhouette
                float3 light = saturate(col * 1.1 + 0.05);                            // glowing centre
                float3 c = lerp(deep, light, pow(ndv, 0.6));
                c *= 0.88 + 0.22 * d;                                               // soft key light
                float3 H = normalize(L + V);
                float nh = saturate(dot(n, H));
                c += pow(nh, 70.0) * 0.85;                                          // crisp gloss
                c += pow(nh, 9.0) * 0.12;                                           // broad sheen
                c += col * pow(1.0 - ndv, 4.0) * 0.18;                              // thin bright rim (subsurface)
                return fixed4(saturate(c), 1);
            }
            ENDCG
        }
    }
}
