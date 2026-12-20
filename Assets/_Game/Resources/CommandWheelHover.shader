Shader "Dungeon/Command Wheel Hover"
{
    Properties
    {
        _MainTex ("Wheel Artwork", 2D) = "white" {}
        _Hover ("Direction and Lift", Vector) = (0, 0, 0, 0)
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
            float4 _Hover;

            float InsideImage(float2 uv)
            {
                return step(0.0, uv.x) * step(uv.x, 1.0) * step(0.0, uv.y) * step(uv.y, 1.0);
            }

            fixed4 frag(v2f_img input) : SV_Target
            {
                const float2 center = float2(0.495, 0.505);
                float2 uv = (input.uv - 0.5) * 1.22 + 0.5;
                fixed4 baseColor = tex2D(_MainTex, saturate(uv));
                fixed gray = dot(baseColor.rgb, fixed3(0.299, 0.587, 0.114));
                baseColor = fixed4(gray, gray, gray, baseColor.a * InsideImage(uv));
                if (_Hover.z <= 0.0 || length(uv - center) < 0.104)
                    return baseColor;

                float2 direction = _Hover.xy;
                float2 anchor = center + direction * 0.27;
                float2 selectedUv = anchor + (uv - anchor - direction * (0.021 * _Hover.z)) / (1.0 + 0.12 * _Hover.z);
                float2 offset = selectedUv - center;
                float onAxis = dot(offset, direction);
                float across = abs(dot(offset, float2(-direction.y, direction.x)));
                float wedge = smoothstep(-0.002, 0.002, onAxis - across)
                    * smoothstep(0.102, 0.106, length(offset));
                fixed4 selected = tex2D(_MainTex, saturate(selectedUv));
                selected.a *= wedge * InsideImage(selectedUv);
                fixed selectedGray = dot(selected.rgb, fixed3(0.299, 0.587, 0.114));
                selected.rgb = lerp(selectedGray.xxx, selected.rgb, _Hover.z);

                float alpha = selected.a + baseColor.a * (1.0 - selected.a);
                float3 rgb = (selected.rgb * selected.a + baseColor.rgb * baseColor.a * (1.0 - selected.a))
                    / max(alpha, 0.001);
                return fixed4(rgb, alpha);
            }
            ENDCG
        }
    }
}
