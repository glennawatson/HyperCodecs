// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using static HyperCodecs.Tests.EmfTestFile;

namespace HyperCodecs.Tests;

/// <summary>Checks embedded bitmap transfers: layouts, scaling, cropping and refusals.</summary>
public sealed class EmfDeviceIndependentBitmapTransferTests
{
    /// <summary>The number of bits in a BGR pixel.</summary>
    private const ushort Bits24 = 0x18;

    /// <summary>The number of bits in a BGRX pixel.</summary>
    private const ushort Bits32 = 0x20;

    /// <summary>Copies a 24-bit bitmap whose rows carry padding, at its own size and scaled up.</summary>
    /// <param name="scale">The destination size multiplier.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(0x02)]
    public async Task Decode_TwentyFourBitBitmap_CopiesBlueGreenRedRows(int scale, CancellationToken cancellationToken)
    {
        // Bottom-up rows: blue, red then green, blue, each row padded from six to eight bytes.
        byte[] bits =
        [
            0xFF, 0, 0, 0, 0, 0xFF, 0, 0,
            0, 0xFF, 0, 0xFF, 0, 0, 0, 0,
        ];
        var file = Create(StretchBits([1, 1, 0x02 * scale, 0x02 * scale], [0, 0, 0x02, 0x02], BitmapInfo(0x02, 0x02, Bits24), bits));

        var pixels = Render(file, cancellationToken);

        await Assert.That(Pixel(pixels, 1, 1)).IsEqualTo(Green);
        await Assert.That(Pixel(pixels, 0x02 * scale, 1)).IsEqualTo(Blue);
        await Assert.That(Pixel(pixels, 1, 0x02 * scale)).IsEqualTo(Blue);
        await Assert.That(Pixel(pixels, 0x02 * scale, 0x02 * scale)).IsEqualTo(Red);
    }

    /// <summary>Copies a cropped part of a 32-bit bitmap wider than a vector, with a scalar tail.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_ThirtyTwoBitCrop_CopiesTheSourceRectangle(CancellationToken cancellationToken)
    {
        const int Side = 0x0A;
        var bits = new byte[Side * Side * 0x04];
        for (var index = 0; index < Side * Side; index++)
        {
            bits[index * 0x04] = 0x10;
            bits[(index * 0x04) + 0x01] = (byte)(index % Side);
            bits[(index * 0x04) + 0x02] = (byte)(index / Side);
        }

        var file = Create(StretchBits([0, 0, 0x07, 0x07], [0x02, 0x01, 0x07, 0x07], BitmapInfo(Side, -Side, Bits32), bits));

        var pixels = Render(file, cancellationToken);

        // Top-down rows: the output pixel at (x, y) comes from source (x + 2, y + 1): red is its row, green its column.
        await Assert.That(Pixel(pixels, 0, 0)).IsEqualTo(0xFF100000U | (0x02U << 0x08) | 0x01U);
        await Assert.That(Pixel(pixels, 0x06, 0x06)).IsEqualTo(0xFF100000U | (0x08U << 0x08) | 0x07U);
    }

    /// <summary>Refuses transfer modes the decoder does not replay.</summary>
    /// <param name="kind">Which field to change.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("usage")]
    [Arguments("raster")]
    [Arguments("rotated")]
    public async Task Decode_UnsupportedTransferMode_ThrowsNotSupported(string kind, CancellationToken cancellationToken)
    {
        var record = Bitmap(
            kind == "usage" ? 1U : 0U,
            kind == "raster" ? 0x00F00021U : 0x00CC0020U);
        var file = kind == "rotated"
            ? Create(Transform(SetWorldTransformType, null, 1, 1, 0, 1, 0, 0), record)
            : Create(record);

        await Assert.That(() => Render(file, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Refuses mirrored and empty destinations.</summary>
    /// <param name="width">The destination width.</param>
    /// <param name="height">The destination height.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, 0x02)]
    [Arguments(0x02, 0)]
    [Arguments(-0x02, 0x02)]
    [Arguments(0x02, -0x02)]
    public async Task Decode_EmptyOrMirroredDestination_ThrowsNotSupported(int width, int height, CancellationToken cancellationToken)
    {
        var file = Create(Bitmap(0, 0x00CC0020, [1, 1, width, height]));

        await Assert.That(() => Render(file, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Draws nothing when the destination lies wholly outside the page.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_DestinationOutsideThePage_DrawsNothing(CancellationToken cancellationToken)
    {
        var pixels = Render(Create(Bitmap(0, 0x00CC0020, [-0x08, 1, 0x02, 0x02])), cancellationToken);

        await Assert.That(Array.TrueForAll(pixels, static pixel => pixel == 0U)).IsTrue();
    }

    /// <summary>Refuses a transfer record shorter than its fixed fields.</summary>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_ShortTransferRecord_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var file = Create(Record(StretchBitsType, 0, 0, 0, 0));

        await Assert.That(() => Render(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Refuses bitmap or header data that does not lie inside the record.</summary>
    /// <param name="offset">The offset of the field to damage: header offset, header length, bits offset or bits length.</param>
    /// <param name="value">The damaged value.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x30, 0x10U)]
    [Arguments(0x30, 0x7FFFU)]
    [Arguments(0x34, 0x7FFFU)]
    [Arguments(0x38, 0x10U)]
    [Arguments(0x38, 0x7FFFU)]
    [Arguments(0x3C, 0x7FFFU)]
    public async Task Decode_PartOutsideTheRecord_ThrowsInvalidData(int offset, uint value, CancellationToken cancellationToken)
    {
        var record = Bitmap(0, 0x00CC0020);
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(offset), value);

        await Assert.That(() => Render(Create(record), cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Refuses a bitmap header that is cut short, declares an unsupported layout or has bad fields.</summary>
    /// <param name="kind">Which defect to build.</param>
    /// <param name="value">The value the defect uses.</param>
    /// <param name="notSupported">Whether the refusal is a not-supported error rather than damaged data.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("size-past-header", 0x44U, false)]
    [Arguments("size-too-small", 0x20U, true)]
    [Arguments("compressed", 0x01U, true)]
    [Arguments("zero-width", 0x00U, false)]
    [Arguments("zero-height", 0x00U, false)]
    [Arguments("minimum-height", 0x00U, false)]
    [Arguments("two-planes", 0x02U, false)]
    [Arguments("sixteen-bit", 0x10U, true)]
    [Arguments("short-bits", 0x00U, false)]
    [Arguments("tall-bits", 0x00U, false)]
    public async Task Decode_DamagedBitmapHeader_ThrowsTheMatchingException(string kind, uint value, bool notSupported, CancellationToken cancellationToken)
    {
        const int Side = 0x02;
        byte[] bits = [0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];
        var info = kind switch
        {
            "size-past-header" or "size-too-small" => BitmapInfo(Side, Side, Bits32, size: value),
            "compressed" => BitmapInfo(Side, Side, Bits32, compression: value),
            "zero-width" => BitmapInfo(0, Side, Bits32),
            "zero-height" => BitmapInfo(Side, 0, Bits32),
            "minimum-height" => BitmapInfo(Side, int.MinValue, Bits32),
            "two-planes" => BitmapInfo(Side, Side, Bits32, planes: (ushort)value),
            "sixteen-bit" => BitmapInfo(Side, Side, (ushort)value),
            "short-bits" => BitmapInfo(0x40, Side, Bits32),
            _ => BitmapInfo(Side, 0x40, Bits32),
        };
        var file = Create(StretchBits([0, 0, Side, Side], [0, 0, Side, Side], info, bits));

        if (notSupported)
        {
            await Assert.That(() => Render(file, cancellationToken)).Throws<NotSupportedException>();
        }
        else
        {
            await Assert.That(() => Render(file, cancellationToken)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Refuses source rectangles that are empty or reach outside the bitmap.</summary>
    /// <param name="x">The source x.</param>
    /// <param name="y">The source y.</param>
    /// <param name="width">The source width.</param>
    /// <param name="height">The source height.</param>
    /// <param name="cancellationToken">Cancels rendering.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(-1, 0, 0x02, 0x02)]
    [Arguments(0, -1, 0x02, 0x02)]
    [Arguments(0, 0, 0, 0x02)]
    [Arguments(0, 0, 0x02, 0)]
    [Arguments(1, 0, 0x02, 0x02)]
    [Arguments(0, 1, 0x02, 0x02)]
    public async Task Decode_SourceRectangleOutsideTheBitmap_ThrowsInvalidData(int x, int y, int width, int height, CancellationToken cancellationToken)
    {
        const int Side = 0x02;
        var record = StretchBits([0, 0, Side, Side], [x, y, width, height], BitmapInfo(Side, Side, Bits32), new byte[Side * Side * 0x04]);

        await Assert.That(() => Render(Create(record), cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Builds a transfer record of a 2 by 2 bitmap.</summary>
    /// <param name="usage">The usage field.</param>
    /// <param name="raster">The raster operation.</param>
    /// <param name="destination">The destination rectangle, or null for the default.</param>
    /// <returns>The record.</returns>
    private static byte[] Bitmap(uint usage, uint raster, int[]? destination = null)
    {
        const int Side = 0x02;
        var record = StretchBits(destination ?? [0, 0, Side, Side], [0, 0, Side, Side], BitmapInfo(Side, Side, Bits32), new byte[Side * Side * 0x04], usage, raster);
        return record;
    }
}
