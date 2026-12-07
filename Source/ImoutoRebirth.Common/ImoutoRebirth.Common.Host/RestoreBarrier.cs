using Microsoft.Extensions.Hosting;

namespace ImoutoRebirth.Common.Host;

internal class RestoreBarrier : IHostedService
{
    private readonly IHostApplicationLifetime _lifetime;

    public RestoreBarrier(IHostApplicationLifetime lifetime) => _lifetime = lifetime;

    public async Task StartAsync(CancellationToken ct)
    {
        var marker = Path.Combine(AppContext.BaseDirectory, "..", "restore.lock");
        if (!File.Exists(marker))
            return;

        var ready = Path.Combine(AppContext.BaseDirectory, "restore.ready");
        await File.WriteAllTextAsync(ready, "", ct);
        _lifetime.ApplicationStarted.Register(() => File.Delete(ready));

        while (File.Exists(marker))
            await Task.Delay(250, ct);
    }

    public Task StopAsync(CancellationToken ct) => Task.CompletedTask;
}
