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
        // arrange
        var throttler = Throttler.Get(nameof(UseAsync_StopsWaitingWhenRequestIsCancelled));
        await throttler.UseAsync(TimeSpan.FromMilliseconds(10));

        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        // act
        var act = async () => await throttler.UseAsync(LongSlot, cancellation.Token);

        // assert
        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task UseAsync_KeepsWorkingAfterACancelledWait()
    {
        // arrange
        var throttler = Throttler.Get(nameof(UseAsync_KeepsWorkingAfterACancelledWait));
        await throttler.UseAsync(TimeSpan.FromMilliseconds(10));

        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));
        await AssertCancellationAsync(async () => await throttler.UseAsync(LongSlot, cancellation.Token));

        // act
        var watch = Stopwatch.StartNew();
        await throttler.UseAsync(TimeSpan.FromMilliseconds(100));
        watch.Stop();

        // assert
        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task UseAsync_WaitsForTheSlotOfThePreviousRequest()
    {
        // arrange
        var throttler = Throttler.Get(nameof(UseAsync_WaitsForTheSlotOfThePreviousRequest));
        await throttler.UseAsync(TimeSpan.FromSeconds(1));

        // act
        var watch = Stopwatch.StartNew();
        await throttler.UseAsync(TimeSpan.FromSeconds(1));
        watch.Stop();

        // assert
        watch.Elapsed.Should().BeGreaterThanOrEqualTo(TimeSpan.FromMilliseconds(500));
    }

    private static async Task AssertCancellationAsync(Func<Task> act)
        => await act.Should().ThrowAsync<OperationCanceledException>();
}
