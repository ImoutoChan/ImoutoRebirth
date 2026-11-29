using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ImoutoRebirth.Navigator.ViewModel;
using ImoutoRebirth.Navigator.ViewModel.ListEntries;
using Xunit;

namespace ImoutoRebirth.Navigator.Tests;

public class FullScreenPreviewVMTests
{
    [Fact]
    public void NextPreview_ShouldRouteOnlyAnimatedPngToAnimationPlayerInBothDirections()
    {
        var still = new ImageEntryVM(Path.Combine(AppContext.BaseDirectory, "Resources", "Icon", "appicon.png"), new Size(128, 128), null);
        var animated = new ImageEntryVM(Path.Combine(AppContext.BaseDirectory, "Resources", "animated_png.png"), new Size(128, 128), null);
        var vm = new FullScreenPreviewVM(_ => throw new InvalidOperationException(), _ => Task.FromResult<IReadOnlyCollection<Services.Tags.Model.FileNote>>([]));

        vm.SetCurrentEntry(still, [still, animated]);
        Assert.Equal(still.Path, vm.Path);
        var firstPreview = vm.PreviewImage;
        Assert.NotNull(firstPreview);
        Assert.Null(vm.PngPath);

        vm.NextPreviewCommand.Execute(true);
        Assert.Equal(animated.Path, vm.PngPath);

        vm.NextPreviewCommand.Execute(false);
        Assert.Equal(still.Path, vm.Path);
        Assert.Same(firstPreview, vm.PreviewImage);
        Assert.Null(vm.PngPath);
    }

    [Fact]
    public void NextPreview_ShouldSetAndClearGifSourceUri()
    {
        var gifPath = Path.Combine(Path.GetTempPath(), "animated # preview.gif");
        var gif = new ImageEntryVM(gifPath, new Size(128, 128), null);
        var still = new ImageEntryVM(
            Path.Combine(AppContext.BaseDirectory, "Resources", "Icon", "appicon.png"),
            new Size(128, 128),
            null);
        var vm = new FullScreenPreviewVM(
            _ => throw new InvalidOperationException(),
            _ => Task.FromResult<IReadOnlyCollection<Services.Tags.Model.FileNote>>([]));

        vm.SetCurrentEntry(gif, [gif, still]);
        Assert.Equal(new Uri(gifPath), vm.GifSourceUri);

        vm.NextPreviewCommand.Execute(true);
        Assert.Null(vm.GifSourceUri);

        vm.NextPreviewCommand.Execute(false);
        Assert.Equal(new Uri(gifPath), vm.GifSourceUri);
    }

    [Fact]
    public async Task DamagedExif_ShouldStillLoadThumbnailAndFullscreenPreview()
    {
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
            vm.SetCurrentEntry(entry, [entry]);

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
    public void SetCurrentEntry_ShouldKeepNavigationAvailableForMissingOrCorruptPng(bool corrupt)
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.png");
        try
        {
            if (corrupt)
                File.WriteAllText(path, "invalid png");

            var entry = new ImageEntryVM(path, new Size(128, 128), null);
            var vm = new FullScreenPreviewVM(_ => throw new InvalidOperationException(), _ => Task.FromResult<IReadOnlyCollection<Services.Tags.Model.FileNote>>([]));
            vm.SetCurrentEntry(entry, [entry]);
            Assert.Same(entry, vm.CurrentEntry);
            Assert.Null(vm.PngPath);
            Assert.Null(vm.PreviewImage);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
