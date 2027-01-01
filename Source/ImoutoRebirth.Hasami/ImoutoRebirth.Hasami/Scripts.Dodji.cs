using System.Text.RegularExpressions;
using Flurl.Http.Configuration;
using ImoutoRebirth.Arachne.Infrastructure.ExHentai;
using ImoutoRebirth.Arachne.Infrastructure.Koakuma;
using ImoutoRebirth.Common;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace ImoutoRebirth.Hasami;

internal static partial class Scripts
{
    public static async Task<int> SplitBasedOnFoundInExHentai()
    {
        var sourcePath = new DirectoryInfo(@"C:\Playground\DodjiMetaSearching\Processed\SourcePlay\Archived\1");
        var targetFoundPath = new DirectoryInfo(Path.Combine(sourcePath.FullName, "!found"));
        var targetMissPath = new DirectoryInfo(Path.Combine(sourcePath.FullName, "!miss"));

        var files = sourcePath.GetFiles();

        targetFoundPath.Create();
        targetMissPath.Create();

        int counter = 0;
        var failed = 0;
        foreach (var file in files)
        {
            try
            {
                var found = await FindOnExHentai(file.Name);

                if (found.None())
                {
                    var koakumaFound = await FindOnKoakuma(file.Name);

                    var isFound = koakumaFound.Any();
                    Console.WriteLine(
                        $"{++counter:000}/{files.Length:000} | {koakumaFound.Any().ToString()[0]} ({koakumaFound.Count:00}) | {file.Name} | ({koakumaFound.FirstOrDefault()?.Title})");

                    var newPath = isFound
                        ? Path.Combine(targetFoundPath.FullName, $"koakuma-{koakumaFound.Count:00}", file.Name)
                        : Path.Combine(targetMissPath.FullName, file.Name);

                    new FileInfo(newPath).Directory?.Create();
                    file.MoveTo(newPath);
                }
                else
                {
                    Console.WriteLine(
                        $"{++counter:000}/{files.Length:000} | {found.Any().ToString()[0]} ({found.Count:00}) | {file.Name} | ({found.FirstOrDefault()?.Title})");


                    var newPath = Path.Combine(targetFoundPath.FullName, $"exhentai-{found.Count:00}", file.Name);

                    new FileInfo(newPath).Directory?.Create();
                    file.MoveTo(newPath);

                }
            }
            catch (Exception e)
            {
                failed++;
                Console.Error.WriteLine(e);
            }
        }
        Console.WriteLine($"Moved {files.Length - failed} of {files.Length} files. Failed: {failed}.");
        return failed == 0 ? 0 : 1;
    }

    private static async Task<IReadOnlyCollection<FoundMetadata>> FindOnExHentai(string fileName)
    {
        var configuration = new ConfigurationBuilder()
            .AddJsonFile("appsettings.json", false)
            .Build();

        var provider = new ExHentaiMetadataProvider(
            new FlurlClientCache(),
            new ExHentaiAuthConfig(
                IpbMemberId: configuration.GetValue<string>("ExHentaiSettings:IpbMemberId"),
                IpbPassHash: configuration.GetValue<string>("ExHentaiSettings:IpbPassHash"),
                Igneous: configuration.GetValue<string>("ExHentaiSettings:Igneous"),
                UserAgent: configuration.GetValue<string>("ExHentaiSettings:UserAgent")),
            NullLogger<ExHentaiMetadataProvider>.Instance);

        var name = Path.GetFileNameWithoutExtension(fileName);

        return await provider.DeepSearchMetadataAsync(name);
    }

    private static async Task<IReadOnlyCollection<KoakumaMetadata>> FindOnKoakuma(string fileName)
    {
        var provider = new KoakumaMetadataProvider(new FlurlClientCache());

        var name = Path.GetFileNameWithoutExtension(fileName);

        var found = await provider.SearchAsync(name);

        if (found.Any())
            return found;

        name = NameCleanRegex().Replace(name, "");

        return await provider.SearchAsync(name);
    }

    [GeneratedRegex(
        @"(?:(\([^)]*?\)|\[[^]]*?\]|\{[^}]*?\})(?=\s*(?:(?:\([^)]*?\)|\[[^]]*?\]|\{[^}]*?\})\s*)*$))",
        RegexOptions.Compiled
        | RegexOptions.IgnoreCase)]
    private static partial Regex NameCleanRegex();
}
