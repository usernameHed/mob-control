// Bursts (soldiers cancelling, tower hits, the tower's explosion and coins, wheel dust), animated on the graphics chip.
// The mesh holds 128 bursts of 7
// camera-facing quads (a centre and six petals), built once; the CPU writes one float4 per burst when it starts
// (_Puffs: x, z, start time, kind) and the time every frame. Each quad grows, flies out and fades by itself.
Shader "MobControl/Puff"
{
    Properties
    {
        _Now ("Time", Float) = 0
        _Life ("Life (s)", Float) = 0.5
        _MainTex ("Smoke sheet (4 x 2 clouds)", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            Name "Puff"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float4 _Puffs[128];
            float _Now;
            // where the tower's turret bolts leave from (kind 14 flies from here to its x, z)
            float4 _BoltFrom;
            // half the cannon's wheel spacing: x across its axles, y front to back (Cannon.WheelHalf)
            float4 _WheelHalf;
            float _Life;
            sampler2D _MainTex;
            // the turret's fireball: its flight (Game.Turret lands the hit after the same time), then the impact
            #define BOLT_FLIGHT 0.4
            #define BOLT_IMPACT 0.35

            struct Attributes
            {
                float3 position : POSITION;   // unused: everything comes from the uniforms
                float2 corner : TEXCOORD0;    // -1..1 on the quad
                float2 which : TEXCOORD1;     // x: the burst's index, y: 0 the centre, 1-6 the petals
            };

            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 corner : TEXCOORD0;
                half4 colour : TEXCOORD1;
                // 1: drawn as a four-point star (the pads' sparkle), 0: a soft disc
                half star : TEXCOORD2;
                // a cloud from the smoke sheet: its cell (x 0-3, y 0-1), and 1 when this quad is a cloud
                float3 cloud : TEXCOORD3;
                // 0 a soft disc (or the star above), 1 a little cube (debris), 2 a thin ring (a hit's flash), 3 a gold coin,
                // 4 a jagged burst star (a fight), 5 a shaded ball (droplets, dust), 6 a glow (white heart, soft edge),
                // 7 the turret's fireball (a teardrop), 8 its muzzle ball (pink, a white star inside), 9 its landing disc
                // (orange, a white cloud at the heart), 10 an electric sprig (a gate's posts), 11 the gate's fat four-point
                // star, 12 the rail's lumpy dust ball
                half form : TEXCOORD4;
            };

            Varyings Vert(Attributes input)
            {
                float4 puff = _Puffs[(int)input.which.x];
                float age = _Now - puff.z;
                // a muzzle flash lives a fifth as long as the others
                float splash = (puff.w == 0.0 || puff.w == 6.0) ? 1.0 : 0.0;
                float smoke = puff.w == 7.0 ? 1.0 : 0.0;
                float charge = puff.w == 8.0 ? 1.0 : 0.0;
                float launch = puff.w == 9.0 ? 1.0 : 0.0;
                float gulp = puff.w == 10.0 ? 1.0 : 0.0;
                float explode = puff.w == 11.0 ? 1.0 : 0.0;
                float coin = puff.w == 12.0 ? 1.0 : 0.0;
                float dust = (puff.w == 13.0 || puff.w == 17.0) ? 1.0 : 0.0;
                // which way the cannon rolled: the dust trails behind it
                float dustDir = puff.w == 17.0 ? -1.0 : 1.0;
                float bolt = puff.w == 14.0 ? 1.0 : 0.0;
                float drive = puff.w == 15.0 ? 1.0 : 0.0;
                float door = puff.w == 16.0 ? 1.0 : 0.0;
                // the gate's electric sprigs (the game's): kind 18 at its left post, 19 at its right one
                float arc = (puff.w == 18.0 || puff.w == 19.0) ? 1.0 : 0.0;
                float arcSide = puff.w == 19.0 ? 1.0 : -1.0;
                // a fight's stars hold a little longer than a blink: the game's stay readable for about a third of a second
                float life = door > 0.5 ? 0.35 : bolt > 0.5 ? BOLT_FLIGHT + BOLT_IMPACT : drive > 0.5 ? _Life * 3.2 : explode > 0.5 ? _Life * 2.6 : coin > 0.5 ? _Life * 3.0 : dust > 0.5 ? _Life * 1.4 : splash > 0.5 ? _Life * 0.9 : gulp > 0.5 ? _Life * 0.7 : charge > 0.5 ? _Life * 1.2 : launch > 0.5 ? _Life * 1.1 : smoke > 0.5 ? _Life * 2.4 : puff.w == 4.0 ? _Life * 0.8 : puff.w == 3.0 ? _Life * 0.6 : puff.w == 5.0 ? _Life * 0.7 : _Life;
                life = arc > 0.5 ? 0.36 : life;
                float t = saturate(age / life);
                // not started, over, or an empty slot: no quad at all
                float alive = (age >= 0.0 && age <= life && puff.w >= 0.0) ? 1.0 : 0.0;
                float eased = 1.0 - (1.0 - t) * (1.0 - t);

                float petal = input.which.y;
                float isPetal = petal > 0.5 ? 1.0 : 0.0;
                float angle = (petal - 1.0) * 1.0471976 + puff.x * 7.0; // 60 degrees apart, turned per burst
                float kind = puff.w;
                // the centre swells then fades, the petals fly out and shrink
                float centreSize = (0.22 + 0.5 * eased) * (1.0 - t * 0.6);
                float petalSize = 0.16 * (1.0 - t) + 0.03;
                float size = lerp(centreSize, petalSize, isPetal) * (kind == 2.0 ? 0.55 : 1.0) * (kind == 1.0 ? 0.75 : 1.0);
                float fly = isPetal * (0.35 + 1.0 * eased) * (kind == 2.0 ? 2.2 : 1.0);
                // the muzzle flash: a big bright core, short petals, forward
                // the muzzle: a white glow swells at the mouth, then a yellow star rises out of it
                float glowPhase = saturate(t / 0.3);
                float starPhase = saturate((t - 0.25) / 0.75);
                size = kind == 4.0 ? (isPetal > 0.5 ? (petal < 1.5 ? 0.75 * sin(starPhase * 3.1416) : 0.0) : 0.7 * sin(glowPhase * 3.1416)) : size;
                // a shot or a champion's streak: small and white, gone fast
                size = kind == 3.0 ? size * 0.38 : size;
                // a soldier popping: a small splash of its colour, droplets flying out and falling
                // as the game's: a big jagged white star on the dying soldier (petal 0), a coloured one beside it (petal 6),
                // round droplets of both teams flying out and falling (1-5)
                float pop = sin(min(t * 5.0, 3.1416));
                float tinted = petal > 5.5 ? 1.0 : 0.0;
                size = splash > 0.5 ? (isPetal < 0.5 ? 0.75 * pop : tinted > 0.5 ? 0.6 * sin(min(t * 4.0, 3.1416)) : 0.1 * (1.0 - t * 0.5)) : size;
                fly = splash > 0.5 ? (tinted > 0.5 ? 0.38 : isPetal * (0.25 + 0.95 * eased)) : fly;
                // wheel smoke: three soft clouds from the sheet, growing and drifting up and back, fading
                float cloudSlot = petal < 3.5 ? 1.0 : 0.0;
                size = smoke > 0.5 ? cloudSlot * (0.55 + 0.6 * eased) : size;
                fly = smoke > 0.5 ? (0.25 + 0.45 * eased) * isPetal : fly;
                // the pad's sparkle, as the game's: one big white four-point star that pops and holds, a small second one
                // beside it; no ring of little stars (the game has none)
                size = kind == 5.0 ? (isPetal < 0.5 ? 0.72 * sin(min(t * 4.0, 3.1416)) * (1.0 - t * 0.3) : petal < 1.5 ? 0.3 * sin(min(t * 5.0, 3.1416)) : 0.0) : size;
                fly = kind == 5.0 ? isPetal * 0.55 : fly;
                fly = kind == 4.0 ? 0.0 : fly;
                float rise = 0.3 + eased * (kind == 2.0 ? 2.5 : 0.6) - (kind == 2.0 ? t * t * 2.0 : 0.0);
                rise = kind == 4.0 ? 1.05 + isPetal * starPhase * 1.2 : rise;
                // on the crossing soldier, as the game's: not floating above the panel
                rise = kind == 5.0 ? 0.95 + 0.2 * eased : rise;
                rise = splash > 0.5 ? (isPetal < 0.5 || tinted > 0.5 ? 0.6 : 0.55 + 0.9 * eased - 1.4 * t * t) : rise;
                rise = smoke > 0.5 ? 0.25 + 0.5 * eased : rise;
                // a blow on the tower, as the game's: a white ring flashes on its face (centre), blue cubes burst out and
                // fall (petals 1-4), a red burst marks the hit (petal 5)
                float tower = kind == 1.0 ? 1.0 : 0.0;
                float cube = tower * (petal > 0.5 && petal < 4.5 ? 1.0 : 0.0);
                float mark = tower * (petal > 4.5 && petal < 5.5 ? 1.0 : 0.0);
                size = tower > 0.5 ? (isPetal < 0.5 ? 0.45 + 1.1 * eased : cube > 0.5 ? 0.2 * (1.0 - t * 0.5) : mark > 0.5 ? 0.65 * sin(min(t * 5.0, 3.1416)) : 0.0) : size;
                fly = tower > 0.5 ? cube * (0.3 + 1.5 * eased) : fly;
                rise = tower > 0.5 ? (cube > 0.5 ? 1.2 + 1.5 * eased - 2.6 * t * t : 1.7) : rise;

                // a wave coming: sparks drawn in from a ring into the tower's door, a red glow swelling there
                size = charge > 0.5 ? (isPetal > 0.5 ? 0.32 * sin(min(t * 4.0, 3.1416) * 0.5 + 0.2) : 0.25 + 0.9 * t * t) : size;
                fly = charge > 0.5 ? isPetal * 2.4 * (1.0 - eased) : fly;
                rise = charge > 0.5 ? 1.1 + isPetal * 0.5 * (1.0 - t) : rise;
                // the throw: a fire ball bursting at the door, flames flying out and up, fading to smoke red
                size = launch > 0.5 ? (isPetal > 0.5 ? 0.55 * (1.0 - t) + 0.08 : 1.7 * sin(min(t * 5.0, 3.1416)) * (1.0 - t * 0.3)) : size;
                fly = launch > 0.5 ? isPetal * (0.3 + 2.2 * eased) : fly;
                rise = launch > 0.5 ? 0.9 + isPetal * (1.4 * eased - 1.0 * t * t) : rise;
                // into the pipe: a little blue ball shrinking into the mouth, blue beads drawn in after it
                size = gulp > 0.5 ? (isPetal > 0.5 ? 0.11 * (1.0 - t * 0.6) : 0.3 * (1.0 - eased)) : size;
                fly = gulp > 0.5 ? isPetal * 0.75 * (1.0 - eased) : fly;
                rise = gulp > 0.5 ? 0.72 : rise;
                // the tower blows up, as the game's: a white-yellow fireball (0), black and red debris cubes thrown high
                // (1-4), two dark smoke clouds rolling out (5-6)
                float debris = explode * (petal > 0.5 && petal < 4.5 ? 1.0 : 0.0);
                float soot = explode * (petal > 4.5 ? 1.0 : 0.0);
                size = explode > 0.5 ? (isPetal < 0.5 ? 2.6 * sin(min(t * 4.5, 3.1416)) : debris > 0.5 ? 0.3 : 1.9 * saturate(t * 5.0) * (0.8 + 0.6 * eased)) : size;
                fly = explode > 0.5 ? (debris > 0.5 ? 0.6 + 4.2 * eased : soot * (0.6 + 1.3 * eased)) : fly;
                rise = explode > 0.5 ? (debris > 0.5 ? 1.6 + 5.0 * eased - 6.0 * t * t : soot > 0.5 ? 1.2 + 1.2 * eased : 1.7) : rise;
                // gold coins: seven per burst pop out of the blast, hang, then stream up to the coin counter (top left)
                float spread = 1.0 - (1.0 - saturate(t * 4.0)) * (1.0 - saturate(t * 4.0));
                // each coin leaves a beat after the one before, so they stream in rather than slide off as one
                float away = saturate((t - 0.3 - 0.03 * petal) / 0.45);
                away = away * away;
                size = coin > 0.5 ? 0.55 * saturate(t * 12.0) : size;
                // each coin its own distance: a clump, not a ring
                fly = coin > 0.5 ? spread * (0.5 + 1.4 * frac(petal * 0.618 + input.which.x * 0.37)) : fly;
                rise = coin > 0.5 ? 2.2 : rise;
                // wheel dust, as the game's: two rows of lumpy grey balls behind the wheels, on the rail (front wheels) and
                // the back wheels' line: two big balls a row (petals 1-2, 4-5) popping in at the wheel's trailing edge,
                // holding, then shrinking to a dot; a small satellite off each row (3, 6)
                float side = petal < 3.5 ? -1.0 : 1.0;
                float row = fmod(petal - 1.0, 3.0);
                float satellite = row > 1.5 ? 1.0 : 0.0;
                float dustJitter = frac(sin(input.which.x * 7.31 + petal * 13.7) * 1931.7);
                float dustSize = satellite > 0.5 ? 0.15 + 0.1 * dustJitter : (row < 0.5 ? 0.39 : 0.28) + 0.13 * dustJitter;
                size = dust > 0.5 ? isPetal * dustSize * saturate(t * 30.0) * (1.0 - t * t) : size;
                // high enough that the camera-facing quad never dips under the sand (its lower half would be cut)
                rise = dust > 0.5 ? dustSize * 0.5 + 0.1 * eased + 0.1 * satellite : rise;
                // the drive's dust: bigger balls of uneven size, popping in fast, holding, then shrinking away
                float ballJitter = frac(sin(input.which.x * 4.1414 + petal * 17.17) * 2711.3);
                size = drive > 0.5 ? isPetal * (0.18 + 0.2 * ballJitter * ballJitter) * saturate(t * 25.0) * (1.0 - t * t * t) : size;
                rise = drive > 0.5 ? 0.22 + 0.15 * eased : rise;

                // the door spit: a red glow filling the doorway, red sparks thrown out down the lane and sideways
                size = door > 0.5 ? (isPetal > 0.5 ? 0.1 * (1.0 - t) : 0.5 * sin(min(t * 4.0, 3.1416))) : size;
                fly = door > 0.5 ? isPetal * (0.2 + 1.3 * eased) : fly;
                rise = door > 0.5 ? 0.35 + isPetal * (0.3 - 0.6 * t * t) : rise;

                // the sprigs: a tall one up the post (0), a short one out of its side (1), a glow at its top (2); each
                // blinks on and off every 1/24 s like the game's, with a new shape each time (the seed goes to the fragment)
                float tick = floor(_Now * 24.0);
                float blink = frac(sin(tick * 3.7 + input.which.x * 1.3 + petal * 5.1) * 437.5) > 0.3 ? 1.0 : 0.0;
                size = arc > 0.5 ? (petal < 0.5 ? 0.55 : petal < 1.5 ? 0.18 : petal < 2.5 ? 0.14 : 0.0) * blink : size;
                fly = arc > 0.5 ? 0.0 : fly;
                rise = arc > 0.5 ? (petal < 0.5 ? 0.55 : petal < 1.5 ? 0.45 + 0.45 * frac(tick * 0.37 + input.which.x * 0.5) : 0.95) : rise;

                // camera-facing: the view matrix rows are the camera's right and up in world space
                float3 right = float3(UNITY_MATRIX_V[0].x, UNITY_MATRIX_V[0].y, UNITY_MATRIX_V[0].z);
                float3 up = float3(UNITY_MATRIX_V[1].x, UNITY_MATRIX_V[1].y, UNITY_MATRIX_V[1].z);
                float3 centre = float3(puff.x, rise, puff.y) + (right * cos(angle) + up * sin(angle)) * fly;
                // the door's sparks fan out on the ground toward the player, not round the screen
                centre = door > 0.5 ? float3(puff.x + cos(angle) * fly * 0.6, rise, puff.y - abs(sin(angle)) * fly - 0.2 * fly) : centre;
                // they all fly to one point near the top left of the screen (Ugo, 2026-12-10): built from the camera, 14 m
                // in front of it, so it stays put on screen whatever the camera does (abs: a render texture flips the projection)
                float3 forward = -float3(UNITY_MATRIX_V[2].x, UNITY_MATRIX_V[2].y, UNITY_MATRIX_V[2].z);
                const float COIN_DEPTH = 14.0;
                float3 coinTarget = _WorldSpaceCameraPos + forward * COIN_DEPTH
                    + right * (-0.72 * COIN_DEPTH / abs(UNITY_MATRIX_P[0][0])) + up * (0.84 * COIN_DEPTH / abs(UNITY_MATRIX_P[1][1]));
                centre = coin > 0.5 ? lerp(centre, coinTarget, away) : centre;
                // nearer the camera a coin would grow: it shrinks on the way, and is gone once there
                size = coin > 0.5 ? size * (1.0 - 0.6 * away) * step(away, 0.97) : size;
                float jitter = frac(sin(input.which.x * 12.9898 + petal * 78.233) * 43758.5453);
                // on the rail it rolls sideways: the burst marks a 1.2 m stretch (PuffRenderer.RAIL_DUST_STEP); its balls sit
                // just behind the trailing wheel and drift a little further back as they live
                float dustBehind = _WheelHalf.x + 0.2 + (satellite > 0.5 ? 0.2 + 0.8 * dustJitter : row * 0.7 + dustJitter * 0.15) + 0.35 * eased;
                // the front row sits on the rail (the burst's z), the back row one wheel spacing behind it, as the game's
                // (where the rail passes through the front axle; ours sits a little ahead of it)
                float dustAcross = (side > 0.0 ? 0.0 : -1.7 * _WheelHalf.y) + (dustJitter - 0.5) * (satellite > 0.5 ? 0.9 : 0.15);
                centre = dust > 0.5 ? float3(puff.x - dustDir * dustBehind, rise, puff.y + dustAcross) : centre;
                // three balls a side spread over the burst's 1.2 m of road (PuffRenderer.DRIVE_DUST_STEP): touching lines
                centre = drive > 0.5 ? float3(puff.x + side * _WheelHalf.x + (jitter - 0.5) * 0.2, rise, puff.y - row * 0.4 - jitter * 0.12) : centre;
                // the turret's fireball, as the game's (measured on its footage, 2026-12-10): a flat red teardrop about
                // 0.85 m across with a white heart toward the front (0) flying in an arc, three smaller drops trailing it
                // (1-3), a pale pink glow ball at the muzzle as it leaves (4); where it lands a big orange disc with a
                // white heart (5) and a red jagged burst star (6)
                float flightAge = _Now - puff.z;
                // the embers lag the ball by 0.07 s each (about 1.2 m): separate sparks, not a column of drops
                float trailT = saturate((flightAge - petal * 0.07) / BOLT_FLIGHT);
                float3 boltTo = float3(puff.x, 0.5, puff.y);
                float3 boltPos = lerp(_BoltFrom.xyz, boltTo, trailT) + float3(0.0, sin(trailT * 3.1416) * 1.2, 0.0);
                float flying = (flightAge - petal * 0.07) < BOLT_FLIGHT ? 1.0 : 0.0;
                float impactT = saturate((flightAge - BOLT_FLIGHT) / BOLT_IMPACT);
                float impact = (petal > 4.5 && flightAge >= BOLT_FLIGHT) ? 1.0 : 0.0;
                float muzzleT = saturate(flightAge / 0.22);
                float drop = petal < 0.5 ? 0.95 : petal < 1.5 ? 0.3 : petal < 2.5 ? 0.2 : 0.0;
                float boltSize = petal < 3.5 ? drop * flying : petal < 4.5 ? 1.4 * sin(min(muzzleT * 2.5, 1.0) * 1.5708) * (1.0 - muzzleT * muzzleT) : 0.0;
                boltSize = petal > 5.5 ? 2.0 * sin(min(impactT * 5.0, 3.1416) * 0.5) * (1.0 - impactT * 0.4) : petal > 4.5 ? 1.3 * saturate(impactT * 6.0) * (1.0 - impactT * 0.3) : boltSize;
                boltSize = petal > 4.5 ? boltSize * impact : boltSize;
                // the impact and the muzzle pulled toward the camera so the soldiers and the turret do not hide them
                float3 boltBack = float3(UNITY_MATRIX_V[2].x, UNITY_MATRIX_V[2].y, UNITY_MATRIX_V[2].z);
                centre = bolt > 0.5 ? (petal > 4.5 ? boltTo + boltBack * 1.2 : petal > 3.5 ? _BoltFrom.xyz + boltBack * 1.0 : boltPos) : centre;
                size = bolt > 0.5 ? boltSize : size;
                // a coin spins about its upright axis: its width breathes
                float spin = coin > 0.5 ? abs(cos(t * 9.0 + petal * 1.3)) * 0.8 + 0.2 : 1.0;
                // the sprigs are thin quads: the tall one narrow, the side one wide and leaning out of the post
                spin = arc > 0.5 ? (petal < 0.5 ? 0.45 : petal < 1.5 ? 2.4 : 1.0) : spin;
                // the tall one runs just outside the post, the side one sticks out of it
                centre = arc > 0.5 ? centre + right * arcSide * (petal < 0.5 ? 0.09 : petal < 1.5 ? 0.32 : 0.0) : centre;
                // the muzzle, as the game's: the glow sits at the barrel's mouth, pulled toward the camera so the barrel does
                // not hide it; a warm halo rides with the fresh soldier (petal 1, its shot arc: Crowd.shader _ShotLift 1.1,
                // flash 0.4 s); the other petals are off
                float muzzle = kind == 4.0 ? 1.0 : 0.0;
                float soldierAge = min(age, 0.4);
                float3 soldierAt = float3(puff.x, 0.45 + 1.1 * sin(soldierAge / 0.4 * 3.1416), puff.y + 0.55 + 6.0 * soldierAge - 4.0 * soldierAge * soldierAge);
                float3 towardCamera = float3(UNITY_MATRIX_V[2].x, UNITY_MATRIX_V[2].y, UNITY_MATRIX_V[2].z);
                float haloFade = 1.0 - saturate(age / 0.3);
                float muzzleSize = petal < 0.5 ? 0.8 * sin(glowPhase * 3.1416) : petal < 1.5 ? 0.55 * haloFade * saturate(age * 30.0) : 0.0;
                float3 muzzleAt = petal < 0.5 ? float3(puff.x, 0.75, puff.y + 0.45) + towardCamera * 0.9 : soldierAt + towardCamera * 0.6;
                centre = muzzle > 0.5 ? muzzleAt : centre;
                size = muzzle > 0.5 ? muzzleSize : size;
                float3 world = centre + (right * input.corner.x * spin + up * input.corner.y) * size * alive;

                // colours: 0 a cancel (white to pink), 1 a tower hit (orange), 2 confetti (a hue per burst), 3 a shot (light blue)
                half3 white = half3(1.0, 1.0, 1.0);
                half3 pink = half3(1.0, 0.45, 0.65);
                half3 orange = half3(1.0, 0.62, 0.2);
                half3 blue = half3(0.92, 0.97, 1.0);
                float hue = frac(input.which.x * 0.618034);
                half3 rainbow = saturate(half3(abs(hue * 6.0 - 3.0) - 1.0, 2.0 - abs(hue * 6.0 - 2.0), 2.0 - abs(hue * 6.0 - 4.0)));
                half3 colour = lerp(white, pink, t * isPetal);
                colour = kind == 1.0 ? lerp(white, orange, 0.4 + 0.6 * t) : colour;
                colour = kind == 2.0 ? rainbow : colour;
                colour = kind == 3.0 ? blue : colour;
                // the game's flash: a white glow ball warming to yellow as it swells, then an orange-yellow star
                half3 yellow = half3(1.0, 0.8, 0.18);
                half3 flame = lerp(half3(1.0, 0.97, 0.8), half3(1.0, 0.72, 0.22), glowPhase);
                // the halo round the fresh soldier a pale warm yellow
                colour = kind == 4.0 ? (petal < 0.5 ? flame : half3(1.0, 0.85, 0.35)) : colour;
                // the pad's sparkle: a white star with small electric-blue stars round it (the game's gate sparks)
                colour = kind == 5.0 ? (isPetal > 0.5 ? half3(0.25, 0.75, 1.0) : white) : colour;
                half3 team = kind == 6.0 ? half3(1.0, 0.36, 0.42) : half3(0.42, 0.78, 1.0);
                // a fight's pop, as the game's: a white star at the heart, droplets of both colours flying out
                half3 other = kind == 6.0 ? half3(0.42, 0.78, 1.0) : half3(1.0, 0.36, 0.42);
                half3 droplet = fmod(petal, 2.0) < 0.5 ? team : other;
                half3 dropletDeep = fmod(petal, 2.0) < 0.5 ? (kind == 6.0 ? half3(0.79, 0.013, 0.05) : half3(0.013, 0.15, 1.0)) : (kind == 6.0 ? half3(0.013, 0.15, 1.0) : half3(0.79, 0.013, 0.05));
                // the coloured star: pink-red for a red soldier, cyan for a blue one (the game's #ff7a9a and cyan; these
                // colours are linear: the project renders in Linear, so sRGB picks are converted)
                half3 starTint = kind == 6.0 ? half3(1.0, 0.2, 0.32) : half3(0.13, 0.69, 1.0);
                colour = splash > 0.5 ? (isPetal < 0.5 ? white : tinted > 0.5 ? starTint : dropletDeep) : colour;
                half3 cubeBlue = lerp(half3(0.12, 0.45, 1.0), half3(0.45, 0.8, 1.0), frac(petal * 0.37 + input.which.x * 0.21));
                colour = tower > 0.5 ? (isPetal < 0.5 ? white : cube > 0.5 ? cubeBlue : half3(1.0, 0.22, 0.25)) : colour;
                half3 fireCore = lerp(half3(1.0, 0.97, 0.7), half3(1.0, 0.45, 0.12), t);
                half3 fireLick = lerp(half3(1.0, 0.75, 0.2), half3(0.95, 0.22, 0.12), t);
                colour = launch > 0.5 ? (isPetal > 0.5 ? fireLick : fireCore) : colour;
                colour = charge > 0.5 ? (isPetal > 0.5 ? half3(1.0, 0.85, 0.35) : lerp(half3(1.0, 0.4, 0.25), half3(1.0, 0.8, 0.5), t)) : colour;
                colour = gulp > 0.5 ? (isPetal > 0.5 ? half3(0.55, 0.85, 1.0) : half3(0.25, 0.6, 1.0)) : colour;
                half3 fire = lerp(lerp(white, half3(1.0, 0.6, 0.03), saturate(t * 6.0)), half3(1.0, 0.25, 0.02), saturate(t * 3.0 - 0.6));
                half3 debrisColour = fmod(petal, 2.0) < 0.5 ? half3(0.012, 0.01, 0.016) : half3(0.71, 0.02, 0.04);
                colour = explode > 0.5 ? (isPetal < 0.5 ? fire : debris > 0.5 ? debrisColour : half3(0.06, 0.055, 0.07)) : colour;
                colour = coin > 0.5 ? white : colour;
                colour = arc > 0.5 ? (petal < 1.5 ? white : half3(0.55, 0.9, 1.0)) : colour;
                // the game's fireball red #f02a2a, its flash orange #ff8c28 (linear)
                half3 boltRed = half3(0.87, 0.023, 0.023);
                colour = door > 0.5 ? (isPetal > 0.5 ? half3(1.0, 0.3, 0.2) : half3(1.0, 0.12, 0.1)) : colour;
                // the muzzle glow a pale pink (its heart goes white), the landing disc orange with a white heart
                colour = bolt > 0.5 ? (petal > 5.5 ? boltRed : petal > 4.5 ? half3(1.0, 0.3, 0.06) : petal > 3.5 ? half3(1.0, 0.68, 0.72) : boltRed) : colour;
                colour = drive > 0.5 ? half3(0.275, 0.258, 0.338) : colour;
                // the game's dust #8f8b9d
                colour = dust > 0.5 ? half3(0.275, 0.258, 0.338) : colour;
                half alpha = (1.0 - t * t) * (kind == 2.0 ? 1.0 : 0.95);
                alpha = coin > 0.5 || debris > 0.5 ? 1.0 - pow(t, 8.0) : alpha;
                alpha = dust > 0.5 || drive > 0.5 ? 1.0 - pow(t, 6.0) : alpha;
                // the muzzle ball and the landing disc are solid but see-through, as the game's
                alpha = bolt > 0.5 ? (petal > 4.5 ? (petal < 5.5 ? 0.85 : 1.0) * (1.0 - impactT * impactT) : petal > 3.5 ? 0.8 * (1.0 - muzzleT * muzzleT * muzzleT) : 1.0) : alpha;
                alpha = soot > 0.5 ? 1.0 - t * t * t : alpha;
                alpha = charge > 0.5 ? (isPetal > 0.5 ? 1.0 : 0.6 + 0.4 * t) : alpha;
                alpha = arc > 0.5 ? (petal < 1.5 ? 1.0 - t * t : 0.6 * (1.0 - t)) : alpha;
                // the game's gate star stays solid white and just pops away: no fade
                alpha = kind == 5.0 ? 1.0 - pow(t, 6.0) : alpha;

                Varyings output;
                output.position = TransformWorldToHClip(world);
                output.corner = input.corner;
                output.colour = half4(colour, alpha);
                // the sparkle's centre and a splash's centre are stars (the splash a fat one)
                float cellIndex = fmod(input.which.x * 3.0 + petal, 8.0);
                output.cloud = float3(fmod(cellIndex, 4.0), floor(cellIndex / 4.0), max(smoke, soot));
                // the game leaves grey-beige dust behind its wheels, not white clouds
                output.colour = smoke > 0.5 ? half4(0.8, 0.76, 0.72, (1.0 - t * t) * 0.9) : output.colour;
                output.star = (charge > 0.5 && isPetal > 0.5) ? 1.0 : kind == 5.0 ? 1.0 : mark > 0.5 ? 1.0 : 0.0;
                // the sprig's shape seed and its direction (x: the seed, y: 0 up the post, the side's sign otherwise)
                output.cloud = arc > 0.5 ? float3(tick * 0.173 + input.which.x * 0.71 + petal * 1.31, petal < 0.5 ? 0.0 : arcSide, 0.0) : output.cloud;
                output.form = (door > 0.5 && isPetal < 0.5) ? 6.0 : (cube > 0.5 || debris > 0.5) ? 1.0 : (tower > 0.5 && isPetal < 0.5) ? 2.0 : coin > 0.5 ? 3.0
                    : ((splash > 0.5 && (isPetal < 0.5 || tinted > 0.5)) || (bolt > 0.5 && petal > 5.5)) ? 4.0 : dust > 0.5 ? 12.0 : (splash > 0.5 || drive > 0.5) ? 5.0
                    : ((explode > 0.5 && isPetal < 0.5) || (kind == 4.0 && petal < 1.5)) ? 6.0 : (bolt > 0.5 && petal < 3.5) ? 7.0
                    : (bolt > 0.5 && petal < 4.5) ? 8.0 : (bolt > 0.5 && petal < 5.5) ? 9.0 : 0.0;
                // the sprigs: 10 a jagged line, the glow at the top a 6
                output.form = arc > 0.5 ? (petal < 1.5 ? 10.0 : 6.0) : output.form;
                // the pad's star: the game's fat four-point star (11), each burst turned its own way
                output.form = (kind == 5.0 && petal < 1.5) ? 11.0 : output.form;
                output.cloud = (kind == 5.0 && petal < 1.5) ? float3(frac(input.which.x * 0.37) * 1.2 - 0.6 + petal * 0.5, 0.0, 0.0) : output.cloud;
                // the drops point their tail back along the flight: its way on screen, in the cloud slot (no cloud here);
                // only the first drop has the white heart (cloud.z)
                float3 way = boltTo - _BoltFrom.xyz;
                float2 wayOnScreen = float2(dot(way, right), dot(way, up));
                output.cloud = (bolt > 0.5 && petal < 3.5) ? float3(wayOnScreen / max(length(wayOnScreen), 0.001), petal < 0.5 ? 1.0 : 0.0) : output.cloud;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                // a soft disc from the quad's corner coordinates: no texture needed
                half d = length(input.corner);
                half disc = saturate((0.95 - d) * 6.0);
                // a four-point star: thin along both axes, fat at the centre
                half2 a = abs(input.corner);
                half star = saturate((0.09 - a.x * a.y * 4.0 - d * 0.06) * 30.0) * saturate((1.0 - d) * 4.0);
                half shape = lerp(disc, star, input.star);
                // a cube seen from above: a rounded square, lit on its top half
                half square = saturate((0.8 - max(a.x, a.y)) * 8.0);
                half ring = saturate((0.16 - abs(d - 0.75)) * 12.0);
                shape = input.form > 1.5 ? ring : input.form > 0.5 ? square : shape;
                half3 tint = input.form > 0.5 && input.form < 1.5 ? lerp(0.75, 1.15, saturate(input.corner.y * 0.5 + 0.5)) : 1.0;
                if (input.form > 11.5)
                {
                    // the rail's dust: a lumpy cloud, three flat discs grown together, lit on top, a darker underside
                    half2 c = input.corner;
                    half lump = max(max(0.7 - length(c), 0.5 - length(c - half2(-0.45, 0.3))), 0.54 - length(c - half2(0.46, -0.12)));
                    half lumpA = saturate(lump * 9.0 + 0.5);
                    half3 lumpRgb = input.colour.rgb * lerp(0.78, 1.18, saturate(c.y * 0.8 + 0.6));
                    return half4(lumpRgb, input.colour.a * lumpA);
                }
                if (input.form > 10.5)
                {
                    // the game's gate star: fat concave-sided four-point star (|x|^0.5 + |y|^0.5 < 1), a hard edge,
                    // a brighter heart
                    float ca = cos(input.cloud.x);
                    float sa = sin(input.cloud.x);
                    float2 r = float2(input.corner.x * ca - input.corner.y * sa, input.corner.x * sa + input.corner.y * ca);
                    half reachStar = sqrt(abs(r.x)) + sqrt(abs(r.y));
                    half fat = saturate((1.0 - reachStar) * 10.0);
                    half3 starRgb = lerp(half3(0.9, 0.97, 1.0), half3(1.0, 1.0, 1.0), saturate(1.0 - length(r) * 2.0));
                    return half4(starRgb, input.colour.a * fat);
                }
                if (input.form > 9.5)
                {
                    // an electric sprig, as the game's: a thin white zigzag with a faint cyan halo, from the post's foot
                    // (along -1) to a random reach, six straight pieces between random nodes, a new shape every tick
                    float seed = input.cloud.x;
                    float along = input.cloud.y == 0.0 ? input.corner.y : input.corner.x * input.cloud.y;
                    float across = input.cloud.y == 0.0 ? input.corner.x : input.corner.y;
                    float u = (along + 1.0) * 3.0;
                    float i0 = floor(u);
                    float h0 = (frac(sin((i0 + seed) * 12.9898) * 43758.5) - 0.5) * 1.4 * saturate(i0);
                    float h1 = (frac(sin((i0 + 1.0 + seed) * 12.9898) * 43758.5) - 0.5) * 1.4;
                    float zig = lerp(h0, h1, frac(u));
                    float dist = abs(across - zig);
                    float reach = step(along, 0.2 + 0.8 * frac(sin(seed * 7.77) * 1234.5));
                    half core = saturate((0.13 - dist) * 18.0) * reach;
                    half halo = saturate((0.45 - dist) * 3.5) * reach * 0.45;
                    half3 sprig = lerp(half3(0.5, 0.88, 1.0), half3(1.0, 1.0, 1.0), core);
                    return half4(sprig, input.colour.a * max(core, halo));
                }
                if (input.form > 7.5)
                {
                    // the game's muzzle ball: a solid pale pink disc with a white-yellow jagged star inside (form 8), and
                    // its landing: a solid orange disc with a white cloud of three lumps at the heart (form 9)
                    half ballEdge = saturate((0.95 - d) * 10.0);
                    float angle = atan2(input.corner.y, input.corner.x);
                    half spikes = pow(abs(cos(angle * 4.5)), 3.0);
                    half starIn = saturate((0.28 + 0.3 * spikes - d) * 12.0);
                    half3 starRgb = lerp(half3(1.0, 0.75, 0.3), half3(1.0, 1.0, 1.0), saturate((0.3 - d) * 6.0));
                    half cloud = saturate((0.24 - length(input.corner - half2(0.0, 0.05))) * 12.0)
                        + saturate((0.17 - length(input.corner - half2(-0.24, -0.1))) * 12.0)
                        + saturate((0.15 - length(input.corner - half2(0.22, -0.08))) * 12.0);
                    cloud = saturate(cloud);
                    half3 cloudRgb = lerp(half3(0.9, 0.88, 0.92), half3(1.0, 1.0, 1.0), saturate(input.corner.y * 2.0 + 0.5));
                    half3 insideRgb = input.form > 8.5 ? cloudRgb : starRgb;
                    half inside = input.form > 8.5 ? cloud : starIn;
                    half3 discRgb = lerp(input.colour.rgb, insideRgb, inside);
                    // the star and the cloud are solid, the disc round them see-through; all fade with the burst
                    return half4(discRgb, ballEdge * saturate(input.colour.a * (1.0 + inside)));
                }
                if (input.form > 6.5)
                {
                    // the fireball, as the game's: a flat red teardrop, its round body toward the front, a lick tapering
                    // to a point behind and bending a little, a darker rim, a round white heart at the front
                    float2 fwd = input.cloud.xy;
                    float2 p = input.corner;
                    float u = -dot(p, fwd);
                    float v = dot(p, float2(-fwd.y, fwd.x));
                    float body = 0.5 - length(p + fwd * 0.3);
                    float taper = saturate((u + 0.3) / 1.25);
                    float lick = (u > -0.3 && u < 0.95) ? 0.48 * (1.0 - taper) * (1.0 - taper * 0.3) - abs(v - 0.14 * taper * taper) : -1.0;
                    float shape = max(body, lick);
                    half edge = saturate(shape * 14.0);
                    half inner = saturate((shape - 0.09) * 14.0);
                    half heart = input.cloud.z * saturate((0.24 - length(p + fwd * 0.36)) * 14.0);
                    half3 ballRgb = lerp(lerp(input.colour.rgb * 0.7, input.colour.rgb, inner), half3(1.0, 1.0, 1.0), heart);
                    return half4(ballRgb, input.colour.a * edge);
                }
                if (input.form > 2.5)
                {
                    // a jagged star: nine spikes of uneven length round a fat heart
                    float angle = atan2(input.corner.y, input.corner.x);
                    half spikes = pow(abs(cos(angle * 4.5)), 4.0);
                    half reach = 0.42 + 0.58 * spikes * (0.75 + 0.25 * sin(angle * 2.0 + 1.0));
                    half jag = saturate((reach - d) * 10.0);
                    // a ball lit from above: lighter top, darker bottom, a small highlight
                    half ball = saturate((0.95 - d) * 8.0);
                    half3 ballTint = lerp(0.9, 1.08, saturate(input.corner.y * 0.6 + 0.6)) + 0.35 * saturate(1.0 - length(input.corner - half2(-0.3, 0.4)) * 4.0);
                    // a gold coin: dark orange rim, gold face, a pale inner ring, a white glint
                    half3 coinRgb = d > 0.74 ? half3(0.71, 0.13, 0.003) : abs(d - 0.48) < 0.07 ? half3(1.0, 0.79, 0.17) : half3(1.0, 0.48, 0.01);
                    coinRgb += 0.5 * saturate(1.0 - length(input.corner - half2(-0.35, 0.35)) * 5.0);
                    // a glow: white at the heart, the colour at the soft edge
                    half3 glowRgb = lerp(input.colour.rgb, half3(1.0, 1.0, 1.0), saturate(1.0 - d * 2.5));
                    half glow = saturate((1.0 - d) * 3.5);
                    half3 rgb = input.form > 5.5 ? glowRgb : input.form > 4.5 ? input.colour.rgb * ballTint : input.form > 3.5 ? input.colour.rgb : coinRgb;
                    half a = input.form > 5.5 ? glow : input.form > 4.5 ? ball : input.form > 3.5 ? jag : ball;
                    return half4(rgb, input.colour.a * a);
                }
                if (input.cloud.z > 0.5)
                {
                    // the cloud's cell of the sheet: 4 across, 2 down (row 0 is the sheet's top)
                    float2 uv = (input.cloud.xy + float2(input.corner.x * 0.5 + 0.5, 0.5 - input.corner.y * 0.5)) / float2(4.0, 2.0);
                    uv.y = 1.0 - uv.y;
                    half4 tex = tex2D(_MainTex, uv);
                    return half4(input.colour.rgb * tex.rgb, input.colour.a * tex.a);
                }
                return half4(input.colour.rgb * tint, input.colour.a * shape);
            }
            ENDHLSL
        }
    }
}
