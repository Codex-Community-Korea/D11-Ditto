Shader "Dungeon/Depth Backdrop"
{
    Properties
    {
        _Tint ("Depth Tint", Color) = (0.105, 0.085, 0.14, 1)
        _Detail ("Rock Detail", Float) = 0.6
    }
    SubShader
    {
        Tags { "Queue" = "Geometry" "RenderType" = "Opaque" }
        Cull Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            fixed4 _Tint;
            float _Detail;

            struct Interpolators
            {
                float4 position : SV_POSITION;
                float3 world : TEXCOORD0;
            };

            Interpolators vert(appdata_base input)
            {
                Interpolators output;
                output.position = UnityObjectToClipPos(input.vertex);
                output.world = mul(unity_ObjectToWorld, input.vertex).xyz;
                return output;
            }

            float hash(float2 cell)
            {
                return frac(sin(dot(cell, float2(127.1, 311.7))) * 43758.5453);
            }

            float noise(float2 p)
            {
                float2 cell = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(hash(cell), hash(cell + float2(1, 0)), f.x),
                    lerp(hash(cell + float2(0, 1)), hash(cell + 1.0), f.x), f.y);
            }

            fixed4 frag(Interpolators input) : SV_Target
            {
                float2 p = input.world.xz;
                float drift = noise(p * 0.14 + float2(_Time.y * 0.06, 0.0));
                float stone = noise(p * 0.85) * 0.68 + noise(p * 3.8) * 0.32;
                float ridge = smoothstep(0.55, 0.76, stone);
                float distanceFade = smoothstep(14.0, 48.0, distance(input.world, _WorldSpaceCameraPos));
                float variations = (drift - 0.45) * 0.45 + ridge * 0.3 - (1.0 - stone) * 0.24;
                return fixed4(_Tint.rgb * (1.0 + variations * _Detail * (1.0 - distanceFade)), 1.0);
            }
            ENDCG
        }
    }
}
