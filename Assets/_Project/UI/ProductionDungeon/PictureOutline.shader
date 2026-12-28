// A picture with a thin light line around it. The line has the same width on the screen at every zoom.
// Built like the sprite shader of the render pipeline, so that many pictures drawn together each keep their own.
Shader "Dungeon Lord/Picture Outline"
{
    Properties
    {
        _MainTex ("Sprite Texture", 2D) = "white" {}
        _OutlineColor ("Outline", Color) = (1,1,1,1)
        _OutlinePixels ("Outline width in pixels", Float) = 1.5
        [HideInInspector] _Color ("Tint", Color) = (1,1,1,1)
        [HideInInspector] _RendererColor ("RendererColor", Color) = (1,1,1,1)
        [HideInInspector] _AlphaTex ("External Alpha", 2D) = "white" {}
        [HideInInspector] _EnableExternalAlpha ("Enable External Alpha", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Cull Off
        ZWrite Off
        Blend One OneMinusSrcAlpha
        Pass
        {
            HLSLPROGRAM
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"
            #pragma vertex OutlineVertex
            #pragma fragment OutlineFragment
            #pragma target 3.0
            #pragma multi_compile_instancing

            struct Attributes
            {
                COMMON_2D_INPUTS
                half4 color : COLOR;
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half4 _OutlineColor;
                float _OutlinePixels;
            CBUFFER_END

            Varyings OutlineVertex(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                SetUpSpriteInstanceProperties();
                Varyings o;
                // A little larger than the picture, so that a wide line has room around it. The added part is empty.
                float3 position = float3(input.positionOS.xy * 1.4, input.positionOS.z);
                o.positionCS = TransformObjectToHClip(UnityFlipSprite(position, unity_SpriteProps.xy));
                o.uv = (input.uv - 0.5) * 1.4 + 0.5;
                o.color = input.color * _Color * unity_SpriteColor;
                return o;
            }

            half4 OutlineFragment(Varyings input) : SV_Target
            {
                half4 picture = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                float2 right = ddx(input.uv) * _OutlinePixels, up = ddy(input.uv) * _OutlinePixels;
                half near = 0;
                for (int i = 0; i < 8; i++)
                {
                    float angle = i * 0.7853982;
                    near = max(near, SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv + right * cos(angle) + up * sin(angle)).a);
                }
                half4 c = picture * input.color;
                c.rgb *= c.a;
                half around = saturate(near * 2.5) * (1 - picture.a) * _OutlineColor.a * input.color.a;
                c.rgb += _OutlineColor.rgb * around;
                c.a += around;
                return c;
            }
            ENDHLSL
        }
    }
}
