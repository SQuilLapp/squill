using System.Buffers.Binary;
using Squill.Presentation.Results;
using Xunit;

namespace Squill.Presentation.Tests.Results;

public sealed class BinaryPreviewViewModelTests
{
    private static byte[] Png(int w, int h)
    {
        var b = new byte[33];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(b, 0);
        "IHDR"u8.CopyTo(b.AsSpan(12));
        BinaryPrimitives.WriteInt32BigEndian(b.AsSpan(16), w);
        BinaryPrimitives.WriteInt32BigEndian(b.AsSpan(20), h);
        return b;
    }

    private static byte[] Jpeg(int w, int h) =>
    [
        0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x04, 0x4A, 0x46, // APP0 with a 2-byte body
        0xFF, 0xC0, 0x00, 0x11, 0x08, (byte)(h >> 8), (byte)h, (byte)(w >> 8), (byte)w, 0x03,
    ];

    private static byte[] Gif(int w, int h)
    {
        var b = new byte[13];
        "GIF89a"u8.CopyTo(b);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(6), (ushort)w);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(8), (ushort)h);
        return b;
    }

    private static byte[] Bmp(int w, int h)
    {
        var b = new byte[54];
        "BM"u8.CopyTo(b);
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(18), w);
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(22), -h);
        return b;
    }

    private static byte[] WebPX(int w, int h)
    {
        var b = new byte[30];
        "RIFF"u8.CopyTo(b);
        "WEBPVP8X"u8.CopyTo(b.AsSpan(8));
        b[24] = (byte)(w - 1);
        b[25] = (byte)((w - 1) >> 8);
        b[27] = (byte)(h - 1);
        b[28] = (byte)((h - 1) >> 8);
        return b;
    }

    [Theory]
    [InlineData("png", BinaryType.Png)]
    [InlineData("jpg", BinaryType.Jpeg)]
    [InlineData("gif", BinaryType.Gif)]
    [InlineData("bmp", BinaryType.Bmp)]
    [InlineData("webp", BinaryType.WebP)]
    public void Detect_Image_ReturnsTypeAndExtension(string extension, BinaryType type)
    {
        var bytes = type switch
        {
            BinaryType.Png => Png(1, 1),
            BinaryType.Jpeg => Jpeg(1, 1),
            BinaryType.Gif => Gif(1, 1),
            BinaryType.Bmp => Bmp(1, 1),
            _ => WebPX(1, 1),
        };

        Assert.Equal(type, BinarySniffer.Detect(bytes));
        Assert.Equal(extension, BinarySniffer.Extension(type));
        Assert.True(BinarySniffer.IsImage(type));
    }

    [Theory]
    [InlineData("%PDF-1.7", BinaryType.Pdf)]
    [InlineData("PK\u0003\u0004", BinaryType.Zip)]
    [InlineData("SQLite format 3\0", BinaryType.Sqlite)]
    [InlineData("hello", BinaryType.Unknown)]
    public void Detect_OtherTypes_ReturnsType(string text, BinaryType type)
    {
        Assert.Equal(type, BinarySniffer.Detect(System.Text.Encoding.Latin1.GetBytes(text)));
        Assert.False(BinarySniffer.IsImage(type));
    }

    [Fact]
    public void Detect_GzipIcoAndEmpty()
    {
        Assert.Equal(BinaryType.Gzip, BinarySniffer.Detect([0x1F, 0x8B, 8]));
        Assert.Equal(BinaryType.Ico, BinarySniffer.Detect([0, 0, 1, 0, 1]));
        Assert.Equal(BinaryType.Unknown, BinarySniffer.Detect([]));
    }

    [Fact]
    public void TryReadDimensions_ReadsEveryHeader()
    {
        Assert.True(BinarySniffer.TryReadDimensions(Png(640, 480), BinaryType.Png, out var w, out var h));
        Assert.Equal((640, 480), (w, h));
        Assert.True(BinarySniffer.TryReadDimensions(Jpeg(300, 200), BinaryType.Jpeg, out w, out h));
        Assert.Equal((300, 200), (w, h));
        Assert.True(BinarySniffer.TryReadDimensions(Gif(32, 16), BinaryType.Gif, out w, out h));
        Assert.Equal((32, 16), (w, h));
        Assert.True(BinarySniffer.TryReadDimensions(Bmp(20, 10), BinaryType.Bmp, out w, out h));
        Assert.Equal((20, 10), (w, h));
        Assert.True(BinarySniffer.TryReadDimensions(WebPX(800, 600), BinaryType.WebP, out w, out h));
        Assert.Equal((800, 600), (w, h));
    }

    [Fact]
    public void TryReadDimensions_CutHeader_ReturnsFalse()
    {
        Assert.False(BinarySniffer.TryReadDimensions(Png(1, 1).AsSpan(0, 20), BinaryType.Png, out _, out _));
        Assert.False(BinarySniffer.TryReadDimensions([0xFF, 0xD8, 0xFF], BinaryType.Jpeg, out _, out _));
        Assert.False(BinarySniffer.TryReadDimensions(Png(1, 1), BinaryType.Pdf, out _, out _));
    }

    [Fact]
    public void Image_ExposesBytesAndDimensions()
    {
        var bytes = Png(10, 20);
        var vm = new BinaryPreviewViewModel(bytes, new FakeDialogService(), null);

        Assert.True(vm.IsImage);
        Assert.Same(bytes, vm.ImageBytes);
        Assert.Equal((10, 20), (vm.ImageWidth, vm.ImageHeight));
        Assert.Equal(BinaryType.Png, vm.DetectedType);
        Assert.Equal(33, vm.Size);
    }

    [Fact]
    public void HexRows_FormatOffsetHexAndAscii()
    {
        var vm = new BinaryPreviewViewModel([.. "Hello, world!\0\nÿ"u8.ToArray(), 0x41], new FakeDialogService(), null);

        Assert.Equal(2, vm.HexRows.Count);
        Assert.Equal("00000000", vm.HexRows[0].Offset);
        Assert.StartsWith("48 65 6C 6C 6F", vm.HexRows[0].Hex);
        Assert.Equal("Hello, world!...", vm.HexRows[0].Ascii);
        Assert.Equal("00000010", vm.HexRows[1].Offset);
    }

    [Fact]
    public void Paging_ShowsFourThousandNinetySixRowsAtATime()
    {
        var vm = new BinaryPreviewViewModel(new byte[16 * 4_096 + 20], new FakeDialogService(), null);

        Assert.Equal(2, vm.PageCount);
        Assert.Equal(4_096, vm.HexRows.Count);
        Assert.False(vm.PreviousPageCommand.CanExecute(null));
        vm.NextPageCommand.Execute(null);
        Assert.Equal(2, vm.HexRows.Count);
        Assert.Equal("00010000", vm.HexRows[0].Offset);
        Assert.False(vm.NextPageCommand.CanExecute(null));
        vm.PreviousPageCommand.Execute(null);
        Assert.Equal(4_096, vm.HexRows.Count);
    }

    [Fact]
    public void Empty_HasOnePageWithoutRows()
    {
        var vm = new BinaryPreviewViewModel([], new FakeDialogService(), null);

        Assert.Equal(1, vm.PageCount);
        Assert.Empty(vm.HexRows);
    }

    [Fact]
    public async Task Save_WritesTheValueToThePickedPath()
    {
        var path = Path.Combine(Path.GetTempPath(), $"squill-{Guid.NewGuid():N}.png");
        var dialogs = new FakeDialogService { SavePathResult = path };
        var bytes = Png(2, 2);
        try
        {
            await new BinaryPreviewViewModel(bytes, dialogs, null).SaveToFileCommand.ExecuteAsync(null);

            Assert.Equal(bytes, await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task Save_Cancelled_WritesNothing()
    {
        var vm = new BinaryPreviewViewModel([1], new FakeDialogService { SavePathResult = null }, null);

        await vm.SaveToFileCommand.ExecuteAsync(null);

        Assert.Null(vm.Error);
    }

    [Fact]
    public void Load_ReadOnlyCell_CannotRun()
    {
        Assert.False(new BinaryPreviewViewModel([1], new FakeDialogService(), null).LoadFromFileCommand.CanExecute(null));
    }

    [Fact]
    public async Task Load_ReplacesTheValueThroughTheEditPath()
    {
        var path = Path.Combine(Path.GetTempPath(), $"squill-{Guid.NewGuid():N}.bin");
        await File.WriteAllBytesAsync(path, [1, 2, 3], TestContext.Current.CancellationToken);
        byte[]? applied = null;
        try
        {
            var vm = new BinaryPreviewViewModel([9], new FakeDialogService { OpenFileResult = path }, v =>
            {
                applied = v;
                return null;
            });

            await vm.LoadFromFileCommand.ExecuteAsync(null);

            Assert.Equal(new byte[] { 1, 2, 3 }, applied);
            Assert.Null(vm.Error);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task Load_AboveTheLimit_IsRefused()
    {
        var path = Path.Combine(Path.GetTempPath(), $"squill-{Guid.NewGuid():N}.bin");
        await File.WriteAllBytesAsync(path, new byte[100], TestContext.Current.CancellationToken);
        var called = false;
        try
        {
            var vm = new BinaryPreviewViewModel([9], new FakeDialogService { OpenFileResult = path }, _ =>
            {
                called = true;
                return null;
            }, 50);

            await vm.LoadFromFileCommand.ExecuteAsync(null);

            Assert.False(called);
            Assert.NotNull(vm.Error);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task Load_RefusedByTheGrid_ShowsTheReason()
    {
        var path = Path.Combine(Path.GetTempPath(), $"squill-{Guid.NewGuid():N}.bin");
        await File.WriteAllBytesAsync(path, [1], TestContext.Current.CancellationToken);
        try
        {
            var vm = new BinaryPreviewViewModel([9], new FakeDialogService { OpenFileResult = path }, _ => "nope");

            await vm.LoadFromFileCommand.ExecuteAsync(null);

            Assert.Equal("nope", vm.Error);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Limits_MatchTheCard()
    {
        Assert.Equal(50L * 1024 * 1024, BinaryPreviewViewModel.MaxImageBytes);
        Assert.Equal(100L * 1024 * 1024, BinaryPreviewViewModel.MaxLoadBytes);
    }
}
