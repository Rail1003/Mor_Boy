// Портал пришельцев: кадр видео (снято на чёрном) складывается со сценой. Почти чёрное — шум сжатия —
// срезается порогом _Cutoff, иначе вокруг кольца виден серый прямоугольник кадра.
// Без LightMode-тега — рисуется и в URP; поддерживает стерео-рендер VR. Лежит в Resources, чтобы попасть в сборку.
Shader "MorskoyBoy/PortalAdditive"
{
    Properties
    {
        _MainTex ("Video", 2D) = "black" {}
        _Color ("Tint (alpha — яркость)", Color) = (1, 1, 1, 1)
        _Cutoff ("Black level", Range(0, 0.3)) = 0.06
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend One One
        ZWrite Off
        Cull Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_ST;
            fixed4 _Color;
            float _Cutoff;

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                fixed3 c = tex2D(_MainTex, i.uv).rgb;
                c = max(c - _Cutoff, 0) / (1 - _Cutoff);
                return fixed4(c * _Color.rgb * _Color.a, 1);
            }
            ENDCG
        }
    }
}
