using System.Diagnostics;
using Flurl.Http;

namespace ImoutoRebirth.Arachne.Infrastructure.ExHentai;

public class ExHentaiRequestLimiter
{
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(4500);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private long? _lastCompletion;
    private long _pausedUntil;

    public bool IsPaused => Stopwatch.GetTimestamp() < Volatile.Read(ref _pausedUntil);

    public Task<IFlurlResponse> SendAsync(Func<Task<IFlurlResponse>> send, CancellationToken ct)
        => RunThrottledAsync(() => SendAndCheckResponse(send), ct);

    public Task<HttpResponseMessage> SendHttpAsync(
        Func<Task<HttpResponseMessage>> send,
        long maxBufferSize,
        CancellationToken ct)
        => RunThrottledAsync(() => SendHttpAndCheckResponse(send, maxBufferSize, ct), ct);

    private async Task<T> RunThrottledAsync<T>(Func<Task<T>> send, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (IsPaused)
                throw new ExHentaiMetadataProviderException("Gallery requests paused after a server restriction.");

            if (_lastCompletion is { } last)
            {
                var remaining = Interval - Stopwatch.GetElapsedTime(last);
                while (remaining > TimeSpan.Zero)
                {
                    await Task.Delay(remaining + TimeSpan.FromMilliseconds(1), ct);
                    remaining = Interval - Stopwatch.GetElapsedTime(last);
                }
            }

            ct.ThrowIfCancellationRequested();
            return await send();
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<IFlurlResponse> SendAndCheckResponse(Func<Task<IFlurlResponse>> send)
    {
        try
        {
            var response = await send();
            if (response.ResponseMessage.RequestMessage?.Method == HttpMethod.Head)
                return response;

            var body = await response.GetStringAsync();
            if (!IsBanMessage(body))
                return response;

            Pause(response.ResponseMessage);
            response.Dispose();
            throw new ExHentaiMetadataProviderException("Gallery requests paused after a ban message.");
        }
        catch (FlurlHttpException ex) when (ex.StatusCode is 403 or 429 or 509 or 503)
        {
            Pause(ex.Call.Response!.ResponseMessage);
            throw;
        }
        finally
        {
            _lastCompletion = Stopwatch.GetTimestamp();
        }
    }

    private async Task<HttpResponseMessage> SendHttpAndCheckResponse(
        Func<Task<HttpResponseMessage>> send,
        long maxBufferSize,
        CancellationToken ct)
    {
        HttpResponseMessage? response = null;
        try
        {
            response = await send();
            if ((int)response.StatusCode is 403 or 429 or 503 or 509)
            {
                Pause(response);
                response.Dispose();
                response = null;
                throw new ExHentaiMetadataProviderException("Gallery requests paused after a server restriction.");
            }

            await response.Content.LoadIntoBufferAsync(maxBufferSize, ct);
            var body = await response.Content.ReadAsStringAsync(ct);
            if (IsBanMessage(body))
            {
                Pause(response);
                response.Dispose();
                response = null;
                throw new ExHentaiMetadataProviderException("Gallery requests paused after a ban message.");
            }

            var completed = response;
            response = null;
            return completed;
        }
        finally
        {
            response?.Dispose();
            _lastCompletion = Stopwatch.GetTimestamp();
        }
    }

    private static bool IsBanMessage(string body)
        => body.Contains("temporarily banned", StringComparison.OrdinalIgnoreCase)
           || body.Contains("excessive pageloads", StringComparison.OrdinalIgnoreCase);

    private void Pause(HttpResponseMessage response)
    {
        var retry = response.Headers.RetryAfter;
        var delay = retry?.Delta ?? retry?.Date - DateTimeOffset.UtcNow;
        var minimum = TimeSpan.FromHours(1);
        var duration = delay > minimum ? delay.Value : minimum;

        Volatile.Write(ref _pausedUntil, Stopwatch.GetTimestamp() + (long)(duration.TotalSeconds * Stopwatch.Frequency));
    }
}
