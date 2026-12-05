using ImoutoRebirth.Lilin.WebApi.Client;
using FileNote = ImoutoRebirth.Navigator.Services.Tags.Model.FileNote;

namespace ImoutoRebirth.Navigator.Services.Tags;

internal class FileNoteService : IFileNoteService
{
    private readonly FilesClient _filesClient;

    public FileNoteService(FilesClient filesClient)
    {
        _filesClient = filesClient;
    }

    public async Task<IReadOnlyCollection<FileNote>> GetFileNotes(Guid fileId)
    {
        var fileInfo = await _filesClient.GetFileInfoAsync(fileId, null);
        return (fileInfo.Notes ?? []).MapToModel();
    }
}
