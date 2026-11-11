using System.Text.Json;
using CsvHelper;
using ImoutoRebirth.Room.Application.Services;
using ImoutoRebirth.Room.Domain.IntegrityAggregate;

namespace ImoutoRebirth.Room.Infrastructure.Service;

internal class IntegrityReportExporter : IIntegrityReportExporter
{
    public async Task<IReadOnlyCollection<string>> ExportReportToFiles(
        IntegrityReportCollection report,
        string exportToFolder)
    {
        Directory.CreateDirectory(exportToFolder);

        var invalidChars = Path.GetInvalidFileNameChars();
        var collectionName = string.Concat(report.CollectionName.Select(c => invalidChars.Contains(c) ? '_' : c));
        var fileName =
            $"Integrity Report {collectionName} (id {report.CollectionId}) {DateTimeOffset.Now:yy-MM-dd-HH-mm}";

        var fullJsonFileName = await WriteJson(report, exportToFolder, fileName);
        var fullCsvFileName = await WriteCsv(report, exportToFolder, fileName);

        return [fullJsonFileName, fullCsvFileName];
    }

    private static async Task<string> WriteCsv(
        IntegrityReportCollection report,
        string reportsDirectory,
        string fileName)
    {
        var reportPath = Path.Combine(reportsDirectory, $"{fileName}.csv");
        await using var csv = CsvWriter.ToFile(reportPath, fileOptions: FileOptions.Asynchronous);
        csv.WriteHeader(
            nameof(IntegrityReportFileStatus.FileId),
            nameof(IntegrityReportFileStatus.ExpectedFullPath),
            nameof(IntegrityReportFileStatus.FileName),
            nameof(IntegrityReportFileStatus.IsPresent),
            nameof(IntegrityReportFileStatus.ExpectedHash),
            nameof(IntegrityReportFileStatus.ActualHash),
            nameof(IntegrityReportFileStatus.ReadingProblem),
            nameof(IntegrityReportFileStatus.Status));

        foreach (var file in report.CalculatedFileStatuses)
        {
            csv.WriteField(file.FileId.ToString());
            csv.WriteField(file.ExpectedFullPath);
            csv.WriteField(file.FileName);
            csv.WriteField(file.IsPresent.ToString());
            csv.WriteField(file.ExpectedHash);
            csv.WriteField(file.ActualHash);
            csv.WriteField(file.ReadingProblem);
            csv.WriteField(file.Status.ToString());
            await csv.EndRecordAsync();
        }

        return reportPath;
    }

    private static async Task<string> WriteJson(
        IntegrityReportCollection report,
        string reportsDirectory,
        string fileName)
    {
        var reportJson = JsonSerializer.Serialize(
            report,
            new JsonSerializerOptions
            {
                WriteIndented = true
            });
        var reportPath = Path.Combine(reportsDirectory, $"{fileName}.json");
        await File.WriteAllTextAsync(reportPath, reportJson);

        return reportPath;
    }
}
