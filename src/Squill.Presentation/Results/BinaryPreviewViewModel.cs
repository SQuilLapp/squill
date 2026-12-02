using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Squill.Presentation.Localization;

namespace Squill.Presentation.Results;

/// <summary>One line of the hex dump: 16 bytes.</summary>
/// <param name="Offset">The offset of the first byte, in hexadecimal.</param>
/// <param name="Hex">The bytes as two-digit hexadecimal numbers.</param>
/// <param name="Ascii">The bytes as characters, a dot for the ones that cannot be printed.</param>
public sealed record HexRow(string Offset, string Hex, string Ascii);

/// <summary>
/// A binary cell value as a paged hex dump and, for a picture, its bytes and size. It can be saved to a file and, when the
/// cell can be edited, replaced by the content of a file.
/// </summary>
public sealed partial class BinaryPreviewViewModel : ViewModelBase
{
    /// <summary>The bytes on one line of the dump.</summary>
    public const int BytesPerRow = 16;

    /// <summary>The lines on one page of the dump.</summary>
    public const int RowsPerPage = 4_096;

    /// <summary>The size above which a picture is not given to the head to decode, in bytes.</summary>
    public const long MaxImageBytes = 50L * 1024 * 1024;

    /// <summary>The size above which a file is not loaded into a cell, in bytes.</summary>
    public const long MaxLoadBytes = 100L * 1024 * 1024;

    private const int BytesPerPage = BytesPerRow * RowsPerPage;

    private readonly byte[] _bytes;
    private readonly IDialogService _dialogs;
    private readonly Func<byte[], string?>? _apply;

    /// <summary>Shows a value.</summary>
    /// <param name="bytes">The cell value.</param>
    /// <param name="dialogs">The dialogs of the file commands.</param>
    /// <param name="apply">Records a new value in the cell and returns why it was refused, or <see langword="null"/>; <see langword="null"/> itself when the cell cannot be edited.</param>
    /// <param name="maxLoadBytes">The size above which a file is refused.</param>
    internal BinaryPreviewViewModel(byte[] bytes, IDialogService dialogs, Func<byte[], string?>? apply, long maxLoadBytes = MaxLoadBytes)
    {
        _bytes = bytes;
        _dialogs = dialogs;
        _apply = apply;
        _maxLoadBytes = maxLoadBytes;
        DetectedType = BinarySniffer.Detect(bytes);
        if (BinarySniffer.IsImage(DetectedType) && bytes.Length <= MaxImageBytes
            && BinarySniffer.TryReadDimensions(bytes, DetectedType, out var w, out var h))
        {
            ImageBytes = bytes;
            ImageWidth = w;
            ImageHeight = h;
        }

        HexRows = BuildPage(0);
    }

    private readonly long _maxLoadBytes;

    /// <summary>Gets the size of the value in bytes.</summary>
    public long Size => _bytes.Length;

    /// <summary>Gets the type found from the first bytes.</summary>
    public BinaryType DetectedType { get; }

    /// <summary>Gets the picture bytes for the head to decode, or <see langword="null"/> when the value is not a picture, is too large or has a bad header.</summary>
    public byte[]? ImageBytes { get; }

    /// <summary>Gets the picture width in pixels, read from the header; 0 without a picture.</summary>
    public int ImageWidth { get; }

    /// <summary>Gets the picture height in pixels, read from the header; 0 without a picture.</summary>
    public int ImageHeight { get; }

    /// <summary>Gets whether the head can draw the value as a picture.</summary>
    public bool IsImage => ImageBytes is not null;

    /// <summary>Gets the number of pages of the dump, at least 1.</summary>
    public int PageCount => Math.Max(1, (_bytes.Length + BytesPerPage - 1) / BytesPerPage);

    /// <summary>Gets the dump lines of the current page.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<HexRow> HexRows { get; private set; }

    /// <summary>Gets the zero-based index of the current page.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NextPageCommand), nameof(PreviousPageCommand))]
    public partial int PageIndex { get; private set; }

    /// <summary>Gets whether the value can be replaced from a file.</summary>
    public bool CanLoad => _apply is not null;

    /// <summary>Gets the sentence for the head to show when the last file command failed, or <see langword="null"/>.</summary>
    [ObservableProperty]
    public partial string? Error { get; private set; }

    partial void OnPageIndexChanged(int value) => HexRows = BuildPage(value);

    [RelayCommand(CanExecute = nameof(CanGoNext))]
    private void NextPage() => PageIndex++;

    private bool CanGoNext() => PageIndex + 1 < PageCount;

    [RelayCommand(CanExecute = nameof(CanGoPrevious))]
    private void PreviousPage() => PageIndex--;

    private bool CanGoPrevious() => PageIndex > 0;

    /// <summary>Asks where to save the value and writes it there.</summary>
    /// <returns>A task that completes when the file is written or the user cancelled.</returns>
    [RelayCommand]
    private async Task SaveToFileAsync()
    {
        Error = null;
        var path = await _dialogs.PickSaveFileAsync("value", BinarySniffer.Extension(DetectedType)).ConfigureAwait(true);
        if (path is null)
            return;
        try
        {
            await File.WriteAllBytesAsync(path, _bytes).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Error = UiText.Format("binary.saveFailed", ex.Message);
        }
    }

    /// <summary>Asks for a file and records its content as the new value of the cell.</summary>
    /// <returns>A task that completes when the value is recorded, refused or the user cancelled.</returns>
    [RelayCommand(CanExecute = nameof(CanLoad))]
    private async Task LoadFromFileAsync()
    {
        Error = null;
        var path = await _dialogs.PickOpenFileAsync(UiText.Get("binary.load"), ["*"]).ConfigureAwait(true);
        if (path is null || _apply is null)
            return;
        try
        {
            var length = new FileInfo(path).Length;
            if (length > _maxLoadBytes)
            {
                Error = UiText.Format("binary.tooLarge", length / 1048576d, _maxLoadBytes / 1048576d);
                return;
            }

            Error = _apply(await File.ReadAllBytesAsync(path).ConfigureAwait(true));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Error = UiText.Format("binary.loadFailed", ex.Message);
        }
    }

    private List<HexRow> BuildPage(int page)
    {
        var start = page * BytesPerPage;
        var end = Math.Min(_bytes.Length, start + BytesPerPage);
        var rows = new List<HexRow>((end - start + BytesPerRow - 1) / BytesPerRow);
        var hex = new StringBuilder(BytesPerRow * 3);
        var ascii = new StringBuilder(BytesPerRow);
        for (var offset = start; offset < end; offset += BytesPerRow)
        {
            hex.Clear();
            ascii.Clear();
            for (var i = offset; i < Math.Min(end, offset + BytesPerRow); i++)
            {
                if (i > offset)
                    hex.Append(' ');
                hex.Append(_bytes[i].ToString("X2", CultureInfo.InvariantCulture));
                ascii.Append(_bytes[i] is >= 0x20 and < 0x7F ? (char)_bytes[i] : '.');
            }

            rows.Add(new HexRow(offset.ToString("X8", CultureInfo.InvariantCulture), hex.ToString(), ascii.ToString()));
        }

        return rows;
    }
}
