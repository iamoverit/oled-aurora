// Five sheets of emission. All distances are relative to the overlay, not the desktop.
float time : register(c0);
float aspectRatio : register(c1);
float2 variation : register(c2);
float entrance : register(c3);
float departure : register(c4);

float hash(float n)
{
    n = frac(n * 0.1031);
    n *= n + 33.33;
    return frac(n * (n + n));
}

float noise(float n)
{
    float f = frac(n);
    return lerp(hash(floor(n)), hash(floor(n) + 1.0), f * f * (3.0 - 2.0 * f));
}

float4 main(float2 uv : TEXCOORD) : COLOR
{
    // The drift can cross the monitor in either direction. Keep the zenith above it.
    if (variation.x < 0.0) uv.x = 1.0 - uv.x;
    float t = time * 0.44;
    float detail = clamp(aspectRatio, 3.5, 14.0);
    float3 light = 0.0;
    float sweep = sin(uv.x * (6.8 + 0.65 * variation.y) - t + 0.55 * sin(uv.x * 12.0 + t * 0.64));
    float arcDistance = abs(uv.x - (0.5 + 0.13 * variation.y));
    [loop]
    for (int layer = 0; layer < 5; layer++)
    {
        float depth = layer * 0.25;
        float phase = layer * (2.37 + 0.29 * variation.x);
        // Project the rays towards a slowly moving magnetic zenith above the strip.
        float tilt = (uv.x - 0.48 - 0.12 * variation.y - 0.18 * sin(t * 0.53)) * 0.58 + 0.12 * sin(phase + uv.x * 6.0);
        float x = uv.x + (0.45 - uv.y) * tilt / detail;
        float u = x * (9.0 + depth * 4.0) + phase - t * (0.7 + depth * 0.3);
        float wave = sin(u + 0.78 * sin(u * 1.71 + t * 1.47));
        float pleat = u * 3.2 + wave * 2.4 + t * 1.7;
        float ripple = sin(pleat + 0.8 * sin(pleat * 1.57 - t));
        float edge = 0.47 - 0.22 * depth + 0.127 * sweep + 0.132 * wave + 0.053 * ripple;
        // A narrow arc ignites locally, spreads along the folds and opens downwards.
        float ignition = entrance - 0.56 * arcDistance - 0.105 * depth - 0.034 * (1.0 - wave);
        float arc = smoothstep(0.0, 0.22, ignition);
        edge -= 0.11 * (1.0 - smoothstep(0.0, 0.44, ignition));
        // The distant sheets catch the wind first. The hem loosens while
        // individual rays lift towards the zenith at different speeds.
        float delay = 0.16 * uv.x + 0.055 * (1.0 - depth) + 0.03 * (1.0 + wave);
        float lift = smoothstep(0.0, 0.72, departure - delay);
        edge = lerp(edge, -0.12, lift * lift);
        arc *= 1.0 - smoothstep(0.15, 0.83, lift);
        float rise = edge - uv.y;
        float h = max(0.0, rise);

        // Texture travels along the folds. Dim neighbouring rays change together.
        float q = x * detail + 0.036 * wave + 0.012 * ripple + phase;
        float strand = noise(q * 36.0 + 1.8 * t);
        float fine = noise(q * 109.0 - 1.4 * t);
        float sheet = noise(q * 3.5 + 0.75 * t);
        // Fade unresolved filaments towards their mean energy in very short strips.
        float2 footprint = fwidth(q) * float2(36.0, 109.0);
        float2 rays = lerp(float2(strand * strand, fine * fine), 0.31, smoothstep(0.55, 1.65, footprint));
        float flux = 0.12 + dot(rays, float2(0.70, 0.52));
        float ray = exp2(-h * (9.0 - 6.0 * sheet)) * smoothstep(-0.012, 0.041, rise) * flux;
        // Rays climb away from the luminous edge, with the brightest arriving first.
        ray *= smoothstep(0.0, 0.225, ignition - 0.24 * h - 0.045 * (1.0 - strand));
        ray *= 1.0 - smoothstep(0.38 + 0.29 * strand, 1.0, lift);
        float core = exp2(-abs(rise - 0.012) * 65.0);
        float halo = exp2(-abs(rise) * 10.0);
        float strength = 0.5 + 0.5 * sin(u * 1.48 - t + ripple * 0.68);
        float energy = (0.105 + strength * strength * 1.34) * (0.55 + 0.93 * sheet) * exp2(-depth * 2.85);

        float hue = 0.5 + 0.5 * sin(6.7 * x + phase + t * 0.64);
        float3 green = float3(0.04, 1.0, 0.27);
        float3 teal = float3(0.025, 0.57, 1.0);
        float3 base = lerp(green, teal, hue * hue);
        float3 upper = lerp(float3(0.19, 0.32, 1.0), float3(0.86, 0.13, 0.85), hue);
        float3 color = lerp(base, upper, smoothstep(0.065, 0.40, h + 0.23 * depth + 0.29 * lift));
        // Soft lower glow, with a slender pink fringe at the brightest folds.
        float fringe = exp2(-abs(rise + 0.015) * 84.0) * strength * strength;
        light += (color * (ray * 1.86 + halo * 0.33 * arc) + (base + 0.17) * core * arc
            + float3(0.73, 0.10, 0.21) * fringe * 0.52 * arc) * energy;
    }
    // Preserve saturated colour in the overlapping rays and premultiply for WPF.
    float3 rgb = 1.0 - exp2(-light * 2.3);
    return float4(rgb, max(rgb.r, max(rgb.g, rgb.b)));
}
