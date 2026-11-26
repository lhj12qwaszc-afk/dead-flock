// 캐릭터 가슴 번호(TextMesh)용 글자 셰이더.
// Unity 기본 글꼴 셰이더(GUI/Text)는 깊이 비교를 화면 UI 설정에서 가져와 '항상 맨 위'로 그려질 때가 있어서
// (카드·몸·벽 너머로 번호가 비침) 같은 그림을 '가려지면 가려지게(LEqual)'로 고정한 복사본.
// 색 = 글자 색(정점 색) × 글꼴 그림의 알파. 안개·조명은 쓰지 않음 (기본 글꼴 셰이더와 같은 모양).
Shader "DeadFlock/WorldText"
{
    Properties
    {
        _MainTex ("Font Texture", 2D) = "white" {}
        _Color ("Text Color", Color) = (1,1,1,1)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" }
        Lighting Off Cull Off ZWrite Off ZTest LEqual
        Offset -2, -2
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata { float4 vertex : POSITION; fixed4 color : COLOR; float2 texcoord : TEXCOORD0; };
            struct v2f { float4 vertex : SV_POSITION; fixed4 color : COLOR; float2 texcoord : TEXCOORD0; };

            sampler2D _MainTex; float4 _MainTex_ST; fixed4 _Color;

            v2f vert (appdata v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.color = v.color * _Color;
                o.texcoord = TRANSFORM_TEX(v.texcoord, _MainTex);
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                fixed4 col = i.color;
                col.a *= tex2D(_MainTex, i.texcoord).a;
                return col;
            }
            ENDCG
        }
    }
}
