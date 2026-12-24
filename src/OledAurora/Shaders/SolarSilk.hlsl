// Luminous threads on twisting, translucent sheets of silk.
float time : register(c0);
float aspectRatio : register(c1);
float2 variation : register(c2);
float entrance : register(c3);
float departure : register(c4);

float4 main(float2 uv : TEXCOORD) : COLOR
{
    if (variation.x < 0.0) uv.x = 1.0 - uv.x;
    float t = time * 0.43;
    float3 light = 0.0;
    float width = clamp(aspectRatio, 3.0, 12.0);
    float x = uv.x + 0.37 / width * sin(uv.y * 4.0 - t * 0.53 + uv.x * 7.0);
    float y = uv.y + 0.153 * sin(7.5 * x + 0.8 * sin(4.0 * uv.x + t) - 0.97 * t);
    float pull = lerp(departure, smoothstep(0.0, 1.0, departure), 0.38);
    [loop]
    for (int i = 0; i < 3; i++)
    {
        float phase = i * (2.45 + 0.37 * variation.x);
        float shift = (i == 1 ? -0.07 : 0.07) * pull * pull;
        float u = (x - shift) * (7.5 + 2.3 * i) - t * (0.79 - 0.21 * i) + phase;
        float bend = sin(u + 0.57 * sin(1.38 * u + 1.6 * t));
        float spin = sin(1.32 * u + 0.82 * sin(2.2 * u - 0.6 * t) + (1.1 + 0.12 * variation.y) * t);
        float axis = 0.357 + bend * 0.166 + 0.043 * sin(u * 3.1 + t);
        float span = sqrt(0.0016 + (0.047 + 0.009 * variation.x) * spin * spin);

        // Thin leading threads enter from opposite edges. Each weave fans out
        // behind its tip as it crosses the opposing ribbon.
        float fromEdge = i == 1 ? 1.0 - uv.x : uv.x;
        float travel = lerp(entrance, smoothstep(0.0, 1.0, entrance), 0.28);
        float trail = travel * 1.34 - fromEdge - 0.055 * i;
        // The trailing ends follow the original direction across the screen.
        // Draw the cloth into a curled gold thread as it slips past each fold.
        float tail = fromEdge + 0.33 + 0.065 * i - 1.47 * pull;
        float gather = smoothstep(0.0, 0.33, tail);
        float unfurl = smoothstep(0.0, 0.225, trail) * gather;
        float tip = smoothstep(0.0, 0.10, trail) * smoothstep(0.0, 0.13, tail);
        span *= 0.045 + 0.955 * unfurl;
        axis += 0.05 * (1.0 - unfurl) * sin(2.0 * u + phase);
        axis -= (1.0 - gather) * (0.065 + 0.042 * cos(3.0 * u));
        float d = (y - axis) / span;
        // Suppress the weave where the projected gap between fibres is subpixel.
        float footprint = fwidth(d);
        float side = clamp(d, -1.0, 1.0);
        float shade = 0.5 + 0.5 * cos(u * 1.8 + side * 1.47 + t * 0.53);
        float face = saturate(1.0 - d * d);
        float rim = abs(abs(y - axis) - span);
        float edge = exp2(-rim * 155.0);
        float hem = exp2(-abs(abs(y - axis) - 0.91 * span) * 114.0);
        float grain = cos(40.0 * side + 2.0 * shade + 1.4 * sin(13.0 * side + u));
        float fiber = pow(0.5 + 0.5 * grain, 3.0) * saturate(1.0 - 12.0 * footprint);
        float highlight = exp2(-abs(d - 0.44 * bend) * 5.3);
        float glint = exp2(-abs(y - axis) * 23.0) * (1.0 - spin * spin);
        float glimmer = pow(0.5 + 0.5 * sin(u * 1.9 - t * 1.8 + side * 0.72), 5);
        // Passing highlights pick out both the hem and individual gold threads.
        float3 copper = float3(1.0, 0.22, 0.016);
        float3 rose = float3(1.0, 0.025, 0.32);
        float3 gold = float3(1.0, 0.52, 0.048);
        float3 champagne = float3(1.0, 0.88, 0.42);
        float3 body = lerp(rose, copper, 0.5 + 0.5 * sin(u * 0.73 + phase));
        float3 sheen = lerp(gold, champagne, shade);
        float3 cloth = body * (0.15 + 0.59 * shade * shade) * face;
        cloth += sheen * (highlight * face * 0.59 + glint * 0.78 + edge * 1.2 + hem * 0.28);
        cloth += champagne * (fiber * face * (0.22 + 0.35 * shade) + glimmer * (1.7 * edge + 0.7 * face));
        cloth += body * exp2(-rim * 16.0) * 0.36;
        cloth += champagne * (1.0 - unfurl) * exp2(-abs(y - axis) * 55.0);
        light += cloth * (0.23 + 0.91 * shade) * (1.0 - 0.29 * i) * tip;
    }
    float3 rgb = 1.0 - exp2(-light * 2.25);
    return float4(rgb, max(rgb.r, max(rgb.g, rgb.b)));
}
