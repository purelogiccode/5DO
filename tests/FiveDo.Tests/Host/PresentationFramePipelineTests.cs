using System.Threading.Tasks;
using FiveDo.Core;
using FiveDo.Host;
using FiveDo.Host.Presentation;

namespace FiveDo.Tests.Host;

public sealed class PresentationFramePipelineTests
{
    [Fact]
    public void Submit_ManualCrop_ProducesCroppedFrameAndSnapshot()
    {
        var pipeline = new PresentationFramePipeline();
        pipeline.Configure(
            autoCropEnabled: true,
            manualCropSet: true,
            new CropInsets(4, 2, 6, 3),
            highResolution: false);
        VdlFrame source = CreateFrame(320, 240, marker: 7);
        VdlFrame? submitted = null;

        pipeline.Submit(source, frame => submitted = frame);

        Assert.NotNull(submitted);
        Assert.Equal(310, submitted.SourceWidth);
        Assert.Equal(235, submitted.SourceHeight);
        Assert.Equal(0.5, submitted.PixelAspect);
        Assert.Equal(310, submitted[0].Width);
        Assert.Equal((ushort)7, submitted[0].PixelBuffer[0]);
        Assert.Equal(new PresentationFrameInfo(310, 235, 0.5, IsCropped: true), pipeline.CurrentInfo);
    }

    [Fact]
    public void Submit_ManualCropInHighResolution_ScalesInsets()
    {
        var pipeline = new PresentationFramePipeline();
        pipeline.Configure(
            autoCropEnabled: false,
            manualCropSet: true,
            new CropInsets(4, 2, 6, 3),
            highResolution: true);
        VdlFrame source = CreateFrame(320, 240, marker: 1);

        pipeline.Submit(source, _ => { });

        Assert.Equal(300, pipeline.CurrentInfo.SourceWidth);
        Assert.Equal(230, pipeline.CurrentInfo.SourceHeight);
        Assert.True(pipeline.CurrentInfo.IsCropped);
    }

    [Fact]
    public void Submit_ManualCrop_NormalizesNegativeInsetsAtConfigure()
    {
        var pipeline = new PresentationFramePipeline();
        pipeline.Configure(
            autoCropEnabled: false,
            manualCropSet: true,
            new CropInsets(-5, -2, 100, 0),
            highResolution: false);
        VdlFrame source = CreateFrame(320, 240, marker: 4);

        pipeline.Submit(source, _ => { });

        Assert.Equal(new PresentationFrameInfo(288, 240, 0.5, IsCropped: true), pipeline.CurrentInfo);
    }

    [Fact]
    public void Submit_ManualCropScaledBeyondNativeMaximum_ValidatesActualGeometry()
    {
        var pipeline = new PresentationFramePipeline();
        pipeline.Configure(
            autoCropEnabled: false,
            manualCropSet: true,
            new CropInsets(32, 32, 32, 32),
            highResolution: true);
        VdlFrame source = CreateFrame(80, 80, marker: 5);

        pipeline.Submit(source, _ => { });

        Assert.Equal(new PresentationFrameInfo(80, 80, 0.5, IsCropped: false), pipeline.CurrentInfo);
    }

    [Fact]
    public void Submit_NoCrop_ReportsSourceGeometry()
    {
        var pipeline = new PresentationFramePipeline();
        pipeline.Configure(false, false, CropInsets.None, highResolution: false);
        VdlFrame source = CreateFrame(320, 240, marker: 2);
        VdlFrame? submitted = null;

        pipeline.Submit(source, frame => submitted = frame);

        Assert.Same(source, submitted);
        Assert.Equal(new PresentationFrameInfo(320, 240, 0.5, IsCropped: false), pipeline.CurrentInfo);
    }

    [Fact]
    public void Controller_TracksRendererSelectionAndClearsPresenters()
    {
        var controller = new PresentationController
        {
            RendererKind = VideoRendererKind.Vulkan,
            RendererLabel = "Vulkan",
            VulkanPresenter = true,
        };

        Assert.Equal(VideoRendererKind.Vulkan, controller.RendererKind);
        Assert.Equal("Vulkan", controller.RendererLabel);
        Assert.True(controller.HasCpuPresenter);

        controller.ClearPresenters();

        Assert.False(controller.VulkanPresenter);
        Assert.False(controller.Direct3DPresenter);
        Assert.Null(controller.CpuRenderer);
        Assert.False(controller.HasCpuPresenter);
    }

    [Fact]
    public async Task ConfigureAndSubmitConcurrently_StayConsistent()
    {
        var pipeline = new PresentationFramePipeline();
        VdlFrame source = CreateFrame(320, 240, marker: 3);
        Task configurator = Task.Run(() =>
        {
            for (var i = 0; i < 500; i++)
            {
                pipeline.Configure(
                    autoCropEnabled: false,
                    manualCropSet: i % 2 == 0,
                    new CropInsets(4, 2, 6, 3),
                    highResolution: false);
                pipeline.ResetAutoCrop();
                _ = pipeline.CurrentInfo;
            }
        });
        Task submitter = Task.Run(() =>
        {
            for (var i = 0; i < 500; i++)
            {
                pipeline.Submit(source, frame =>
                {
                    Assert.InRange(frame.SourceWidth, 16, 320);
                    Assert.InRange(frame.SourceHeight, 16, 240);
                });
            }
        });

        await Task.WhenAll(configurator, submitter);
    }

    private static VdlFrame CreateFrame(int width, int height, ushort marker)
    {
        var frame = new VdlFrame
        {
            SourceWidth = width,
            SourceHeight = height,
            PixelAspect = 0.5,
        };
        for (var line = 0; line < height; line++)
        {
            frame[line].Width = width;
            frame[line].PixelBuffer[..width].Fill(marker);
        }

        return frame;
    }
}
