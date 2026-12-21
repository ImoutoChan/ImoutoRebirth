using ImoutoViewer.Model;

namespace ImoutoViewer.ViewModel;

internal class OpenWithVM
{
    private readonly MainWindowVM _parent;
    private IReadOnlyCollection<EditProgram>? _currentList;

    public OpenWithVM(MainWindowVM parent)
    {
        _parent = parent;
    }

    public IReadOnlyCollection<EditProgram> CurrentList => _currentList ??= GetEditors().ToArray();

    private IEnumerable<EditProgram> GetEditors()
    {
        if (ImageEditorLocator.Find("Photoshop.exe") is { } photoshop)
            yield return new EditProgram(_parent, "Photoshop", photoshop, "photoshop.ico");

        if (ImageEditorLocator.Find("mspaint.exe") is { } paint)
            yield return new EditProgram(_parent, "Paint", paint, "ms_paint.ico");

        if (ImageEditorLocator.Find("i_view64.exe", "i_view32.exe") is { } irfanView)
            yield return new EditProgram(_parent, "IrfanView", irfanView, "irfan_view.ico");

        if (ImageEditorLocator.Find("photocraft.exe") is { } photoCraft)
            yield return new EditProgram(_parent, "PhotoCraft", photoCraft);
    }
}
