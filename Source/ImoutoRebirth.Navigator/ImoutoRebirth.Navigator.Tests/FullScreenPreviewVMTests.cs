using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ImoutoRebirth.Navigator.ViewModel;
using ImoutoRebirth.Navigator.ViewModel.ListEntries;
using SixLabors.ImageSharp.Formats.Webp;
using SixLabors.ImageSharp.PixelFormats;
using Xunit;

namespace ImoutoRebirth.Navigator.Tests;

public class FullScreenPreviewVMTests
{
    [Fact]
    public async Task NextPreview_ShouldCancelPendingImageAndIgnoreItsLateResult()
    {
        // arrange
        var first = new ImageEntryVM("first.jpg", new Size(128, 128), null);
        var second = new ImageEntryVM("second.jpg", new Size(128, 128), null);
        var third = new ImageEntryVM("third.jpg", new Size(128, 128), null);
        var timeout = TimeSpan.FromSeconds(10);
        var secondStarted = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondResult = new TaskCompletionSource<BitmapSource>(TaskCreationOptions.RunContinuationsAsynchronously);
        var firstImage = CreateBitmap(1);
        var secondImage = CreateBitmap(2);
        var thirdImage = CreateBitmap(3);
        var vm = new FullScreenPreviewVM(
            _ => throw new InvalidOperationException(),
            _ => Task.FromResult<IReadOnlyCollection<Services.Tags.Model.FileNote>>([]),
            (path, _, ct) =>
            {
                if (path == second.Path)
                {
                    secondStarted.SetResult(ct);
                    return secondResult.Task;
                }

                return Task.FromResult(path == first.Path ? firstImage : thirdImage);
            });

        // act
        await vm.SetCurrentEntryAsync(first, [first, second, third]);
        var pending = vm.NextPreviewCommand.ExecuteAsync(true);
        var ct = await secondStarted.Task.WaitAsync(timeout);

        try
        {
            Assert.Same(second, vm.CurrentEntry);
            Assert.True(vm.NextPreviewCommand.CanExecute(true));

            await vm.NextPreviewCommand.ExecuteAsync(true).WaitAsync(timeout);
            Assert.True(ct.IsCancellationRequested);
            Assert.Same(third, vm.CurrentEntry);
            Assert.Same(thirdImage, vm.PreviewImage);
        }
        finally
        {
            secondResult.SetResult(secondImage);
            await pending.WaitAsync(timeout);
        }

        // assert
        Assert.Equal(third.Path, vm.Path);
        Assert.Same(thirdImage, vm.PreviewImage);
    }

    [Fact]
    public async Task Close_ShouldCancelPendingImage()
    {
        // arrange
        var entry = new ImageEntryVM("pending.jpg", new Size(128, 128), null);
        var timeout = TimeSpan.FromSeconds(10);
        var started = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
        var image = CreateBitmap(1);
        var vm = new FullScreenPreviewVM(
            _ => throw new InvalidOperationException(),
            _ => Task.FromResult<IReadOnlyCollection<Services.Tags.Model.FileNote>>([]),
            async (_, _, ct) =>
            {
                started.SetResult(ct);
                await Task.Delay(Timeout.InfiniteTimeSpan, ct);
                return image;
            });

        // act
        var pending = vm.SetCurrentEntryAsync(entry, [entry]);
        var ct = await started.Task.WaitAsync(timeout);
        vm.CloseCommand.Execute(null);
        await pending.WaitAsync(timeout);

        // assert
        Assert.True(ct.IsCancellationRequested);
        Assert.Null(vm.PreviewImage);
    }

    [Fact]
    public async Task SetCurrentEntry_ShouldLoadWebPIntoFullscreenPreview()
    {
        // arrange
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.webp");
        try
        {
            using var image = new SixLabors.ImageSharp.Image<Rgba32>(16, 8);
            await using (var stream = File.Create(path))
            {
                await image.SaveAsync(stream, new WebpEncoder());
            }

            var entry = new ImageEntryVM(path, new Size(128, 128), null);
            var vm = new FullScreenPreviewVM(
                _ => throw new InvalidOperationException(),
                _ => Task.FromResult<IReadOnlyCollection<Services.Tags.Model.FileNote>>([]));

            // act
            await vm.SetCurrentEntryAsync(entry, [entry]);

            // assert
            Assert.Equal(ListEntryType.WebP, vm.Type);
            Assert.Equal(16, vm.PreviewImage?.PixelWidth);
            Assert.Equal(8, vm.PreviewImage?.PixelHeight);
            Assert.True(vm.PreviewImage?.IsFrozen);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task NextPreview_ShouldRouteOnlyAnimatedPngToAnimationPlayerInBothDirections()
    {
        // arrange
        var still = new ImageEntryVM(Path.Combine(AppContext.BaseDirectory, "Resources", "Icon", "appicon.png"), new Size(128, 128), null);
        var animated = new ImageEntryVM(Path.Combine(AppContext.BaseDirectory, "Resources", "animated_png.png"), new Size(128, 128), null);
        var vm = new FullScreenPreviewVM(_ => throw new InvalidOperationException(), _ => Task.FromResult<IReadOnlyCollection<Services.Tags.Model.FileNote>>([]));

        // act
        await vm.SetCurrentEntryAsync(still, [still, animated]);

        // assert
        Assert.Equal(still.Path, vm.Path);
        var firstPreview = vm.PreviewImage;
        Assert.NotNull(firstPreview);
        Assert.True(firstPreview.IsFrozen);
        Assert.Null(vm.PngPath);

        await vm.NextPreviewCommand.ExecuteAsync(true);
        Assert.Equal(animated.Path, vm.PngPath);

        await vm.NextPreviewCommand.ExecuteAsync(false);
        Assert.Equal(still.Path, vm.Path);
        Assert.Same(firstPreview, vm.PreviewImage);
        Assert.Null(vm.PngPath);
    }

    [Fact]
    public async Task NextPreview_ShouldSetAndClearGifSourceUri()
    {
        // arrange
        var gifPath = Path.Combine(Path.GetTempPath(), "animated # preview.gif");
        var gif = new ImageEntryVM(gifPath, new Size(128, 128), null);
        var still = new ImageEntryVM(
            Path.Combine(AppContext.BaseDirectory, "Resources", "Icon", "appicon.png"),
            new Size(128, 128),
            null);
        var vm = new FullScreenPreviewVM(
            _ => throw new InvalidOperationException(),
            _ => Task.FromResult<IReadOnlyCollection<Services.Tags.Model.FileNote>>([]));

        // act
        await vm.SetCurrentEntryAsync(gif, [gif, still]);

        // assert
        Assert.Equal(new Uri(gifPath), vm.GifSourceUri);

        await vm.NextPreviewCommand.ExecuteAsync(true);
        Assert.Null(vm.GifSourceUri);

        await vm.NextPreviewCommand.ExecuteAsync(false);
        Assert.Equal(new Uri(gifPath), vm.GifSourceUri);
    }

    [Fact]
    public async Task DamagedExif_ShouldStillLoadThumbnailAndFullscreenPreview()
    {
        // arrange
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.jpg");
        byte[] incompleteExif =
        [
            0xFF, 0xE1, 0x00, 0x1E,
            0x45, 0x78, 0x69, 0x66, 0x00, 0x00,
            0x4D, 0x4D, 0x00, 0x2A, 0x00, 0x00, 0x00, 0x08,
            0x00, 0x01,
            0x01, 0x12, 0x00, 0x03, 0x00, 0x00, 0x00, 0x01, 0x00, 0x01, 0x00, 0x00
        ];

        try
        {
            var encoder = new JpegBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(
                BitmapSource.Create(16, 8, 96, 96, PixelFormats.Bgr24, null, new byte[16 * 8 * 3], 16 * 3)));
            using var jpeg = new MemoryStream();
            encoder.Save(jpeg);
            var encoded = jpeg.ToArray();
            using (var file = File.Create(path))
            {
                file.Write(encoded.AsSpan(0, 2));
                file.Write(incompleteExif);
                file.Write(encoded.AsSpan(2));
            }

            var entry = new ImageEntryVM(path, new Size(8, 8), null);
            var vm = new FullScreenPreviewVM(
                _ => throw new InvalidOperationException(),
                _ => Task.FromResult<IReadOnlyCollection<Services.Tags.Model.FileNote>>([]));

            // act
            await vm.SetCurrentEntryAsync(entry, [entry]);

            // assert
            Assert.Equal(ListEntryType.Image, vm.Type);
            Assert.Equal(16, vm.PreviewImage?.PixelWidth);
            Assert.Equal(8, vm.PreviewImage?.PixelHeight);

            var loaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            entry.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(entry.IsLoading) && !entry.IsLoading)
                    loaded.TrySetResult();
            };
            entry.Load();
            await loaded.Task.WaitAsync(TimeSpan.FromSeconds(10));

            Assert.Equal(new Size(16, 8), entry.PixelSize);
            Assert.Equal(8, entry.Image?.PixelWidth);
            Assert.Equal(4, entry.Image?.PixelHeight);
            Assert.True(entry.Image?.IsFrozen);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SetCurrentEntry_ShouldKeepNavigationAvailableForMissingOrCorruptPng(bool corrupt)
    {
        // arrange
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.png");
        try
        {
            if (corrupt)
                File.WriteAllText(path, "invalid png");

            var entry = new ImageEntryVM(path, new Size(128, 128), null);
            var vm = new FullScreenPreviewVM(_ => throw new InvalidOperationException(), _ => Task.FromResult<IReadOnlyCollection<Services.Tags.Model.FileNote>>([]));

            // act
            await vm.SetCurrentEntryAsync(entry, [entry]);

            // assert
            Assert.Same(entry, vm.CurrentEntry);
            Assert.Null(vm.PngPath);
            Assert.Null(vm.PreviewImage);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static BitmapSource CreateBitmap(byte value)
    {
        var bitmap = BitmapSource.Create(1, 1, 96, 96, PixelFormats.Gray8, null, new[] { value }, 1);
        bitmap.Freeze();
        return bitmap;
    }
}
