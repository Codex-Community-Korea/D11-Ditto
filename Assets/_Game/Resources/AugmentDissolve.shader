Shader "Dungeon/Augment Dissolve"
{
    Properties
    {
        _MainTex ("Card Texture", 2D) = "white" {}
        _Effect ("Dissolve, Heat, Glow, Opacity", Vector) = (0, 0, 0, 1)
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" }
        Cull Off
        ZWrite Off
        ZTest Always
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _Effect;

            float Hash(float2 cell)
            {
                return frac(sin(dot(cell, float2(127.1, 311.7))) * 43758.5453);
            }

            float Noise(float2 uv)
            {
                float2 cell = floor(uv);
                float2 blend = frac(uv);
                blend = blend * blend * (3.0 - 2.0 * blend);
                return lerp(lerp(Hash(cell), Hash(cell + float2(1, 0)), blend.x),
                    lerp(Hash(cell + float2(0, 1)), Hash(cell + 1.0), blend.x), blend.y);
            }

            fixed4 frag(v2f_img input) : SV_Target
            {
                fixed4 color = tex2D(_MainTex, input.uv);
                float grain = Noise(input.uv * float2(20, 32)) * 0.7
                    + Noise(input.uv * float2(76, 122)) * 0.3;
                float distanceToEdge = grain * 0.79 + input.uv.y * 0.21 - _Effect.x;
                float edge = (1.0 - smoothstep(0.0, 0.09, distanceToEdge)) * _Effect.y;
                fixed3 ember = lerp(fixed3(1, 0.21, 0.025), fixed3(1, 0.88, 0.43),
                    1.0 - smoothstep(0.0, 0.035, distanceToEdge));
                color.rgb = lerp(color.rgb, ember, edge);
                color.rgb = lerp(color.rgb, fixed3(1, 0.81, 0.4), _Effect.z);
                color.a *= smoothstep(0.0, 0.014, distanceToEdge) * _Effect.w;
                return color;
            }
            ENDCG
        }
    }
}
