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
            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 t = tex2D(_MainTex, i.uv);
                float sh = t.r * 1.25;                                  // R holds shade / 1.25
                // real cubes: shadows get deeper AND more saturated (orange -> deep red), not greyer: darken with a power curve
                float k = 1.0 + saturate(1.0 - sh) * 2.2;
                fixed3 c = sh >= 1.0 ? i.col.rgb * sh : pow(max(i.col.rgb, 0.0001), k) * (0.55 + 0.45 * sh);
                c += t.ggg * fixed3(1.0, 0.85, 0.75);                  // whitish, slightly warm highlight
                return fixed4(c, t.a * i.col.a);
            }
            ENDCG
        }
    }
}
