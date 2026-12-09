// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks reading unsigned values from Exif fields and finding Exif data in JPEG headers.</summary>
public sealed class ExifFieldTests
{
    /// <summary>The bytes of the byte field.</summary>
    private static readonly byte[] ByteValues = [0x07, 0x09];

    /// <summary>The bytes of the text field.</summary>
    private static readonly byte[] TextValue = [0x41];

    /// <summary>Reads a value from a field that stores bytes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetUnsignedValue_ByteField_ReturnsByte()
    {
        var field = new ExifField(ExifFieldType.Byte, (uint)ByteValues.Length, ByteValues, littleEndian: true);
        await Assert.That(field.GetUnsignedValue(1)).IsEqualTo(0x09U);
    }

    /// <summary>Rejects a field that does not store unsigned integers.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetUnsignedValue_AsciiField_Throws()
    {
        var field = new ExifField(ExifFieldType.Ascii, 1, TextValue, littleEndian: true);
        await Assert.That(() => field.GetUnsignedValue(0)).Throws<InvalidOperationException>();
    }

    /// <summary>Finds no Exif data in a JPEG header that ends at the first scan.</summary>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryReadJpeg_NoExifSegment_ReturnsFalse(CancellationToken cancellationToken)
    {
        byte[] source = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x04, 0x00, 0x00, 0xFF, 0xDA];
        await Assert.That(ExifMetadataReader.TryReadJpeg(source, cancellationToken, out _)).IsFalse();
    }

    /// <summary>Finds no Exif data in a stream that is not a JPEG.</summary>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryReadJpeg_NotJpeg_ReturnsFalse(CancellationToken cancellationToken)
    {
        byte[] source = [0x01, 0x02, 0x03, 0x04];
        await Assert.That(ExifMetadataReader.TryReadJpeg(source, cancellationToken, out _)).IsFalse();
    }

    /// <summary>Rejects a JPEG header that ends before a scan or end marker.</summary>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryReadJpeg_HeaderWithoutScan_Throws(CancellationToken cancellationToken)
    {
        byte[] source = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x04, 0x00, 0x00];
        await Assert.That(() => ExifMetadataReader.TryReadJpeg(source, cancellationToken, out _)).Throws<InvalidDataException>();
    }
}
