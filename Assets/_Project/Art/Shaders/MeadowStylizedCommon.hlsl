#ifndef XIANXIA_MEADOW_STYLIZED_COMMON_INCLUDED
#define XIANXIA_MEADOW_STYLIZED_COMMON_INCLUDED

// Shared painterly meadow colors & drifting cumulus cloud shadows (outside UnityPerMaterial).
float4 _MeadowRootColor;
float4 _MeadowMidColor;
float4 _MeadowTipColor;
float4 _MeadowPatchColor;
float4 _MeadowCloudShadowColor;
float4 _MeadowWaveTintColor;
float4 _MeadowCloudParams; // xy = driftVelXZ, z = cloudScale, w = cloudShadowStrength
float _MeadowSeasonSnow;
float _MeadowGlobalsReady;

float MeadowHash21(float2 p)
{
    p = frac(p * float2(127.1, 311.7));
    p += dot(p, p + 34.53);
    return frac(p.x * p.y);
}

float MeadowNoise(float2 p)
{
    float2 i = floor(p);
    float2 f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    float a = MeadowHash21(i);
    float b = MeadowHash21(i + float2(1.0, 0.0));
    float c = MeadowHash21(i + float2(0.0, 1.0));
    float d = MeadowHash21(i + float2(1.0, 1.0));
    return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
}

void GetMeadowColors(
    out half3 rootCol, out half3 midCol, out half3 patchCol,
    out half3 tipCol, out half3 cloudCol, out half3 waveCol,
    out float2 cloudVel, out float cloudScale, out float cloudStr)
{
    if (_MeadowGlobalsReady > 0.5)
    {
        rootCol = _MeadowRootColor.rgb;
        midCol = _MeadowMidColor.rgb;
        patchCol = _MeadowPatchColor.rgb;
        tipCol = _MeadowTipColor.rgb;
        cloudCol = _MeadowCloudShadowColor.rgb;
        waveCol = _MeadowWaveTintColor.rgb;
        cloudVel = _MeadowCloudParams.xy;
        cloudScale = max(_MeadowCloudParams.z, 0.005);
        cloudStr = saturate(_MeadowCloudParams.w);
    }
    else
    {
        // Linear-space rich Song-dynasty emerald spring defaults.
        rootCol  = half3(0.015, 0.092, 0.032);
        midCol   = half3(0.045, 0.220, 0.036);
        patchCol = half3(0.155, 0.440, 0.045);
        tipCol   = half3(0.365, 0.700, 0.078);
        cloudCol = half3(0.009, 0.062, 0.046);
        waveCol  = half3(0.715, 0.905, 0.190);
        cloudVel = float2(1.4, 0.65);
        cloudScale = 0.022;
        cloudStr = 0.68;
    }
}

float SampleMeadowCloudSun(float2 worldXZ, float timeSec, float2 cloudVel, float cloudScale)
{
    float2 uv1 = (worldXZ - cloudVel * timeSec) * cloudScale;
    float2 uv2 = (worldXZ - cloudVel * timeSec * 0.72) * (cloudScale * 2.15) + float2(7.3, -4.1);
    float fbm = MeadowNoise(uv1) * 0.68 + MeadowNoise(uv2) * 0.32;
    return smoothstep(0.28, 0.74, fbm);
}

half3 SampleMeadowGroundAlbedo(float2 worldXZ, float timeSec, out float outCloudSun)
{
    half3 rootCol, midCol, patchCol, tipCol, cloudCol, waveCol;
    float2 cloudVel; float cloudScale, cloudStr;
    GetMeadowColors(rootCol, midCol, patchCol, tipCol, cloudCol, waveCol, cloudVel, cloudScale, cloudStr);
    outCloudSun = SampleMeadowCloudSun(worldXZ, timeSec, cloudVel, cloudScale);

    float macro = MeadowNoise(worldXZ * 0.032 + float2(2.1, 5.4));
    float fine = MeadowNoise(worldXZ * 0.13 - float2(1.7, 3.2));
    half3 baseCol = lerp(rootCol, midCol, smoothstep(0.18, 0.66, fine));
    baseCol = lerp(baseCol, patchCol, smoothstep(0.40, 0.85, macro) * 0.78);
    return lerp(cloudCol, baseCol, lerp(1.0 - cloudStr, 1.0, outCloudSun));
}

half3 SampleMeadowBladeAlbedo(float2 worldXZ, float height01, float bladeSeed, float gustWave, float timeSec, out float outCloudSun)
{
    half3 rootCol, midCol, patchCol, tipCol, cloudCol, waveCol;
    float2 cloudVel; float cloudScale, cloudStr;
    GetMeadowColors(rootCol, midCol, patchCol, tipCol, cloudCol, waveCol, cloudVel, cloudScale, cloudStr);
    half3 groundCol = SampleMeadowGroundAlbedo(worldXZ, timeSec, outCloudSun);

    float macro = MeadowNoise(worldXZ * 0.032 + float2(2.1, 5.4));
    half3 upperCol = lerp(midCol, patchCol, smoothstep(0.32, 0.82, macro));
    upperCol = lerp(upperCol, tipCol, smoothstep(0.35, 1.0, height01));
    upperCol *= lerp(0.90, 1.12, bladeSeed);
    upperCol = lerp(cloudCol * 1.15, upperCol, lerp(1.0 - cloudStr * 0.92, 1.0, outCloudSun));

    half3 col = lerp(groundCol, upperCol, smoothstep(0.04, 0.88, height01));
    col += waveCol * (gustWave * outCloudSun * height01 * 0.36);
    return col;
}

#endif
