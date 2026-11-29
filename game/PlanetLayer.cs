using System;
using System.Collections.Generic;
using Godot;
using Starfoundry.Sim;
using Starfoundry.Ui;

namespace Starfoundry.Game;

/// <summary>
/// The planets and the far stars of the system bubbles (ADR 0056). A planet is 1.5 to 40 Mm in radius and hundreds of megametres away, the camera's far plane a hundred kilometres:
/// each planet is drawn as an impostor on a shell around the camera, in the true direction, scaled by <c>shell / distance</c> so that its angular size is exactly the real one
/// (<see cref="SystemSpace.Place"/>). It is lit by its own star, from the true direction planet to anchor, so the phase is the real one wherever the ship is. The anchors of the other
/// systems are small glows on the same shell, fainter with distance. Nothing here is read from simulation state beyond the galaxy (planets are a pure function of the seed).
/// </summary>
public sealed partial class PlanetLayer : Node3D
{
    private const float Shell = 120_000f, MinAngular = 0.0004f;
    private const double FarStars = 40e9;

    private readonly Dictionary<int, MeshInstance3D> _planets = new();
    private MultiMeshInstance3D? _stars;
    private MultiMesh? _starMesh;
    private ShaderMaterial? _starMaterial;

    /// <summary>Planets drawn and far stars drawn this frame (for the measurement).</summary>
    public int PlanetsDrawn { get; private set; }
    public int StarsDrawn { get; private set; }

    /// <summary>Where each drawn planet is: the place on the shell and the apparent radius, by planet index (for the checks).</summary>
    public IReadOnlyDictionary<int, (Vector3 Position, float Radius)> Placed => _placed;
    private readonly Dictionary<int, (Vector3 Position, float Radius)> _placed = new();

    public PlanetLayer() { Name = "PlanetLayer"; }

    private const string PlanetCode = @"shader_type spatial;
render_mode unshaded, cull_back, depth_draw_opaque, fog_disabled;
uniform vec3 sun_dir = vec3(0.0, 0.0, 1.0);
uniform vec3 sun_color : source_color = vec3(1.0, 0.95, 0.85);
uniform vec3 col_a : source_color = vec3(0.45, 0.35, 0.28);
uniform vec3 col_b : source_color = vec3(0.25, 0.2, 0.18);
uniform vec3 atm : source_color = vec3(0.4, 0.6, 1.0);
uniform float bands = 0.0;
uniform float seed = 0.0;
uniform float atm_amount = 0.0;
varying vec3 wnormal;
varying vec3 lpos;
float hash(vec3 p) { p = fract(p * 0.3183099 + vec3(0.1, 0.2, 0.3)); p *= 17.0; return fract(p.x * p.y * p.z * (p.x + p.y + p.z)); }
float vnoise(vec3 x) {
    vec3 i = floor(x), f = fract(x);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(mix(hash(i), hash(i + vec3(1,0,0)), f.x), mix(hash(i + vec3(0,1,0)), hash(i + vec3(1,1,0)), f.x), f.y),
               mix(mix(hash(i + vec3(0,0,1)), hash(i + vec3(1,0,1)), f.x), mix(hash(i + vec3(0,1,1)), hash(i + vec3(1,1,1)), f.x), f.y), f.z);
}
float fbm(vec3 p) { float a = 0.5, s = 0.0; for (int i = 0; i < 5; i++) { s += a * vnoise(p); p = p * 2.03 + 11.7; a *= 0.5; } return s; }
void vertex() {
    wnormal = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
    lpos = normalize(VERTEX);
}
void fragment() {
    vec3 p = lpos + vec3(seed);
    float n = fbm(p * 3.0);
    float detail = fbm(p * 11.0);
    float band = 0.5 + 0.5 * sin(lpos.y * (6.0 + 10.0 * bands) + n * 5.0 + seed);
    float k = mix(n * 0.7 + detail * 0.5, band * 0.8 + detail * 0.3, bands);
    vec3 albedo = mix(col_b, col_a, clamp(k, 0.0, 1.0));
    float lit = max(dot(normalize(wnormal), normalize(sun_dir)), 0.0);
    float soft = smoothstep(0.0, 0.18, lit) * lit + 0.06 * lit;
    vec3 colour = albedo * sun_color * (0.012 + 1.15 * soft);
    float rim = pow(1.0 - clamp(dot(normalize(NORMAL), normalize(VIEW)), 0.0, 1.0), 3.0);
    float day = smoothstep(-0.25, 0.55, dot(normalize(wnormal), normalize(sun_dir)));
    colour += atm * rim * atm_amount * day * 0.9;
    ALBEDO = colour;
}
";

    private const string StarCode = @"shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, skip_vertex_transform, fog_disabled;
uniform vec4 tint : source_color = vec4(1.0);
void vertex() {
    vec3 centre = (MODEL_MATRIX * vec4(0.0, 0.0, 0.0, 1.0)).xyz;
    float size = length(MODEL_MATRIX[0].xyz);
    vec3 right = normalize(INV_VIEW_MATRIX[0].xyz);
    vec3 up = normalize(INV_VIEW_MATRIX[1].xyz);
    vec3 world = centre + (right * VERTEX.x + up * VERTEX.y) * size;
    VERTEX = (VIEW_MATRIX * vec4(world, 1.0)).xyz;
}
void fragment() {
    float r = length(UV * 2.0 - 1.0);
    float a = pow(clamp(1.0 - r, 0.0, 1.0), 2.6) + 0.9 * smoothstep(0.16, 0.0, r);
    ALBEDO = tint.rgb;
    ALPHA = clamp(a, 0.0, 1.0) * tint.a * COLOR.a;
}
";

    /// <summary>The look of a planet from its seed and size: the colours, how banded it is, how much atmosphere. A big one is a gas giant.</summary>
    public static (Color A, Color B, Color Atm, float Bands, float AtmAmount, float Phase) LookOf(int seed, long radiusCells)
    {
        var rng = new RandomNumberGenerator { Seed = (ulong)(uint)seed * 0x9E3779B97F4A7C15UL + 17UL };
        bool gas = radiusCells >= 12_000_000;
        if (gas)
        {
            float hue = rng.Randf();
            return (Color.FromHsv(hue, 0.16f + rng.Randf() * 0.30f, 0.88f), Color.FromHsv((hue + 0.04f + rng.Randf() * 0.07f) % 1f, 0.30f + rng.Randf() * 0.25f, 0.5f),
                Color.FromHsv((hue + 0.5f) % 1f, 0.3f, 1f), 1f, 0.8f, rng.Randf() * 40f);
        }
        float h = rng.Randf();
        bool ocean = rng.Randf() < 0.3f;
        if (ocean)
            return (Color.FromHsv(0.3f + rng.Randf() * 0.08f, 0.35f, 0.55f), Color.FromHsv(0.58f + rng.Randf() * 0.05f, 0.65f, 0.55f), new Color(0.45f, 0.7f, 1f), 0f, 1f, rng.Randf() * 40f);
        return (Color.FromHsv(0.05f + h * 0.08f, 0.3f + rng.Randf() * 0.3f, 0.72f), Color.FromHsv(0.03f + h * 0.06f, 0.4f, 0.32f), new Color(0.8f, 0.6f, 0.45f), 0f, rng.Randf() < 0.3f ? 0.35f : 0f, rng.Randf() * 40f);
    }

    private static Shader? _sharedShader;

    private static ShaderMaterial MaterialOf(int seed, long radiusCells)
    {
        _sharedShader ??= new Shader { Code = PlanetCode };
        var mat = new ShaderMaterial { Shader = _sharedShader };
        var (a, b, atm, bands, atmAmount, phase) = LookOf(seed, radiusCells);
        mat.SetShaderParameter("col_a", a);
        mat.SetShaderParameter("col_b", b);
        mat.SetShaderParameter("atm", atm);
        mat.SetShaderParameter("bands", bands);
        mat.SetShaderParameter("atm_amount", atmAmount);
        mat.SetShaderParameter("seed", phase);
        return mat;
    }

    /// <summary>A planet at unit radius with the look of its seed and size, lit from <paramref name="sunDir"/> (the gallery shows the looks side by side).</summary>
    public static MeshInstance3D Sample(int seed, long radiusCells, Vector3 sunDir)
    {
        var mat = MaterialOf(seed, radiusCells);
        mat.SetShaderParameter("sun_dir", sunDir.Normalized());
        mat.SetShaderParameter("sun_color", new Vector3(1f, 0.95f, 0.85f));
        return new MeshInstance3D { Name = "PlanetSample", Mesh = new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = 96, Rings = 48 }, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
    }

    private MeshInstance3D PlanetNode(int index, GeneratedPlanet planet)
    {
        if (_planets.TryGetValue(index, out var found)) return found;
        var node = new MeshInstance3D
        {
            Name = "Planet" + index,
            Mesh = new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = 96, Rings = 48 },
            MaterialOverride = MaterialOf(planet.Seed, planet.Radius),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            ExtraCullMargin = 16384f,
            Visible = false,
        };
        AddChild(node);
        return _planets[index] = node;
    }

    private void EnsureStars()
    {
        if (_stars is not null) return;
        _starMaterial = new ShaderMaterial { Shader = new Shader { Code = StarCode } };
        _starMaterial.SetShaderParameter("tint", new Color(1f, 0.93f, 0.8f, 0.9f));
        _starMesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = new QuadMesh { Size = Vector2.One }, InstanceCount = 64, VisibleInstanceCount = 0 };
        _stars = new MultiMeshInstance3D { Name = "FarStars", Multimesh = _starMesh, MaterialOverride = _starMaterial, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, ExtraCullMargin = 16384f };
        AddChild(_stars);
    }

    /// <summary>The apparent angular radius under which the glow of a far star is drawn, from its fade (a far system is a point).</summary>
    private const float StarGlowAngular = 0.0035f;

    /// <summary>
    /// Call every frame with the camera position in the view's cells. Places the planets of the systems whose anchors are within <paramref name="planetReach"/> (cells) and a glow
    /// for the anchor of every other system within the far range. <paramref name="keyTint"/> is the colour of the light of the star the ship is in.
    /// </summary>
    public void Update(BeltNetwork net, Vector3 camera, double planetReach, Color keyTint)
    {
        PlanetsDrawn = StarsDrawn = 0;
        _placed.Clear();
        if (net.Galaxy is not { } g || net.Bubbles is null) { Visible = false; return; }
        Visible = true;
        foreach (var n in _planets.Values) n.Visible = false;
        EnsureStars();
        var (cx, cy, cz) = (View.OriginX + (double)camera.X, View.OriginY + (double)camera.Y, View.OriginZ + (double)camera.Z); // the camera in world cells, in double
        int starN = 0;
        foreach (var s in g.Systems)
        {
            double sx = s.X - cx, sy = s.Y - cy, sz = s.Z - cz, sd = Math.Sqrt(sx * sx + sy * sy + sz * sz);
            if (sd <= planetReach)
            {
                foreach (int i in g.PlanetsOf(s.Id))
                {
                    var p = g.Planets[i];
                    double dx = p.X - cx, dy = p.Y - cy, dz = p.Z - cz, d = Math.Sqrt(dx * dx + dy * dy + dz * dz);
                    if (d <= 0) continue;
                    var imp = SystemSpace.Place(d, p.Radius, Shell);
                    if (SystemSpace.AngularRadius(d, p.Radius) < MinAngular) continue;
                    var dir = new Vector3((float)(dx / d), (float)(dy / d), (float)(dz / d));
                    var node = PlanetNode(i, p);
                    double lx = s.X - p.X, ly = s.Y - p.Y, lz = s.Z - p.Z, ll = Math.Max(Math.Sqrt(lx * lx + ly * ly + lz * lz), 1.0);
                    var mat = (ShaderMaterial)node.MaterialOverride;
                    mat.SetShaderParameter("sun_dir", new Vector3((float)(lx / ll), (float)(ly / ll), (float)(lz / ll)));
                    mat.SetShaderParameter("sun_color", new Vector3(keyTint.R, keyTint.G, keyTint.B));
                    var pos = camera + dir * (float)imp.Distance;
                    node.Transform = new Transform3D(Basis.Identity.Scaled(Vector3.One * (float)imp.Radius), pos);
                    node.Visible = true;
                    PlanetsDrawn++;
                    _placed[i] = (pos, (float)imp.Radius);
                }
            }
            else if (sd < FarStars && starN < _starMesh!.InstanceCount)
            {
                float fade = SystemSpace.DistanceFade(sd, FarStars);
                var dir = new Vector3((float)(sx / sd), (float)(sy / sd), (float)(sz / sd));
                float size = Shell * StarGlowAngular * 2f * (0.6f + 0.4f * fade);
                _starMesh.SetInstanceTransform(starN, new Transform3D(Basis.Identity.Scaled(Vector3.One * size), camera + dir * Shell));
                _starMesh.SetInstanceColor(starN, new Color(1f, 1f, 1f, fade));
                starN++;
            }
        }
        _starMesh!.VisibleInstanceCount = starN;
        StarsDrawn = starN;
    }
}
