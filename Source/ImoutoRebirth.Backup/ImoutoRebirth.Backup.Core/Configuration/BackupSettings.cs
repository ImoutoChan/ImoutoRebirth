using System.Text.Json.Serialization;

namespace ImoutoRebirth.Backup.Core.Configuration;

public record BackupSettings
{
    public bool Enabled { get; init; } = true;

    public string Destination { get; init; } = @"%LocalAppData%\ImoutoRebirth\Backups";

    public Schedule Schedule { get; init; } = new();

    public Retention Retention { get; init; } = new();

    public Privacy Privacy { get; init; } = new();

    public Notifications Notifications { get; init; } = new();

    public bool VerifyAfterCreation { get; init; } = true;

    [JsonIgnore]
    public string Folder => Environment.ExpandEnvironmentVariables(Destination);

    public void Validate()
    {
        if (!Path.IsPathFullyQualified(Folder) || Folder.StartsWith(@"\\") || Folder.Contains('%'))
            throw new InvalidDataException("Choose a local folder with an absolute path.");

        if (new[] { Retention.Daily, Retention.Weekly, Retention.Monthly, Retention.Yearly }.Any(x => x is < 1))
            throw new InvalidDataException("Enter positive retention periods or Forever.");

        Schedule.Next(DateTime.Now);
    }
}

public record Schedule(
    string Frequency = "Daily",
    string Time = "03:00",
    int Hours = 6,
    DayOfWeek[]? Days = null)
{
    public DateTime Next(DateTime now)
    {
        var start = now.Date.Add(TimeOnly.ParseExact(Time, "HH:mm").ToTimeSpan());
        if (Frequency == "Hourly" && Hours is >= 1 and <= 24)
        {
            var anchor = new DateTime(2020, 1, 1).Add(start.TimeOfDay);
            return anchor.AddHours((Math.Floor((now - anchor).TotalHours / Hours) + 1) * Hours);
        }

        for (var day = start; day <= start.AddDays(7); day = day.AddDays(1))
        {
            if (day > now && (Frequency == "Daily" || Frequency == "Weekly" && Days?.Contains(day.DayOfWeek) == true))
                return day;
        }

        throw new InvalidDataException("Select a schedule and at least one weekday.");
    }
}

public record Retention(int? Daily = 7, int? Weekly = 4, int? Monthly = 12, int? Yearly = null);

public record Privacy(bool IncludeCredentials = false, bool Encrypt = false);

public record Notifications(bool OnFailure = true, bool OnSuccess = false);

public record Connections(
    Guid InstallationId,
    string ApplicationVersion,
    string Bin,
    string Owner,
    Dictionary<string, string> Databases,
    string Configuration,
    bool CredentialsAvailable);
