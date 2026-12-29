// SpriteBatch supplies the vertex transform and the interpolated control map in slot zero.
sampler Surface : register(s0);
texture Materials;
sampler Sheet = sampler_state
{
    Texture = <Materials>; MinFilter = Linear; MagFilter = Linear; MipFilter = Linear;
    AddressU = Clamp; AddressV = Clamp;
};
texture Features;
sampler Detail = sampler_state
{
    Texture = <Features>; MinFilter = Linear; MagFilter = Linear;
    AddressU = Clamp; AddressV = Clamp;
};
texture Grain;
sampler Noise = sampler_state
{
    Texture = <Grain>; MinFilter = Linear; MagFilter = Linear;
    AddressU = Wrap; AddressV = Wrap;
};
float3 MaterialMeans[4];
float2 Dimensions;
float3 Shallow;
float Time;
float Extra;
float Sharpness;

// Three overlapping samples share a triangular lattice in world space.
// A vertex keeps the same material offset in every triangle that touches it.
struct Patches
{
    float2 first;
    float2 second;
    float2 third;
    float3 weights;
};

static const float LatticeScale = 3.6;

// Sample a different interior region per vertex. The displacement of a
// contributing vertex is at most one lattice step, leaving a mip border.
float2 PatchUV(float2 tile, float2 vertex)
{
    float2 center = float2(vertex.x + vertex.y*.5, vertex.y*.8660254) / LatticeScale;
    float2 jitter = tex2D(Noise, (vertex + .5) / 128).ba - .5;
    return .25 + .454 * (tile - center + jitter*.44);
}

// Barycentric weights vanish at each opposite edge. Squaring softens the transition.
Patches GetPatches(float2 tile)
{
    float2 grid = float2(tile.x - tile.y * .57735, tile.y * 1.1547) * LatticeScale;
    float2 origin = floor(grid);
    float2 f = frac(grid);
    float upper = step(1, f.x + f.y);
    float2 corner = lerp(f, 1-f, upper);
    float3 weights = float3(1-corner.x-corner.y, corner.x, corner.y);

    Patches result;
    result.first = PatchUV(tile, origin + upper);
    result.second = PatchUV(tile, origin + float2(1-upper, upper));
    result.third = PatchUV(tile, origin + float2(upper, 1-upper));
    weights *= weights;
    result.weights = weights / dot(weights, float3(1,1,1));
    return result;
}

// Use the continuous material coordinates for mip selection across triangle edges.
float3 Blend(Patches patches, float2 dx, float2 dy, float2 quadrant, float3 mean)
{
    float4 a = tex2Dgrad(Sheet, patches.first + quadrant, dx, dy);
    float4 b = tex2Dgrad(Sheet, patches.second + quadrant, dx, dy);
    float4 c = tex2Dgrad(Sheet, patches.third + quadrant, dx, dy);

    // Keep distinct stones and grass blades through the overlap. Zero edge weights stay zero.
    float3 detail = float3(a.a, b.a, c.a) - 128.0/255.0;
    float3 weights = patches.weights * (1 + Sharpness*.36*saturate(abs(detail)*12));
    weights /= dot(weights, float3(1,1,1));
    float3 blended = weights.x*a.rgb + weights.y*b.rgb + weights.z*c.rgb;

    // Restore contrast, then apply a bounded unsharp mask to luminance only.
    float3 color = mean + (blended-mean) * rsqrt(dot(weights, weights));
    float sharpen = clamp(dot(weights,detail), -.09, .09);
    return color + Sharpness*.22*sharpen;
}

float3 Material(Patches patches, float2 tile, float2 quadrant, float3 mean)
{
    // A slightly smaller footprint selects finer mips while retaining trilinear filtering.
    float footprint = .454 * (1 - .18*Sharpness);
    return Blend(patches, ddx(tile)*footprint, ddy(tile)*footprint, quadrant, mean);
}

// Take derivatives before branching so shores use the same mip levels as open water.
float3 Water(float2 tile, float coverage)
{
    float2 dx = ddx(tile)*.454;
    float2 dy = ddy(tile)*.454;
    if (coverage <= 0) return 0;
    return Blend(GetPatches(tile), dx, dy, float2(.5,.5), MaterialMeans[3]);
}

// Bend the broad colour fields gently to avoid aligned bands of light and dark soil.
float2 GroundNoise(float2 p, float scale)
{
    float2 drift = tex2D(Noise, p * .0011).ba - .5;
    return tex2D(Noise, p * scale + drift * .014).rg - .5;
}

texture SceneryAtlas;
sampler Ledge = sampler_state
{
    Texture = <SceneryAtlas>; MinFilter = Linear; MagFilter = Linear; MipFilter = Linear;
    AddressU = Clamp; AddressV = Clamp;
};

// B carries the bridge axis only on road cells. Cliffs use it for the north/south component.
float BridgeAxis(float2 p)
{
    float4 center = tex2D(Detail,(floor(p)+.5)/Dimensions);
    return center.b * (1-center.g);
}

// A south-facing escarpment exposes the whole wall. On the far side the upper
// ground hides the wall, leaving only a broken lip and its shadow on the low side.
float3 Cliff(float3 soil, float3 base, float3 second, float2 uv, float4 detail,
             float2 large, float2 medium, float2 fine, float3 kind)
{
    float desert = kind.x;
    float grass = kind.y;
    float city = kind.z;
    float natural = 1 - desert - grass - city;
    float2 p = uv * Dimensions;
    // Ordinary ground contributes neutral red and zero blue to the filtered control sample.
    float2 downhill = (detail.rb - (128./255.)*float2(1,detail.g))*(255./127.) / max(.08,detail.g);
    downhill = clamp(downhill,-1,1);
    float2 offset = downhill*.47/Dimensions;
    float high = tex2D(Detail,uv-offset).g;
    float low = tex2D(Detail,uv+offset).g;
    float front = smoothstep(.06,.98,downhill.y);
    float side = saturate(1-abs(downhill.y));
    float2 crag = tex2D(Noise,p*float2(.052,.019)).rg-.5;
    float rough = (crag.y*.26+medium.x*.19+fine.y*.091+large.y*.12)*(1-city*.96);
    float face = detail.g + rough - grass*.08;
    float foot = smoothstep(.31,.48,face);
    float crest = low + rough - .23 - .29*side;
    float wall = foot * lerp(1-smoothstep(-.09,.09,crest),1,front);
    float lip = (1-smoothstep(.02,.17-city*.10,abs(crest)))*foot;
    float rim = (1-smoothstep(.024,.18-city*.12,abs(face-.42))) * smoothstep(.0,.54,low-high);
    rim = lerp(lip,rim,front);
    float shadow = saturate(high-low)*saturate(detail.g*4);

    // Keep the baked rock grain and light the faces from the upper right.
    float lit = saturate(.50+.31*downhill.x-.15*downhill.y+crag.x*.44);
    float relief = saturate(.43+.23*downhill.x-.12*downhill.y+crag.x*.65+medium.y*.42+fine.x*.21);
    float3 rock = second * (desert*float3(.96,.85,.66) + grass*float3(.88,.9,.82) + city*.83 + natural);
    rock = lerp(rock,base,.43*desert);
    rock *= .22 + 1.15*relief*relief;
    rock += grass*float3(.21,.19,.15)*smoothstep(.74,1,relief);
    rock = lerp(rock,second*(.24+.52*relief+.24*(1-high)),city);
    float column = p.x*.32 + p.y*.089 + large.x*.076 + medium.x*.012 + crag.x*.037;
    float row = .254 + .068*(high-low) + (crag.y*.053 + medium.y*.022)*(1-city);
    float2 strata = float2(.086 + .326*abs(frac(column*.5)*2-1),clamp(row,.224,.299));
    float3 stone = tex2Dbias(Ledge, float4(strata, 0, -.25*Sharpness)).rgb;
    stone *= (.59+1.24*lit) * (1+fine.y*.22);
    rock = lerp(rock,stone,.55-.30*city-.11*desert+.23*natural);
    rock *= 1-city*.36*(1-smoothstep(.006,.035,frac(p.x*.96)));
    // The foreshortened side and rear slopes still occupy blocked ground. Blend
    // exposed stone into the upper shelf, without repeating the vertical strata.
    float shelf = smoothstep(.24,.91,detail.g+rough)*(1-front);
    float3 gravel = lerp(second, float3(.46,.395,.30), .39*grass);
    gravel = lerp(gravel,base*.76,.35*natural);
    soil = lerp(soil,gravel*(.88+.52*crag.y+.41*medium.x+.34*fine.x),shelf*.62);
    soil *= 1-.52*shadow;
    soil = lerp(soil,rock*(1-.33*shadow),wall);
    return soil + rim*(.44 + .32*city - .15*natural + fine.x*.27)*lerp(base,float3(.63,.53,.38),grass);
}

float4 Landscape(float2 uv : TEXCOORD0) : COLOR0
{
    float2 p = uv * Dimensions;
    float4 cell = tex2D(Surface, uv);
    float4 detail = tex2D(Detail, uv);
    float2 large = GroundNoise(p, .0041);
    float2 medium = tex2D(Noise, p * .025).rg - .5;
    float2 fine = tex2D(Noise, p * .207).rg - .5;
    float edge = medium.x * .17 + fine.x * .08;
    float2 tile = p * .196 + large*.062 + medium*.006;
    Patches ground = GetPatches(tile);
    float3 sand = Material(ground, tile, float2(0,0), MaterialMeans[0]);
    float3 dirt = Material(ground, tile, float2(.5,0), MaterialMeans[1]);
    float3 asphalt = Material(ground, tile, float2(0,.5), MaterialMeans[2]);
    float patches = saturate(.28 + large.x + .46 * large.y + edge + (cell.a-detail.g)*.88);
    float3 soil = lerp(sand,dirt, smoothstep(.18,.94,patches)*.88);
    soil *= .99 + large.y*.17 + medium.y*.052;
    soil *= 1 + (detail.r-.502)*.72*(1-saturate(detail.g*3));
    // Keep rubble, the no-build apron, footpaths and tunnel mouths distinct from open land.
    float mark = detail.a;
    soil *= 1 - .34*smoothstep(.35,.76,mark+edge*.35) - .22*smoothstep(.81,1,mark);
    soil *= 1 - .1*smoothstep(.07,.22,mark);

    float shore = cell.g + (edge + large.y*.19);
    float2 flow = float2(.019,.007)*Time;
    float3 water = Water(p*float2(.18,.26) + large*.051 + flow, cell.g);
    float3 ripples = Water(p*float2(.255,.39) - flow*.79, cell.g * Extra);
    water = lerp(water,ripples,.32*Extra);
    float3 wet = lerp(dirt, float3(.19,.16,.12), .43);
    float3 shallows = lerp(water, Shallow, .68 + medium.y*.23);
    float3 river = lerp(shallows, water, smoothstep(.15,.83,cell.b)) * (1.13-.29*cell.b);
    float foam = 1-smoothstep(.002,.047,abs(shore-.545));
    river = lerp(river, float3(.92,.97,.85), foam*(.5+.62*fine.y));
    soil = lerp(soil,wet,smoothstep(.2,.48,shore));
    soil = lerp(soil,river,smoothstep(.46,.52,shore));

    float road = cell.r + edge*.25;
    float2 dx = float2(1/Dimensions.x,0);
    float2 dy = float2(0,1/Dimensions.y);
    float2 westEast = float2(tex2D(Surface,uv-dx).r,tex2D(Surface,uv+dx).r);
    float2 northSouth = float2(tex2D(Surface,uv-dy).r,tex2D(Surface,uv+dy).r);
    float horizontal = step(.75, min(westEast.x,westEast.y)) * (1-step(.63,max(northSouth.x,northSouth.y)));
    float vertical = step(.75, min(northSouth.x,northSouth.y)) * (1-step(.63,max(westEast.x,westEast.y)));
    float along = horizontal > 0 ? p.x : p.y;
    float across = horizontal > 0 ? p.y : p.x;
    float width = max(.024, fwidth(p.x)*.56);
    float stripe = 1-smoothstep(width*.45,width*1.4,abs(frac(across+.5)-.5));
    float lane = saturate(horizontal+vertical)*step(frac(along*.82),.6)*stripe;
    float wear = saturate(.65 + .52*fine.y + .46*medium.x);
    float continuous = max(min(westEast.x,westEast.y),min(northSouth.x,northSouth.y));
    float side = (1-smoothstep(.009,.036,abs(road-.608))) * smoothstep(.14,.46,continuous);
    asphalt *= 1-.12*Extra*(1-smoothstep(.02,.07,abs(abs(road-.81)-.09)));
    asphalt = lerp(asphalt,float3(.91,.83,.68),side*wear);
    asphalt = lerp(asphalt,float3(.98,.72,.24),lane*wear);
    float bridge = BridgeAxis(p);
    if (bridge > .1)
    {
        float plank = frac((bridge > .7 ? p.y : p.x)*5);
        asphalt = lerp(asphalt,float3(.35,.34,.31),.35)*(.72+.28*step(.08,plank));
        asphalt = lerp(asphalt,float3(.95,.68,.18),step(.23,plank)*(1-smoothstep(.53,.69,road)));
    }
    soil = lerp(soil,dirt,smoothstep(.20,.39,road)*.72);
    soil = lerp(soil,asphalt,smoothstep(.385,.515,road));
    return float4(Cliff(soil,sand,dirt,uv,detail,large,medium,fine,float3(0,0,0)),1);
}

technique Ground
{
    pass Pass0 { PixelShader = compile ps_3_0 Landscape(); }
}

// One-hot selection of ochre desert, olive grassland or ruined city.
float3 LandscapeKind;
// Keep the fine grain visible at play scale without magnifying individual stones at high zoom.
float4 ClassicLandscape(float2 uv : TEXCOORD0) : COLOR0
{
    float desert = LandscapeKind.x;
    float grass = LandscapeKind.y;
    float city = LandscapeKind.z;
    float2 p = uv * Dimensions;
    float4 cell = tex2D(Surface, uv);
    float4 detail = tex2D(Detail, uv);
    float2 large = GroundNoise(p, .0031);
    float2 medium = tex2D(Noise, p * .033).rg - .5;
    float2 fine = tex2D(Noise, p * .231).rg - .5;
    float edge = medium.x*.19 + fine.x*.14;
    float2 tile = p * (.207 + desert*.071) + (large*.109 + medium*.006)*(1-city);
    Patches ground = GetPatches(tile);
    float3 base = Material(ground, tile, float2(0,0), MaterialMeans[0]);
    float3 second = Material(ground, tile, float2(.5,0), MaterialMeans[1]);
    float patches = smoothstep(.1,.94,.18 + large.x + .46*large.y + edge + (cell.a-detail.g)*.57);
    float3 soil = lerp(base,second,.14 + .62*patches);
    soil *= desert*float3(.88,1.04,1.14) + grass*float3(1.02,1.18,1.26) + city*float3(.93,.95,.93);
    soil *= 1 + .21*large.y + .073*medium.y + fine.y*.16;
    soil *= 1 + (detail.r-.502)*.68*(1-saturate(detail.g*3)) - .36*smoothstep(.35,.91,detail.a);

    // Dark worn streets and unmarked, softly rutted dirt tracks.
    float road = cell.r + edge*(1+city*.59);
    float2 dx = float2(1/Dimensions.x,0);
    float2 dyRoad = float2(0,1/Dimensions.y);
    float2 across = float2(tex2D(Surface,uv-dx).r,tex2D(Surface,uv+dx).r);
    float2 along = float2(tex2D(Surface,uv-dyRoad).r,tex2D(Surface,uv+dyRoad).r);
    float span = max(min(across.x,across.y),min(along.x,along.y));
    float3 track = Material(ground, tile, float2(0,.5), MaterialMeans[2]);
    track *= desert*float3(.81,.91,1.13) + grass*float3(.91,.92,.78) + city*.96;
    track *= 1 + .1*medium.y + .12*large.x - .14*(1-smoothstep(.03,.16,abs(road-.81)));
    float coverage = smoothstep(.23+city*.16,.82-city*.24,road);
    coverage *= 1 - city*(1-smoothstep(.04,.44,span))*(.32-.46*medium.x);
    float kerb = (1-smoothstep(.014,.049,abs(road-.395)))*city*span;
    soil = lerp(soil,track,coverage) * (1+.40*kerb);
    float bridge = BridgeAxis(p);
    float deck = max(city*(1-smoothstep(.03,.16,abs(detail.a-.263))),step(.1,bridge));
    float axisDeck = min(across.x,across.y)>min(along.x,along.y) ? p.x : p.y;
    soil *= 1-.24*deck*coverage*(1-smoothstep(.016,.052,frac(axisDeck*3)));
    float rail = deck*(1-smoothstep(.043,.16,abs(cell.r-.72)));
    soil = lerp(soil,float3(.56,.45,.32)*(.64+.36*step(.13,frac(axisDeck*2))),rail);

    // Silt-coloured water and soft banks without a bright foam outline.
    float shore = cell.g + (edge+large.y*.13)*(1-city*.93);
    float2 flow = float2(.009,.003)*Time;
    float3 water = Water(p*float2(.18,.26) + large*.051 + flow, cell.g);
    water *= desert*float3(.82,.97,1.41) + grass*float3(1.21,1.39,1.58) + city*float3(1.04,1.39,1.43);
    water = lerp(Shallow,water,.29 + .71*smoothstep(.13,.91,cell.b));
    water *= .96 + .09*medium.y + .09*fine.y + .14*large.x;
    soil *= 1-.27*smoothstep(.13,.51,shore);
    soil = lerp(soil,water,smoothstep(.34+city*.1,.59-city*.1,shore));

    return float4(Cliff(soil,base,second,uv,detail,large,medium,fine,LandscapeKind),1);
}

technique Classic
{
    pass Pass0 { PixelShader = compile ps_3_0 ClassicLandscape(); }
}
