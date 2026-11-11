using System.Windows;
using System.Windows.Media.Imaging;
using ImoutoRebirth.Navigator.Behaviors;

namespace ImoutoRebirth.Navigator.ViewModel.ListEntries;

internal interface INavigatorListEntry : IDragable
{
    void Load();

    void UpdatePreview(Size previewSize);

    object IDragable.CreateDragData() => new DataObject(DataFormats.FileDrop, new[] { Path });

    ListEntryType Type { get; }

    Size ViewPortSize { get; }

    Guid? DbId { get; }

    string Path { get; }

    bool IsLoading { get; }

    BitmapSource? Image { get; }

    bool IsRatingLoaded { get; }

    void SetRating(bool isFavorite, int rating);

    bool IsFavorite { get; }

    int Rating { get; }
}
