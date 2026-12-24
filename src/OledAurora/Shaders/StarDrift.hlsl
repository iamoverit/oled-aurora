// A river of starlight and broken dust lanes, viewed through three moving star fields.
float time : register(c0);
float aspectRatio : register(c1);
float2 variation : register(c2);
float entrance : register(c3);
float departure : register(c4);

float cloud(float2 p)
{
    // Interpolate four lattice values together, without a noise texture.
    float2 f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    float cell = dot(floor(p), float2(1.0, 157.0));
    float4 h = frac((cell + float4(0.0, 1.0, 157.0, 158.0)) * 0.1031);
    h *= h + 33.33;
    h = frac(h * h * 2.0);
    float2 row = lerp(h.xz, h.yw, f.x);
    return lerp(row.x, row.y, f.y);
}

float3 stars(float2 p, float pixel, float frequency, float speed, bool flare)
{
    p -= float2(speed, speed * (0.08 + 0.16 * variation.y)) * time;
    const float2x2 rotate = float2x2(0.8, 0.6, -0.6, 0.8);
    p = mul(rotate, p) * frequency;
    float3 h = frac(floor(p).xyx * float3(0.1031, 0.1030, 0.0973));
    h += dot(h, h.yzx + 33.33);
    h = frac((h.xxy + h.yzz) * h.zyx);
    float2 d = frac(p) - 0.5 - (h.xy - 0.5) * (flare ? 0.54 : 0.76);
    float power = h.z * h.z;
    float twinkle = 0.86 + 0.14 * sin(h.x * 17.0 + time * (0.9 + h.y));

    // Broaden subpixel points, fading the densest field in very small previews.
    float radius = max(0.012 + power * (flare ? 0.016 : 0.023), 0.60 * pixel * frequency);
    float r2 = dot(d, d);
    float core = exp2(-r2 / (radius * radius));
    float3 color = lerp(float3(0.47, 0.72, 1.0), float3(1.0, 0.72, 0.51), h.y);
    float3 light = lerp(color, 1.0, 0.64) * core;
    if (flare)
    {
        // Keep the diffraction spikes aligned even though the lattice is rotated.
        d = mul(d, rotate);
        float2 axes = abs(d) / float2(0.09, 0.14);
        float rays = exp2(-2.0 * (axes.x + axes.y) - 96.0 * min(abs(d.x), abs(d.y)));
        light += color * (exp2(-r2 * 175.0) * 0.28 + rays * (1.0 + h.x)) * power * power;
        power *= power;
    }
    float edge = saturate(1.6 - r2 * (flare ? 31.0 : 112.0));
    float visibility = saturate(1.35 - pixel * frequency * (flare ? 2.5 : 4.0));
    // Independent lifetimes let the last stars drift on after the dust clears.
    float spark = saturate(min(4.0 * entrance - 1.56 * h.x, 4.0 * (1.0 - departure) - 1.56 * h.y));
    return light * (0.12 + power) * twinkle * edge * visibility * spark;
}

float4 main(float2 uv : TEXCOORD) : COLOR
{
    if (variation.x < 0.0) uv.x = 1.0 - uv.x;
    float t = time * 0.066;
    float x = uv.x * clamp(aspectRatio, 5.0, 12.0) - t;
    float y = uv.y - 0.28 - 0.15 * sin(x * 1.67 + t * 0.9) - 0.095 * sin(x * 3.28 - t);
    float2 base = float2(x * 1.8, y * 3.2) + float2(9.3, 5.4) + variation;
    float2 eddies = float2(cloud(base + t), cloud(base.yx - t)) - 0.5;
    float2 p = base + eddies * 1.32;
    p = p * 1.7 + 0.53 * float2(cloud(p * 4.1 + t), cloud(p.yx * 4.1));

    // Turn the lattice between octaves to break up parallel bands in the nebula.
    const float2x2 turn = float2x2(1.72, 1.27, -1.27, 1.72);
    float dust = 0.35 * cloud(p);
    p = mul(turn, p);
    dust += 0.24 * cloud(p);
    p = mul(turn, p) * 0.28 + 7.3 * base;
    dust += 0.18 * cloud(p);
    // Let finer octaves recede as the strip narrows to avoid crawling edges.
    // Share their noise code to stay within the ps_3_0 instruction budget.
    float footprint = max(abs(ddx(x)), abs(ddy(y)));
    [loop]
    for (int octave = 0; octave < 2; octave++)
    {
        p = mul(turn, p);
        float fade = saturate(footprint * (50.0 + 46.0 * octave));
        dust += (0.13 - 0.03 * octave) * lerp(cloud(p), 0.5, fade);
    }

    float lane = y + eddies.x * 0.29 + (dust - 0.5) * 0.53;
    float halo = exp2(-y * y * 9.0);
    float cloudBand = exp2(-lane * lane * 24.0);
    float core = exp2(-abs(lane) * 13.0);
    float hot = saturate(0.50 + 0.48 * sin(x * 2.14 + t) + eddies.y);
    float3 cool = float3(0.17, 0.10, 1.0);
    float3 gas = lerp(float3(0.08, 0.49, 1.0), float3(1.0, 0.06, 0.44), hot);
    float3 light = cool * halo * (0.04 + dust * 0.45);
    float density = saturate(2.4 * (dust - 0.29));
    light += gas * cloudBand * (density * density * 3.5);
    light += float3(1.0, 0.64, 0.42) * core * (0.3 + hot) * saturate(0.5 + eddies.y * 1.4);
    // After the first stars, dense knots bloom out into the diffuse outer dust.
    float bloom = entrance - 0.16 - 0.26 * (1.0 - dust) - 0.19 * (1.0 - cloudBand);
    // The diffuse gas disperses downwind, breaking into islands of dense dust.
    float remnant = 0.93 - departure - 0.26 * (1.0 - uv.x) - 0.29 * (1.0 - dust);
    light *= smoothstep(0.0, 0.38, min(bloom, remnant));

    // The band fills the viewport, while stars remain round at every coverage.
    float span = clamp(aspectRatio * 0.40 + 5.0, 5.0, 15.0);
    float2 field = uv * float2(span, span / max(aspectRatio, 0.01)) + variation * float2(2.4, 1.3);
    field.x -= 0.12 * departure * departure;
    float pixel = abs(ddx(field.x));
    light += stars(field + 3.1, pixel, 22.0, 0.019, false) * (0.24 + 1.40 * cloudBand);
    light += stars(field + 5.2, pixel, 9.0, 0.045, false) * (0.60 + 1.5 * halo);
    light += stars(field + 8.3, pixel, 4.6, 0.085, true) * 3.5;

    float3 rgb = 1.0 - exp2(-light * 2.0);
    return float4(rgb, max(rgb.r, max(rgb.g, rgb.b)));
}
