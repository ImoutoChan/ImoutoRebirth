using ImoutoRebirth.Navigator.Services.Tags.Model;
using ImoutoRebirth.Navigator.UserControls;
using Newtonsoft.Json;

namespace ImoutoRebirth.Navigator.ViewModel;

internal class UgoiraFrameData
{
    [JsonProperty("data")]
    public required IReadOnlyCollection<FrameData> Data { get; set; }

    [JsonProperty("content_type")]
    public required string ContentType { get; set; }

    public static IReadOnlyCollection<DelayItem>? GetDelays(IReadOnlyCollection<FileTag> tags)
    {
        var value = tags.FirstOrDefault(x => x.Source.IsBuiltIn && x.Tag.Title == "UgoiraFrameData")?.Value;
        if (string.IsNullOrEmpty(value))
            return null;

        var frames = JsonConvert.DeserializeObject<UgoiraFrameData>(value);
        return frames?.Data?.Select(x => new DelayItem(x.Delay, x.File)).ToList();
    }

    public class FrameData
    {
        [JsonProperty("delay")]
        public int Delay { get; set; }

        [JsonProperty("file")]
        public required string File { get; set; }
    }
}
