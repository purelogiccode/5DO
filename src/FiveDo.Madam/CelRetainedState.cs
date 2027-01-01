using System;
using System.Runtime.InteropServices;
using FiveDo.Core;

namespace FiveDo.Madam;

/// <summary>
/// Retained CEL geometry and pixel-processor state that survives across CCBs and save
/// states. FreeDO keeps these values in file-scope globals outside the MADAM register file.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct CelRetainedState
{
    public int XPosition1616;
    public int YPosition1616;
    public int Hdx1616;
    public int Hdy1616;
    public int Vdx1616;
    public int Vdy1616;
    public int Hddx1616;
    public int Hddy1616;
    public int SpriteWidth;
    public int SpriteHeight;
    public int ClipX;
    public int ClipY;
    public CcbControl Flags;
    public TexelFunction TexelFunction;
    public int TextureWidthStart;
    public int TextureHeightStart;
    public int TextureWidthLimit;
    public int TextureHeightLimit;
    public int TexelIncrementX;
    public int TexelIncrementY;
    public uint PixelControl;

    internal static void Write(IStateWriter writer, CelRetainedState state)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteInt32(state.XPosition1616);
        writer.WriteInt32(state.YPosition1616);
        writer.WriteInt32(state.Hdx1616);
        writer.WriteInt32(state.Hdy1616);
        writer.WriteInt32(state.Vdx1616);
        writer.WriteInt32(state.Vdy1616);
        writer.WriteInt32(state.Hddx1616);
        writer.WriteInt32(state.Hddy1616);
        writer.WriteInt32(state.SpriteWidth);
        writer.WriteInt32(state.SpriteHeight);
        writer.WriteInt32(state.ClipX);
        writer.WriteInt32(state.ClipY);
        writer.WriteUInt32((uint)state.Flags);
        writer.WriteUInt32((uint)state.TexelFunction);
        writer.WriteInt32(state.TextureWidthStart);
        writer.WriteInt32(state.TextureHeightStart);
        writer.WriteInt32(state.TextureWidthLimit);
        writer.WriteInt32(state.TextureHeightLimit);
        writer.WriteInt32(state.TexelIncrementX);
        writer.WriteInt32(state.TexelIncrementY);
        writer.WriteUInt32(state.PixelControl);
    }

    internal static CelRetainedState Read(IStateReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        var state = new CelRetainedState
        {
            XPosition1616 = reader.ReadInt32(),
            YPosition1616 = reader.ReadInt32(),
            Hdx1616 = reader.ReadInt32(),
            Hdy1616 = reader.ReadInt32(),
            Vdx1616 = reader.ReadInt32(),
            Vdy1616 = reader.ReadInt32(),
            Hddx1616 = reader.ReadInt32(),
            Hddy1616 = reader.ReadInt32(),
            SpriteWidth = reader.ReadInt32(),
            SpriteHeight = reader.ReadInt32(),
            ClipX = reader.ReadInt32(),
            ClipY = reader.ReadInt32(),
            Flags = (CcbControl)reader.ReadUInt32(),
        };

        var texelFunction = reader.ReadUInt32();
        if (texelFunction > (uint)TexelFunction.Arbitrary)
        {
            throw new InvalidStateException($"Invalid CEL texel function {texelFunction}.");
        }

        state.TexelFunction = (TexelFunction)texelFunction;
        state.TextureWidthStart = reader.ReadInt32();
        state.TextureHeightStart = reader.ReadInt32();
        state.TextureWidthLimit = reader.ReadInt32();
        state.TextureHeightLimit = reader.ReadInt32();
        state.TexelIncrementX = reader.ReadInt32();
        state.TexelIncrementY = reader.ReadInt32();
        state.PixelControl = reader.ReadUInt32();
        return state;
    }
}
