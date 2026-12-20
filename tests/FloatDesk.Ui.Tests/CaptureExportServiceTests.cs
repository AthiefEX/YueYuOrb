using FloatDesk.App.Capture;
using FloatDesk.Core.Geometry;

namespace FloatDesk.Ui.Tests;

public sealed class CaptureExportServiceTests
{
    [Theory]
    [InlineData(320, 180)]
    [InlineData(640, 480)]
    [InlineData(180, 320)]
    public void RenderPreservesAllFourCornersAndUsesPixelUnits(int width, int height)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var bytes = new byte[width * height * 4];
                for (var i = 0; i < bytes.Length; i += 4)
                { bytes[i] = (byte)(i / 4 % width % 251); bytes[i + 1] = (byte)(i / 4 / width % 251); bytes[i + 2] = 127; bytes[i + 3] = 255; }
                using var frame = new FloatDesk.Core.Models.CaptureFrame(new PixelRect(-50, 20, width, height), width * 4, bytes);
                var bitmap = CaptureExportService.Render(frame, []);
                Assert.Equal(96, bitmap.DpiX);
                Assert.Equal(96, bitmap.DpiY);
                var actual = new byte[bytes.Length]; bitmap.CopyPixels(actual, width * 4, 0);
                Assert.Equal(bytes, actual);
                using var stream = new MemoryStream();
                var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
                encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap)); encoder.Save(stream);
                stream.Position = 0;
                var decoded = System.Windows.Media.Imaging.BitmapFrame.Create(stream, System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
                Assert.Equal(width, decoded.PixelWidth); Assert.Equal(height, decoded.PixelHeight);
                decoded.CopyPixels(actual, width * 4, 0); Assert.Equal(bytes, actual);
            }
            catch (Exception error) { failure = error; }
        });
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); thread.Join();
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }

    [Fact]
    public void CropPreservesPhysicalPixelsAcrossNegativeCoordinates()
    {
        var virtualBounds = new PixelRect(-200, 0, 600, 300);
        var sourcePixels = Enumerable.Range(0, 600 * 300 * 4)
            .Select(index => (byte)(index % 251))
            .ToArray();
        using var source = new FloatDesk.Core.Models.CaptureFrame(
            virtualBounds,
            600 * 4,
            sourcePixels);
        var target = new PixelRect(-100, 50, 400, 200);

        using var cropped = CaptureExportService.Crop(source, target);

        Assert.Equal(target, cropped.Bounds);
        Assert.Equal(400 * 4, cropped.Stride);
        Assert.Equal(400 * 200 * 4, cropped.Bgra32.Length);
        var expectedOffset = (50 * 600 + 100) * 4;
        Assert.Equal(sourcePixels[expectedOffset], cropped.Bgra32.Span[0]);
    }
}
