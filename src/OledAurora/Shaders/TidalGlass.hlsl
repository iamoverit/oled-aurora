// A shallow sea seen from below. The viewport mask and fade are applied by WPF.
float time : register(c0);
float aspectRatio : register(c1);
float2 variation : register(c2);
float entrance : register(c3);
float departure : register(c4);

// Three crossing swells bend light along their wave normals. Where the
// determinant of the resulting refraction map vanishes, light concentrates
// into a thin caustic. Distort the coordinates first to break up the lattice.
float caustic(float2 p, float t)
{
    float2 tide = sin(float2(dot(p, float2(0.31, 0.18)), dot(p, float2(-0.16, 0.43)))
                    + t * float2(0.52, -0.43));
    p += 1.75 * tide + 0.36 * sin(p.yx * 1.43 + tide + float2(-t, t));
    float3 wave = cos(float3(p.x, dot(p, float2(0.50, 0.866)), dot(p, float2(-0.50, 0.866)))
                    + t * float3(0.87, -0.67, 1.04));
    wave *= float3(0.89, 0.95, 0.82);
    float det = 1.0 + dot(wave, 1.0) + 0.75 * dot(wave, wave.yzx);

    // Filter both the main caustic and the finer ripples over the pixel footprint.
    float fine = sin(dot(p, float2(1.28, 0.88)) - t) + sin(dot(p, float2(-0.45, 1.62)) + t) + wave.y;
    float2 fold = float2(det, fine);
    float2 width = float2(0.066, 0.14) + 0.44 * fwidth(fold);
    float2 focus = exp2(-abs(fold) / width) / width;
    return dot(focus, float2(0.066, 0.047)) + 0.27 * exp2(-abs(det) * 3.4);
}

// Suspended flecks drifting through the light, with subpixel coverage
// attenuated in a short viewport or in the settings preview.
float motes(float2 p, float t)
{
    p += float2(0.24 * t + 0.18 * sin(0.93 * t + p.y * 0.57), 0.39 * t);
    float3 cell = frac(floor(p).xyx * float3(0.1031, 0.1030, 0.0973));
    cell += dot(cell, cell.yzx + 31.32);
    float3 seed = frac((cell.xxy + cell.yzz) * cell.zyx);
    float2 center = 0.16 + 0.68 * seed.xy;
    float2 delta = frac(p) - center;
    float radius = 0.006 + 0.052 * seed.z * seed.z * seed.z;
    float area = radius * radius;
    float footprint = max(abs(ddx(p.x)), abs(ddy(p.y)));
    float spread = area + 0.35 * footprint * footprint;
    float r2 = dot(delta, delta) / spread;
    return (area / spread) * (exp2(-r2) + 0.12 * exp2(-0.12 * r2));
}

float4 main(float2 uv : TEXCOORD) : COLOR
{
    if (variation.x < 0.0) uv.x = 1.0 - uv.x;
    float t = time;
    float width = clamp(aspectRatio, 3.0, 15.0);
    float x = (uv.x - 0.5) * width + variation.x;
    float y = uv.y;

    // Trace a fan of shafts back to their moving openings in the surface.
    float lean = 0.53 + 0.17 * variation.y + 0.08 * sin(0.46 * t);
    float u = (x + y * lean) / (1.0 + 0.08 * y);
    float swell = sin(2.37 * u - 0.62 * t + 1.2 * sin(1.24 * u + 0.47 * t));
    float window = 0.50 + 0.35 * swell + 0.15 * sin(4.22 * u + 0.25 * t);
    float q = u + 0.044 * sin(7.1 * u + 0.45 * t) + 0.025 * sin(12.1 * u - 0.61 * t);
    float shafts = 0.50 + 0.24 * sin(17.3 * q - 0.82 * t) + 0.16 * sin(28.3 * q + 1.14 * t)
                  + 0.10 * sin(61.0 * q - 1.30 * t);
    float glints = sin(110.0 * q + 1.4 * t);
    float sun = (0.18 + 0.82 * window) * (0.04 + 2.86 * shafts * shafts)
              * (1.0 + 0.12 * glints * (1.0 - y));

    // Foreshorten the overhead ripples as the view approaches the horizon.
    float ripple = 0.028 * sin(4.4 * x + 0.91 * t + 0.74 * swell);
    float2 p = float2(x * 15.0, (y + ripple) * 54.0) / (1.0 + y * 0.41);
    float lace = caustic(p + 3.0 * variation.yx, t);
    float surface = exp2(-y * (7.3 - 1.7 * swell));

    // Ripples catch the light first. The brightest shafts reach deeper before
    // the surrounding water fills with scattered light.
    float opening = entrance - 0.16 * (1.0 - window);
    float shimmer = smoothstep(0.0, 0.17, opening - 0.52 * y);
    float penetration = smoothstep(0.0, 0.24, opening - 0.07 * (1.0 - shafts) - 0.49 * y);
    float scatter = smoothstep(0.0, 0.42, opening - 0.41 * y);
    // A passing wave shadows the slanted shafts. The deep water darkens
    // first, leaving broken reflections on the sunlit crests.
    float across = saturate((u - variation.x) / width + 0.5);
    float shadow = departure - 0.41 * across - 0.12 * window - 0.06 * shafts - 0.09 * (1.0 - y);
    penetration *= 1.0 - smoothstep(0.0, 0.21, shadow);
    scatter *= 1.0 - smoothstep(0.0, 0.31, shadow);
    shimmer *= 1.0 - smoothstep(0.10, 0.315, shadow);
    float3 light = lerp(float3(0.018, 0.12, 1.32), float3(0.010, 1.36, 0.93), window)
                 * (0.44 + surface) * scatter;
    float3 beam = lerp(float3(0.045, 1.24, 2.48), float3(0.54, 2.55, 1.57), window * window);
    light += beam * sun * exp2(-y * 1.78) * penetration;
    light += float3(0.54, 0.66, 0.26) * sun * sun * surface * shimmer;
    light += float3(1.72, 3.82, 2.87) * lace * (0.73 + 1.31 * sun) * surface * shimmer;

    float2 water = float2(x, y);
    float dust = motes(water * 8.0, t) + 0.75 * motes(water * 14.5 + 9.7, t * 0.74);
    light += float3(1.35, 2.20, 2.55) * dust * (0.08 + sun) * penetration;

    float3 rgb = 1.0 - exp2(-light);
    return float4(rgb, max(rgb.r, max(rgb.g, rgb.b)));
}
