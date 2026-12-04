namespace Starfoundry.Ui;

/// <summary>Spanish and English text of the research queue (ADR 0067): the research panel, the HUD lines, the toasts and the key panel. Merged into <see cref="Loc"/>'s table (and overriding the older wording of the start button).</summary>
public static partial class Loc
{
    private static readonly Dictionary<string, (string Es, string En)> ResearchQueueTable = new()
    {
        ["research.start"] = ("Investigar ya  [Intro]", "Research now  [Enter]"),
        ["research.queue.button"] = ("Cola ({0})  [{1}]", "Queue ({0})  [{1}]"),
        ["research.queue.back"] = ("Detalles  [{0}]", "Details  [{0}]"),
        ["research.queue.add"] = ("A la cola  [Mayús+Intro]", "Queue it  [Shift+Enter]"),
        ["research.queue.remove"] = ("Quitar  [Supr]", "Unqueue  [Del]"),
        ["research.queue.addTip"] = ("Añade el nodo al final de la cola, con lo que le falte por delante. En un nodo repetible añade un nivel.", "Adds the node at the end of the queue, with whatever it still needs in front. On a repeatable node it adds one level."),
        ["research.queue.removeTip"] = ("Quita el nodo de la cola, y con él lo que dependa de él. En un nodo repetible quita el último nivel.", "Takes the node out of the queue, and whatever depends on it. On a repeatable node it takes out the last level."),
        ["research.queue.place"] = ("En la cola: puesto {0}", "Queued: place {0}"),
        ["research.queue.title"] = ("COLA DE INVESTIGACIÓN", "RESEARCH QUEUE"),
        ["research.queue.empty"] = ("La cola está vacía. Elige un nodo del árbol y pulsa Mayús+Intro.", "The queue is empty. Pick a node of the tree and press Shift+Enter."),
        ["research.queue.order"] = ("Se investiga de arriba abajo.", "Researched from top to bottom."),
        ["research.queue.up"] = ("Subir (Mayús+↑)", "Move up (Shift+↑)"),
        ["research.queue.down"] = ("Bajar (Mayús+↓)", "Move down (Shift+↓)"),
        ["research.queue.delete"] = ("Quitar (Supr)", "Remove (Del)"),
        ["research.queue.blocked"] = ("No se puede: un nodo no va antes de lo que requiere.", "Not possible: a node cannot go before what it requires."),
        ["research.queue.clear"] = ("Vaciar la cola", "Clear the queue"),
        ["research.queue.added"] = ("A la cola: {0}", "Queued: {0}"),
        ["research.queue.removed"] = ("Fuera de la cola: {0}", "Removed from the queue: {0}"),
        ["research.queue.cleared"] = ("Cola vaciada: los laboratorios paran. Lo entregado se conserva.", "Queue cleared: the labs stop. What they were given is kept."),
        ["research.queue.finishedNext"] = ("Investigación terminada: {0}. Ahora: {1}.", "Research finished: {0}. Now: {1}."),
        ["research.queue.finishedLast"] = ("Investigación terminada: {0}. La cola está vacía (Tab).", "Research finished: {0}. The queue is empty (Tab)."),
        ["research.queue.more"] = ("{0} y {1} más", "{0} and {1} more"),
        ["research.queue.currentNext"] = ("En marcha: {0}  ·  Después: {1}", "In progress: {0}  ·  Next: {1}"),
        ["hud.queue.current"] = ("Investigando: {0} ({1}%)", "Research: {0} ({1}%)"),
        ["hud.queue.next"] = ("Después: {0}", "Next: {0}"),
        ["hud.queue.nextMore"] = ("Después: {0} (+{1})", "Next: {0} (+{1})"),
        ["hud.queue.nothing"] = ("Después: nada en la cola", "Next: nothing queued"),
        ["act.researchQueue.name"] = ("cola de investigación", "research queue"),
        ["act.researchQueue.hint"] = ("En la pestaña Investigación, cambia entre los detalles del nodo y la cola.", "On the Research tab, switches between the node's details and the queue."),
        ["key.researchQueue"] = ("A la cola", "Queue it"),
        ["key.researchMove"] = ("Mover en la cola", "Move in the queue"),
        ["key.researchRemove"] = ("Quitar de la cola", "Remove from the queue"),
        ["key.cap.del"] = ("Supr", "Del"),
    };
}
