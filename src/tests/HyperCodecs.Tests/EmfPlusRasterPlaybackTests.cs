// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using static HyperCodecs.Tests.EmfPlusTestFile;

namespace HyperCodecs.Tests;

/// <summary>Checks EMF+ bitmap objects, image attributes and the DrawImage record.</summary>
public sealed class EmfPlusRasterPlaybackTests
{
    /// <summary>The pixel unit of a source rectangle.</summary>
    private const uint PixelUnit = 0x02;

    /// <summary>The GDI+ identifier of straight-alpha ARGB32.</summary>
    private const uint Argb32 = 0x0026200A;

    /// <summary>The image data type of a bitmap.</summary>
    private const uint BitmapType = 0x01;

    /// <summary>The wrap mode that clamps.</summary>
    private const uint WrapClamp = 0x04;

    /// <summary>The attribute that clamps to the bitmap.</summary>
    private const uint BitmapClamp = 0x01;

    /// <summary>The index of the attributes object.</summary>
    private const ushort AttributesSlot = 0x01;

    /// <summary>The index of the graphics version word in an image header.</summary>
    private const int VersionWord = 0;

    /// <summary>The index of the image type word in an image header.</summary>
    private const int TypeWord = 1;

    /// <summary>The index of the pixel format word in an image header.</summary>
    private const int FormatWord = 5;

    /// <summary>The index of the bitmap data type word in an image header.</summary>
    private const int DataTypeWord = 6;

    /// <summary>The length of an EMF+ record header.</summary>
    private const int RecordHeaderLength = 0x0C;

    /// <summary>The number of bytes in a pixel.</summary>
    private const int PixelBytes = 0x04;

    /// <summary>The pixel a gradient bitmap holds at its top-left corner, in output order.</summary>
    private const uint FirstPixel = 0xFF010203;

    /// <summary>The pixel a gradient bitmap holds at its bottom-right corner, in output order.</summary>
    private const uint LastPixel = 0xFF0F090A;

    /// <summary>Copies a bitmap over the whole frame with every supported destination encoding.</summary>
    /// <param name="compressed">Whether the destination rectangle uses signed 16-bit coordinates.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Render_BitmapOverTheFrame_CopiesThePixels(bool compressed, CancellationToken cancellationToken)
    {
        var pixels = Render(Raster(DrawRecord(compressed: compressed)), cancellationToken);

        await Assert.That(Pixel(pixels, 0, 0)).IsEqualTo(FirstPixel);
        await Assert.That(Pixel(pixels, Side - 1, Side - 1)).IsEqualTo(LastPixel);
    }

    /// <summary>Refuses a bitmap draw when a required setting is absent.</summary>
    /// <param name="interpolation">Whether nearest-neighbor interpolation is selected.</param>
    /// <param name="pixelOffset">Whether the half-pixel offset is selected.</param>
    /// <param name="sourceCopy">Whether source-copy compositing is selected.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false, true, true)]
    [Arguments(true, false, true)]
    [Arguments(true, true, false)]
    public async Task Render_MissingRasterSetting_ThrowsNotSupported(bool interpolation, bool pixelOffset, bool sourceCopy, CancellationToken cancellationToken)
    {
        var file = Raster(DrawRecord(), interpolation, pixelOffset, sourceCopy);

        await Assert.That(() => Render(file, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Refuses sampling and offset modes other than the supported ones.</summary>
    /// <param name="type">The setting record type.</param>
    /// <param name="mode">The mode flag.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(SetInterpolationType, 0x01)]
    [Arguments(SetPixelOffsetType, 0x01)]
    public async Task Render_UnsupportedRasterMode_ThrowsNotSupported(ushort type, int mode, CancellationToken cancellationToken)
    {
        var file = Simple(Record(type, (ushort)mode));

        await Assert.That(() => Render(file, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Refuses a bitmap object that is cut short, damaged or inconsistent.</summary>
    /// <param name="kind">Which defect to build.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("short")]
    [Arguments("signature")]
    [Arguments("zero-width")]
    [Arguments("negative-height")]
    [Arguments("pixel-length")]
    [Arguments("stride")]
    public async Task Render_DamagedBitmapObject_ThrowsInvalidData(string kind, CancellationToken cancellationToken)
    {
        var image = kind switch
        {
            "short" => Record(ObjectType, ImageObjectFlag, Words(VersionOne, BitmapType)),
            "signature" => WithWord(ImageRecord(), VersionWord, 0x12345001),
            "zero-width" => ImageRecord(width: 0),
            "negative-height" => ImageRecord(height: -1),
            "pixel-length" => ImageRecord(pixelBytes: (Side * Side * PixelBytes) - PixelBytes),
            _ => ImageRecord(stride: Side),
        };

        await Assert.That(() => Render(Simple(image), cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Refuses a bitmap that is not an uncompressed ARGB32 bitmap.</summary>
    /// <param name="kind">Which defect to build.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("metafile")]
    [Arguments("format")]
    [Arguments("compressed")]
    [Arguments("version")]
    public async Task Render_UnsupportedBitmapObject_ThrowsNotSupported(string kind, CancellationToken cancellationToken)
    {
        var image = kind switch
        {
            "metafile" => WithWord(ImageRecord(), TypeWord, 0x02),
            "format" => WithWord(ImageRecord(), FormatWord, 0x00022009),
            "compressed" => WithWord(ImageRecord(), DataTypeWord, 0x01),
            _ => WithWord(ImageRecord(), VersionWord, 0xDBC01003),
        };

        await Assert.That(() => Render(Simple(image), cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Refuses an attributes object of the wrong size, signature, wrap mode or clamp option.</summary>
    /// <param name="kind">Which defect to build.</param>
    /// <param name="notSupported">Whether the refusal is a not-supported error.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("short", false)]
    [Arguments("signature", false)]
    [Arguments("version", true)]
    [Arguments("wrap", true)]
    [Arguments("clamp", true)]
    public async Task Render_DamagedAttributes_ThrowsTheMatchingException(string kind, bool notSupported, CancellationToken cancellationToken)
    {
        var attributes = kind switch
        {
            "short" => Record(ObjectType, AttributesObjectFlag | AttributesSlot, Words(VersionOne, 0)),
            "signature" => AttributesRecord(version: 0x12345001),
            "version" => AttributesRecord(version: 0xDBC01003),
            "wrap" => AttributesRecord(wrap: 0x01),
            _ => AttributesRecord(clamp: 0x00),
        };

        if (notSupported)
        {
            await Assert.That(() => Render(Simple(attributes), cancellationToken)).Throws<NotSupportedException>();
        }
        else
        {
            await Assert.That(() => Render(Simple(attributes), cancellationToken)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Refuses a DrawImage record that names an unusable object, unit or payload.</summary>
    /// <param name="kind">Which defect to build.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("size")]
    [Arguments("image-slot")]
    [Arguments("attributes-slot")]
    [Arguments("attributes-undefined")]
    [Arguments("attributes-is-image")]
    [Arguments("image-is-attributes")]
    [Arguments("unit")]
    public async Task Render_DamagedDrawImage_ThrowsInvalidData(string kind, CancellationToken cancellationToken)
    {
        var draw = kind switch
        {
            "size" => Record(DrawImageType, 0, Words(AttributesSlot, PixelUnit)),
            "image-slot" => DrawRecord(slot: 0x46),
            "attributes-slot" => DrawRecord(attributes: 0x46),
            "attributes-undefined" => DrawRecord(attributes: 0x05),
            "attributes-is-image" => DrawRecord(attributes: 0),
            "image-is-attributes" => DrawRecord(slot: AttributesSlot),
            _ => DrawRecord(unit: 0x01),
        };

        await Assert.That(() => Render(Raster(draw), cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Refuses a bitmap that is cropped, moved, transformed or does not match the output frame.</summary>
    /// <param name="kind">Which defect to build.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("cropped-source")]
    [Arguments("moved-destination")]
    [Arguments("moved-compressed-destination")]
    [Arguments("transformed")]
    [Arguments("smaller-bitmap")]
    public async Task Render_BitmapNotCoveringTheFrame_ThrowsNotSupported(string kind, CancellationToken cancellationToken)
    {
        var records = kind switch
        {
            "cropped-source" => Raster(DrawRecord(source: [1, 0, Side, Side])),
            "moved-destination" => Raster(DrawRecord(destination: [0, 1, Side, Side])),
            "moved-compressed-destination" => Raster(DrawRecord(destination: [1, 0, Side, Side], compressed: true)),
            "transformed" => Raster(DrawRecord(), transform: Record(SetWorldType, 0, Floats(1, 0, 0, 1, 1, 0))),
            _ => Raster(DrawRecord(source: [0, 0, 0x04, 0x04], destination: [0, 0, 0x04, 0x04]), image: ImageRecord(width: 0x04, height: 0x04)),
        };

        await Assert.That(() => Render(records, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Replaces a bitmap object by a brush in the same slot.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Render_BrushReplacesBitmap_RefusesToDrawTheSlot(CancellationToken cancellationToken)
    {
        var file = Raster(DrawRecord(), replacement: SolidBrush(0, RedArgb));

        await Assert.That(() => Render(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Builds a file that defines an image and attributes object, selects settings and draws the image.</summary>
    /// <param name="draw">The DrawImage record.</param>
    /// <param name="interpolation">Whether to select nearest-neighbor interpolation.</param>
    /// <param name="pixelOffset">Whether to select the half-pixel offset.</param>
    /// <param name="sourceCopy">Whether to select source-copy compositing.</param>
    /// <param name="transform">An optional record to play before the drawing.</param>
    /// <param name="image">The image object, or the default one.</param>
    /// <param name="replacement">A record to play after the objects and before the drawing.</param>
    /// <returns>The file.</returns>
    private static byte[] Raster(
        byte[] draw,
        bool interpolation = true,
        bool pixelOffset = true,
        bool sourceCopy = true,
        byte[]? transform = null,
        byte[]? image = null,
        byte[]? replacement = null)
    {
        List<byte[]> records = [Record(SetPageType, (ushort)PixelUnit, Floats(1))];
        if (interpolation)
        {
            records.Add(Record(SetInterpolationType, 0x05));
        }

        if (pixelOffset)
        {
            records.Add(Record(SetPixelOffsetType, 0x04));
        }

        if (sourceCopy)
        {
            records.Add(Record(SetCompositingType, 1));
        }

        records.Add(image ?? ImageRecord());
        records.Add(AttributesRecord());
        if (replacement is not null)
        {
            records.Add(replacement);
        }

        if (transform is not null)
        {
            records.Add(transform);
        }

        records.Add(draw);
        return Simple([.. records]);
    }

    /// <summary>Creates an image object holding a gradient bitmap.</summary>
    /// <param name="width">The bitmap width.</param>
    /// <param name="height">The bitmap height.</param>
    /// <param name="stride">The stride, or negative for tightly packed rows.</param>
    /// <param name="pixelBytes">The number of pixel bytes, or negative for the exact amount.</param>
    /// <returns>The object record.</returns>
    private static byte[] ImageRecord(int width = Side, int height = Side, int stride = -1, int pixelBytes = -1)
    {
        var count = pixelBytes < 0 ? Math.Max(width, 0) * Math.Max(height, 0) * PixelBytes : pixelBytes;
        var pixels = new byte[count];
        for (var index = 0; index + PixelBytes <= count; index += PixelBytes)
        {
            var column = (index / PixelBytes) % Math.Max(width, 1);
            var row = (index / PixelBytes) / Math.Max(width, 1);
            pixels[index] = (byte)(1 + column + row);
            pixels[index + 1] = (byte)(0x02 + column);
            pixels[index + 0x02] = (byte)(0x03 + column);
            pixels[index + 0x03] = byte.MaxValue;
        }

        var header = Words(VersionOne, BitmapType, (uint)width, (uint)height, (uint)(stride < 0 ? width * PixelBytes : stride), Argb32, 0);
        return Record(ObjectType, ImageObjectFlag, [.. header, .. pixels]);
    }

    /// <summary>Changes one header word of an image object.</summary>
    /// <param name="record">The object record.</param>
    /// <param name="word">The index of the header word.</param>
    /// <param name="value">The new value.</param>
    /// <returns>The same record.</returns>
    private static byte[] WithWord(byte[] record, int word, uint value)
    {
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(RecordHeaderLength + (word * sizeof(uint))), value);
        return record;
    }

    /// <summary>Creates an image attributes object.</summary>
    /// <param name="wrap">The wrap mode.</param>
    /// <param name="clamp">The clamp option.</param>
    /// <param name="version">The graphics version.</param>
    /// <returns>The object record.</returns>
    private static byte[] AttributesRecord(uint wrap = WrapClamp, uint clamp = BitmapClamp, uint version = VersionOne) =>
        Record(ObjectType, AttributesObjectFlag | AttributesSlot, Words(version, 0, wrap, 0, clamp, 0));

    /// <summary>Creates a DrawImage record that covers the whole sample frame by default.</summary>
    /// <param name="slot">The image object slot.</param>
    /// <param name="attributes">The attributes object slot.</param>
    /// <param name="unit">The source unit.</param>
    /// <param name="source">The source rectangle as left, top, width and height, or the whole frame.</param>
    /// <param name="destination">The destination rectangle, or the whole frame.</param>
    /// <param name="compressed">Whether the destination uses signed 16-bit coordinates.</param>
    /// <returns>The record.</returns>
    private static byte[] DrawRecord(ushort slot = 0, uint attributes = AttributesSlot, uint unit = PixelUnit, int[]? source = null, int[]? destination = null, bool compressed = false)
    {
        int[] whole = [0, 0, Side, Side];
        var from = source ?? whole;
        var to = destination ?? whole;
        var rectangle = compressed
            ? Shorts([.. to.Select(static value => (short)value)])
            : Floats([.. to.Select(static value => (float)value)]);
        var flags = (ushort)(slot | (compressed ? CompressedFlag : 0));
        return Record(DrawImageType, flags, [.. Words(attributes, unit), .. Floats([.. from.Select(static value => (float)value)]), .. rectangle]);
    }
}
