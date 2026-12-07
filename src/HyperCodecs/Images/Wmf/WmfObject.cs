// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Wmf;

/// <summary>The portion of a graphics object needed for solid and null brushes and pens.</summary>
/// <param name="Kind">The object slot kind.</param>
/// <param name="Color">The packed RGBA color, or zero for a null pen or brush.</param>
internal readonly record struct WmfObject(WmfObjectKind Kind, uint Color)
{
    /// <summary>Identifies a built-in GDI object instead of an entry in the WMF object table.</summary>
    internal const ushort StockFlag = 0x8000;

    /// <summary>The width of the pen object operands.</summary>
    private const int PenBytes = 10;

    /// <summary>The width of the brush object operands.</summary>
    private const int BrushBytes = 8;

    /// <summary>The offset of the color after the pen's style and width.</summary>
    private const int PenColorOffset = sizeof(ushort) + WmfParameters.PointBytes;

    /// <summary>The style value shared by solid pens and brushes.</summary>
    private const ushort Solid = 0;

    /// <summary>The style value for a pen that produces no stroke.</summary>
    private const ushort NullPen = 5;

    /// <summary>The style value for a brush that produces no fill.</summary>
    private const ushort NullBrush = 1;

    /// <summary>The largest supported single-pixel pen width.</summary>
    private const int MaximumPenWidth = 1;

    /// <summary>Reads a cosmetic solid or null pen.</summary>
    /// <param name="data">The pen object operands.</param>
    /// <returns>The pen slot.</returns>
    /// <exception cref="NotSupportedException">The pen requires a geometric width or unsupported stroke style.</exception>
    internal static WmfObject ReadPen(ReadOnlySpan<byte> data)
    {
        WmfParameters.RequireLength(data, PenBytes);
        var style = BinaryPrimitives.ReadUInt16LittleEndian(data);
        if (style == NullPen)
        {
            return new(WmfObjectKind.Pen, 0);
        }

        var width = BinaryPrimitives.ReadInt16LittleEndian(data[sizeof(ushort)..]);
        if (style == Solid && width is >= 0 and <= MaximumPenWidth)
        {
            return new(WmfObjectKind.Pen, WmfParameters.ReadColor(data[PenColorOffset..]));
        }

        throw new NotSupportedException("The WMF pen style or width is not supported.");
    }

    /// <summary>Reads a solid or null brush.</summary>
    /// <param name="data">The brush object operands.</param>
    /// <returns>The brush slot.</returns>
    /// <exception cref="NotSupportedException">The brush is a hatch or pattern.</exception>
    internal static WmfObject ReadBrush(ReadOnlySpan<byte> data)
    {
        WmfParameters.RequireLength(data, BrushBytes);
        return BinaryPrimitives.ReadUInt16LittleEndian(data) switch
        {
            Solid => new(WmfObjectKind.Brush, WmfParameters.ReadColor(data[sizeof(ushort)..])),
            NullBrush => new(WmfObjectKind.Brush, 0),
            _ => throw new NotSupportedException("The WMF brush style is not supported."),
        };
    }

    /// <summary>Resolves a built-in brush or pen.</summary>
    /// <param name="handle">The flagged object handle.</param>
    /// <returns>The built-in object.</returns>
    /// <exception cref="NotSupportedException">The handle is not a built-in pen or brush.</exception>
    internal static WmfObject GetStock(ushort handle) => handle switch
    {
        0x8000 => new(WmfObjectKind.Brush, 0xFFFF_FFFF),
        0x8001 => new(WmfObjectKind.Brush, 0xFFC0_C0C0),
        0x8002 => new(WmfObjectKind.Brush, 0xFF80_8080),
        0x8003 => new(WmfObjectKind.Brush, 0xFF40_4040),
        0x8004 => new(WmfObjectKind.Brush, 0xFF00_0000),
        0x8005 => new(WmfObjectKind.Brush, 0),
        0x8006 => new(WmfObjectKind.Pen, 0xFFFF_FFFF),
        0x8007 => new(WmfObjectKind.Pen, 0xFF00_0000),
        0x8008 => new(WmfObjectKind.Pen, 0),
        _ => throw new NotSupportedException("The WMF stock object is not a supported pen or brush."),
    };
}
