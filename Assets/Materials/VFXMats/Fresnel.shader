Shader "Custom/Fresnel"
{
    // The outline on the ball while a bird is close enough to hit it (see FresnelManager), in that player's colour.
    // The surface is pushed out by _OutlineWidth, so the outline also sticks out past the ball as a halo instead of
    // only sitting on its edge, and it pulses gently so it catches the eye.
    Properties
    {
        _RimColor ("Rim Color", Color) = (1,0.6,0.2,1)
        _RimPower ("Rim Power", Range(0.1, 10)) = 1.0
        _RimWidth ("Rim Width", Range(0,1)) = 0.4
        _RimThickness ("Rim Thickness", Range(0,1)) = 0.25
        _Alpha ("Alpha", Range(0,1)) = 0.9
        _OutlineWidth ("Outline Width (world units past the ball)", Range(0, 0.5)) = 0.08
        _PulseSpeed ("Pulse Speed", Range(0, 20)) = 6
        _PulseAmount ("Pulse Amount", Range(0, 1)) = 0.35
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" }
        LOD 100
        Cull Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 normal : TEXCOORD0;
                float3 worldPos : TEXCOORD1;
            };

            fixed4 _RimColor;
            float _RimPower;
            float _RimWidth;
            float _RimThickness;
            float _Alpha;
            float _OutlineWidth;
            float _PulseSpeed;
            float _PulseAmount;

            // 0 to 1 and back, over and over
            float Pulse()
            {
                return 0.5 + 0.5 * sin(_Time.y * _PulseSpeed);
            }

            v2f vert(appdata v)
            {
                v2f o;
                float3 worldNormal = UnityObjectToWorldNormal(v.normal);
                float3 worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;

                // Grow past the ball, breathing in and out a little with the pulse
                float width = _OutlineWidth * (1.0 + _PulseAmount * (Pulse() - 0.5));
                worldPos += worldNormal * width;

                o.pos = UnityWorldToClipPos(worldPos);
                o.worldPos = worldPos;
                o.normal = worldNormal;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float3 viewDir = normalize(_WorldSpaceCameraPos - i.worldPos);
                float ndotv = 1.0 - saturate(dot(normalize(i.normal), viewDir));
                float rim = pow(ndotv, _RimPower);
                // Use step for a hard edge, _RimWidth = where rim starts, _RimThickness = thickness of the outline
                float rimMask = step(_RimWidth, rim) - step(_RimWidth + _RimThickness, rim);

                // Brightens and dims with the pulse, never dropping below (1 - _PulseAmount) of full strength
                float strength = 1.0 - _PulseAmount * (1.0 - Pulse());
                fixed4 col = fixed4(_RimColor.rgb, saturate(_Alpha * strength) * rimMask);
                return col;
            }
            ENDCG
        }
    }
    FallBack "Diffuse"
}
