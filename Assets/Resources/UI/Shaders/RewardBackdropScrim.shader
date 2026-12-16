Shader "NeverTheLast/RewardBackdropScrim"
{
    Properties { [HideInInspector] _MainTex ("White", 2D) = "white" {} }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" }
        Cull Off Lighting Off ZWrite Off ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _BackdropTex;
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 vertex : SV_POSITION; float2 uv : TEXCOORD0; };
            v2f vert(appdata input)
            {
                v2f output;
                output.vertex = UnityObjectToClipPos(input.vertex);
                output.uv = input.uv;
                return output;
            }
            float4 frag(v2f input) : SV_Target
            {
                float t = 1 - input.uv.y;
                float4 top = float4(10,16,34,0) / 255;
                float4 middle = float4(14,22,46,0) / 255;
                float4 bottom = top;
                top.a = .82; middle.a = .60; bottom.a = .86;
                float4 color = t < .4 ? lerp(top,middle,smoothstep(0,.4,t)) : lerp(middle,bottom,smoothstep(.4,1,t));
                float3 field = tex2D(_BackdropTex,input.uv).rgb;
                #if !defined(UNITY_COLORSPACE_GAMMA)
                    field = LinearToGammaSpace(field);
                #endif
                // 시안의 지각상 알파로 합성한다. 밝기·남색 틴트는 색에 적용한다.
                field = saturate((field - .65) * 1.7 + .65) * float3(.75,.85,1);
                float3 result = lerp(field,color.rgb,color.a);
                // 최종 출력 한 단계 폭의 고정 디더로 등고선을 흩뜨린다.
                float noise = frac(52.9829189 * frac(dot(input.vertex.xy,float2(.06711056,.00583715)))) - .5;
                result += noise / 255;
                #if !defined(UNITY_COLORSPACE_GAMMA)
                    result = GammaToLinearSpace(result);
                #endif
                return float4(result,1);
            }
            ENDCG
        }
    }
}
