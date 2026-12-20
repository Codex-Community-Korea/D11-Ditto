Shader "Dungeon/Skill Bar Cooldown"
{
    Properties
    {
        _MainTex ("Skill Bar", 2D) = "white" {}
        _Cooldown ("Slot and Remaining Fraction", Vector) = (0, 0, 0, 0)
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
            float4 _Cooldown;

            fixed4 frag(v2f_img input) : SV_Target
            {
                fixed4 icon = tex2D(_MainTex, input.uv);
                float gray = dot(icon.rgb, float3(0.299, 0.587, 0.114));
                float2 centered = float2(input.uv.x * 6.0 - _Cooldown.x, input.uv.y * 2.0 - 1.0) - 0.5;
                float angle = frac(atan2(centered.x, centered.y) / 6.2831853 + 1.0);
                float wedge = step(angle, _Cooldown.y) * step(0.001, _Cooldown.y);
                icon.rgb = gray * lerp(0.83, 0.43, wedge);
                return icon;
            }
            ENDCG
        }
    }
}
