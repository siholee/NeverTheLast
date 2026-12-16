Shader "NeverTheLast/RewardBackdropBlur"
{
    Properties { _MainTex ("Snapshot", 2D) = "white" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            float4 _Direction;
            float _Saturation;
            float4 frag(v2f_img input) : SV_Target
            {
                float2 step = _MainTex_TexelSize.xy * _Direction.xy;
                float3 color = tex2D(_MainTex, input.uv).rgb * .227027;
                color += tex2D(_MainTex, input.uv + step * 1.384615).rgb * .316216;
                color += tex2D(_MainTex, input.uv - step * 1.384615).rgb * .316216;
                color += tex2D(_MainTex, input.uv + step * 3.230769).rgb * .070270;
                color += tex2D(_MainTex, input.uv - step * 3.230769).rgb * .070270;
                color = lerp(dot(color, fixed3(.2126, .7152, .0722)).xxx, color, _Saturation);
                return float4(color, 1);
            }
            ENDCG
        }
    }
}
