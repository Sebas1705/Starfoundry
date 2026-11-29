using System;
using Godot;
using Starfoundry.Ui;

namespace Starfoundry.Game;

/// <summary>
/// Space ambience: a procedural sky (stars, a soft nebula band, a bright sun disc) whose hue comes from the system seed,
/// a directional light aligned with the sun disc, sky ambient light, soft glow, tonemapping, and a small cloud of drifting dust
/// that follows the camera so movement has a sense of speed and depth.
/// </summary>
public static class Ambience
{
    /// <summary>Multiplies the fog density: 1 at the first world scale, lower with the rock scale (ADR 0054), where rocks are seen kilometres away and 1/0.0012 is only 830 m. Set by the play scene before it builds the sky.</summary>
    public static float FogScale { get; set; } = 1f;

    private const string SkyShader = @"
shader_type sky;

uniform vec3 base_color = vec3(0.02, 0.03, 0.07);
uniform vec3 nebula_color = vec3(0.35, 0.18, 0.55);
uniform vec3 band_normal = vec3(0.0, 1.0, 0.0);
uniform vec3 sun_dir = vec3(0.4, 0.6, -0.7);
uniform vec3 sun_color = vec3(1.0, 0.92, 0.75);
uniform vec3 sun2_dir = vec3(-0.4, 0.5, 0.7);
uniform vec3 sun2_color = vec3(0.0); // a binary star's second sun; black switches it off
uniform float seed_offset = 0.0;

const mat3 ROT = mat3(vec3(0.36, 0.48, -0.8), vec3(-0.8, 0.6, 0.0), vec3(0.48, 0.64, 0.6));

float hash13(vec3 p) {
    uvec3 q = uvec3(ivec3(floor(p + 0.5)) + ivec3(int(seed_offset * 7.0)));
    q *= uvec3(1597334673u, 3812015801u, 2798796415u);
    uint n = (q.x ^ q.y ^ q.z) * 1597334673u;
    return float(n >> 8u) * (1.0 / 16777215.0);
}

vec3 hash33(vec3 p) {
    return vec3(hash13(p), hash13(p + 17.1), hash13(p + 43.7));
}

float vnoise(vec3 p) {
    vec3 i = floor(p);
    vec3 f = fract(p);
    f = f * f * f * (f * (f * 6.0 - 15.0) + 10.0);
    float n000 = hash13(i);
    float n100 = hash13(i + vec3(1.0, 0.0, 0.0));
    float n010 = hash13(i + vec3(0.0, 1.0, 0.0));
    float n110 = hash13(i + vec3(1.0, 1.0, 0.0));
    float n001 = hash13(i + vec3(0.0, 0.0, 1.0));
    float n101 = hash13(i + vec3(1.0, 0.0, 1.0));
    float n011 = hash13(i + vec3(0.0, 1.0, 1.0));
    float n111 = hash13(i + vec3(1.0, 1.0, 1.0));
    return mix(mix(mix(n000, n100, f.x), mix(n010, n110, f.x), f.y),
               mix(mix(n001, n101, f.x), mix(n011, n111, f.x), f.y), f.z);
}

float fbm(vec3 p) {
    float a = 0.5;
    float s = 0.0;
    for (int i = 0; i < 5; i++) {
        s += a * vnoise(p);
        p = ROT * p * 2.03 + 11.7;
        a *= 0.5;
    }
    return s;
}

// One layer of point stars: a random point per cell, a tiny soft dot, a few bright ones.
vec3 stars(vec3 dir, float density, float size) {
    vec3 p = dir * density;
    vec3 cell = floor(p);
    vec3 r = hash33(cell);
    vec3 centre = cell + 0.2 + 0.6 * hash33(cell + 5.3);
    float present = step(0.93, r.x);
    float d = length(p - centre);
    float dot_ = smoothstep(size, 0.0, d);
    float temp = r.y;
    vec3 tint = mix(vec3(1.0, 0.8, 0.6), vec3(0.7, 0.85, 1.0), temp);
    return tint * dot_ * present * (0.4 + 1.6 * r.z * r.z);
}

// Rare bright stars: a hot core with a soft coloured glow, so the sky has a few near stars among the fine ones (depth).
vec3 bright_stars(vec3 dir) {
    vec3 p = dir * 26.0;
    vec3 cell = floor(p);
    vec3 r = hash33(cell + 91.0);
    vec3 centre = cell + 0.25 + 0.5 * hash33(cell + 7.7);
    float present = step(0.955, r.x);
    float d = length(p - centre);
    vec3 tint = mix(vec3(1.0, 0.70, 0.45), vec3(0.62, 0.78, 1.0), r.y);
    float core = smoothstep(0.16, 0.0, d);
    float glow = exp(-d * 7.0) * 0.45;
    return tint * (core * 2.6 + glow) * present * (0.4 + 1.1 * r.z * r.z);
}

uniform vec3 p1_dir = vec3(-0.6, 0.1, 0.5);
uniform vec3 p1_a = vec3(0.8, 0.6, 0.4);
uniform vec3 p1_b = vec3(0.5, 0.3, 0.2);
uniform vec3 p1_atm = vec3(0.6, 0.7, 1.0);
uniform float p1_size = 0.14;
uniform float p1_ring = 1.0;
uniform float p1_bands = 1.0;
uniform vec3 p2_dir = vec3(0.7, -0.1, -0.3);
uniform vec3 p2_a = vec3(0.4, 0.5, 0.6);
uniform vec3 p2_b = vec3(0.3, 0.35, 0.4);
uniform vec3 p2_atm = vec3(0.5, 0.7, 1.0);
uniform float p2_size = 0.045;
uniform float p2_bands = 0.0;
uniform vec3 far_star_dir = vec3(0.1, 0.2, 0.9);
uniform vec3 far_star_color = vec3(1.0, 0.5, 0.35);

// A lit sphere on the sky: banded or rocky surface, a day/night terminator, an atmosphere rim, a faint halo and an optional ring.
// Returns rgb in xyz and the coverage in w (the halo is added with a low coverage so it blends over the stars).
vec4 body(vec3 dir, vec3 bdir, float ang, vec3 ca, vec3 cb, vec3 atm, float bands, float ring, vec3 sdir) {
    bdir = normalize(bdir);
    float c = dot(dir, bdir);
    if (c <= 0.0) return vec4(0.0);
    vec3 t1 = normalize(cross(bdir, abs(bdir.y) > 0.95 ? vec3(1.0, 0.0, 0.0) : vec3(0.0, 1.0, 0.0)));
    vec3 t2 = cross(bdir, t1);
    vec2 p = vec2(dot(dir, t1), dot(dir, t2)) / ang;
    float r = length(p);
    vec3 col = vec3(0.0);
    float a = 0.0;
    if (r < 1.0) {
        float z = sqrt(1.0 - r * r);
        vec3 n = normalize(t1 * p.x + t2 * p.y + bdir * z);
        vec3 axis = normalize(t2 + 0.35 * t1);
        float lat = dot(n, axis);
        float warp = fbm(n * 3.0 + seed_offset) * 2.2;
        float band = sin(lat * 14.0 * bands + warp * 3.0) * 0.5 + 0.5;
        float crater = fbm(n * 6.0 + 9.0);
        vec3 albedo = mix(ca, cb, mix(crater, band, bands));
        // Fine grain: turbulence along the bands (or mottling on a rocky world) and a few darker storm spots.
        float fine = fbm(n * 11.0 + 3.0 + warp);
        albedo *= 0.8 + 0.4 * fine;
        albedo *= 1.0 - 0.3 * smoothstep(0.62, 0.72, fbm(n * 2.2 + 17.0)) * bands;
        float diff = dot(n, normalize(sdir));
        float lit = smoothstep(-0.12, 0.55, diff);
        float rim = pow(1.0 - z, 3.0) * smoothstep(-0.3, 0.5, diff);
        col = albedo * (0.06 + lit * 1.05) + atm * rim * 0.9;
        a = smoothstep(1.0, 0.985, r);
    } else {
        float h = exp(-(r - 1.0) * 9.0);
        col = atm * h * 0.22;
        a = h * 0.5;
    }
    if (ring > 0.5) {
        float ca_ = 0.94, sa_ = 0.34;
        vec2 q = vec2(p.x * ca_ - p.y * sa_, p.x * sa_ + p.y * ca_);
        q.y *= 3.6;
        float rr = length(q);
        float rband = smoothstep(1.45, 1.55, rr) * smoothstep(2.35, 2.2, rr);
        float stripes = 0.7 + 0.3 * sin(rr * 17.0 + seed_offset) * sin(rr * 41.0) + 0.12 * sin(rr * 120.0 + fbm(vec3(rr * 6.0, seed_offset, 1.0)) * 6.0);
        float hidden = (q.y < 0.0 && r < 1.0) ? 0.0 : 1.0;
        float ra = rband * stripes * 0.8 * hidden;
        vec3 rc = mix(ca, cb, 0.5) * (0.35 + 0.8 * max(dot(normalize(vec3(t1 * 0.0 + t2 * 0.4 + bdir * 0.9)), normalize(sdir)), 0.0));
        col = mix(col, rc, ra);
        a = max(a, ra);
    }
    return vec4(col, a);
}

void sky() {
    vec3 dir = normalize(EYEDIR);
    float up = dir.y * 0.5 + 0.5;
    vec3 col = base_color * (0.55 + 0.9 * up);

    // A soft band of nebula, thickest along the great circle around band_normal, broken up by noise.
    float lat = dot(dir, normalize(band_normal));
    float band = exp(-lat * lat * 9.0);
    float clouds = fbm(dir * 2.6 + seed_offset * 7.0);
    float detail = fbm(dir * 7.0 + 3.1);
    float neb = band * smoothstep(0.30, 0.85, clouds) * (0.6 + 0.8 * detail);
    col += nebula_color * neb * 0.55;
    col += nebula_color.zxy * band * smoothstep(0.5, 1.0, detail) * 0.18;

    // Stars: two layers, dimmed where the nebula is bright.
    float clear = 1.0 - 0.6 * neb;
    col += (stars(dir, 90.0, 0.32) + stars(dir, 190.0, 0.28) * 0.7 + stars(dir, 340.0, 0.3) * 0.45) * clear;
    col += bright_stars(dir) * clear;
    // A dense, faint star haze inside the nebula band (the unresolved galactic plane), cut by dark dust lanes.
    float lane = smoothstep(0.35, 0.7, fbm(dir * 4.0 + 21.0));
    col += mix(vec3(0.8, 0.85, 1.0), nebula_color, 0.4) * band * lane * 0.05 * (0.5 + detail);
    col *= 1.0 - 0.45 * band * smoothstep(0.55, 0.8, fbm(dir * 5.5 + 40.0));

    // A far red/blue giant: a point with a soft halo.
    float fs = max(dot(dir, normalize(far_star_dir)), 0.0);
    col += far_star_color * (smoothstep(0.99985, 0.99995, fs) * 3.0 + pow(fs, 900.0) * 0.5 + pow(fs, 60.0) * 0.05);

    // Distant bodies, lit by the sun of the system.
    vec4 b1 = body(dir, p1_dir, p1_size, p1_a, p1_b, p1_atm, p1_bands, p1_ring, sun_dir);
    col = mix(col, b1.rgb, clamp(b1.a, 0.0, 1.0));
    vec4 b2 = body(dir, p2_dir, p2_size, p2_a, p2_b, p2_atm, p2_bands, 0.0, sun_dir);
    col = mix(col, b2.rgb, clamp(b2.a, 0.0, 1.0));

    // Sun: a bright core, a tight halo, a wide glow and a faint horizontal lens streak.
    float s = max(dot(dir, normalize(sun_dir)), 0.0);
    float disc = smoothstep(0.9985, 0.9993, s);
    float halo = pow(s, 220.0) * 0.9 + pow(s, 24.0) * 0.18 + pow(s, 6.0) * 0.05;
    vec3 sd = normalize(sun_dir);
    vec3 side = normalize(cross(sd, vec3(0.0, 1.0, 0.0)) + vec3(0.0001));
    float along = dot(dir - sd * dot(dir, sd), side);
    float streak = exp(-abs(dot(dir - sd * dot(dir, sd), cross(sd, side))) * 90.0) * exp(-abs(along) * 5.0) * step(0.0, dot(dir, sd));
    col += sun_color * (disc * 6.0 + halo + streak * 0.07);
    float s2 = max(dot(dir, normalize(sun2_dir)), 0.0);
    col += sun2_color * (smoothstep(0.9989, 0.9995, s2) * 5.0 + pow(s2, 160.0) * 0.55 + pow(s2, 18.0) * 0.1);

    COLOR = col;
}
";

    private static WorldEnvironment? _env;
    private static ShaderMaterial? _skyMaterial;
    private static DirectionalLight3D? _sun, _rim, _sun2;
    private static MeshInstance3D? _glare;
    private static ShaderMaterial? _glareMaterial;
    private static Viewport? _viewport;
    private static GpuParticles3D? _dust, _farDust;
    private static StandardMaterial3D? _dustMaterial, _farDustMaterial;
    private static Godot.Environment? _environment;
    private static MeshInstance3D? _streaks;
    private static StandardMaterial3D? _streakMaterial;
    private static Vector3 _tracked;

    /// <summary>Tells the ambience where the ship is (world position); its frame-to-frame speed drives the motion streaks and the haze.</summary>
    public static void Track(Vector3 shipPosition) => _tracked = shipPosition;

    private static Vector3 _lastPos;

    /// <summary>
    /// A rebase of the view origin (ADR 0053, Play.RebaseView) moved every world position by <paramref name="originShift"/> cells the other way. The ambience is camera relative (the sky,
    /// the sun glare, the dust and the haze follow the camera and need nothing), but the speed of the ship is the step of its tracked position, so both stored positions shift too: no
    /// velocity spike, no one-frame stop of the streaks. The streak specks are fixed in the world and wrap inside a box, so <see cref="DrawStreaks"/> adds the phase of the origin.
    /// </summary>
    public static void Rebase((long X, long Y, long Z) originShift)
    {
        var d = new Vector3(originShift.X, originShift.Y, originShift.Z);
        _tracked -= d;
        _lastPos -= d;
    }

    /// <summary>The view origin modulo the streak box, per axis: the lattice of specks stays where it was in the world when the origin moves by a multiple of 1,000 (not of 60). Zero at the origin.</summary>
    private static Vector3 StreakPhase()
    {
        float P(long c) => (float)(((c % (2L * (long)StreakBox)) + 2L * (long)StreakBox) % (2L * (long)StreakBox));
        return new Vector3(P(View.OriginX), P(View.OriginY), P(View.OriginZ));
    }

    private static ulong _currentSeed = ulong.MaxValue;

    /// <summary>A stable seed for a system of a galaxy (so each system gets its own sky).</summary>
    public static ulong SystemSeed(ulong galaxySeed, int system) => Mix(galaxySeed ^ ((ulong)(system + 1) * 0x9E3779B97F4A7C15UL));

    // ---- look constants (proposal values, tuned by eye on the shots of docs/prototypes/lighting-pass.md) -----------

    /// <summary>Exposure and white point of the ACES tone mapper (AgX was tried on the same shots: it washed the hull to white and greyed the nebula, so ACES stays).</summary>
    private const float Exposure = 1.0f, WhitePoint = 6.0f;
    /// <summary>Bloom: emitters above the threshold glow, the rest stays crisp.</summary>
    private const float GlowThreshold = 0.9f, GlowIntensity = 0.75f, GlowBloomAmount = 0.1f, GlowScale = 2.0f;
    /// <summary>Distance (client units, inside the camera's far plane) of the glare quad that carries the sun's lens flare.</summary>
    private const float GlareDistance = 380f;

    private static Node? _root;
    private static StarLight _star = StarLight.YellowDwarf;
    private static Vector3 _sunDir = Vector3.Up;
    private static QualityProfile _profile = GraphicsQualities.ProfileOf(GraphicsQualities.Default);
    private static Color _keyTint = Colors.White;

    /// <summary>The colour of the light of the star of the system the ship is in.</summary>
    public static Color KeyTint => _keyTint;

    /// <summary>True while the quality level adds the extra interior lamps (cockpit second lamp, floor bounce). Module models read it when they are built; <see cref="ApplyQuality"/> flips the ones already in the tree.</summary>
    public static bool InteriorExtras => _profile.InteriorExtras;

    /// <summary>The group of the optional interior lamps, so a quality change can switch them without rebuilding the models.</summary>
    public const string InteriorExtraGroup = "interior_extra";

    /// <summary>The profile the renderer can really run: the Compatibility renderer has no SSAO, no clustered shadow atlas to speak of and a small per-object light limit, so it always gets Low.</summary>
    private static QualityProfile EffectiveProfile(GraphicsQuality q)
    {
        bool compatibility = RenderingServer.GetCurrentRenderingMethod() == "gl_compatibility";
        return GraphicsQualities.ProfileOf(compatibility ? GraphicsQuality.Low : q);
    }

    /// <summary>Builds the environment, sun light and dust under <paramref name="root"/> and tints them for the seed and the star type (<paramref name="starId"/>, null for the home star).</summary>
    public static void Build(Node3D root, ulong systemSeed, string? starId = null)
    {
        _skyMaterial = new ShaderMaterial { Shader = new Shader { Code = SkyShader } };
        _profile = EffectiveProfile(SettingsStore.Current.Graphics);
        var environment = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Sky,
            Sky = new Sky { SkyMaterial = _skyMaterial, RadianceSize = Sky.RadianceSizeEnum.Size128 },
            AmbientLightSource = Godot.Environment.AmbientSource.Sky,
            // Lowered from 1.35: with the sun shadowed, the side turned away from the star is meant to be dark (lamps carry the rooms).
            AmbientLightEnergy = _profile.AmbientEnergy,
            ReflectedLightSource = Godot.Environment.ReflectionSource.Sky,
            TonemapMode = Godot.Environment.ToneMapper.Aces,
            TonemapExposure = Exposure,
            TonemapWhite = WhitePoint,
            GlowEnabled = true,
            GlowIntensity = GlowIntensity,
            GlowStrength = 1.0f,
            GlowBloom = GlowBloomAmount,
            GlowHdrThreshold = GlowThreshold,
            GlowHdrScale = GlowScale,
            GlowBlendMode = Godot.Environment.GlowBlendModeEnum.Screen,
            // A very thin tinted haze: distant deposits and stations fall into the dark with a hint of the system colour.
            FogEnabled = true,
            FogMode = Godot.Environment.FogModeEnum.Exponential,
            FogDensity = 0.0012f * FogScale,
            FogSkyAffect = 0.0f,
            FogLightEnergy = 0.8f,
            AdjustmentEnabled = true,
            AdjustmentContrast = 1.08f,
            AdjustmentSaturation = 1.08f,
        };
        _environment = environment;
        _env = new WorldEnvironment { Environment = environment };
        root.AddChild(_env);
        _root = root;
        _viewport = root.IsInsideTree() ? root.GetViewport() : null;

        // The key light: the star. Colour and strength come from its type; it is the only light that casts shadows.
        _sun = new DirectionalLight3D { LightEnergy = 1.1f, ShadowEnabled = false, Name = "Sun" };
        root.AddChild(_sun);
        // Binary stars: a second, cooler sun without shadows (switched on by Retint).
        _sun2 = new DirectionalLight3D { LightEnergy = 0f, ShadowEnabled = false, Visible = false, Name = "SecondSun" };
        root.AddChild(_sun2);
        // A faint rim light from behind the shadow side, in the sky tint: a bright edge on the dark faces of hulls and rocks without flattening them.
        _rim = new DirectionalLight3D { LightEnergy = 0.2f, ShadowEnabled = false, LightSpecular = 1f, Name = "Rim" };
        root.AddChild(_rim);

        // Small decorative meshes (glow strips, sparks, puffs) never cast: the shadow pass draws the hull and the big hardware only.
        var shadowTree = root.GetTree();
        shadowTree.NodeAdded += NoShadowFromDecoration;
        root.TreeExiting += () => shadowTree.NodeAdded -= NoShadowFromDecoration;

        _glare = BuildGlare();
        root.AddChild(_glare);

        SettingsStore.Changed += OnSettingsChanged;
        root.TreeExiting += () => SettingsStore.Changed -= OnSettingsChanged;

        _dust = BuildDust(false);
        root.AddChild(_dust);
        _farDust = BuildDust(true);
        root.AddChild(_farDust);
        _dust.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        _farDust.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;

        // The dust cloud follows the camera so the specks stay around the viewer while they stay put in the world.
        var tree = root.GetTree();
        void Follow()
        {
            if (_dust is null || !GodotObject.IsInstanceValid(_dust)) return;
            var cam = _dust.GetViewport()?.GetCamera3D();
            if (cam is null) return;
            _dust.GlobalPosition = cam.GlobalPosition;
            if (_farDust is not null && GodotObject.IsInstanceValid(_farDust)) _farDust.GlobalPosition = cam.GlobalPosition;
        }
        _streaks = BuildStreaks();
        root.AddChild(_streaks);
        _lastPos = Vector3.Zero;
        bool hasLast = false;
        var velocity = Vector3.Zero;
        void Update()
        {
            Follow();
            var cam = _dust?.GetViewport()?.GetCamera3D();
            if (cam is null || _streaks is null || !GodotObject.IsInstanceValid(_streaks)) return;
            double dt = tree.Root.GetProcessDeltaTime();
            var p = _tracked;
            if (hasLast && dt > 1e-4 && (p - _lastPos).Length() < 120f * (float)dt) // a bigger step is a teleport (a jump, a respawn), not flight
            {
                // The velocity vector in the world, smoothed so a sudden start or stop eases in and the streaks never snap.
                var v = (p - _lastPos) / (float)dt;
                velocity = velocity.Lerp(v, (float)Math.Min(1.0, dt * 8.0));
            }
            else if (hasLast) velocity = Vector3.Zero;
            // Above 120 cells per second the position step looks like a teleport: the cruise drives (up to 10 Mm/s) report their velocity from the simulation instead.
            if (ReportedVelocity is { } reported && reported.LengthSquared() > 120f * 120f) velocity = velocity.Lerp(reported, (float)Math.Min(1.0, dt * 8.0));
            if (ForcedVelocity is { } forced) velocity = forced; // scripted shots (--streak-shot)
            _lastPos = p;
            hasLast = true;
            float speed = velocity.Length();
            float k = Mathf.Clamp((speed - StreakStartSpeed) / (StreakFullSpeed - StreakStartSpeed), 0f, 1f);
            k = k * k * (3f - 2f * k); // eased fade in with speed
            _streaks.Visible = k > 0.01f;
            _streaks.GlobalTransform = Transform3D.Identity; // the mesh is built in world space
            DrawStreaks(cam.GlobalPosition, velocity, k);
            if (_environment is not null) _environment.FogDensity = (0.0012f + 0.0012f * k) * FogScale;
            UpdateSun(cam, tree.Root.GetProcessDeltaTime());
        }
        tree.ProcessFrame += Update;
        root.TreeExiting += () => tree.ProcessFrame -= Update;

        _currentSeed = ulong.MaxValue;
        _currentStar = null;
        Retint(systemSeed, starId);
        ApplyQuality();
    }

    private static (float Az, float El)? ForcedSun
    {
        get
        {
            foreach (string a in OS.GetCmdlineUserArgs())
                if (a.StartsWith("--sun=", StringComparison.Ordinal))
                {
                    var parts = a["--sun=".Length..].Split(',');
                    if (parts.Length == 2 && float.TryParse(parts[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float az) && float.TryParse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float el))
                        return (az, el);
                }
            return null;
        }
    }

    private static string? _currentStar;
    private static double _pulseTime;

    private static void OnSettingsChanged() => ApplyQuality();

    /// <summary>
    /// Applies the graphics quality of the settings to the running scene: shadows (cascades, atlas, distance, bias), anti-aliasing of the main view,
    /// ambient occlusion, ambient strength, fog scattering, the sun glare and the optional interior lamps. Safe to call at any time (Settings changes it live).
    /// </summary>
    public static void ApplyQuality()
    {
        _profile = EffectiveProfile(SettingsStore.Current.Graphics);
        var p = _profile;
        if (_environment is not null)
        {
            _environment.AmbientLightEnergy = p.AmbientEnergy;
            _environment.FogSunScatter = p.FogSunScatter;
            _environment.SsaoEnabled = p.Ssao;
            if (p.Ssao) { _environment.SsaoRadius = 0.6f; _environment.SsaoIntensity = 1.8f; _environment.SsaoPower = 1.6f; _environment.SsaoDetail = 0.5f; }
        }
        if (_sun is not null && GodotObject.IsInstanceValid(_sun))
        {
            _sun.ShadowEnabled = p.Shadows;
            _sun.DirectionalShadowMode = p.ShadowSplits >= 2 ? DirectionalLight3D.ShadowMode.Parallel2Splits : DirectionalLight3D.ShadowMode.Orthogonal;
            _sun.DirectionalShadowMaxDistance = Math.Max(p.ShadowDistance, 1f);
            _sun.DirectionalShadowSplit1 = 0.2f; // the near cascade covers the ship and its neighbours, the far one the rocks around
            _sun.DirectionalShadowBlendSplits = true;
            _sun.DirectionalShadowFadeStart = 0.85f; // shadows fade out near the limit instead of popping
            _sun.ShadowBias = 0.03f;
            _sun.ShadowNormalBias = 1.2f;
            _sun.ShadowBlur = 1.4f;
        }
        if (p.Shadows)
        {
            RenderingServer.DirectionalShadowAtlasSetSize(p.ShadowAtlas, true);
            RenderingServer.DirectionalSoftShadowFilterSetQuality(p.ShadowSplits >= 2 ? RenderingServer.ShadowQuality.SoftMedium : RenderingServer.ShadowQuality.SoftLow);
        }
        if (_viewport is not null && GodotObject.IsInstanceValid(_viewport))
            _viewport.Msaa3D = p.Msaa >= 4 ? Viewport.Msaa.Msaa4X : p.Msaa >= 2 ? Viewport.Msaa.Msaa2X : Viewport.Msaa.Disabled;
        if (_glare is not null && GodotObject.IsInstanceValid(_glare)) _glare.Visible = p.SunGlare;
        if (_root is not null && GodotObject.IsInstanceValid(_root) && _root.IsInsideTree())
            foreach (var n in _root.GetTree().GetNodesInGroup(InteriorExtraGroup))
                if (n is Node3D n3 && GodotObject.IsInstanceValid(n3)) n3.Visible = p.InteriorExtras;
    }

    /// <summary>Decorative meshes (the emissive strips and lamps, sparks, puffs) do not cast shadows.</summary>
    private static void NoShadowFromDecoration(Node n)
    {
        if (n is not MeshInstance3D mi) return;
        string name = mi.Name;
        if (name.StartsWith("Glow", StringComparison.Ordinal) || name.StartsWith("Sparks", StringComparison.Ordinal) || name.StartsWith("Puffs", StringComparison.Ordinal) || name == "Swirl")
            mi.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
    }

    /// <summary>
    /// The star's per-frame work: the pulsar's gentle flicker (under 10 percent, about 1.3 Hz) and the glare quad that sits on the sun's direction
    /// in front of the camera (depth tested, so rocks, the hull and the cockpit frame cover it, and it fades in as the view turns towards the sun).
    /// </summary>
    private static void UpdateSun(Camera3D cam, double dt)
    {
        _pulseTime += dt;
        if (_sun is not null && GodotObject.IsInstanceValid(_sun) && _star.PulseDepth > 0f)
        {
            float pulse = 1f + _star.PulseDepth * MathF.Sin((float)_pulseTime * 8.2f);
            _sun.LightEnergy = _star.Energy * pulse;
        }
        if (_glare is null || !GodotObject.IsInstanceValid(_glare) || !_glare.Visible || _glareMaterial is null) return;
        float facing = Mathf.Clamp((-cam.GlobalTransform.Basis.Z).Dot(_sunDir), 0f, 1f);
        float k = Mathf.Clamp((facing - 0.35f) / 0.65f, 0f, 1f);
        k *= k;
        _glare.GlobalPosition = cam.GlobalPosition + _sunDir * GlareDistance;
        _glareMaterial.SetShaderParameter("strength", k);
        _glareMaterial.SetShaderParameter("tint", new Vector3(_keyTint.R, _keyTint.G, _keyTint.B));
    }

    private const string GlareShader = @"
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, fog_disabled, shadows_disabled;

uniform float strength = 0.0;
uniform vec3 tint = vec3(1.0, 0.95, 0.85);
uniform float size = 150.0;

void vertex() {
    // A camera-facing quad: the model's position only, the rotation of the camera.
    MODELVIEW_MATRIX = VIEW_MATRIX * mat4(INV_VIEW_MATRIX[0], INV_VIEW_MATRIX[1], INV_VIEW_MATRIX[2], MODEL_MATRIX[3]);
    VERTEX.xy *= size;
}

void fragment() {
    vec2 p = UV * 2.0 - 1.0;
    float r = length(p);
    float core = exp(-r * r * 22.0) * 0.9;
    float halo = 0.22 / (1.0 + r * r * 90.0);
    float streak_h = exp(-abs(p.y) * 90.0) * exp(-abs(p.x) * 3.2) * 0.35;
    float streak_v = exp(-abs(p.x) * 140.0) * exp(-abs(p.y) * 6.0) * 0.12;
    float edge = smoothstep(1.0, 0.7, max(abs(p.x), abs(p.y)));
    float g = (core + halo + streak_h + streak_v) * edge * strength;
    ALBEDO = tint * g * 1.6;
    ALPHA = 1.0;
}
";

    /// <summary>The sun glare: one additive quad, one draw call.</summary>
    private static MeshInstance3D BuildGlare()
    {
        _glareMaterial = new ShaderMaterial { Shader = new Shader { Code = GlareShader } };
        return new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(1f, 1f) },
            MaterialOverride = _glareMaterial,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            ExtraCullMargin = 4096f,
            Name = "SunGlare",
        };
    }

    /// <summary>Gives the sky, the sun and the dust the colours of another system; <paramref name="starId"/> (the star type of the system, null for the home star) sets the key light.</summary>
    public static void Retint(ulong systemSeed, string? starId = null)
    {
        if (_skyMaterial is null || _sun is null || (systemSeed == _currentSeed && starId == _currentStar)) return;
        _currentSeed = systemSeed;
        _currentStar = starId;
        _star = StarLight.For(starId);
        var rng = new RandomNumberGenerator { Seed = systemSeed };

        float hue = rng.Randf();
        var baseColor = Color.FromHsv(hue, 0.45f, 0.055f);
        var nebula = Color.FromHsv((hue + 0.12f + rng.Randf() * 0.25f) % 1f, 0.55f + rng.Randf() * 0.3f, 0.7f);
        // The key light follows the star type (a client-only table); the seed only nudges it a little so two systems of one type are not twins.
        var seedSun = Color.FromHsv(0.08f + rng.Randf() * 0.1f, 0.15f + rng.Randf() * 0.3f, 1f);
        var sunColor = new Color(_star.R, _star.G, _star.B).Lerp(seedSun, 0.15f);
        _keyTint = sunColor;

        // The sun sits above the horizon (so the light comes from above) at a seed-dependent azimuth and height.
        float az = rng.Randf() * Mathf.Tau;
        float el = Mathf.DegToRad(12f + rng.Randf() * 50f);
        if (ForcedSun is { } fs) { az = Mathf.DegToRad(fs.Az); el = Mathf.DegToRad(fs.El); } // a test flag: --sun=azimuth,elevation (degrees) for reproducible shots
        var sunDir = new Vector3(Mathf.Cos(el) * Mathf.Cos(az), Mathf.Sin(el), Mathf.Cos(el) * Mathf.Sin(az)).Normalized();
        var bandNormal = new Vector3(rng.Randf() - 0.5f, rng.Randf() * 0.8f + 0.2f, rng.Randf() - 0.5f).Normalized();

        _skyMaterial.SetShaderParameter("base_color", new Vector3(baseColor.R, baseColor.G, baseColor.B));
        _skyMaterial.SetShaderParameter("nebula_color", new Vector3(nebula.R, nebula.G, nebula.B));
        _skyMaterial.SetShaderParameter("sun_color", new Vector3(sunColor.R, sunColor.G, sunColor.B));
        _skyMaterial.SetShaderParameter("sun_dir", sunDir);
        _sunDir = sunDir;
        _skyMaterial.SetShaderParameter("band_normal", bandNormal);
        _skyMaterial.SetShaderParameter("seed_offset", rng.Randf() * 40f);

        // Two distant bodies (a gas giant, often ringed, and a small world) and a far giant star, away from the sun.
        Vector3 Spot(float minElDeg, float maxElDeg, Vector3 avoid, float maxDot)
        {
            for (int i = 0; i < 20; i++)
            {
                float a = rng.Randf() * Mathf.Tau, e = Mathf.DegToRad(minElDeg + rng.Randf() * (maxElDeg - minElDeg));
                var d = new Vector3(Mathf.Cos(e) * Mathf.Cos(a), Mathf.Sin(e), Mathf.Cos(e) * Mathf.Sin(a));
                if (d.Dot(avoid) < maxDot) return d;
            }
            return -avoid;
        }
        var g = Spot(-25f, 35f, sunDir, 0.4f);
        var gasHue = rng.Randf();
        var ga = Color.FromHsv(gasHue, 0.35f + rng.Randf() * 0.4f, 0.85f);
        var gb = Color.FromHsv((gasHue + 0.05f + rng.Randf() * 0.08f) % 1f, 0.5f + rng.Randf() * 0.3f, 0.45f);
        var gatm = Color.FromHsv((gasHue + 0.5f) % 1f, 0.3f, 1f);
        _skyMaterial.SetShaderParameter("p1_dir", g);
        _skyMaterial.SetShaderParameter("p1_a", new Vector3(ga.R, ga.G, ga.B));
        _skyMaterial.SetShaderParameter("p1_b", new Vector3(gb.R, gb.G, gb.B));
        _skyMaterial.SetShaderParameter("p1_atm", new Vector3(gatm.R, gatm.G, gatm.B));
        _skyMaterial.SetShaderParameter("p1_size", 0.05f + rng.Randf() * 0.05f);
        _skyMaterial.SetShaderParameter("p1_ring", rng.Randf() < 0.45f ? 1f : 0f);
        _skyMaterial.SetShaderParameter("p1_bands", 1f);
        var w = Spot(-30f, 40f, g, 0.8f);
        var wa = Color.FromHsv(rng.Randf(), 0.25f + rng.Randf() * 0.35f, 0.7f);
        var wb = wa.Darkened(0.5f);
        _skyMaterial.SetShaderParameter("p2_dir", w);
        _skyMaterial.SetShaderParameter("p2_a", new Vector3(wa.R, wa.G, wa.B));
        _skyMaterial.SetShaderParameter("p2_b", new Vector3(wb.R, wb.G, wb.B));
        _skyMaterial.SetShaderParameter("p2_atm", new Vector3(0.5f, 0.75f, 1f));
        _skyMaterial.SetShaderParameter("p2_size", 0.03f + rng.Randf() * 0.035f);
        _skyMaterial.SetShaderParameter("p2_bands", rng.Randf() < 0.3f ? 0.6f : 0f);
        var fsc = rng.Randf() < 0.5f ? new Color(1f, 0.45f, 0.3f) : new Color(0.55f, 0.7f, 1f);
        _skyMaterial.SetShaderParameter("far_star_dir", Spot(-10f, 50f, sunDir, 0.2f));
        _skyMaterial.SetShaderParameter("far_star_color", new Vector3(fsc.R, fsc.G, fsc.B));
        if (_environment is not null) _environment.FogLightColor = baseColor.Lerp(nebula, 0.3f).Lightened(0.1f);
        // The dust catches the colour of the system: cool near the star, tinted by the nebula far away.
        if (_dustMaterial is not null) _dustMaterial.AlbedoColor = new Color(0.75f, 0.82f, 1f, 0.55f).Lerp(sunColor, 0.25f) with { A = 0.55f };
        if (_farDustMaterial is not null) _farDustMaterial.AlbedoColor = nebula.Lerp(Colors.White, 0.35f) with { A = 0.22f };

        // The light travels from the sun towards the scene: its forward (-Z) axis points opposite the sun direction.
        _sun.LightColor = sunColor;
        _sun.LightEnergy = _star.Energy;
        if (_sun2 is not null)
        {
            var c2 = new Color(_star.SecondR, _star.SecondG, _star.SecondB);
            _sun2.Visible = _star.Binary;
            _sun2.LightColor = c2;
            _sun2.LightEnergy = _star.Binary ? 0.7f : 0f;
            _skyMaterial.SetShaderParameter("sun2_color", _star.Binary ? new Vector3(c2.R, c2.G, c2.B) : Vector3.Zero);
        }
        if (_rim is not null) _rim.LightColor = nebula.Lerp(new Color(0.7f, 0.82f, 1f), 0.6f).Lightened(0.25f);
        _seedSunDir = sunDir;
        _realSunWeight = 0f;
        AimLights(sunDir);
    }

    private static Vector3 _seedSunDir = Vector3.Up;
    private static Vector3 _realSunDir = Vector3.Up;
    private static float _realSunWeight;

    /// <summary>
    /// The direction of the key light, the sky's sun and the glare: the sun's, the second sun's (a binary) and the rim light that stands behind the shadow side.
    /// </summary>
    private static void AimLights(Vector3 sunDir)
    {
        if (_sun is null || _skyMaterial is null) return;
        var up = Mathf.Abs(sunDir.Y) > 0.95f ? Vector3.Right : Vector3.Up;
        _sun.Basis = Basis.LookingAt(-sunDir, up);
        _sunDir = sunDir;
        _skyMaterial.SetShaderParameter("sun_dir", sunDir);
        if (_sun2 is not null)
        {
            // A binary's second sun stands about 35 degrees away and lower, in its own colour, without shadows.
            float a2 = Mathf.DegToRad(35f);
            var sun2Dir = new Vector3(sunDir.X * Mathf.Cos(a2) - sunDir.Z * Mathf.Sin(a2), Mathf.Max(0.15f, sunDir.Y * 0.6f), sunDir.X * Mathf.Sin(a2) + sunDir.Z * Mathf.Cos(a2)).Normalized();
            _sun2.Basis = Basis.LookingAt(-sun2Dir, Mathf.Abs(sun2Dir.Y) > 0.95f ? Vector3.Right : Vector3.Up);
            _skyMaterial.SetShaderParameter("sun2_dir", sun2Dir);
        }
        if (_rim is not null)
        {
            // The rim stands behind the shadow side of the scene (the sun's direction turned round, a little above the horizon) in the cool sky tint.
            var rimFrom = new Vector3(-sunDir.X, 0.28f, -sunDir.Z).Normalized();
            _rim.Basis = Basis.LookingAt(-rimFrom, Vector3.Up);
        }
    }

    /// <summary>The direction of the star in the view at this moment (the sun the planets are lit by) and how much of the real direction the light and sky use (ADR 0056).</summary>
    public static Vector3 RealSunDirection => _realSunDir;

    /// <summary>
    /// Inside a system bubble the star is a real place: far from the anchor the sun of the sky, the key light and the glare turn to the true direction of the star
    /// (<paramref name="toStar"/>, a unit vector in the view) by <paramref name="weight"/> (0 keeps the seeded sun of the working area, 1 is all real). Cheap to call every frame.
    /// </summary>
    public static void SetRealSun(Vector3 toStar, float weight)
    {
        _realSunDir = toStar.LengthSquared() < 1e-9f ? _seedSunDir : toStar.Normalized();
        weight = Mathf.Clamp(weight, 0f, 1f);
        if (weight <= 0f && _realSunWeight <= 0f) return; // nothing to do while the seeded sun stands
        _realSunWeight = weight;
        var d = _seedSunDir.Lerp(_realSunDir, weight);
        if (d.LengthSquared() < 1e-6f) d = _realSunDir;
        var dir = d.Normalized();
        if (dir.DistanceSquaredTo(_sunDir) < 1e-8f) return;
        AimLights(dir);
    }

    /// <summary>Above this speed (cells per second) the streaks stop following the true motion (see <see cref="DrawStreaks"/>): the apparent rate they stream at and their length.</summary>
    public const float WarpStartSpeed = 1500f, WarpApparentSpeed = 700f, WarpStreakLength = 44f;

    private const float StreakStartSpeed = 1.2f, StreakFullSpeed = 16f;
    private const int StreakCount = 260;
    private const float StreakBox = 30f;
    /// <summary>Tunable look of the streaks: the exposure (seconds of travel drawn as a line), the shortest and longest line, the half width at rest and the extra at speed, and the peak brightness. Raised in round 8: inside the cockpit windows the lines were thin and short.</summary>
    public const float StreakExposure = 0.2f, StreakMinLength = 0.6f, StreakMaxLength = 16f, StreakHalfWidth = 0.035f, StreakHalfWidthFast = 0.02f, StreakPeak = 1.0f;

    /// <summary>Where the motion streaks stand (offsets of the specks inside a box that follows the camera) and how they are drawn.</summary>
    private static Vector3[] _streakSeeds = Array.Empty<Vector3>();
    private static ImmediateMesh? _streakMesh;

    /// <summary>
    /// The motion streaks: fixed specks of the world seen from the moving ship (ADR 0033). Each one is a thin quad drawn from the speck towards
    /// the direction of travel, so the lines converge on the point the ship is heading to and flow past opposite to the motion. They are built
    /// in world space from the velocity vector and the camera position, so nothing about them depends on the camera's up or on a particle's own
    /// velocity (the particle version aligned to a nearly zero velocity and drew vertical lines).
    /// </summary>
    private static MeshInstance3D BuildStreaks()
    {
        _streakMaterial = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            VertexColorUseAsAlbedo = true,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            NoDepthTest = false,
        };
        var rng = new Random(7741);
        _streakSeeds = new Vector3[StreakCount];
        for (int i = 0; i < StreakCount; i++)
            _streakSeeds[i] = new Vector3((float)rng.NextDouble(), (float)rng.NextDouble(), (float)rng.NextDouble()) * (2f * StreakBox);
        _streakMesh = new ImmediateMesh();
        return new MeshInstance3D
        {
            Mesh = _streakMesh,
            MaterialOverride = _streakMaterial,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            ExtraCullMargin = 4096f,
            Visible = false,
            Name = "MotionStreaks",
        };
    }

    /// <summary>
    /// Rebuilds the streak quads for the camera at <paramref name="cam"/> and the world velocity <paramref name="velocity"/> (units per second).
    /// <paramref name="fade"/> is 0 at rest and 1 from <see cref="StreakFullSpeed"/> on. Public so a headless shot can check the geometry.
    /// </summary>
    public static void DrawStreaks(Vector3 cam, Vector3 velocity, float fade)
    {
        if (_streakMesh is null) return;
        _streakMesh.ClearSurfaces();
        DebugSegments?.Clear();
        float speed = velocity.Length();
        if (fade <= 0.01f || speed < 0.2f) return;
        var dir = velocity / speed;
        // The exposure of the line: the distance the ship covers in a short time, so a streak is longer the faster the ship flies.
        // The system drive (ADR 0056) covers a whole box (60 cells) in a thousandth of a second: the real motion would only shimmer. Past WarpStartSpeed the specks stream past
        // at a fixed apparent rate along the heading instead (lines longer, so the speed still reads), and the real position is left out of the wrap.
        bool warp = speed > WarpStartSpeed;
        float length = warp ? WarpStreakLength : Mathf.Clamp(speed * StreakExposure, StreakMinLength, StreakMaxLength);
        var wrapCam = warp ? dir * (float)(Time.GetTicksMsec() / 1000.0 * WarpApparentSpeed) : cam;
        float half = StreakHalfWidth + StreakHalfWidthFast * Mathf.Clamp(speed / 24f, 0f, 1f);
        bool began = false; // a surface with no vertices is an engine error, so it is begun with the first quad
        float box = 2f * StreakBox;
        var phase = StreakPhase();
        for (int i = 0; i < StreakCount; i++)
        {
            var seed = _streakSeeds[i];
            // The speck is fixed in the world: its offset from the camera wraps inside the box, so the field is endless and never moves with the ship.
            var rel = new Vector3(Wrap(seed.X - wrapCam.X - phase.X, box), Wrap(seed.Y - wrapCam.Y - phase.Y, box), Wrap(seed.Z - wrapCam.Z - phase.Z, box)) - new Vector3(StreakBox, StreakBox, StreakBox);
            float dist = rel.Length();
            if (dist < 2.5f) continue;
            // Fade at the edge of the box (a speck wraps there) and very close to the eye.
            float edge = Mathf.Clamp((StreakBox - Mathf.Max(Mathf.Abs(rel.X), Mathf.Max(Mathf.Abs(rel.Y), Mathf.Abs(rel.Z)))) / 5f, 0f, 1f);
            float near = Mathf.Clamp((dist - 2.5f) / 4f, 0f, 1f);
            float a = StreakPeak * fade * edge * near * (0.45f + 0.55f * (seed.X * 7.31f % 1f));
            if (a < 0.01f) continue;
            var p0 = cam + rel;                 // where the speck is
            var p1 = p0 + dir * length;         // the line points towards where the ship is heading: the speck slides back along it
            var side = rel.Cross(dir);
            if (side.LengthSquared() < 1e-6f) continue; // exactly ahead or behind: it is a point, not a line
            DebugSegments?.Add((p0, p1));
            if (!began) { _streakMesh.SurfaceBegin(Mesh.PrimitiveType.Triangles); began = true; }
            side = side.Normalized() * half * Mathf.Clamp(dist / 10f, 0.7f, 3f);
            var head = new Color(0.82f, 0.9f, 1f, a);
            var tail = new Color(0.82f, 0.9f, 1f, 0f);
            // p0 is the bright end (the speck), p1 fades out.
            _streakMesh.SurfaceSetColor(head); _streakMesh.SurfaceAddVertex(p0 - side);
            _streakMesh.SurfaceSetColor(head); _streakMesh.SurfaceAddVertex(p0 + side);
            _streakMesh.SurfaceSetColor(tail); _streakMesh.SurfaceAddVertex(p1 + side);
            _streakMesh.SurfaceSetColor(head); _streakMesh.SurfaceAddVertex(p0 - side);
            _streakMesh.SurfaceSetColor(tail); _streakMesh.SurfaceAddVertex(p1 + side);
            _streakMesh.SurfaceSetColor(tail); _streakMesh.SurfaceAddVertex(p1 - side);
        }
        if (began) _streakMesh.SurfaceEnd();
    }

    /// <summary>The ship's world velocity in cells per second from the simulation, set every frame by the game (null when there is none); only the fast flight uses it.</summary>
    public static Vector3? ReportedVelocity;

    /// <summary>A scripted shot sets the world velocity the streaks use (units per second); null in play.</summary>
    public static Vector3? ForcedVelocity;

    /// <summary>When not null, <see cref="DrawStreaks"/> records each line it draws (the speck and the far end), for the streak shot to check against the view.</summary>
    public static System.Collections.Generic.List<(Vector3 From, Vector3 To)>? DebugSegments;

    private static float Wrap(float v, float size) => v - size * Mathf.Floor(v / size);

    /// <summary>The near dust (small, fast specks that give the feel of speed) or the far dust (bigger, dimmer, slower motes spread wide, for depth).</summary>
    private static GpuParticles3D BuildDust(bool far)
    {
        var process = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
            EmissionBoxExtents = far ? new Vector3(140f, 90f, 140f) : new Vector3(45f, 30f, 45f),
            Direction = new Vector3(0.3f, -0.1f, 0.2f),
            Spread = 180f,
            InitialVelocityMin = far ? 0.02f : 0.1f,
            InitialVelocityMax = far ? 0.15f : 0.5f,
            Gravity = Vector3.Zero,
            ScaleMin = far ? 2.0f : 0.5f,
            ScaleMax = far ? 5.0f : 1.4f,
        };
        // A soft round dot: a plain quad showed up as a small light square when a speck drifted close to the camera.
        var dot = new Gradient();
        dot.SetColor(0, new Color(1f, 1f, 1f, 1f));
        dot.SetColor(1, new Color(1f, 1f, 1f, 0f));
        var dotTex = new GradientTexture2D { Gradient = dot, Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(1f, 0.5f), Width = 32, Height = 32 };
        var mesh = new QuadMesh { Size = new Vector2(0.09f, 0.09f) };
        var material = new StandardMaterial3D
        {
            AlbedoTexture = dotTex,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = far ? new Color(0.6f, 0.65f, 0.9f, 0.22f) : new Color(0.75f, 0.82f, 1f, 0.55f),
            VertexColorUseAsAlbedo = false,
            NoDepthTest = false,
        };
        mesh.Material = material;
        if (far) _farDustMaterial = material; else _dustMaterial = material;
        return new GpuParticles3D
        {
            Amount = far ? 140 : 350,
            Lifetime = 14.0,
            Preprocess = 14.0,
            LocalCoords = false,
            ProcessMaterial = process,
            DrawPass1 = mesh,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            VisibilityAabb = far ? new Aabb(new Vector3(-150f, -100f, -150f), new Vector3(300f, 200f, 300f)) : new Aabb(new Vector3(-50f, -35f, -50f), new Vector3(100f, 70f, 100f)),
        };
    }

    private static ulong Mix(ulong x)
    {
        x ^= x >> 30; x *= 0xBF58476D1CE4E5B9UL;
        x ^= x >> 27; x *= 0x94D049BB133111EBUL;
        x ^= x >> 31;
        return x;
    }
}
