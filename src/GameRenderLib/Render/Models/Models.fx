// DesktopGL. Three packed columns carry the affine world transform.
// Tint is only applied to TeamColor primitives. Construction is shared by every part.
float4x4 ViewProjection;
texture Diffuse;
sampler TextureSampler = sampler_state
{
    Texture = <Diffuse>;
    MinFilter = Linear;
    MagFilter = Linear;
    MipFilter = Linear;
    AddressU = Wrap;
    AddressV = Wrap;
};

struct VertexInput
{
    float4 Position : POSITION0;
    float3 Normal : NORMAL0;
    float4 Tangent : TANGENT0;
    float2 UV : TEXCOORD0;
    float4 ColumnX : TEXCOORD1;
    float4 ColumnY : TEXCOORD2;
    float4 ColumnZ : TEXCOORD3;
    float4 Tint : COLOR0;
    float4 Construction : TEXCOORD4;
};

// Keep both shadow projections and every shading preset on the same cut surface.
// The organic ripple is evaluated relative to the site, independent of camera motion.
float3 ConstructionEdge(float3 world, float4 site)
{
    if (site.y < 0) return float3(world.y + .5, site.yz);
    if (site.y == 0) return float3(1000, 0, 0);
    float distance = site.x - world.y;
    if (site.y == 2)
    {
        float phase = dot(world.xz, float2(.17, .12)) - site.w;
        distance += site.z * (sin(phase + site.x * .21) * 3 + sin(phase * 2.7 - site.x * .1) * 1.6);
    }
    return float3(distance, site.yz);
}

float4 FinishSurface(float3 color, float3 edge)
{
    clip(edge.x);
    if (edge.y < 0)
    {
        float ash = dot(color, float3(.28, .58, .14));
        return float4(lerp(color, ash * float3(.24, .20, .19), edge.z), 1);
    }
    float3 rim = edge.y < 1.5 ? float3(1, .6, .16) :
                 edge.y < 2.5 ? float3(.95, .19, .045) : float3(.14, .94, 1);
    float intensity = saturate(1 - edge.x * .46) * edge.z;
    return float4(lerp(color, rim, intensity), 1);
}

struct VertexOutput
{
    float4 Position : POSITION0;
    float3 UVLight : TEXCOORD0;
    float3 Edge : TEXCOORD1;
    float4 Color : COLOR0;
};

VertexOutput TransformModel(VertexInput input)
{
    VertexOutput output;
    float3 world = float3(dot(input.Position, input.ColumnX),
                          dot(input.Position, input.ColumnY),
                          dot(input.Position, input.ColumnZ));
    float3 normal = normalize(float3(dot(input.Normal, input.ColumnX.xyz),
                                     dot(input.Normal, input.ColumnY.xyz),
                                     dot(input.Normal, input.ColumnZ.xyz)));
    float light = 0.48 + 0.70 * saturate(dot(normal, normalize(float3(-0.5, 1, 0.35))))
                       + 0.18 * saturate(dot(normal, normalize(float3(1, 0.1, -0.5))));
    output.Position = mul(float4(world, 1), ViewProjection);
    output.UVLight = float3(input.UV,light);
    output.Edge = ConstructionEdge(world, input.Construction);
    output.Color = input.Tint;
    return output;
}

// Team atlases already contain colored paint. Replace its hue while retaining
// the authored value variation, neutral scratches and exposed metal.
float3 Paint(float2 uv, float4 tint)
{
    float3 base = tex2D(TextureSampler, uv).rgb;
    float value = max(base.r,max(base.g,base.b));
    float chroma = value - min(base.r,min(base.g,base.b));
    float weight = tint.a * smoothstep(0.03,0.22,chroma);
    return lerp(base, saturate((0.08 + 0.92*tint.rgb) * value * 1.22), weight);
}

float4 ShadeModel(VertexOutput input) : COLOR0
{
    return FinishSurface(Paint(input.UVLight.xy, input.Color) * input.UVLight.z, input.Edge);
}

technique Low
{
    pass Pass0
    {
        VertexShader = compile vs_3_0 TransformModel();
        PixelShader = compile ps_3_0 ShadeModel();
    }
}

float3 PlacementColor;

float4 ShadePreview(VertexOutput input) : COLOR0
{
    float3 lit = Paint(input.UVLight.xy, input.Color) * input.UVLight.z;
    return float4(lerp(lit, PlacementColor, .38) * .55, .55);
}

technique Preview
{
    pass Pass0
    {
        VertexShader = compile vs_3_0 TransformModel();
        PixelShader = compile ps_3_0 ShadePreview();
    }
}

texture NormalMap;
texture MaterialMap;
sampler Normals = sampler_state { Texture = <NormalMap>; MinFilter = Linear; MagFilter = Linear; };
sampler Materials = sampler_state { Texture = <MaterialMap>; MinFilter = Linear; MagFilter = Linear; };

struct Surface
{
    float4 Position : POSITION0;
    float2 UV : TEXCOORD0;
    float3 Normal : TEXCOORD1;
    float4 Tangent : TEXCOORD2;
    float3 World : TEXCOORD3;
    float3 Edge : TEXCOORD4;
    float4 Tint : COLOR0;
};

float3 WorldPoint(VertexInput v)
{
    return float3(dot(v.Position, v.ColumnX), dot(v.Position, v.ColumnY), dot(v.Position, v.ColumnZ));
}

float3 WorldDirection(VertexInput v, float3 direction)
{
    return normalize(float3(dot(direction, v.ColumnX.xyz), dot(direction, v.ColumnY.xyz),
                            dot(direction, v.ColumnZ.xyz)));
}

Surface TransformSurface(VertexInput v)
{
    Surface o;
    o.World = WorldPoint(v);
    o.Edge = ConstructionEdge(o.World, v.Construction);
    o.Position = mul(float4(o.World, 1), ViewProjection);
    o.Normal = WorldDirection(v, v.Normal);
    o.Tangent = float4(WorldDirection(v, v.Tangent.xyz), v.Tangent.w);
    o.UV = v.UV;
    o.Tint = v.Tint;
    return o;
}

// Fit the studio sky and broad reflection cards of the model preview.
// Rough finishes spread the reflected highlights over a wider angle.
float3 Environment(float3 r, float rough)
{
    float3 sky = lerp(float3(0.13,0.135,0.14), float3(0.39,0.46,0.58), smoothstep(-0.4,0.75,r.y));
    float warm = smoothstep(0.72 - 0.4 * rough, 0.96, dot(r, normalize(float3(-0.84,0.6,0.51))));
    float cool = smoothstep(0.81 - 0.4 * rough, 0.985, dot(r, normalize(float3(0.75,0.35,-0.52))));
    float horizon = 1 - smoothstep(0, 0.13 + rough * 0.25, abs(r.y - 0.08));
    return sky + (float3(2.6,2.4,2.1)*warm + float3(1.7,2.1,2.6)*cool + horizon*0.45)
        * (1 - 0.88 * rough);
}

// Schlick Fresnel, GGX distribution and Smith visibility for the key light.
float3 Fresnel(float3 f0, float cosine)
{
    float x = 1 - saturate(cosine);
    return f0 + (1 - f0) * (x*x*x*x*x);
}

float Visibility(float cosine, float k)
{
    return cosine / (cosine * (1 - k) + k);
}

float3 ToLinear(float3 c)
{
    return lerp(c / 12.92, pow(abs((c + 0.055) / 1.055), 2.4), step(0.04045, c));
}

float3 DisplayColor(float3 scene)
{
    // ACES filmic fit followed by the sRGB transfer into the sprite back buffer.
    float3 x = scene * 0.63;
    float3 c = saturate((x * (2.51*x + 0.03)) / (x * (2.43*x + 0.59) + 0.14));
    return lerp(c * 12.92, 1.055 * pow(c, 1.0/2.4) - 0.055, step(0.0031308, c));
}

float4 LightSurface(Surface input, float shadow, float ao)
{
    float3 n = normalize(input.Normal);
    float3 t = normalize(input.Tangent.xyz - n * dot(input.Tangent.xyz, n));
    float3 b = cross(n, t) * input.Tangent.w;
    float3 detail = tex2D(Normals, input.UV).xyz * 2 - 1;
    n = normalize(t * detail.x + b * detail.y + n * detail.z);
    float3 albedo = ToLinear(Paint(input.UV, input.Tint));
    float3 orm = tex2D(Materials, input.UV).rgb;
    float rough = clamp(orm.g, 0.24, 1);
    float metal = orm.b;
    float3 f0 = lerp(float3(0.04,0.04,0.04), albedo, metal);

    float3 v = normalize(float3(0,1,1.41421356));
    float3 l = normalize(float3(-6,13,6));
    float3 h = normalize(l+v);
    float nv = max(0.001, dot(n,v));
    float nl = saturate(dot(n,l));
    float nh = saturate(dot(n,h));
    float a2 = rough*rough*rough*rough;
    float d = nh*nh*(a2-1)+1;
    float k = (rough+1)*(rough+1)*0.125;
    float3 f = Fresnel(f0, dot(v,h));
    float3 specular = a2 * f * Visibility(nv,k) * Visibility(nl,k) / max(0.00001, 4*nv*d*d);
    float3 diffuse = albedo * (1-metal);
    float3 direct = float3(1.22,1.08,0.89) * shadow * ((1-f)*diffuse*nl + specular*0.5);

    float3 bounce = float3(0.29,0.33,0.42) * (0.72 + 0.28*n.y);
    bounce += float3(0.22,0.33,0.48) * saturate(dot(n,normalize(float3(-1,5,-12))));
    bounce += float3(0.20,0.22,0.24) * saturate(dot(n,normalize(float3(7,3,7))));
    float3 reflection = Environment(reflect(-v,n),rough) * Fresnel(f0,nv) * (1 - 0.55*rough);
    float3 light = direct + (bounce * diffuse + reflection) * (ao * orm.r);
    return FinishSurface(DisplayColor(light), input.Edge);
}

float4 ShadeMedium(Surface input) : COLOR0
{
    return LightSurface(input, 1, 1);
}

technique Medium
{
    pass Pass0
    {
        VertexShader = compile vs_3_0 TransformSurface();
        PixelShader = compile ps_3_0 ShadeMedium();
    }
}

// High quality uses the same posed mesh for both depth passes and final lighting.
float4x4 DepthProjection;
float4x4 LightProjection;
float4 DepthMetrics; // camera texel size, world units per pixel, camera depth range
float3 ShadowMetrics; // shadow texel size and maximum footprint in world units
texture LightDepth;
texture CameraDepth;
sampler SunDepth = sampler_state
{
    Texture = <LightDepth>; MinFilter = Point; MagFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};
sampler EyeDepth = sampler_state
{
    Texture = <CameraDepth>; MinFilter = Point; MagFilter = Point;
    AddressU = Clamp; AddressV = Clamp;
};

struct DepthVertex
{
    float4 Position : POSITION0;
    float Depth : TEXCOORD0;
    float Edge : TEXCOORD1;
};

DepthVertex TransformDepth(VertexInput v)
{
    DepthVertex o;
    float3 world = WorldPoint(v);
    o.Position = mul(float4(world,1),DepthProjection);
    o.Edge = ConstructionEdge(world, v.Construction).x;
    o.Depth = o.Position.z;
    return o;
}

float4 WriteDepth(DepthVertex v) : COLOR0
{
    clip(v.Edge);
    return float4(v.Depth,0,0,1);
}

technique Depth
{
    pass Pass0
    {
        VertexShader = compile vs_3_0 TransformDepth();
        PixelShader = compile ps_3_0 WriteDepth();
    }
}

float SunVisibility(float3 world, float3 normal)
{
    float3 pos = world + normal * (ShadowMetrics.z * 0.85);
    float3 p = mul(float4(pos,1),LightProjection).xyz;
    float2 uv = p.xy * float2(0.5,-0.5) + 0.5;
    float2 d = ShadowMetrics.xy * 0.5;
    float4 samples = float4(tex2D(SunDepth,uv-d).r, tex2D(SunDepth,uv+d).r,
                            tex2D(SunDepth,uv+float2(d.x,-d.y)).r, tex2D(SunDepth,uv+float2(-d.x,d.y)).r);
    return 0.18 + 0.205 * dot(step(p.z - 0.00018 * ShadowMetrics.z,samples),float4(1,1,1,1));
}

// Reconstruct the camera-space vector from this fragment to a neighboring
// surface. A flat slope contributes zero, even when it faces away from the eye.
float Occlusion(float3 p, float3 n, float2 offset)
{
    float depth = tex2D(EyeDepth,p.xy + offset * DepthMetrics.xy).r;
    float3 delta = float3(offset * float2(1,-1) * DepthMetrics.z, (p.z-depth)*DepthMetrics.w);
    float distance2 = max(0.0001,dot(delta,delta));
    float angle = dot(delta,n)*rsqrt(distance2);
    return saturate(angle - 0.10) * saturate(1 - distance2/324);
}

float AmbientVisibility(float3 world, float3 normal)
{
    float3 p = mul(float4(world,1),ViewProjection).xyz;
    p.xy = p.xy * float2(0.5,-0.5) + 0.5;
    float3 n = float3(normal.x, 0.816497*normal.y - 0.577350*normal.z,
                      0.577350*normal.y + 0.816497*normal.z);
    float r = clamp(floor(2.5/DepthMetrics.z+0.5),1,12);
    float s = clamp(floor(5.5/DepthMetrics.z+0.5),2,28);
    float occlusion = Occlusion(p,n,float2(r,0)) + Occlusion(p,n,float2(-r,0))
        + Occlusion(p,n,float2(0,r)) + Occlusion(p,n,float2(0,-r))
        + Occlusion(p,n,float2(s,s)) + Occlusion(p,n,float2(-s,-s))
        + Occlusion(p,n,float2(-s,s)) + Occlusion(p,n,float2(s,-s));
    return max(0.30,1 - occlusion * 0.27);
}

float4 ShadeHigh(Surface input) : COLOR0
{
    float3 normal = normalize(input.Normal);
    float visibility = SunVisibility(input.World,normal);
    float ao = AmbientVisibility(input.World,normal);
    return LightSurface(input, visibility * lerp(0.65,1,ao), ao);
}

technique High
{
    pass Pass0
    {
        VertexShader = compile vs_3_0 TransformSurface();
        PixelShader = compile ps_3_0 ShadeHigh();
    }
}
