using System.Windows;

namespace ImoutoRebirth.Navigator.Behaviors;

internal interface IDragable
{
    object CreateDragData();

    /// <summary>
    /// Allowed Drag & Drop effects.
    /// </summary>
    DragDropEffects AllowDragDropEffects { get; }
}