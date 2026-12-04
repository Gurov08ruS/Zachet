Shader "Zachet/Menu Landscape"
{
    Properties
    {
        _BaseColor("Color", Color) = (1,1,1,1)
        _SurfaceTex("Surface", 2D) = "white" {}
        _PathTex("Path", 2D) = "white" {}
        _IsTerrain("Terrain", Float) = 0
        _PathPhase("Path phase", Float) = 0
        _PathOffset("Path offset", Float) = 0
        _TextureScale("Texture scale", Float) = .2
        _MenuFogColor("Fog", Color) = (.16,.23,.25,1)
        _MenuFogDensity("Fog density", Float) = .012
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_SurfaceTex); SAMPLER(sampler_SurfaceTex);
            TEXTURE2D(_PathTex); SAMPLER(sampler_PathTex);
            CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half4 _MenuFogColor;
            float _MenuFogDensity;
            float _TextureScale;
            float _IsTerrain;
            float _PathPhase;
            float _PathOffset;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; half3 normalWS : TEXCOORD0; half4 color : COLOR; half fog : TEXCOORD1; float3 positionWS : TEXCOORD2; };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.color = v.color * _BaseColor;
                float distanceToCamera = distance(TransformObjectToWorld(v.positionOS.xyz), _WorldSpaceCameraPos);
                o.fog = exp(-pow(distanceToCamera * _MenuFogDensity, 2));
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                Light light = GetMainLight();
                half diffuse = saturate(dot(normalize(i.normalWS), light.direction));
                half3 illumination = half3(.30,.34,.36) + light.color * (.15 + diffuse * .70);
                half3 n = abs(normalize(i.normalWS));
                n = pow(n, 4); n /= max(n.x + n.y + n.z, .0001);
                float3 p = i.positionWS * _TextureScale;
                half3 textureColor = SAMPLE_TEXTURE2D(_SurfaceTex, sampler_SurfaceTex, p.zy).rgb * n.x
                    + SAMPLE_TEXTURE2D(_SurfaceTex, sampler_SurfaceTex, p.xz).rgb * n.y
                    + SAMPLE_TEXTURE2D(_SurfaceTex, sampler_SurfaceTex, p.xy).rgb * n.z;
                if (_IsTerrain > .5)
                {
                    float center = 8 + sin(i.positionWS.z * .045 + _PathPhase) * 9;
                    float edgeVariation = sin(i.positionWS.z * .39 + _PathOffset) * .35
                        + sin(i.positionWS.z * .83 + _PathOffset) * .18;
                    float distanceFromPath = abs(i.positionWS.x - center) + edgeVariation;
                    float path = 1 - smoothstep(2.2, 4.4, distanceFromPath);
                    half3 dirt = SAMPLE_TEXTURE2D(_PathTex, sampler_PathTex, p.xz).rgb;
                    textureColor = lerp(textureColor, dirt, path);
                }
                return half4(lerp(_MenuFogColor.rgb, textureColor * illumination, i.fog), 1);
            }
            ENDHLSL
        }
    }
}
