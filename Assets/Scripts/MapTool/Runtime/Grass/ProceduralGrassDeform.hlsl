#ifndef PROCEDURAL_GRASS_DEFORM_INCLUDED
#define PROCEDURAL_GRASS_DEFORM_INCLUDED

// The one deformation every pass of "Planting Day/Procedural Grass" uses (Forward, ShadowCaster, DepthOnly, DepthNormals),
// so colour, shadow and depth see each blade in the same place.
//
// Mesh data (see GrassClumpMesh.cs):
//   TEXCOORD2 = blade root (object space xyz), normalized height from root (0) to tip (1)
//   TEXCOORD3 = blade length (object space), random 0..1, stiffness, unused
//
// Bending: each blade bends as an arc of constant curvature around its root, in world space. Wind, the shock waves and
// the characters walking through each give a bend vector on the ground plane (direction × angle at the tip, radians);
// their sum, capped at _MaxBend, bends the blade. Timing and direction come from the root's world XZ only, so both edges
// of a blade move together, and an instance's rotation and scale (Terrain detail instances) change nothing about where
// it is pushed.

// Shock wave globals, set by PWTA.MapTool.GrassShockwaves when an impact happens (never per frame). Up to
// GRASS_MAX_SHOCKS waves; their pushes add up where they overlap.
//   _GrassWaveCount      = waves in use
//   _GrassWaveCenters[i] = center (world xyz), start time (same clock as _Time.y: Time.time in Play, realtime in the editor)
//   _GrassWaveParams[i]  = strength, speed (m/s), wave width (m), max radius (m). Strength 0: no wave.
//   _GrassWaveHolds[i]   = seconds blades stay down after the front (sustained fire), dirX, dirZ, cos(halfAngle) (<= -1: full circle)
//   _GrassWavePulses[i]  = last sustained-fire pulse time (< 0: none), unused, unused, unused
#define GRASS_MAX_SHOCKS 8
#define GRASS_PULSE_DURATION 0.14
#define GRASS_PULSE_STRENGTH 0.28
float  _GrassWaveCount;
float4 _GrassWaveCenters[GRASS_MAX_SHOCKS];
float4 _GrassWaveParams[GRASS_MAX_SHOCKS];
float4 _GrassWaveHolds[GRASS_MAX_SHOCKS];
float4 _GrassWavePulses[GRASS_MAX_SHOCKS];

// Blades within this distance of a center fade that wave's push out: they have no outward direction to lean in.
#define GRASS_SHOCK_CENTER_FADE 0.35

// Character pushes: the segments PWTA.MapTool.FoliageInteraction uploads before each camera for every FoliageInteractor
// (a live segment per character plus its fading trail), the same globals the BotD foliage bends with.
//   _FoliagePushA[i] = segment start xyz, radius;  _FoliagePushB[i] = segment end xyz, strength (trail already faded)
//   _FoliagePushParams[i].x = vertical reach
#define GRASS_MAX_PUSHES 16
float  _FoliagePushCount;
float4 _FoliagePushA[GRASS_MAX_PUSHES];
float4 _FoliagePushB[GRASS_MAX_PUSHES];
float4 _FoliagePushParams[GRASS_MAX_PUSHES];
// Where the push peaks (fraction of the radius) and how close to the path blades lean along the way walked instead of
// outward: the same field as GetFoliagePush in BotD_Wind_ShaderGraph.cginc.
#define GRASS_PUSH_PEAK    0.4
#define GRASS_PUSH_TRAMPLE 0.55

// How far the camera rendering now looks down: the sine of its pitch, 0..1 (PWTA.MapTool.GrassView, set before each
// camera, so its colour, depth and shadow passes all see the same blades).
float _GrassViewDown;

struct GrassBlade
{
    float3 positionWS;
    float3 normalWS;
    float  height01;   // 0 at the root, 1 at the tip
    float  random01;
};

// Smooth 2D value noise, 0..1.
float GrassHash(float2 p)
{
    p = frac(p * float2(123.34, 456.21));
    p += dot(p, p + 45.32);
    return frac(p.x * p.y);
}

float GrassNoise(float2 p)
{
    float2 i = floor(p);
    float2 f = frac(p);
    float2 u = f * f * (3.0 - 2.0 * f);
    float a = GrassHash(i);
    float b = GrassHash(i + float2(1, 0));
    float c = GrassHash(i + float2(0, 1));
    float d = GrassHash(i + float2(1, 1));
    return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
}

// Ambient wind: gusts are a noise field that travels along the wind direction, so a gust passes over clump after clump.
// Returns the bend vector (ground plane, radians at the tip).
float2 GrassWindBend(float2 rootXZ, float random01, float time)
{
    float2 dir = _WindDirection.xy;
    dir *= rsqrt(max(dot(dir, dir), 1e-6));
    float2 side = float2(-dir.y, dir.x);
    float along = dot(rootXZ, dir);
    float across = dot(rootXZ, side);

    float scale = max(_WindGustScale, 0.1);
    float gust = GrassNoise(float2(along - time * _WindGustSpeed, across * 0.6) / scale);
    gust = smoothstep(0.25, 0.85, gust);

    // A small, quicker sway on top; its phase follows the gusts' travel so neighbours stay in step.
    float phase = time * _WindSwayFrequency * 6.2831853 - along * 0.9 + random01 * 1.3;
    float sway = sin(phase) * (0.35 + 0.65 * gust);

    float lean = _WindStrength * (0.35 + gust) + _WindSway * sway;
    float flutter = _WindSway * 0.35 * sin(phase * 1.7 + random01 * 4.0);
    return dir * lean + side * flutter;
}

// The spring a blade comes back up with after a front: released from the pressed lean with no speed, damped so its first
// swing back reaches _ShockRebound of the lean on the other side, cut off at `settle` seconds. Worked out once per vertex.
struct GrassSpring
{
    float zeta, omega, omegaD, settle;
};

GrassSpring GrassMaterialSpring()
{
    GrassSpring s;
    float r = clamp(_ShockRebound, 0.001, 0.9);
    float lr = log(r);
    s.zeta = -lr * rsqrt(9.8696044 + lr * lr);
    s.omega = 6.2831853 * max(_ShockRecoveryHz, 0.05);
    s.omegaD = s.omega * sqrt(1.0 - s.zeta * s.zeta);
    s.settle = 5.0 / (s.zeta * s.omega);
    return s;
}

// How far a blade leans (0 = upright, 1 = fully pushed, negative = rebound) tau seconds after a wave front reached it,
// for a front that takes passTime seconds to pass (width / speed) and holds it `held` seconds more. Mirrored by
// GrassShockwaves.Lean in C#.
float GrassShockResponse(float tau, float passTime, float held, GrassSpring s)
{
    if (tau <= 0.0)
        return 0.0;
    float attack = clamp(passTime * 0.35, 0.03, 0.12);
    float down = passTime + held;
    if (tau < down)
        return smoothstep(0.0, attack, tau);
    float pressed = smoothstep(0.0, attack, down);
    float y = tau - down;
    float spring = exp(-s.zeta * s.omega * y) * (cos(s.omegaD * y) + s.zeta * s.omega / s.omegaD * sin(s.omegaD * y));
    return pressed * spring * (1.0 - smoothstep(s.settle * 0.6, s.settle, y));
}

// Transient over-bend pulse on each carried-on sustained shot: pushes slightly further down, rebounds a little, and settles.
// Mirrored by GrassShockwaves.OverbendPulse in C#.
float GrassShockPulse(float pulseTau)
{
    if (pulseTau <= 0.0 || pulseTau >= GRASS_PULSE_DURATION)
        return 0.0;
    float u = pulseTau / GRASS_PULSE_DURATION;
    return smoothstep(0.0, 0.18, u) * exp(-4.5 * u) * cos(u * 4.712389);
}

// The shock waves' bend vector for a blade rooted at rootWS (ground plane, radians at the tip): each wave pushes away
// from its own center and the pushes add up. `amount` is the largest |lean| of any wave; `pulseAmount` is the transient
// over-bend pulse so blades already at _MaxBend can dip slightly further and spring back.
float2 GrassShockBend(float3 rootWS, float time, float random01, GrassSpring s, out float amount, out float pulseAmount)
{
    amount = 0.0;
    pulseAmount = 0.0;
    float2 bend = float2(0, 0);
    float fadeStart = min(_ShockFadeStart, 0.99);
    int count = (int)min(_GrassWaveCount, GRASS_MAX_SHOCKS);
    [loop] for (int i = 0; i < count; i++)
    {
        float4 p = _GrassWaveParams[i];
        float strength = p.x;
        float radius = max(p.w, 0.01);
        float2 offset = rootWS.xz - _GrassWaveCenters[i].xz;
        float distSq = dot(offset, offset);
        // Most blades are outside most waves: leave before any of the costly part.
        if (strength <= 0.0 || distSq >= radius * radius)
            continue;
        float dist = sqrt(distSq);
        float4 h = _GrassWaveHolds[i];
        float sectorFade = 1.0;
        if (h.w > -1.0)
        {
            float2 radial = offset / max(dist, 1e-5);
            float alignment = dot(radial, h.yz);
            if (alignment <= h.w)
                continue;
            float edgeSoft = max(0.08, (1.0 - h.w) * 0.25);
            sectorFade = smoothstep(h.w, min(1.0, h.w + edgeSoft), alignment);
        }
        float speed = max(p.y, 0.01);
        float passTime = max(p.z, 0.01) / speed;
        float held = h.x;
        float tau = (time - _GrassWaveCenters[i].w) - dist / speed;
        if (tau <= 0.0 || tau >= passTime + held + s.settle)
            continue;

        float lean = GrassShockResponse(tau, passTime, held, s);
        float pulse = 0.0;
        float sideWhip = 0.0;
        float lastPulse = _GrassWavePulses[i].x;
        if (held > 0.0 && lastPulse >= 0.0 && tau > 0.0 && tau < passTime + held)
        {
            // Active while shots keep arriving; fades out quickly once sustained fire stops.
            float active = 1.0 - smoothstep(0.06, 0.15, time - lastPulse);
            // Traveling ripple train driven by tau so pulses propagate across the full radius even at 1000+ RPM.
            float wave = 0.5 + 0.5 * sin(tau * 34.0 + random01 * 1.2);
            float ripple = wave * wave; // sharp push-down peak, bouncy return
            lean = lerp(lean, 0.78 + ripple * 0.48, active);
            pulse = ripple * active;
            sideWhip = sin(tau * 26.0 + random01 * 6.2831853) * 0.16 * active;
        }
        // Fades out smoothly towards the max radius, near the center, and at the sector edges.
        float falloff = 1.0 - smoothstep(radius * fadeStart, radius, dist);
        float centerFade = smoothstep(0.0, GRASS_SHOCK_CENTER_FADE, dist);
        float env = strength * falloff * centerFade * sectorFade;
        float push = lean * env;
        amount = max(amount, abs(push));
        pulseAmount = max(pulseAmount, pulse * env);
        float2 radialDir = offset / max(dist, 1e-5);
        float2 sideDir = float2(-radialDir.y, radialDir.x);
        bend += radialDir * push + sideDir * (sideWhip * env);
    }
    return bend * _ShockBend;
}

// The characters' bend vector (ground plane, radians at the tip) and its lean amount: outward from each path segment,
// 0 on the centre line, peaking at GRASS_PUSH_PEAK of the radius; along the way walked near the centre line. Overlapping
// segments do not add up beyond the strongest one, so the joints of a path show no bumps. Same field as GetFoliagePush.
float2 GrassCharacterBend(float3 rootWS, out float amount)
{
    float2 sum = float2(0, 0);
    float strongest = 0.0;
    int count = (int)min(_FoliagePushCount, GRASS_MAX_PUSHES);
    [loop] for (int i = 0; i < count; i++)
    {
        float4 a = _FoliagePushA[i];
        float4 b = _FoliagePushB[i];
        float radius = max(a.w, 0.01);
        float2 ab = b.xz - a.xz;
        float segLenSq = dot(ab, ab);
        float t = segLenSq > 1e-8 ? saturate(dot(rootWS.xz - a.xz, ab) / segLenSq) : 0.0;
        float3 closest = lerp(a.xyz, b.xyz, t);
        float2 delta = rootWS.xz - closest.xz;
        float distSq = dot(delta, delta);
        if (distSq >= radius * radius || b.w <= 0.0)
            continue;
        float dist = sqrt(distSq);
        float sr = dist / radius;
        float reach = max(_FoliagePushParams[i].x, 0.01);
        float weight = b.w * saturate(1.0 - (abs(rootWS.y - closest.y) - reach) / reach);

        float segLen = sqrt(segLenSq);
        float2 outward = dist > 1e-4 ? delta / dist : float2(0, 0);
        float outAmount = smoothstep(0.0, GRASS_PUSH_PEAK, sr) * (1.0 - smoothstep(GRASS_PUSH_PEAK, 1.0, sr));
        // The way walked fades in over the first quarter radius of a fresh segment.
        float2 along = segLen > 1e-4 ? ab / segLen : float2(0, 0);
        float alongAmount = (1.0 - smoothstep(0.0, GRASS_PUSH_TRAMPLE, sr)) * saturate(segLen / (0.25 * radius));

        float2 v = (outward * outAmount + along * alongAmount) * weight;
        sum += v;
        strongest = max(strongest, length(v));
    }
    float len = length(sum);
    if (len > strongest)
        sum *= strongest / len;
    amount = strongest;
    return sum * _PushBend;
}

// Seen from above, upright blades show almost none of their length and the ground shows between the clumps: lean each
// blade further out of its clump as the camera's pitch goes from _TopViewFrom to _TopViewFull degrees. The way out is
// the root's from the clump's center, which both edges of a blade share. Returns the bend vector (ground plane, radians).
float2 GrassTopViewBend(float3 rootOS, float random01)
{
    float pitch = degrees(asin(saturate(_GrassViewDown)));
    float amount = _TopViewLean * smoothstep(_TopViewFrom, max(_TopViewFull, _TopViewFrom + 0.01), pitch);
    if (amount <= 0.0)
        return float2(0, 0);
    float3 outWS = TransformObjectToWorldDir(float3(rootOS.x, 0, rootOS.z), false);
    float2 out2 = outWS.xz;
    float len = length(out2);
    // A root at the very center has no way out of its own: a random one.
    float a = random01 * 6.2831853;
    out2 = len > 1e-4 ? out2 / len : float2(cos(a), sin(a));
    return out2 * amount;
}

// Rotates v about the unit axis by angle (Rodrigues).
float3 GrassRotate(float3 v, float3 axis, float angle)
{
    float s, c;
    sincos(angle, s, c);
    return v * c + cross(axis, v) * s + axis * dot(axis, v) * (1.0 - c);
}

GrassBlade GrassDeform(float3 positionOS, float3 normalOS, float4 rootAndHeight, float4 bladeData)
{
    GrassBlade blade;
    float3 positionWS = TransformObjectToWorld(positionOS);
    float3 rootWS = TransformObjectToWorld(rootAndHeight.xyz);
    float3 normalWS = TransformObjectToWorldNormal(normalOS);
    float t = saturate(rootAndHeight.w);
    // World length: the instance's scale along the blade's up axis.
    float lengthWS = length(TransformObjectToWorldDir(float3(0, bladeData.x, 0), false));
    float time = _Time.y;

    float shockAmount, shockPulse, pushAmount;
    float2 shock = GrassShockBend(rootWS, time, bladeData.y, GrassMaterialSpring(), shockAmount, shockPulse);
    float2 push = GrassCharacterBend(rootWS, pushAmount);
    // A pushed blade cannot also sway: the shock or the character takes over while it lasts.
    float held = saturate(max(shockAmount, pushAmount));
    float2 wind = GrassWindBend(rootWS.xz, bladeData.y, time) * (1.0 - held) * bladeData.z;
    float2 bend = wind + shock + push + GrassTopViewBend(rootAndHeight.xyz, bladeData.y);

    float angle = length(bend);
    float2 dir = angle > 1e-5 ? bend / angle : float2(1, 0);
    // Allow a small transient over-bend above _MaxBend during sustained-fire pulses so blades dip slightly further and spring back.
    angle = min(angle, min(_MaxBend + saturate(shockPulse) * 0.22, 1.50));

    // A constant-curvature arc of the blade's length, bent `angle` at the tip: the point at height t moves out by
    // L(1 − cos(angle·t))/angle and down to L·sin(angle·t)/angle. Both edges of the blade get the same offset.
    float a = angle * t;
    float outward, upward;
    if (angle > 1e-3)
    {
        outward = lengthWS * (1.0 - cos(a)) / angle;
        upward = lengthWS * sin(a) / angle - lengthWS * t;
    }
    else
    {
        outward = lengthWS * angle * t * t * 0.5;
        upward = 0.0;
    }
    positionWS += float3(dir.x, 0, dir.y) * outward + float3(0, upward, 0);

    // The surface turns with the blade: tilt towards the bend by the arc's angle at this height.
    float3 axis = float3(dir.y, 0, -dir.x);
    normalWS = GrassRotate(normalWS, axis, a);

    blade.positionWS = positionWS;
    blade.normalWS = normalWS;
    blade.height01 = t;
    blade.random01 = bladeData.y;
    return blade;
}

// The normal the blade is shaded with: its surface leaned towards the sky, so a clump reads as one soft volume and
// both faces light alike (the blades are drawn double-sided).
float3 GrassShadingNormal(float3 normalWS)
{
    float3 n = normalize(normalWS);
    // Face the sky with whichever side is up.
    n = n.y < 0.0 ? -n : n;
    return normalize(lerp(n, float3(0, 1, 0), _NormalUpBlend));
}

#endif
