// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Emf;

/// <summary>A solid or null pen or brush from the handle table.</summary>
/// <param name="Kind">The graphics object category.</param>
/// <param name="Color">The low 24 bits of the COLORREF.</param>
/// <param name="Width">The pen width, or zero for a brush.</param>
internal readonly record struct EmfObject(EmfObjectKind Kind, uint Color, int Width)
{
    /// <summary>The COLORREF for a transparent pen or brush.</summary>
    internal const uint Null = uint.MaxValue;

    /// <summary>The COLORREF for a white pen or brush.</summary>
    internal const uint White = 0x00FFFFFF;

    /// <summary>The bit that identifies a built-in graphics object.</summary>
    private const uint StockFlag = 0x80000000;

    /// <summary>The field containing the handle in object operations.</summary>
    private const int HandleOffset = EmfRecord.PrefixLength;

    /// <summary>The offset of the pen or brush style.</summary>
    private const int StyleOffset = 12;

    /// <summary>The offset of the width in a CREATEPEN record.</summary>
    private const int PenWidthOffset = 16;

    /// <summary>The offset of the color in a CREATEPEN record.</summary>
    private const int PenColorOffset = 24;

    /// <summary>The offset of the color in a CREATEBRUSHINDIRECT record.</summary>
    private const int BrushColorOffset = 16;

    /// <summary>Adds a supported solid or null pen to the handle table.</summary>
    /// <param name="record">The creation record.</param>
    /// <param name="objects">The graphics object table.</param>
    /// <exception cref="InvalidDataException">The pen width is negative.</exception>
    /// <exception cref="NotSupportedException">The pen style is not solid or null.</exception>
    internal static void CreatePen(ReadOnlySpan<byte> record, Span<EmfObject> objects)
    {
        const uint NullPen = 5;
        var style = EmfRecord.UInt32(record, StyleOffset);
        var color = EmfRecord.UInt32(record, PenColorOffset) & White;
        var width = EmfRecord.Int32(record, PenWidthOffset);
        if (width < 0)
        {
            throw new InvalidDataException("An enhanced metafile pen has a negative width.");
        }

        var pen = style switch
        {
            0 => new EmfObject(EmfObjectKind.Pen, color, Math.Max(1, width)),
            NullPen => new EmfObject(EmfObjectKind.Pen, Null, 0),
            _ => throw new NotSupportedException("The enhanced metafile pen style is not supported."),
        };
        Store(record, objects, pen);
    }

    /// <summary>Adds a supported solid or null brush to the handle table.</summary>
    /// <param name="record">The creation record.</param>
    /// <param name="objects">The graphics object table.</param>
    /// <exception cref="NotSupportedException">The brush style is not solid or null.</exception>
    internal static void CreateBrush(ReadOnlySpan<byte> record, Span<EmfObject> objects)
    {
        const int HatchOffset = 20;
        EmfRecord.Require(record, HatchOffset + sizeof(uint));
        var style = EmfRecord.UInt32(record, StyleOffset);
        var color = style switch
        {
            0 => EmfRecord.UInt32(record, BrushColorOffset) & White,
            1 => Null,
            _ => throw new NotSupportedException("The enhanced metafile brush style is not supported."),
        };
        Store(record, objects, new(EmfObjectKind.Brush, color, 0));
    }

    /// <summary>Selects a recorded or stock graphics object into its device context slot.</summary>
    /// <param name="record">The selection record.</param>
    /// <param name="objects">The graphics handle table.</param>
    /// <param name="state">The device context.</param>
    /// <returns>The updated device context.</returns>
    /// <exception cref="InvalidDataException">The command selects an empty handle table slot.</exception>
    internal static EmfDrawingState Select(ReadOnlySpan<byte> record, ReadOnlySpan<EmfObject> objects, in EmfDrawingState state)
    {
        var handle = EmfRecord.UInt32(record, HandleOffset);
        var value = (handle & StockFlag) != 0
            ? ReadStock(handle & ~StockFlag)
            : objects[CheckHandle(handle, objects.Length)];
        return value.Kind switch
        {
            EmfObjectKind.Pen => state with { Pen = value },
            EmfObjectKind.Brush => state with { Brush = value },
            _ => throw new InvalidDataException("An enhanced metafile selects an empty graphics object handle."),
        };
    }

    /// <summary>Frees a handle for reuse without modifying saved graphics state.</summary>
    /// <param name="record">The deletion record.</param>
    /// <param name="objects">The graphics handle table.</param>
    internal static void Delete(ReadOnlySpan<byte> record, Span<EmfObject> objects)
    {
        var handle = EmfRecord.UInt32(record, HandleOffset);
        objects[CheckHandle(handle, objects.Length)] = default;
    }

    /// <summary>Stores a new object in an unused handle slot.</summary>
    /// <param name="record">The object creation record.</param>
    /// <param name="objects">The graphics handle table.</param>
    /// <param name="value">The object selected by the record.</param>
    /// <exception cref="InvalidDataException">The handle already identifies a live object.</exception>
    private static void Store(ReadOnlySpan<byte> record, Span<EmfObject> objects, EmfObject value)
    {
        var handle = CheckHandle(EmfRecord.UInt32(record, HandleOffset), objects.Length);
        if (objects[handle].Kind != EmfObjectKind.Empty)
        {
            throw new InvalidDataException("An enhanced metafile reuses an active graphics object handle.");
        }

        objects[handle] = value;
    }

    /// <summary>Validates an index into the handle table; zero is reserved.</summary>
    /// <param name="handle">The recorded handle.</param>
    /// <param name="capacity">The declared handle table capacity.</param>
    /// <returns>The checked table index.</returns>
    /// <exception cref="InvalidDataException">The handle is reserved or outside the table.</exception>
    private static int CheckHandle(uint handle, int capacity) =>
        handle != 0 && handle < capacity ? (int)handle : throw new InvalidDataException("Invalid enhanced metafile graphics handle.");

    /// <summary>Resolves the built-in monochrome and grayscale pens and brushes.</summary>
    /// <param name="index">The stock object identifier.</param>
    /// <returns>The requested built-in object.</returns>
    /// <exception cref="NotSupportedException">The stock object is not a supported brush or pen.</exception>
    private static EmfObject ReadStock(uint index) => index switch
    {
        0x00 => new(EmfObjectKind.Brush, White, 0),
        0x01 => new(EmfObjectKind.Brush, 0x00C0C0C0, 0),
        0x02 => new(EmfObjectKind.Brush, 0x00808080, 0),
        0x03 => new(EmfObjectKind.Brush, 0x00404040, 0),
        0x04 => new(EmfObjectKind.Brush, 0, 0),
        0x05 => new(EmfObjectKind.Brush, Null, 0),
        0x06 => new(EmfObjectKind.Pen, White, 1),
        0x07 => new(EmfObjectKind.Pen, 0, 1),
        0x08 => new(EmfObjectKind.Pen, Null, 0),
        _ => throw new NotSupportedException("The enhanced metafile stock object is not supported."),
    };
}
