// 剑宿天幕只合成云层、暗尘和远星。剑星、宿名和界面不进这张着色器。
sampler cloudSampler:register(s0)=sampler_state{MinFilter=Linear;MagFilter=Linear;AddressU=Clamp;AddressV=Clamp;};
texture uNoise;
sampler noiseSampler:register(s1)=sampler_state{Texture=<uNoise>;MinFilter=Linear;MagFilter=Linear;AddressU=Wrap;AddressV=Wrap;};
texture uStars;
sampler starSampler:register(s2)=sampler_state{Texture=<uStars>;MinFilter=Linear;MagFilter=Linear;AddressU=Clamp;AddressV=Clamp;};

float uTime;
float2 uFar;
float2 uNear;
float2 uSize;
float uActivity;
float uDensity;
float uAwake;
float3 uFamily;
float uFamilyMix;
float3 uLine;
float uLineMix;

float4 Nebula(float4 tint:COLOR0,float2 uv:TEXCOORD0):COLOR0
{
    float2 aspect=float2(uSize.x/max(uSize.y,1),1);
    float2 farUv=uv+uFar;
    float2 nearUv=uv+uNear;
    float2 n1=tex2D(noiseSampler,farUv*float2(2.3,1.7)*aspect*0.42+uTime*float2(0.012,-0.007)).rg*2-1;
    float2 n2=tex2D(noiseSampler,nearUv*float2(5.1,3.2)*aspect*0.48+uTime*float2(-0.018,0.012)+n1*0.12).rg*2-1;
    float2 q1=saturate(farUv+(n1*16+n2*4)/max(uSize,1));
    float2 q2=saturate(nearUv+(float2(-n1.y,n1.x)*26+n2*14)/max(uSize,1));
    float4 farC=tex2D(cloudSampler,q1);
    float4 nearC=tex2D(cloudSampler,q2);
    float detail=tex2D(noiseSampler,nearUv*float2(7.2,4.8)+uTime*float2(0.042,-0.027)).r;
    float lane=saturate(farC.g*3.2);
    float act=min(uActivity,1.15);
    float gain=lerp(1,lerp(0.7,1.25,lerp(nearC.a,detail,0.6)),lane*act);
    float3 color=lerp(farC.rgb,nearC.rgb,0.28*lane)*gain*(1-0.19*saturate(uDensity));
    float2 bq=saturate(q1+float2(0.012,0.14)*uAwake);
    float4 fork=tex2D(cloudSampler,bq);
    float forkMask=saturate(fork.g*5-0.55)*saturate(1-lane*1.6)*saturate(1.05-uv.x*1.15)*uAwake;
    color=lerp(color,fork.rgb,forkMask*0.7);
    color=lerp(color,uFamily,saturate(uFamilyMix)*lane);
    color=lerp(color,uLine,saturate(uLineMix)*nearC.a*lane);
    float4 stars=tex2D(starSampler,saturate(uv+uFar*0.35));
    color=lerp(color,stars.rgb,stars.a*(1-0.23*saturate(uDensity))*(1+forkMask*0.35));
    return float4(saturate(color),1)*tint;
}

technique NebulaPass
{
    pass Sky
    {
        PixelShader=compile ps_2_0 Nebula();
    }
}
