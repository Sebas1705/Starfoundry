namespace Starfoundry.Ui;

/// <summary>Spanish and English text of the system bubbles on the client (ADR 0056): the system cruise readout, the planets, the system map and the scanner in the void. Merged into <see cref="Loc"/>'s table.</summary>
public static partial class Loc
{
    private static readonly Dictionary<string, (string Es, string En)> SystemTable = new()
    {
        ["hud.sys.free"] = ("Crucero libre: hasta {0}", "Cruise clear: up to {0}"),
        ["hud.sys.spool"] = ("Motor de sistema: {0} de {1} ({2}%)", "System drive: {0} of {1} ({2}%)"),
        ["hud.sys.brakeField"] = ("Frenando: zona de trabajo a {0}, límite {1}", "Braking: working area in {0}, limit {1}"),
        ["hud.sys.brakePlanet"] = ("Frenando: {0} a {1}, límite {2}", "Braking: {0} in {1}, limit {2}"),
        ["hud.sys.brakePlanetNear"] = ("{0}: zona del planeta, límite {1}", "{0}: planet zone, limit {1}"),
        ["hud.sys.brakeHelio"] = ("Heliopausa a {0}: el motor se apaga, límite {1}", "Heliopause in {0}: the drive winds down, limit {1}"),

        ["nav.anchor"] = ("ancla de {0}", "anchor of {0}"),

        ["map.systemView"] = ("Sistema", "System"),
        ["map.galaxyView"] = ("Galaxia", "Galaxy"),
        ["map.systemViewTip"] = ("Alterna entre el mapa de la galaxia y el mapa del sistema (planetas, anillos de distancia y heliopausa).", "Switches between the galaxy map and the system map (planets, distance rings and the heliopause)."),
        ["map.you"] = ("Tú", "You"),
        ["map.heliopause"] = ("Heliopausa", "Heliopause"),
        ["map.fromStar"] = ("a {0} de la estrella", "{0} from the star"),
        ["map.away"] = ("a {0}", "{0} away"),

        ["map.ore"] = ("Zonas de mineral", "Ore zones"),
        ["map.oreTip"] = ("Muestra u oculta las zonas de roca suelta (escasa, media y rica) alrededor de la nave, hasta el alcance de navegación.", "Shows or hides the zones of loose rock (thin, medium and rich) round the ship, up to the navigation range."),
        ["map.ore.title"] = ("Densidad de roca suelta", "Loose rock density"),
        ["map.ore.thin"] = ("Escasa", "Thin"),
        ["map.ore.medium"] = ("Media", "Medium"),
        ["map.ore.rich"] = ("Rica", "Rich"),
        ["map.ore.noField"] = ("Sin rocas", "No rocks"),
        ["map.ore.note"] = ("Corte a tu altura. Ninguna zona está vacía.", "Slice at your height. No zone is empty."),
        ["map.ore.hereThin"] = ("Estás en una zona escasa", "You are in a thin zone"),
        ["map.ore.hereMedium"] = ("Estás en una zona media", "You are in a medium zone"),
        ["map.ore.hereRich"] = ("Estás en una zona rica", "You are in a rich zone"),
        ["map.ore.hereNone"] = ("Estás fuera del campo de rocas", "You are outside the rock field"),
        ["map.ore.nav"] = ("Navegación {0}", "Nav range {0}"),
        ["map.ore.scan"] = ("Escáner {0}", "Scanner {0}"),

        ["scan.void"] = ("El escáner no encuentra nada: en el vacío entre sistemas solo alcanzas a {0}.", "The scanner finds nothing: in the void between the systems it only reaches {0}."),
        ["nav.rangeVoid"] = ("Alcance de navegación: {0}. Más allá, ve hacia el ancla con el mapa.", "Navigation range: {0}. Beyond it, head for an anchor using the map."),

    };
}
