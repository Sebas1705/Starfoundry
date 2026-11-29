namespace Starfoundry.Ui;

/// <summary>
/// Engine-free maths of the system bubbles on the client (ADR 0056): planet names, where a planet is drawn so that a far body fits the camera, the zone that
/// is slowing the system cruise drive, the direction of the sun inside a bubble and the scale of the system map. Lengths are in cells (one cell is one metre,
/// ADR 0052) and speeds in metres per second, so the sim's units per tick are converted by the caller.
/// </summary>
public static class SystemSpace
{
    public const double Mm = 1e6, Gm = 1e9;

    private static readonly string[] Roman = { "I", "II", "III", "IV", "V", "VI", "VII", "VIII" };

    /// <summary>The name of the <paramref name="index"/>-th (zero based) planet of a system: "Vega II". Planets have no names of their own in the content.</summary>
    public static string PlanetName(string systemName, int index) =>
        (systemName.Length == 0 ? "?" : systemName) + " " + (index >= 0 && index < Roman.Length ? Roman[index] : (index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));

    // ---- where a planet is drawn --------------------------------------------------------------------------------------------

    /// <summary>
    /// A planet as the camera draws it: the centre <paramref name="Distance"/> from the camera along the true direction, and a sphere of <paramref name="Radius"/>.
    /// <paramref name="Real"/> is true when this is the true place and size.
    /// </summary>
    public readonly record struct Impostor(double Distance, double Radius, bool Real);

    /// <summary>
    /// A planet 1.5 to 40 Mm in radius is gigametres away; the camera's far plane is a few hundred kilometres. Past <paramref name="shell"/> the planet is drawn on a
    /// sphere of that radius around the camera, scaled by <c>shell / distance</c>: the angular size (<c>radius / distance</c>) is exactly the real one, so nothing
    /// shows the trick. Nearer than the shell it is drawn as it is.
    /// </summary>
    public static Impostor Place(double distance, double radius, double shell)
    {
        if (!(distance > 0) || !double.IsFinite(distance) || !(radius > 0)) return new Impostor(Math.Max(0, double.IsFinite(distance) ? distance : 0), Math.Max(0, radius), true);
        if (distance <= shell) return new Impostor(distance, radius, true);
        double k = shell / distance;
        return new Impostor(shell, radius * k, false);
    }

    /// <summary>The angular radius in radians of a sphere seen from <paramref name="distance"/> (distance to the centre); a quarter turn from inside the sphere.</summary>
    public static double AngularRadius(double distance, double radius) => distance <= radius ? Math.PI / 2 : Math.Asin(Math.Min(1.0, radius / distance));

    /// <summary>How much of a planet's glow or marker a distance leaves: 1 near, falling to 0.35 at <paramref name="far"/> (the far systems are fainter than the near ones).</summary>
    public static float DistanceFade(double distance, double far) => (float)(1.0 - 0.65 * Math.Clamp(distance / Math.Max(far, 1.0), 0.0, 1.0));

    // ---- the zone that is braking the cruise drive --------------------------------------------------------------------------

    public enum ZoneKind { None, Field, Planet, Heliopause }

    /// <summary>The zone that allows the least speed: what it is, which planet (index in the system's list, -1 otherwise), the speed it allows and the distance to the edge of its zone (negative inside it).</summary>
    public readonly record struct BrakeZone(ZoneKind Kind, int Planet, double AllowedMps, double DistanceToEdge);

    /// <summary>The numbers of the bubble's governor in metres and seconds.</summary>
    /// <param name="CapMps">The system cruise speed (10 Mm/s).</param>
    /// <param name="FieldMps">The field cruise speed, at which a curve ends at the edge of a zone.</param>
    /// <param name="SystemDecel">The deceleration the approach curve of the system regime assumes (m/s2).</param>
    /// <param name="FieldDecel">The same for the field regime curve inside a planet's zone.</param>
    /// <param name="RegionRadius">Radius of the rock field region of an anchor, within which the field governor applies.</param>
    /// <param name="BubbleRadius">The heliopause.</param>
    /// <param name="PlanetZone">Width of the planet zone beyond its surface.</param>
    public readonly record struct Governor(double CapMps, double FieldMps, double SystemDecel, double FieldDecel, double RegionRadius, double BubbleRadius, double PlanetZone);

    /// <summary>The governor of a world's rules in metres and seconds (a unit is 1/240 m, a tick 1/30 s; the curves are in thousandths of a unit per tick squared).</summary>
    public static Governor GovernorOf(Starfoundry.Sim.BubbleRules bubbles, Starfoundry.Sim.WorldScaleRules scale, long fieldRegionCells)
    {
        double perTick = Starfoundry.Sim.Units.TicksPerSecond / (double)Starfoundry.Sim.Units.CellUnits;
        double perTick2 = Starfoundry.Sim.Units.TicksPerSecond * (double)Starfoundry.Sim.Units.TicksPerSecond / Starfoundry.Sim.Units.CellUnits / 1000.0;
        return new Governor(bubbles.SpeedUnitsPerTick * perTick, scale.Cruise.SpeedUnitsPerTick * perTick, bubbles.CurveMilli * perTick2, scale.Cruise.CurveMilli * perTick2,
            fieldRegionCells, bubbles.RadiusCells, bubbles.Planets.ZoneCells);
    }

    /// <summary>
    /// The speed the system governor allows at a point and the zone that sets it, from the distance to the anchor and the distance to the centre and the radius of every planet,
    /// the same curves as the simulation (<c>BubbleLimit</c>): a region ends the curve at the field cruise speed, a planet the same at the edge of its zone and at rest on the surface,
    /// the heliopause at rest. The result tells the HUD what to say; the simulation stays the one that limits the ship.
    /// </summary>
    public static BrakeZone Binding(in Governor g, double distanceToAnchor, IReadOnlyList<(double Distance, double Radius)> planets)
    {
        var best = new BrakeZone(ZoneKind.None, -1, g.CapMps, double.PositiveInfinity);
        void Offer(ZoneKind kind, int planet, double allowed, double edge)
        {
            if (allowed < best.AllowedMps) best = new BrakeZone(kind, planet, Math.Max(0.0, allowed), edge);
        }
        double a = Math.Max(g.SystemDecel, 1e-9);
        Offer(ZoneKind.Field, -1, Math.Sqrt(g.FieldMps * g.FieldMps + 2 * a * Math.Max(0.0, distanceToAnchor - g.RegionRadius)), distanceToAnchor - g.RegionRadius);
        if (distanceToAnchor < g.BubbleRadius)
            Offer(ZoneKind.Heliopause, -1, Math.Sqrt(2 * a * (g.BubbleRadius - distanceToAnchor)), g.BubbleRadius - distanceToAnchor);
        for (int i = 0; i < planets.Count; i++)
        {
            double toSolid = planets[i].Distance - planets[i].Radius, toZone = toSolid - g.PlanetZone;
            double allowed = toSolid <= 0 ? 0 : toZone > 0 ? Math.Sqrt(g.FieldMps * g.FieldMps + 2 * a * toZone) : Math.Min(g.FieldMps, Math.Sqrt(2 * Math.Max(g.FieldDecel, 1e-9) * toSolid));
            Offer(ZoneKind.Planet, i, allowed, toZone);
        }
        return best;
    }

    // ---- the sun of a bubble -------------------------------------------------------------------------------------------------

    /// <summary>
    /// How much of the real direction to the star a ship inside a bubble uses for the sun: nothing inside <paramref name="near"/> of the anchor (the sky of the working area
    /// keeps its seeded sun, so the field does not swing as the ship moves about), all of it beyond <paramref name="far"/>, a smooth step between.
    /// </summary>
    public static float RealSunWeight(double distanceToAnchor, double near, double far)
    {
        if (!(far > near)) return distanceToAnchor >= far ? 1f : 0f;
        double t = Math.Clamp((distanceToAnchor - near) / (far - near), 0.0, 1.0);
        return (float)(t * t * (3 - 2 * t));
    }

    // ---- the map of a system ---------------------------------------------------------------------------------------------------

    /// <summary>The ring spacings of the system map: 1-2-5 steps from 1 Mm to 5 Gm, so a ring label reads "500 Mm" or "1.0 Gm".</summary>
    public static double RingStep(double radius)
    {
        double target = Math.Max(radius, 1.0) / 3.0;
        double exp = Math.Floor(Math.Log10(target)), basis = Math.Pow(10, exp), m = target / basis;
        double mant = m < 1.5 ? 1 : m < 3.5 ? 2 : m < 7.5 ? 5 : 10;
        return Math.Max(mant * basis, 1.0);
    }

    // ---- sound -----------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// How far into the system drive the ship is, 0 to 1 on a logarithmic scale from boost speeds (about 100 m/s) to the system cruise (10 Mm/s, five decades): the
    /// engine's sound rises through it, so the spool-up is heard and not only seen.
    /// </summary>
    public static float DriveLevel(double speedMps, double lowMps = 100.0, double highMps = 1e7)
    {
        if (!(speedMps > lowMps)) return 0f;
        return (float)Math.Clamp(Math.Log10(speedMps / lowMps) / Math.Log10(highMps / lowMps), 0.0, 1.0);
    }
}
