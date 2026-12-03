Shader "JellyBusters/CellSprite"
{
    Properties { [PerRendererData] _MainTex ("Sprite", 2D) = "white" {} _Color ("Tint", Color) = (1,1,1,1) }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" "CanUseSpriteAtlas"="True" }
        Cull Off Lighting Off ZWrite Off Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex; fixed4 _Color;
            struct appdata { float4 vertex : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; fixed4 col : COLOR; float2 uv : TEXCOORD0; };
            v2f vert(appdata i) { v2f o; o.pos = UnityObjectToClipPos(i.vertex); o.uv = i.uv; o.col = i.color * _Color; return o; }
            // texture: R = diffuse shade (multiplies the cell colour), G = specular (added as white), A = coverage
            float3 rgb2hsv(float3 c)
            {
                float4 K = float4(0.0, -1.0 / 3.0, 2.0 / 3.0, -1.0);
                float4 p = lerp(float4(c.bg, K.wz), float4(c.gb, K.xy), step(c.b, c.g));
                float4 q = lerp(float4(p.xyw, c.r), float4(c.r, p.yzx), step(p.x, c.r));
                float d = q.x - min(q.w, q.y);
                return float3(abs(q.z + (q.w - q.y) / (6.0 * d + 1e-5)), d / (q.x + 1e-5), q.x);
            }
            float3 hsv2rgb(float3 c)
            {
                float3 p = abs(frac(c.xxx + float3(1.0, 2.0 / 3.0, 1.0 / 3.0)) * 6.0 - 3.0);
                return c.z * lerp(float3(1, 1, 1), saturate(p - 1.0), c.y);
            }
            // texture: R = shade / 1.25 (1 = flat face), G = specular (added, whitish), A = coverage
            // Real cubes (measured, level 17): shaded parts shift hue toward purple and gain saturation rather than turning
            // grey - cyan's front face is a deep blue (25,140,240), orange's bevel goes red; seams are near black.
            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 t = tex2D(_MainTex, i.uv);
                float sh = t.r * 1.25;
                float3 col = i.col.rgb;
                float3 c;
                if (sh >= 1.0) c = col * sh;
                else
                {
                    float d = 1.0 - sh;
                    float3 h = rgb2hsv(col);
                    float toward = 0.75 - h.x;                         // shortest way round the hue circle to purple (270 deg)
                    toward -= round(toward);
                    float cool = smoothstep(0.25, 0.4, h.x) * (1.0 - smoothstep(0.62, 0.72, h.x));   // only cyan / blue / green shift
                    h.x = frac(h.x + toward * cool * saturate(d * d * 0.28 / max(abs(toward), 1e-3)));   // warm hues (orange, yellow, pink) keep their hue
                    h.y = saturate(h.y + d * 0.6 * step(0.08, h.y));   // greys (white / charcoal) stay neutral
                    h.z *= 1.0 - d * 0.22;
                    c = hsv2rgb(h);
                    c *= saturate((sh - 0.08) / 0.3);                   // seams fall off to black
                }
                c += t.ggg * fixed3(1.0, 0.9, 0.82);
                return fixed4(c, t.a * i.col.a);
            }
            ENDCG
        }
    }
}
