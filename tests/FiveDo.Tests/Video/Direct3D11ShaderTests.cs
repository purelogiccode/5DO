using System;
using FiveDo.Video.Direct3D;

namespace FiveDo.Tests.Video;

public sealed class Direct3D11ShaderTests
{
    [Fact]
    public void AllShaders_CompileForShaderModel5()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        string[] names = Direct3D11Renderer.CompileAllShaders();
        Assert.Equal(
            ["Frame.vert", "Palette.frag", "Scale.frag", "Hqx.frag", "Mmpx.frag", "Xbr.frag", "FsrEasu.frag", "FsrRcas.frag", "VoidPattern.frag"],
            names);
    }

    [Fact]
    public void MmpxShader_UsesWholeColorEqualityHelpers()
    {
        foreach ((string name, _, string source) in Direct3D11Shaders.All)
        {
            if (string.Equals(name, "Mmpx.frag", StringComparison.Ordinal))
            {
                Assert.Contains("all(b == a0)", source, StringComparison.Ordinal);
                Assert.Contains("!all(b == a0)", source, StringComparison.Ordinal);
                return;
            }
        }

        Assert.Fail("Mmpx.frag was not registered.");
    }

    [Fact]
    public void PixelShaders_UseExplicitLodSampling()
    {
        // Older Windows D3DCompiler builds reject implicit-gradient Sample calls
        // inside the filter's dynamic flow control with X4014. The pipeline has one
        // mip level, so SampleLevel(..., 0.0) is equivalent and compiles everywhere.
        foreach (var (name, _, source) in Direct3D11Shaders.All)
        {
            Assert.DoesNotContain(".Sample(", source, StringComparison.Ordinal);
            Assert.DoesNotContain(".SampleBias(", source, StringComparison.Ordinal);
            Assert.DoesNotContain(".SampleGrad(", source, StringComparison.Ordinal);
            Assert.True(
                !name.EndsWith(".frag", StringComparison.Ordinal)
                    || source.Contains(".SampleLevel(", StringComparison.Ordinal)
                    || !source.Contains("SamplerState", StringComparison.Ordinal),
                $"{name} samples a texture without an explicit LOD.");
        }
    }
}
