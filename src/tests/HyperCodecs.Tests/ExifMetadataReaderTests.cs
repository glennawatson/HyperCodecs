// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Security.Cryptography;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks Exif metadata against an ExifTool-authored JPEG and small TIFF directory fixtures.</summary>
public sealed class ExifMetadataReaderTests
{
    /// <summary>The JPEG written by an independent image encoder and Exif metadata writer.</summary>
    internal const string ExifJpeg = "image-exif-metadata.jpg";

    /// <summary>A little-endian TIFF block with two three-byte strips in IFD1.</summary>
    internal const string UncompressedThumbnail =
        "49492A000800000001001201030001000000080000001A0000000300"
        + "03010300010000000100000011010400020000004400000017010300020000000300030000000000"
        + "4C0000004F000000112233445566";

    /// <summary>Checks the primary, capture, location and interoperability directories, plus JPEG thumbnail bytes.</summary>
    /// <param name="cancellationToken">Cancels fixture reads and metadata parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryReadJpeg_ReadsExifToolMetadataAndThumbnail(CancellationToken cancellationToken)
    {
        var fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", ExifJpeg);
        var source = await File.ReadAllBytesAsync(fixture, cancellationToken);
        var expected = await File.ReadAllTextAsync($"{fixture}.sha256", cancellationToken);
        var found = ExifMetadataReader.TryReadJpeg(source, cancellationToken, out var metadata);
        await Assert.That(found).IsTrue();
        await Assert.That(metadata.Orientation).IsEqualTo(ExifOrientation.RightTop);
        await Assert.That(metadata.IsLittleEndian).IsFalse();
        await Assert.That(metadata.ThumbnailStripCount).IsEqualTo(0);
        await Assert.That(Convert.ToHexStringLower(SHA256.HashData(metadata.JpegThumbnail.Span))).IsEqualTo(expected.Trim());
        await AssertCameraFields(metadata, cancellationToken);
    }

    /// <summary>Checks little-endian inline values and out-of-line strip offsets.</summary>
    /// <param name="cancellationToken">Cancels metadata parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_ExposesUncompressedThumbnailStrips(CancellationToken cancellationToken)
    {
        const int StripCount = 2;
        var metadata = ExifMetadataReader.Read(Convert.FromHexString(UncompressedThumbnail), cancellationToken);
        await Assert.That(metadata.IsLittleEndian).IsTrue();
        await Assert.That(metadata.Orientation).IsEqualTo(ExifOrientation.LeftBottom);
        await Assert.That(metadata.JpegThumbnail.IsEmpty).IsTrue();
        await Assert.That(metadata.ThumbnailStripCount).IsEqualTo(StripCount);
        await Assert.That(Convert.ToHexString(metadata.GetThumbnailStrip(0, cancellationToken).Span)).IsEqualTo("112233");
        await Assert.That(Convert.ToHexString(metadata.GetThumbnailStrip(1, cancellationToken).Span)).IsEqualTo("445566");
        await Assert.That(() => metadata.GetThumbnailStrip(StripCount, cancellationToken)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Checks the default orientation and optional Exif APP1 prefix.</summary>
    /// <param name="cancellationToken">Cancels metadata parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_NoOrientationTagDefaultsToTopLeft(CancellationToken cancellationToken)
    {
        var source = Convert.FromHexString("4578696600004D4D002A00000008000000000000");
        var metadata = ExifMetadataReader.Read(source, cancellationToken);
        var hasGlobalPositioningSystemTag = metadata.TryGetTag(ExifDirectory.GlobalPositioningSystem, 1, cancellationToken, out _);
        await Assert.That(metadata.Orientation).IsEqualTo(ExifOrientation.TopLeft);
        await Assert.That(hasGlobalPositioningSystemTag).IsFalse();
    }

    /// <summary>Checks that XMP in an APP1 segment is not mistaken for Exif.</summary>
    /// <param name="cancellationToken">Cancels metadata parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryReadJpeg_SkipsApplication1WithoutExifIdentifier(CancellationToken cancellationToken)
    {
        var source = Convert.FromHexString("FFD8FFE10006686F7374FFD9");
        var found = ExifMetadataReader.TryReadJpeg(source, cancellationToken, out _);
        await Assert.That(found).IsFalse();
    }

    /// <summary>Checks handling of malformed TIFF headers, directories and field values.</summary>
    /// <param name="hexadecimal">The invalid TIFF metadata.</param>
    /// <param name="cancellationToken">Cancels metadata parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("49492A00080000")]
    [Arguments("4D49002A00000008000000000000")]
    [Arguments("49492B0008000000000000000000")]
    [Arguments("49492A00FFFFFFFF000000000000")]
    [Arguments("49492A0008000000000008000000")]
    [Arguments("49492A0008000000FFFF00000000")]
    [Arguments("49492A0008000000010012010300010000000900000000000000")]
    public async Task Read_RejectsInvalidTiff(string hexadecimal, CancellationToken cancellationToken)
    {
        var source = Convert.FromHexString(hexadecimal);
        await Assert.That(() => ExifMetadataReader.Read(source, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a field range cannot wrap into the Exif block.</summary>
    /// <param name="cancellationToken">Cancels metadata parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryGetTag_RejectsOverflowingValueSize(CancellationToken cancellationToken)
    {
        const ushort Tag = 0x0100;
        var source = Convert.FromHexString("49492A0008000000010000010C00FFFFFFFF0800000000000000");
        var metadata = ExifMetadataReader.Read(source, cancellationToken);
        await Assert.That(() => metadata.TryGetTag(ExifDirectory.Primary, Tag, cancellationToken, out _)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that uncompressed strips cannot point outside the Exif block.</summary>
    /// <param name="cancellationToken">Cancels metadata parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetThumbnailStrip_RejectsOutOfBoundsOffset(CancellationToken cancellationToken)
    {
        const int FirstStripPointer = 0x44;
        var source = Convert.FromHexString(UncompressedThumbnail);
        BinaryPrimitives.WriteUInt32LittleEndian(source.AsSpan(FirstStripPointer), uint.MaxValue);
        var metadata = ExifMetadataReader.Read(source, cancellationToken);
        await Assert.That(() => metadata.GetThumbnailStrip(0, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that an Exif payload cannot read beyond its containing JPEG segment.</summary>
    /// <param name="cancellationToken">Cancels metadata parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryReadJpeg_RejectsTruncatedApplication1Payload(CancellationToken cancellationToken)
    {
        var source = Convert.FromHexString("FFD8FFE1000845786966000049492A0008000000000000000000FFD9");
        await Assert.That(() => ExifMetadataReader.TryReadJpeg(source, cancellationToken, out _)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that opening metadata observes a canceled token.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_ObservesCancellation()
    {
        using var source = new CancellationTokenSource();
        await source.CancelAsync();
        var tiff = Convert.FromHexString(UncompressedThumbnail);
        await Assert.That(() => ExifMetadataReader.Read(tiff, source.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Checks known inline and out-of-line fields written by ExifTool.</summary>
    /// <param name="metadata">The parsed Exif metadata.</param>
    /// <param name="cancellationToken">Cancels field lookups.</param>
    /// <returns>A task representing the field checks.</returns>
    private static async Task AssertCameraFields(ExifMetadata metadata, CancellationToken cancellationToken)
    {
        const ushort MakeTag = 0x010F;
        const ushort ExposureTag = 0x829A;
        const ushort GlobalPositioningSystemLatitudeReferenceTag = 0x0001;
        const ushort InteroperabilityIndexTag = 0x0001;
        const uint ExposureDenominator = 125;
        var make = metadata.TryGetTag(ExifDirectory.Primary, MakeTag, cancellationToken, out var camera);
        var exposure = metadata.TryGetTag(ExifDirectory.Exif, ExposureTag, cancellationToken, out var time);
        var latitude = metadata.TryGetTag(ExifDirectory.GlobalPositioningSystem, GlobalPositioningSystemLatitudeReferenceTag, cancellationToken, out var direction);
        var interoperability = metadata.TryGetTag(ExifDirectory.Interoperability, InteroperabilityIndexTag, cancellationToken, out var index);
        await Assert.That(make && exposure && latitude && interoperability).IsTrue();
        await Assert.That(Convert.ToHexString(camera.Data.Span)).IsEqualTo(Convert.ToHexString("HyperCodecs Fixture Camera\0"u8));
        await Assert.That(time.Type).IsEqualTo(ExifFieldType.Rational);
        await Assert.That(BinaryPrimitives.ReadUInt32BigEndian(time.Data.Span)).IsEqualTo(1U);
        await Assert.That(BinaryPrimitives.ReadUInt32BigEndian(time.Data.Span[sizeof(uint)..])).IsEqualTo(ExposureDenominator);
        await Assert.That(Convert.ToHexString(direction.Data.Span)).IsEqualTo("4E00");
        await Assert.That(Convert.ToHexString(index.Data.Span)).IsEqualTo("52393800");
    }
}
