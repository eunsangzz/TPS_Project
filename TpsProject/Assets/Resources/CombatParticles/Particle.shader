Shader "TPS/Combat Particle"
{
    Properties
    {
        _MainTex("Particle", 2D) = "white" {}
        _DstBlend("Destination", Float) = 1
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            Blend SrcAlpha [_DstBlend]
            ZWrite Off
            Cull Off
            CGPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            struct Vertex { float4 pos : POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varying { float4 pos : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            Varying Vert(Vertex v)
            {
                Varying o;
                o.pos = UnityObjectToClipPos(v.pos);
                o.uv = v.uv;
                o.color = v.color;
                return o;
            }
            half4 Frag(Varying i) : SV_Target { return i.color * tex2D(_MainTex, i.uv); }
            ENDCG
        }
    }
}
