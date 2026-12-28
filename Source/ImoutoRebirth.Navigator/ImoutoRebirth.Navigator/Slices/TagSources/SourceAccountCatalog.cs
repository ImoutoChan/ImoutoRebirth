using System.Globalization;
using ImoutoRebirth.Navigator.Services.Tags.Model;

namespace ImoutoRebirth.Navigator.Slices.TagSources;

internal static class SourceAccountCatalog
{
    private static readonly SourceAccountField Login = new("Login", "Login");
    private static readonly SourceAccountField UserId = new("UserId", "User ID");
    private static readonly SourceAccountField ApiKey = new("ApiKey", "API key", IsSecret: true);

    public static IReadOnlyDictionary<FileTagSource, SourceAccountDefinition> All { get; }
        = new SourceAccountDefinition[]
        {
            new(FileTagSource.Yandere, ["Arachne", "Harpy"], [Login, ApiKey]),
            new(FileTagSource.Danbooru, ["Arachne", "Harpy"], [Login, UserId, ApiKey]),
            new(FileTagSource.Sankaku, ["Arachne"], [Login, new("Password", "Password", IsSecret: true)]),
            new(FileTagSource.Gelbooru, ["Arachne", "Harpy"], [UserId, ApiKey]),
            new(FileTagSource.Rule34, ["Arachne"], [UserId, ApiKey]),
            new(
                FileTagSource.ExHentai,
                ["Arachne"],
                [
                    new("IpbMemberId", "ipb_member_id"),
                    new("IpbPassHash", "ipb_pass_hash", IsSecret: true),
                    new("Igneous", "igneous", IsSecret: true),
                    new("UserAgent", "User agent")
                ])
        }.ToDictionary(account => account.Source).AsReadOnly();
}

internal class SourceAccountDefinition
{
    public SourceAccountDefinition(
        FileTagSource source,
        IReadOnlyCollection<string> services,
        IReadOnlyCollection<SourceAccountField> fields)
    {
        Source = source;
        Services = services;
        Fields = fields.Select(field => field with { Key = source + field.Property }).ToArray();
    }

    public FileTagSource Source { get; }

    public IReadOnlyCollection<string> Services { get; }

    public IReadOnlyCollection<SourceAccountField> Fields { get; }

    public string GetSectionName(string service)
        => service == "Arachne" ? $"{Source}Settings" : Source.ToString();

    public string? Validate(IReadOnlyDictionary<string, string> values, bool allowStoredSecrets = false)
    {
        if (values.Values.All(string.IsNullOrEmpty))
            return null;

        foreach (var field in Fields)
        {
            if (!values.TryGetValue(field.Key, out var value) && field.IsSecret && allowStoredSecrets)
                continue;

            var error = ValidateField(field, value);
            if (error != null)
                return $"{field.Label} {error}";
        }

        return null;
    }

    private string? ValidateField(SourceAccountField field, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return "is required.";

        if (value.Any(char.IsControl))
            return "cannot contain line breaks or control characters.";

        return field.Property switch
        {
            "UserId" or "IpbMemberId" when !int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
                                         || id < 1 => "must be a positive number.",
            "Login" when Source == FileTagSource.Danbooru && value.Contains(':') => "cannot contain a colon.",
            "UserAgent" when value.Any(c => c > '~') => "must contain only printable ASCII characters.",
            "IpbPassHash" or "Igneous" when value.Any(c => c is < '!' or > '~' or '"' or ',' or ';' or '\\')
                => "must contain only the cookie value.",
            _ => null
        };
    }
}

internal record SourceAccountField(string Property, string Label, bool IsSecret = false, string Key = "");
