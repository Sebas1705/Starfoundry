namespace Starfoundry.Ui;

/// <summary>Spanish and English text of the production statistics (ADR 0075): the Statistics tab, its keys and the key panel. Merged into <see cref="Loc"/>'s table.</summary>
public static partial class Loc
{
    private static readonly Dictionary<string, (string Es, string En)> StatsTable = new()
    {
        ["computer.tab.stats"] = ("Estadísticas", "Statistics"),
        ["stats.title"] = ("PRODUCCIÓN: ÚLTIMOS {0}", "PRODUCTION: LAST {0}"),
        ["stats.collecting"] = ("PRODUCCIÓN: midiendo…", "PRODUCTION: measuring…"),
        ["stats.window.minute"] = ("1 min  [{0}]", "1 min  [{0}]"),
        ["stats.window.five"] = ("5 min  [{0}]", "5 min  [{0}]"),
        ["stats.window.tip"] = ("Cambia entre el último minuto y los últimos 5.", "Switches between the last minute and the last 5."),
        ["stats.page"] = ("{0}/{1}", "{0}/{1}"),
        ["stats.page.prevTip"] = ("Página anterior [{0}]", "Previous page [{0}]"),
        ["stats.page.nextTip"] = ("Página siguiente [{0}]", "Next page [{0}]"),
        ["stats.col.item"] = ("Objeto (por minuto)", "Item (per minute)"),
        ["stats.col.made"] = ("Hecho", "Made"),
        ["stats.col.used"] = ("Usado", "Used"),
        ["stats.col.net"] = ("Saldo", "Net"),
        ["stats.col.tip"] = ("Usado cuenta lo que gastan máquinas, laboratorios, torretas, reparaciones, reactores y la nave. No cuenta lo que se construye.", "Used counts what machines, labs, turrets, repairs, reactors and the ship use up. What goes into building is not counted."),
        ["stats.items.none"] = ("Nada hecho ni usado en este tiempo.", "Nothing made or used in this time."),
        ["stats.stalls.title"] = ("Máquinas paradas", "Stalled machines"),
        ["stats.stalls.working"] = ("{0} de {1} trabajando", "{0} of {1} working"),
        ["stats.stalls.none"] = ("Ninguna máquina parada.", "No machine is held up."),
        ["stats.stalls.noMachines"] = ("No hay máquinas.", "There are no machines."),
        ["stats.row"] = ("{0}: {1} de {2} ahora · {3}% del tiempo", "{0}: {1} of {2} now · {3}% of the time"),
        ["stats.why.lowPower"] = ("Poca energía: va más lento", "Low power: running slowly"),
        ["stats.why.noPower"] = ("Sin energía", "No power"),
        ["stats.why.missingInput"] = ("Falta: {0}", "Missing: {0}"),
        ["stats.why.outputFull"] = ("Salida llena: {0}", "Output full: {0}"),
        ["stats.why.noDeposit"] = ("Sin yacimiento", "No deposit"),
        ["stats.why.depositEmpty"] = ("Yacimiento agotado: {0}", "Deposit used up: {0}"),
        ["stats.why.noBelt"] = ("Sin cinta de entrada: {0}", "No input belt: {0}"),
        ["stats.why.storageFull"] = ("Almacén lleno", "Storage full"),
        ["stats.why.noResearch"] = ("Sin investigación elegida", "No research chosen"),
        ["stats.why.off"] = ("Apagada: sin receta", "Off: no recipe"),
        ["act.openStats.name"] = ("estadísticas", "statistics"),
        ["act.openStats.hint"] = ("Abre las estadísticas de producción: ritmos por objeto y máquinas paradas.", "Opens the production statistics: rates per item and stalled machines."),
        ["act.statsWindow.name"] = ("1 o 5 min", "1 or 5 min"),
        ["act.statsWindow.hint"] = ("En la pestaña Estadísticas, cambia entre 1 y 5 minutos.", "On the Statistics tab, switches between 1 and 5 minutes."),
        ["act.statsPage.name"] = ("pasar página", "turn page"),
        ["act.statsPage.hint"] = ("En la pestaña Estadísticas, página anterior y siguiente.", "On the Statistics tab, previous and next page."),
        ["act.statsPage.slot.0"] = ("Estadísticas: página anterior", "Statistics: previous page"),
        ["act.statsPage.slot.1"] = ("Estadísticas: página siguiente", "Statistics: next page"),
        ["key.statsWindow"] = ("1 o 5 minutos", "1 or 5 minutes"),
        ["key.statsPage"] = ("Cambiar de página", "Turn the page"),
    };
}
