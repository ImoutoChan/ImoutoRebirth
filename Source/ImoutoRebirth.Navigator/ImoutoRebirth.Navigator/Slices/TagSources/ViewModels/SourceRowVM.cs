using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using ImoutoRebirth.Lilin.WebApi.Client;
using ImoutoRebirth.Navigator.Services.Tags.Model;

namespace ImoutoRebirth.Navigator.Slices.TagSources.ViewModels;

internal enum SourceIndicator
{
    Neutral,
    Checking,
    Success,
    Warning,
    Error
}

internal partial class SourceRowVM : ObservableObject
{
    private readonly TagSourcesClient _client;
    private int _check;

    public SourceRowVM(TagSource source, TagSourcesClient client)
    {
        Source = source;
        _client = client;

        if (source.IsBuiltIn && Enum.IsDefined(typeof(FileTagSource), source.Id))
            BuiltInSource = (FileTagSource)source.Id;
    }

    public TagSource Source { get; }

    public FileTagSource? BuiltInSource { get; }

    public bool HasAccount => BuiltInSource is { } source && SourceAccountCatalog.All.ContainsKey(source);

    public bool HasParser => BuiltInSource is { } source && source != FileTagSource.Manual;

    public bool IsNetwork => BuiltInSource is { } source && source is not (FileTagSource.Manual or FileTagSource.Lamia);

    public string Category => Source.IsBuiltIn ? "Manual tags" : Source.IsArchived ? "Archived" : "Custom";

    public string Action => HasAccount ? $"Configure {Source.Name}" : Source.IsBuiltIn ? $"View {Source.Name}" : $"Edit {Source.Name}";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ConnectionLabel), nameof(ConnectionHint), nameof(Indicator), nameof(ShowConnectionHint))]
    public partial bool IsChecking { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ConnectionLabel), nameof(ConnectionHint), nameof(Indicator), nameof(ShowConnectionHint))]
    public partial SourceConnectionResult? Connection { get; set; }

    public string ConnectionLabel => Presentation.Label;

    public SourceIndicator Indicator => Presentation.Indicator;

    public string ConnectionHint => Presentation.Hint;

    public bool ShowConnectionHint => Indicator is SourceIndicator.Warning or SourceIndicator.Error
        || IsNetwork && !IsChecking && Connection == null;

    private ConnectionPresentation Presentation => Connection switch
    {
        _ when IsChecking => new("Checking", SourceIndicator.Checking, "Checking the saved connection…"),
        { } result => ConnectionPresentation.For(result.Status, result.Message),
        _ when !IsNetwork => new("Local", SourceIndicator.Neutral, "This source runs locally."),
        _ => new("Unknown", SourceIndicator.Neutral, "No connection result yet. Refresh to check.")
    };

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ParserLabel), nameof(ParserHint), nameof(Pending), nameof(Errors), nameof(HasErrors))]
    [NotifyPropertyChangedFor(nameof(HasHistory), nameof(HistorySummary), nameof(HasHistoryDetails))]
    public partial SourceParsingState? Parsing { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ParserLabel), nameof(Pending), nameof(Errors))]
    public partial bool IsReadingState { get; set; } = true;

    public string ParserLabel => Parsing?.Parser == SourceParserStatus.Checking
        ? "Checking…"
        : Parsing?.Parser.ToString() ?? (IsReadingState ? "Loading…" : "Unknown");

    public string ParserHint => Parsing?.Parser switch
    {
        SourceParserStatus.Paused => "The worker paused requests because the source was unavailable.",
        SourceParserStatus.Active => "The worker is processing files.",
        SourceParserStatus.History => "The worker is reading history.",
        SourceParserStatus.Checking => "The worker is checking source availability.",
        SourceParserStatus.Ready when !IsNetwork => "The local worker is responding.",
        SourceParserStatus.Ready => "The worker is accepting metadata requests.",
        _ => "The worker has not reported its availability."
    };

    public string Pending => Parsing?.Pending?.ToString("N0", CultureInfo.CurrentCulture) ?? (IsReadingState ? "…" : "—");

    public string Errors => Parsing?.Errors?.ToString("N0", CultureInfo.CurrentCulture) ?? (IsReadingState ? "…" : "—");

    public bool HasErrors => Parsing?.Errors > 0;

    public bool HasHistory => Parsing?.HistoryEnabled == true;

    public string HistorySummary => Parsing switch
    {
        { IsLoadingHistory: true } => "Updating…",
        { LastTagHistoryId: not null } or { LastNoteUpdateAt: not null } => "Active",
        _ => "—"
    };

    public bool HasHistoryDetails => HasHistory && Parsing != null
        && (Parsing.LastTagHistoryId != null || Parsing.LastTagUpdateAt != null || Parsing.LastNoteUpdateAt != null);

    public async Task CheckConnectionAsync(
        CancellationToken ct,
        Task<IReadOnlyCollection<SourceConnectionResult>>? batch = null)
    {
        if (!IsNetwork)
            return;

        var check = ++_check;
        IsChecking = true;
        SourceConnectionResult? result = null;

        try
        {
            if (batch == null)
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(TimeSpan.FromSeconds(25));
                result = await _client.TestSourceConnectionAsync(
                    Source.Id,
                    new TestSourceConnectionRequest(null),
                    timeout.Token);
            }
            else
            {
                result = (await batch).FirstOrDefault(report => report.SourceId == Source.Id);
            }
        }
        catch (Exception)
        {
            result = null;
        }
        finally
        {
            if (check == _check)
            {
                if (!ct.IsCancellationRequested)
                {
                    Connection = result?.SourceId == Source.Id
                        ? result
                        : new SourceConnectionResult(
                            "Could not check the connection. Try refreshing.",
                            Source.Id,
                            SourceConnectionStatus.Unavailable);
                }

                IsChecking = false;
            }
        }
    }
}

internal readonly record struct ConnectionPresentation(string Label, SourceIndicator Indicator, string Hint)
{
    public static ConnectionPresentation ForDraft(SourceConnectionResult result)
    {
        var presentation = For(result.Status, result.Message);
        var label = presentation.Indicator == SourceIndicator.Success ? presentation.Label : result.Message;
        var indicator = presentation.Indicator == SourceIndicator.Neutral ? SourceIndicator.Warning : presentation.Indicator;

        return new(label, indicator, result.Message);
    }

    public static ConnectionPresentation For(SourceConnectionStatus status, string hint) => status switch
    {
        SourceConnectionStatus.Authenticated => new("Authenticated", SourceIndicator.Success, hint),
        SourceConnectionStatus.Reachable => new("Reachable", SourceIndicator.Success, hint),
        SourceConnectionStatus.NotConfigured => new("Unconfigured", SourceIndicator.Neutral, hint),
        SourceConnectionStatus.InvalidCredentials => new("Auth rejected", SourceIndicator.Error, hint),
        SourceConnectionStatus.Unavailable => new("Unavailable", SourceIndicator.Error, hint),
        _ => new("Unknown", SourceIndicator.Neutral, hint)
    };
}
