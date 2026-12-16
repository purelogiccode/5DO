using System;
using FiveDo.Core;

namespace FiveDo.Video;

/// <summary>
/// The VDLP display-list processor. FreeDO: <c>vdlp.cpp</c>.
/// </summary>
/// <remarks>
/// <para>
/// Parses the display list in VRAM and fills one <see cref="VdlLine"/> per scanline with raw
/// indexed pixels, the per-line CLUT, the output-control word, and the background color.
/// </para>
/// <para>
/// The reference reads VRAM through <c>_mem_read32((addr &amp; VRAM_SIZE_MASK) + VRAM)</c>;
/// this class does the same through <see cref="IRam"/>, using the active
/// <see cref="MemoryLayout"/> so expanded DRAM/VRAM layouts decode correctly.
/// </para>
/// </remarks>
public sealed class Vdlp : IVdlp, IStateSection
{
    private uint VramOffset => (uint)_ram.Layout.VramBase;
    private uint VramPlaneSize => (uint)_ram.Layout.VramSize;
    private uint VramMask => _ram.Layout.VramSizeMask;
    private const uint VdlControl = 0x80000000;
    private const uint VdlBackground = 0xe0000000;
    private const uint VdlRgbControlMask = 0x60000000;
    private const uint VdlPenMask = 0x1f000000;
    private const uint VdlRedMask = 0x00ff0000;
    private const uint VdlGreenMask = 0x0000ff00;
    private const uint VdlBlueMask = 0x000000ff;
    private const int VdlPenShift = 24;
    private const int VdlRedShift = 16;
    private const int VdlGreenShift = 8;

    private static readonly uint[] PixelsPerLine = { 320, 384, 512, 640, 1024, 320, 320, 320 };

    private static readonly uint[] StartupVdl =
    {
        0x00004410, 0x002c0000, 0x002c0000, 0x002b0098,
        0x00000000, 0x01080808, 0x02101010, 0x03191919,
        0x04212121, 0x05292929, 0x06313131, 0x073a3a3a,
        0x08424242, 0x094a4a4a, 0x0a525252, 0x0b5a5a5a,
        0x0c636363, 0x0d6b6b6b, 0x0e737373, 0x0f7b7b7b,
        0x10848484, 0x118c8c8c, 0x12949494, 0x139c9c9c,
        0x14a5a5a5, 0x15adadad, 0x16b5b5b5, 0x17bdbdbd,
        0x18c5c5c5, 0x19cecece, 0x1ad6d6d6, 0x1bdedede,
        0x1ce6e6e6, 0x1defefef, 0x1ef8f8f8, 0x1fffffff,
        0xe0010101, 0xc001002c, 0x002180ef, 0x002c0000,
        0x002c0000, 0x002b00a8, 0x00000000, 0x002c0000,
        0x002c0000, 0x002b0000,
    };

    private readonly IRam _ram;
    private readonly CompatibilityState _compatibility;
    private readonly byte[] _clutB = new byte[VdlLine.ClutSize];
    private readonly byte[] _clutG = new byte[VdlLine.ClutSize];
    private readonly byte[] _clutR = new byte[VdlLine.ClutSize];

    private uint _background;
    private uint _headVdl;
    private uint _nextVdl;
    private uint _modulo = 320;
    private uint _currentVdl;
    private uint _currentBitmap;
    private uint _previousBitmap;
    private uint _outControl;
    private uint _clutDma;
    private VideoRegionProfile _region = VideoRegionProfile.Ntsc;
    private int _lineDelay;
    private int _persistLength;
    private int _forceLine;

    /// <summary>Initializes a new instance of the <see cref="Vdlp"/> class.</summary>
    /// <param name="ram">Raw VRAM accessor.</param>
    /// <param name="compatibility">Compatibility flags. Defaults to a new instance.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="ram"/> is null.</exception>
    public Vdlp(IRam ram, CompatibilityState? compatibility = null)
    {
        ArgumentNullException.ThrowIfNull(ram);
        _ram = ram;
        _compatibility = compatibility ?? new CompatibilityState();
        Reset();
    }

    /// <summary>Gets or sets the active video region profile.</summary>
    public VideoRegionProfile Region
    {
        get => _region;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            _region = value;
            UpdateScreenMode();
        }
    }

    /// <summary>Gets the widest VDL pixel count observed since reset.</summary>
    /// <remarks>
    /// This is a diagnostic for high-resolution validation: 384/512/640/1024-pixel
    /// modes select the native wide layout instead of the four-plane 2x layout.
    /// </remarks>
    public uint MaxModulo { get; private set; } = EmulatorConstants.VideoWidth;

    /// <summary>Gets the number of visible scanlines rendered from a wide VDL mode.</summary>
    public long WideLineCount { get; private set; }

    /// <summary>Gets the retained display-list head. FreeDO: <c>HEADVDL</c>; Opera: <c>head_vdl</c>.</summary>
    public uint HeadVdl => _headVdl;

    /// <summary>Gets the current display-list pointer. FreeDO: <c>CURRENTVDL</c>.</summary>
    public uint CurrentVdl => _currentVdl;

    /// <summary>Gets the current bitmap pointer. FreeDO: <c>CURRENTBMP</c>.</summary>
    public uint CurrentBitmap => _currentBitmap;

    /// <summary>Gets the previous bitmap pointer. FreeDO: <c>PREVIOUSBMP</c>.</summary>
    public uint PreviousBitmap => _previousBitmap;

    /// <summary>Gets the current line width. FreeDO: <c>MODULO</c>.</summary>
    public uint Modulo => _modulo;

    /// <summary>Gets the output-control word. FreeDO: <c>OUTCONTROLL</c>.</summary>
    public uint OutControl => _outControl;

    /// <summary>Gets the background color word. FreeDO: <c>BACKGROUND</c>.</summary>
    public uint Background => _background;

    /// <summary>Gets the raw CLUT DMA word. FreeDO: <c>CLUTDMA.raw</c>.</summary>
    public uint ClutDma => _clutDma;

    /// <summary>Gets the current line delay. FreeDO: <c>linedelay</c>.</summary>
    public int LineDelay => _lineDelay;

    /// <summary>Gets or sets the MADAM CLUT DMA enable source. Opera: <c>madam_clut_dma_enabled</c>.</summary>
    public Func<bool>? ClutDmaEnabled { get; set; }

    /// <summary>Gets or sets the MADAM video DMA enable source. Opera: <c>madam_video_dma_enabled</c>.</summary>
    public Func<bool>? VideoDmaEnabled { get; set; }

    /// <summary>Gets the save-state section identifier.</summary>
    public uint Id => StateSectionIds.Vdlp;

    /// <summary>Gets the save-state section version.</summary>
    /// <remarks>
    /// Version 3 separates the retained head from the active successor cursor.
    /// Version 4 stores the 24-bit VDL background; versions 1-3 convert their
    /// packed 5-bit value on load.
    /// </remarks>
    public ushort Version => 4;

    /// <summary>Resets the VDLP and writes the startup display list. FreeDO: <c>_vdl_Init</c>.</summary>
    public void Reset()
    {
        _background = 0;
        _headVdl = 0xb0000;
        _nextVdl = 0xb0000;
        _modulo = 320;
        _currentVdl = 0;
        _currentBitmap = 0;
        _previousBitmap = 0;
        _outControl = 0;
        _clutDma = 0;
        _lineDelay = 0;
        _persistLength = 0;
        _forceLine = 0;
        MaxModulo = EmulatorConstants.VideoWidth;
        WideLineCount = 0;
        UpdateScreenMode();

        for (var i = 0u; i < (uint)StartupVdl.Length; i++)
        {
            _ram.Write32(_headVdl + (i * 4) + VramOffset, StartupVdl[i]);
        }

        for (var i = 0; i < VdlLine.ClutSize; i++)
        {
            var value = (byte)(((i & 0x1f) << 3) | ((i >> 2) & 7));
            _clutB[i] = value;
            _clutG[i] = value;
            _clutR[i] = value;
        }
    }

    /// <summary>Sets the display-list head. FreeDO: <c>_vdl_ProcessVDL</c>.</summary>
    /// <param name="address">VDL address within VRAM.</param>
    public void ProcessVdl(uint address)
    {
        // Opera: retain the CPU-programmed head; the current field keeps
        // traversing its existing display list until the next force line.
        _headVdl = address;
    }

    /// <summary>Renders one scanline. FreeDO: <c>_vdl_DoLineNew</c>.</summary>
    /// <param name="line2X">Absolute VDL line counter.</param>
    /// <param name="frame">Destination frame.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="frame"/> is null.</exception>
    public void DoLine(int line2X, VdlFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);

        var line = line2X & 0x7ff;
        if (line == 0)
        {
            // A VDL programmed during the previous field becomes visible here.
            // Opera latches this boundary at scanline 5 because its visible area
            // starts at scanline 21. 5DO still starts visible output at scanline
            // 16, so keep the boundary at zero until OP-SYS-05 aligns the region
            // timing; starting at five here would shift the boot display.
            _lineDelay = 0;
            _forceLine = 0;
        }

        if (ClutDmaEnabled?.Invoke() ?? true)
        {
            if (line == _forceLine)
            {
                // Every field restarts from the retained head. The entry itself
                // is processed even when the previous field left a delay.
                _nextVdl = _headVdl;
                ExecuteVdl();
            }

            // When the current entry's persist count is exhausted, the successor
            // is processed on this same line. This second call is what keeps a
            // zero-persist head from shifting the whole field by a line.
            if (_lineDelay <= 0)
            {
                ExecuteVdl();
            }
        }

        var y = line - _region.StartScanline;

        if (y >= 0 && y < _region.Height)
        {
            if (_compatibility.TrueHighResolution)
            {
                if (_compatibility.WideScreen)
                {
                    WideLineCount++;
                    RenderWideHighResolutionLine(frame, y);
                }
                else
                {
                    RenderHighResolutionLine(frame, y);
                }
            }
            else if (_compatibility.HighResolution)
            {
                RenderScaledHighResolutionLine(frame, y);
            }
            else
            {
                VdlLine target = frame.Lines[y];
                var videoDmaEnabled = (_clutDma & (1u << 21)) != 0
                    && (VideoDmaEnabled?.Invoke() ?? true);
                if (videoDmaEnabled)
                {
                    var lineWidth = (int)Math.Min(_modulo, VdlLine.MaxPixels);
                    if (lineWidth <= 0)
                    {
                        lineWidth = EmulatorConstants.VideoWidth;
                    }

                    Span<ushort> destination = target.PixelBuffer;
                    var vramOffset = (_previousBitmap ^ 2) & VramMask;

                    // A 3DO scanline stores one 16-bit pixel in each 32-bit VRAM word.
                    // The two halves of a word belong to an adjacent-line pair, so the
                    // source advances four bytes per pixel. Reading halfwords back to
                    // back mixes two scanlines and halves the horizontal resolution.
                    // Addresses wrap within the active VRAM plane at the hardware mask.
                    ReadOnlySpan<uint> words = _ram.Words;
                    var lane = (int)(vramOffset & 3);
                    var vramBaseWord = (int)(VramOffset >> 2);
                    var planeWords = (int)(VramPlaneSize >> 2);
                    var wordMask = planeWords - 1;
                    if (!words.IsEmpty && lane <= 2)
                    {
                        var wordOffset = (int)(vramOffset >> 2);
                        var shift = lane * 8;
                        for (var i = 0; i < lineWidth; i++)
                        {
                            var index = vramBaseWord + ((wordOffset + i) & wordMask);
                            destination[i] = (ushort)(words[index] >> shift);
                        }
                    }
                    else
                    {
                        for (var i = 0; i < lineWidth; i++)
                        {
                            uint address = VramOffset + ((vramOffset + ((uint)i * 4)) & VramMask);
                            destination[i] = _ram.Read16(address);
                        }
                    }

                    target.Width = lineWidth;
                    _clutB.AsSpan().CopyTo(target.ClutB);
                    _clutG.AsSpan().CopyTo(target.ClutG);
                    _clutR.AsSpan().CopyTo(target.ClutR);
                }

                target.OutControl = _outControl;
                target.ClutDma = _clutDma;
                target.Background = _background;
                if (!videoDmaEnabled)
                {
                    // Opera: a disabled bitmap DMA renders a black line. The old
                    // pixels and background must not persist from the previous field.
                    target.PixelBuffer.Clear();
                    target.Background = 0;
                }
            }
        }

        if ((_currentBitmap & 2) != 0)
        {
            _currentBitmap = unchecked(_currentBitmap + (_modulo * 4) - 2);
        }
        else
        {
            _currentBitmap = unchecked(_currentBitmap + 2);
        }

        if ((_clutDma & (1u << 17)) == 0)
        {
            _previousBitmap = _currentBitmap;
        }
        else if ((_previousBitmap & 2) != 0)
        {
            _previousBitmap = unchecked(_previousBitmap + (_modulo * 4) - 2);
        }
        else
        {
            _previousBitmap = unchecked(_previousBitmap + 2);
        }

        _lineDelay--;
        _outControl &= ~1u;
    }

    /// <summary>
    /// Renders one native VDL line as two 640-wide lines for the presentation-only
    /// high-resolution mode.
    /// </summary>
    /// <remarks>
    /// The legacy <c>--high-res</c> option keeps the guest-visible machine identical to
    /// native 320x240 and only enlarges the finished frame. Each native pixel becomes a
    /// 2x horizontal pair and each native line is emitted twice. The output width is the
    /// region's double-native width (640 for NTSC/PAL1, 768 for PAL2), widened when a
    /// wider VDLP mode is active, so 320-wide modes are an exact 2x nearest upscale and
    /// wider modes are resampled rather than cropped.
    /// </remarks>
    private void RenderScaledHighResolutionLine(VdlFrame frame, int y)
    {
        VdlLine target0 = frame.Lines[y * 2];
        VdlLine target1 = frame.Lines[(y * 2) + 1];

        var videoDmaEnabled = (_clutDma & (1u << 21)) != 0
            && (VideoDmaEnabled?.Invoke() ?? true);
        if (videoDmaEnabled)
        {
            var sourceWidth = (int)Math.Min(_modulo, VdlLine.MaxPixels);
            if (sourceWidth <= 0)
            {
                sourceWidth = EmulatorConstants.VideoWidth;
            }

            var outputWidth = Math.Min(
                Math.Max(_region.Width * 2, sourceWidth),
                VdlLine.MaxPixels);
            Span<ushort> destination0 = target0.PixelBuffer;
            Span<ushort> destination1 = target1.PixelBuffer;
            var vramOffset = (_previousBitmap ^ 2) & VramMask;
            ReadOnlySpan<uint> words = _ram.Words;
            var lane = (int)(vramOffset & 3);
            var vramBaseWord = (int)(VramOffset >> 2);
            var planeWords = (int)(VramPlaneSize >> 2);
            var wordMask = planeWords - 1;
            if (!words.IsEmpty && lane <= 2)
            {
                var wordOffset = (int)(vramOffset >> 2);
                var shift = lane * 8;
                for (var x = 0; x < outputWidth; x++)
                {
                    var sample = (int)(((long)x * sourceWidth) / outputWidth);
                    var index = vramBaseWord + ((wordOffset + sample) & wordMask);
                    var pixel = (ushort)(words[index] >> shift);
                    destination0[x] = pixel;
                    destination1[x] = pixel;
                }
            }
            else
            {
                for (var x = 0; x < outputWidth; x++)
                {
                    var sample = (int)(((long)x * sourceWidth) / outputWidth);
                    uint address = VramOffset + ((vramOffset + ((uint)sample * 4)) & VramMask);
                    var pixel = _ram.Read16(address);
                    destination0[x] = pixel;
                    destination1[x] = pixel;
                }
            }

            target0.Width = outputWidth;
            target1.Width = outputWidth;
            _clutB.AsSpan().CopyTo(target0.ClutB);
            _clutG.AsSpan().CopyTo(target0.ClutG);
            _clutR.AsSpan().CopyTo(target0.ClutR);
            _clutB.AsSpan().CopyTo(target1.ClutB);
            _clutG.AsSpan().CopyTo(target1.ClutG);
            _clutR.AsSpan().CopyTo(target1.ClutR);
        }

        target0.OutControl = _outControl;
        target0.ClutDma = _clutDma;
        target0.Background = _background;
        target1.OutControl = _outControl;
        target1.ClutDma = _clutDma;
        target1.Background = _background;

        if (!videoDmaEnabled)
        {
            target0.PixelBuffer.Clear();
            target1.PixelBuffer.Clear();
            target0.Background = 0;
            target1.Background = 0;
        }
    }

    /// <summary>
    /// Renders one low-resolution VDL line as two independent high-resolution lines for
    /// the experimental true 2× CEL mode.
    /// </summary>
    /// <remarks>
    /// The 3DO stores a 640x480 frame in four VRAM planes sized by the active VRAM capacity. Each low-resolution
    /// bitmap line supplies the even/odd columns of two adjacent high-resolution
    /// scanlines: planes 0/1 form the even line and planes 2/3 form the odd line.
    /// </remarks>
    private void RenderHighResolutionLine(VdlFrame frame, int y)
    {
        VdlLine target0 = frame.Lines[y * 2];
        VdlLine target1 = frame.Lines[(y * 2) + 1];

        var videoDmaEnabled = (_clutDma & (1u << 21)) != 0
            && (VideoDmaEnabled?.Invoke() ?? true);
        if (videoDmaEnabled)
        {
            var lineWidth = (int)Math.Min(_modulo, VdlLine.MaxPixels / 2);
            if (lineWidth <= 0)
            {
                lineWidth = EmulatorConstants.VideoWidth;
            }

            var outputWidth = Math.Min(_region.Width * 2, VdlLine.MaxPixels);
            var highWidth = lineWidth * 2;
            Span<ushort> destination0 = target0.PixelBuffer;
            Span<ushort> destination1 = target1.PixelBuffer;
            var vramOffset = (_previousBitmap ^ 2) & VramMask;
            ReadOnlySpan<uint> words = _ram.Words;
            var lane = (int)(vramOffset & 3);
            var vramBaseWord = (int)(VramOffset >> 2);
            var planeWords = (int)(VramPlaneSize >> 2);
            var wordMask = planeWords - 1;
            if (!words.IsEmpty && lane <= 2)
            {
                var wordOffset = (int)(vramOffset >> 2);
                var shift = lane * 8;
                if (outputWidth == highWidth)
                {
                    for (var i = 0; i < lineWidth; i++)
                    {
                        var x = i * 2;
                        var word = vramBaseWord + ((wordOffset + i) & wordMask);
                        destination0[x] = (ushort)(words[word] >> shift);
                        destination0[x + 1] = (ushort)(words[word + planeWords] >> shift);
                        destination1[x] = (ushort)(words[word + (2 * planeWords)] >> shift);
                        destination1[x + 1] = (ushort)(words[word + (3 * planeWords)] >> shift);
                    }
                }
                else
                {
                    for (var x = 0; x < outputWidth; x++)
                    {
                        var highX = (int)(((long)x * highWidth) / outputWidth);
                        var word = vramBaseWord + ((wordOffset + (highX >> 1)) & wordMask);
                        var plane = highX & 1;
                        destination0[x] = (ushort)(words[word + (plane * planeWords)] >> shift);
                        destination1[x] = (ushort)(words[word + ((plane + 2) * planeWords)] >> shift);
                    }
                }
            }
            else
            {
                if (outputWidth == highWidth)
                {
                    for (var i = 0; i < lineWidth; i++)
                    {
                        var x = i * 2;
                        uint sample = VramOffset + ((vramOffset + ((uint)i * 4)) & VramMask);
                        destination0[x] = _ram.Read16(sample);
                        destination0[x + 1] = _ram.Read16(sample + VramPlaneSize);
                        destination1[x] = _ram.Read16(sample + (2 * VramPlaneSize));
                        destination1[x + 1] = _ram.Read16(sample + (3 * VramPlaneSize));
                    }
                }
                else
                {
                    for (var x = 0; x < outputWidth; x++)
                    {
                        var highX = (int)(((long)x * highWidth) / outputWidth);
                        uint highSource = VramOffset + ((vramOffset + ((uint)(highX >> 1) * 4)) & VramMask);
                        var plane = (uint)(highX & 1);
                        destination0[x] = _ram.Read16(
                            highSource + (plane * VramPlaneSize));
                        destination1[x] = _ram.Read16(
                            highSource + ((plane + 2) * VramPlaneSize));
                    }
                }
            }

            target0.Width = outputWidth;
            target1.Width = outputWidth;
            _clutB.AsSpan().CopyTo(target0.ClutB);
            _clutG.AsSpan().CopyTo(target0.ClutG);
            _clutR.AsSpan().CopyTo(target0.ClutR);
            _clutB.AsSpan().CopyTo(target1.ClutB);
            _clutG.AsSpan().CopyTo(target1.ClutG);
            _clutR.AsSpan().CopyTo(target1.ClutR);
        }

        target0.OutControl = _outControl;
        target0.ClutDma = _clutDma;
        target0.Background = _background;
        target1.OutControl = _outControl;
        target1.ClutDma = _clutDma;
        target1.Background = _background;

        if (!videoDmaEnabled)
        {
            target0.PixelBuffer.Clear();
            target1.PixelBuffer.Clear();
            target0.Background = 0;
            target1.Background = 0;
        }
    }

    private void RenderWideHighResolutionLine(VdlFrame frame, int y)
    {
        VdlLine target0 = frame.Lines[y * 2];
        VdlLine target1 = frame.Lines[(y * 2) + 1];

        var videoDmaEnabled = (_clutDma & (1u << 21)) != 0
            && (VideoDmaEnabled?.Invoke() ?? true);
        if (videoDmaEnabled)
        {
            var sourceWidth = (int)Math.Min(_modulo, VdlLine.MaxPixels);
            if (sourceWidth <= 0)
            {
                sourceWidth = EmulatorConstants.VideoWidth;
            }

            var outputWidth = Math.Min(
                Math.Max(_region.Width * 2, sourceWidth),
                VdlLine.MaxPixels);
            Span<ushort> destination0 = target0.PixelBuffer;
            Span<ushort> destination1 = target1.PixelBuffer;
            var vramOffset = (_previousBitmap ^ 2) & VramMask;
            ReadOnlySpan<uint> words = _ram.Words;
            var lane = (int)(vramOffset & 3);
            var vramBaseWord = (int)(VramOffset >> 2);
            var planeWords = (int)(VramPlaneSize >> 2);
            var wordMask = planeWords - 1;
            if (!words.IsEmpty && lane <= 2)
            {
                var wordOffset = (int)(vramOffset >> 2);
                var shift = lane * 8;
                for (var x = 0; x < outputWidth; x++)
                {
                    var sample = (int)(((long)x * sourceWidth) / outputWidth);
                    var index = vramBaseWord + ((wordOffset + sample) & wordMask);
                    var pixel = (ushort)(words[index] >> shift);
                    destination0[x] = pixel;
                    destination1[x] = pixel;
                }
            }
            else
            {
                for (var x = 0; x < outputWidth; x++)
                {
                    var sample = (int)(((long)x * sourceWidth) / outputWidth);
                    uint address = VramOffset + ((vramOffset + ((uint)sample * 4)) & VramMask);
                    var pixel = _ram.Read16(address);
                    destination0[x] = pixel;
                    destination1[x] = pixel;
                }
            }

            target0.Width = outputWidth;
            target1.Width = outputWidth;
            _clutB.AsSpan().CopyTo(target0.ClutB);
            _clutG.AsSpan().CopyTo(target0.ClutG);
            _clutR.AsSpan().CopyTo(target0.ClutR);
            _clutB.AsSpan().CopyTo(target1.ClutB);
            _clutG.AsSpan().CopyTo(target1.ClutG);
            _clutR.AsSpan().CopyTo(target1.ClutR);
        }

        target0.OutControl = _outControl;
        target0.ClutDma = _clutDma;
        target0.Background = _background;
        target1.OutControl = _outControl;
        target1.ClutDma = _clutDma;
        target1.Background = _background;

        if (!videoDmaEnabled)
        {
            target0.PixelBuffer.Clear();
            target1.PixelBuffer.Clear();
            target0.Background = 0;
            target1.Background = 0;
        }
    }

    /// <summary>Writes the VDLP save-state payload. FreeDO: <c>_vdl_Save</c>.</summary>
    /// <param name="writer">Destination writer.</param>
    public void Save(IStateWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteBytes(_clutB);
        writer.WriteBytes(_clutG);
        writer.WriteBytes(_clutR);
        writer.WriteUInt32(_background);
        writer.WriteInt32(_forceLine);
        writer.WriteUInt32(_currentVdl);
        writer.WriteUInt32(_headVdl);
        writer.WriteUInt32(_nextVdl);
        writer.WriteUInt32(_modulo);
        writer.WriteUInt32(_currentBitmap);
        writer.WriteUInt32(_previousBitmap);
        writer.WriteUInt32(_outControl);
        writer.WriteUInt32(_clutDma);
        writer.WriteInt32(_lineDelay);
        writer.WriteInt32(_persistLength);
    }

    /// <summary>Reads the VDLP save-state payload. FreeDO: <c>_vdl_Load</c>.</summary>
    /// <param name="reader">Source reader.</param>
    public void Load(IStateReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        reader.ReadBytes(_clutB);
        reader.ReadBytes(_clutG);
        reader.ReadBytes(_clutR);
        var version = reader is StateSectionReader sectionReader ? sectionReader.Version : 1;

        if (reader is StateSectionReader { Version: 1 })
        {
            // Version 1 stored the CPU-programmed head separately from the active
            // cursor. Opera's migration restarts traversal from the active cursor;
            // the old head may not be the entry the display was actually using.
            _background = ConvertBackground(reader.ReadUInt32(), version);
            _ = reader.ReadUInt32(); // old head_vdl
            _modulo = reader.ReadUInt32();
            _currentVdl = reader.ReadUInt32();
            _currentBitmap = reader.ReadUInt32();
            _previousBitmap = reader.ReadUInt32();
            _outControl = reader.ReadUInt32();
            _clutDma = reader.ReadUInt32();
            _lineDelay = reader.ReadInt32();
            _headVdl = _currentVdl;
            _nextVdl = _currentVdl;
            _forceLine = 0;
            _persistLength = _lineDelay > 0 ? _lineDelay : 0;
            UpdateScreenMode();
            return;
        }

        if (reader is StateSectionReader { Version: 2 })
        {
            // Version 2 kept the retained head in the successor slot; the active
            // cursor was already past the entry body. Resume from the successor.
            _background = ConvertBackground(reader.ReadUInt32(), version);
            _ = reader.ReadInt32(); // old force_line
            _currentVdl = reader.ReadUInt32();
            var nextVdl = reader.ReadUInt32();
            _modulo = reader.ReadUInt32();
            _currentBitmap = reader.ReadUInt32();
            _previousBitmap = reader.ReadUInt32();
            _outControl = reader.ReadUInt32();
            _clutDma = reader.ReadUInt32();
            _lineDelay = reader.ReadInt32();
            _persistLength = reader.ReadInt32();
            _headVdl = nextVdl;
            _nextVdl = nextVdl;
            _forceLine = 0;
            UpdateScreenMode();
            return;
        }

        _background = ConvertBackground(reader.ReadUInt32(), version);
        _ = reader.ReadInt32(); // saved force_line; normalized to the current cadence
        _forceLine = 0;
        _currentVdl = reader.ReadUInt32();
        _headVdl = reader.ReadUInt32();
        _nextVdl = reader.ReadUInt32();
        _modulo = reader.ReadUInt32();
        _currentBitmap = reader.ReadUInt32();
        _previousBitmap = reader.ReadUInt32();
        _outControl = reader.ReadUInt32();
        _clutDma = reader.ReadUInt32();
        _lineDelay = reader.ReadInt32();
        _persistLength = reader.ReadInt32();
        UpdateScreenMode();
    }

    private static uint ConvertBackground(uint background, int version)
    {
        if (version >= 4)
        {
            return background;
        }

        var red = FrameAssembler.Expand5((byte)((background >> 10) & 0x1f));
        var green = FrameAssembler.Expand5((byte)((background >> 5) & 0x1f));
        var blue = FrameAssembler.Expand5((byte)(background & 0x1f));
        return ((uint)red << 16) | ((uint)green << 8) | blue;
    }

    private uint ReadVram(uint address)
    {
        return _ram.Read32((address & VramMask) + VramOffset);
    }

    private void ExecuteVdl()
    {
        // Opera: a zero display-list word is a stop. Keep the previous control
        // word and bitmap so the remaining visible lines repeat the last entry;
        // treating zero as a valid entry blanks the final scanline.
        if (_nextVdl == 0)
        {
            return;
        }

        _currentVdl = _nextVdl;
        var entry = ReadVram(_currentVdl);
        if (entry == 0)
        {
            return;
        }

        _clutDma = entry;

        if ((entry & (1u << 16)) != 0)
        {
            _currentBitmap = ReadVram(_currentVdl + ((_compatibility.FixMode & FixMode.BitTiming5) != FixMode.None ? 8u : 4u));
        }

        if ((entry & (1u << 15)) != 0)
        {
            _previousBitmap = ReadVram(_currentVdl + ((_compatibility.FixMode & FixMode.BitTiming5) != FixMode.None ? 4u : 8u));
        }

        uint nextVdl;
        if ((entry & (1u << 18)) != 0)
        {
            nextVdl = unchecked(_currentVdl + ReadVram(_currentVdl + 12) + 16);
        }
        else
        {
            nextVdl = ReadVram(_currentVdl + 12);
        }

        _currentVdl += 16;

        var commandCount = (int)((entry >> 9) & 0x3f);
        var ignoreCommands = false;
        for (var i = 0; i < commandCount; i++)
        {
            var command = ReadVram(_currentVdl);
            _currentVdl += 4;

            if ((command & VdlControl) == 0)
            {
                var colorIndex = (int)((command & VdlPenMask) >> VdlPenShift);
                switch (command & VdlRgbControlMask)
                {
                    case 0x00000000:
                        _clutR[colorIndex] = (byte)((command & VdlRedMask) >> VdlRedShift);
                        _clutG[colorIndex] = (byte)((command & VdlGreenMask) >> VdlGreenShift);
                        _clutB[colorIndex] = (byte)(command & VdlBlueMask);
                        break;
                    case 0x60000000:
                        _clutR[colorIndex] = (byte)((command & VdlRedMask) >> VdlRedShift);
                        break;
                    case 0x40000000:
                        _clutG[colorIndex] = (byte)((command & VdlGreenMask) >> VdlGreenShift);
                        break;
                    case 0x20000000:
                        _clutB[colorIndex] = (byte)(command & VdlBlueMask);
                        break;
                }
            }
            else if ((command & 0xff000000) == VdlBackground)
            {
                if (ignoreCommands)
                {
                    continue;
                }

                // The 3DO background register is 24-bit RGB. Keep all eight bits per
                // channel: the XRGB8888 path and the CPU frame assembler output them
                // directly, while the 0RGB1555 path narrows to five bits at conversion.
                var red = (command >> 16) & 0xff;
                var green = (command >> 8) & 0xff;
                var blue = command & 0xff;
                _background = (red << 16) | (green << 8) | blue;
            }
            else if ((command & 0xe0000000) == 0xc0000000)
            {
                if (ignoreCommands)
                {
                    continue;
                }

                _outControl = command;
                ignoreCommands = (_outControl & 2) != 0;
            }
            else if (command == 0xffffffff)
            {
                if (ignoreCommands)
                {
                    continue;
                }

                for (var j = 0; j < VdlLine.ClutSize; j++)
                {
                    var value = (byte)(((j & 0x1f) << 3) | ((j >> 2) & 7));
                    _clutB[j] = value;
                    _clutG[j] = value;
                    _clutR[j] = value;
                }
            }
        }

        _nextVdl = nextVdl;
        _modulo = PixelsPerLine[(entry >> 23) & 7];
        if (_modulo > MaxModulo)
        {
            MaxModulo = _modulo;
        }

        UpdateScreenMode();
        _persistLength = (int)(entry & 0x1ff);
        _lineDelay = _persistLength;
    }

    private void UpdateScreenMode()
    {
        _compatibility.WideScreen = _modulo > _region.Width;
        // The region width includes PAL2's 384-pixel default, but a title can program a
        // 320-pixel field in the same region. Keep the active line modulo so the true-2x
        // CEL clip cannot exceed the bitmap row stride.
        _compatibility.ScreenWidth = _modulo > 0
            ? (int)_modulo
            : _region.Width;
    }
}
