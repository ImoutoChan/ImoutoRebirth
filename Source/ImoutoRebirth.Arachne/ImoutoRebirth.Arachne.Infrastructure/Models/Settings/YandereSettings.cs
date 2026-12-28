namespace ImoutoRebirth.Arachne.Infrastructure.Models.Settings;

public class YandereSettings
{
    public string Login { get; set; } = "";

    public string ApiKey { get; set; } = "";

    public int Delay { get; set; }

    public required string BotUserAgent { get; set; }
}
