namespace PobOverlay
{
    /// <summary>Dónde va cada cosa, en píxeles físicos de pantalla.</summary>
    struct Placement { public Native.RECT Dock, Panel; public bool DockOnLeftEdge, Hidden; }
    interface IGameLayout : System.IDisposable
    {
        event System.Action Changed;            // se dispara en el hilo de la interfaz
        Placement Current(int dockWidth, int dockHeight, int panelWidth, int panelHeight); // tamaños en píxeles físicos
        void Resync();                          // el usuario indicó que los paneles del juego están cerrados
    }
}
