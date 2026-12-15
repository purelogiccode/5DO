using FiveDo.Frontend.Avalonia.Views;
using FiveDo.Host;

namespace FiveDo.Tests.Frontend;

public sealed class OverscanScaleTests
{
    [Fact]
    public void ScaleManualOverscan_DoublesNativePixelsInHighResolution()
    {
        var crop = new CropInsets(4, 1, 2, 4);

        Assert.Equal(
            new CropInsets(8, 2, 4, 8),
            MainWindow.ScaleManualOverscan(crop, highResolution: true));
        Assert.Equal(crop, MainWindow.ScaleManualOverscan(crop, highResolution: false));
        Assert.Equal(
            CropInsets.None,
            MainWindow.ScaleManualOverscan(CropInsets.None, highResolution: true));
    }
}
