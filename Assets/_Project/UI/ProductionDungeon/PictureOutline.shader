// A picture with a thin light line around it. The line has the same width on the screen at every zoom.
Shader "Dungeon Lord/Picture Outline"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _OutlineColor ("Outline", Color) = (1,1,1,1)
        _OutlinePixels ("Outline width in pixels", Float) = 1.5
        [HideInInspector] _RendererColor ("RendererColor", Color) = (1,1,1,1)
        [HideInInspector] _Flip ("Flip", Vector) = (1,1,1,1)
        [PerRendererData] _AlphaTex ("External Alpha", 2D) = "white" {}
        [PerRendererData] _EnableExternalAlpha ("Enable External Alpha", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" "CanUseSpriteAtlas"="True" }
        Cull Off
        Lighting Off
        ZWrite Off
        Blend One OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex SpriteVert
            #pragma fragment Outline
            #pragma target 3.0
            #pragma multi_compile_instancing
            #include "UnitySprites.cginc"

            fixed4 _OutlineColor;
            float _OutlinePixels;

            fixed4 Outline(v2f IN) : SV_Target
            {
                float2 uv = IN.texcoord;
                fixed4 picture = SampleSpriteTexture(uv);
                float2 right = ddx(uv) * _OutlinePixels, up = ddy(uv) * _OutlinePixels;
                fixed near = 0;
                for (int i = 0; i < 8; i++)
                {
                    float angle = i * 0.7853982;
                    near = max(near, tex2D(_MainTex, uv + right * cos(angle) + up * sin(angle)).a);
                }
                fixed4 c = picture * IN.color;
                c.rgb *= c.a;
                fixed around = saturate(near * 2.5) * (1 - picture.a) * _OutlineColor.a * IN.color.a;
                c.rgb += _OutlineColor.rgb * around;
                c.a += around;
                return c;
            }
            ENDCG
        }
    }
}
