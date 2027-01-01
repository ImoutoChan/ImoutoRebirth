using System.Diagnostics;
using AwesomeAssertions;
using ImoutoRebirth.Arachne.Infrastructure;
using Xunit;

namespace ImoutoRebirth.Arachne.Tests.Infrastructure;

public class ThrottlerTests
{
    private static readonly TimeSpan LongSlot = TimeSpan.FromSeconds(30);

    [Fact]
    public async Task UseAsync_StopsWaitingWhenRequestIsCancelled()
    {
        var throttler = Throttler.Get(nameof(UseAsync_StopsWaitingWhenRequestIsCancelled));
        await throttler.UseAsync(TimeSpan.FromMilliseconds(10));

        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        var act = async () => await throttler.UseAsync(LongSlot, cancellation.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task UseAsync_KeepsWorkingAfterACancelledWait()
    {
        var throttler = Throttler.Get(nameof(UseAsync_KeepsWorkingAfterACancelledWait));
        await throttler.UseAsync(TimeSpan.FromMilliseconds(10));

        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));
        await AssertCancellationAsync(async () => await throttler.UseAsync(LongSlot, cancellation.Token));

        var watch = Stopwatch.StartNew();
        await throttler.UseAsync(TimeSpan.FromMilliseconds(100));
        watch.Stop();

        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task UseAsync_WaitsForTheSlotOfThePreviousRequest()
    {
        var throttler = Throttler.Get(nameof(UseAsync_WaitsForTheSlotOfThePreviousRequest));
        await throttler.UseAsync(TimeSpan.FromSeconds(1));

        var watch = Stopwatch.StartNew();
        await throttler.UseAsync(TimeSpan.FromSeconds(1));
        watch.Stop();

        watch.Elapsed.Should().BeGreaterThanOrEqualTo(TimeSpan.FromMilliseconds(500));
    }

    private static async Task AssertCancellationAsync(Func<Task> act)
        => await act.Should().ThrowAsync<OperationCanceledException>();
}
