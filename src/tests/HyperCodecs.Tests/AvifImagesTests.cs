// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Security.Cryptography;
using HyperCodecs.Images;
using HyperCodecs.Images.Avif;

namespace HyperCodecs.Tests;

/// <summary>Checks AVIF primary item dimensions and extracts AV1 payloads without decoding pixels.</summary>
public sealed class AvifImagesTests
{
    /// <summary>The 18 by 14 image encoded by FFmpeg and libaom.</summary>
    private const string FixtureName = "image-avif-18x14.avif";

    /// <summary>The reduced-still frame of a uniform luma field, independently encoded by libaom.</summary>
    private const string AverageFixture = "image-avif-monochrome-dc.avif";

    /// <summary>The reduced-still frame of a two-luma pattern, independently encoded by libaom.</summary>
    private const string PaletteFixture = "image-avif-monochrome-palette.avif";

    /// <summary>The independent encoder's width.</summary>
    private const int Width = 18;

    /// <summary>The independent encoder's height.</summary>
    private const int Height = 14;

    /// <summary>The byte value used to detect writes on an invalid extent.</summary>
    private const byte NoWriteMarker = 0xEF;

    /// <summary>The number of seeded mutations in each fuzz pass.</summary>
    private const int FuzzAttempts = 256;

    /// <summary>Reproduces the same corruptions on either target framework.</summary>
    private const int FuzzSeed = 0x61766966;

    /// <summary>Checks that the raster entry point reads the primary item's size.</summary>
    /// <param name="cancellationToken">Cancels fixture loading and parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetSize_IndependentAvif_ReturnsItemDimensions(CancellationToken cancellationToken)
    {
        var source = await File.ReadAllBytesAsync(FixturePath(FixtureName), cancellationToken);
        await Assert.That(ImageDecoders.GetSize(source, cancellationToken)).IsEqualTo(new(Width, Height));
    }

    /// <summary>Compares extracted compressed bytes with FFmpeg's packet hash.</summary>
    /// <param name="cancellationToken">Cancels fixture loading and extraction.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CopyPrimaryAv1_IndependentAvif_MatchesReferencePacket(CancellationToken cancellationToken)
    {
        var path = FixturePath(FixtureName);
        var source = await File.ReadAllBytesAsync(path, cancellationToken);
        var expected = await File.ReadAllTextAsync($"{path}.sha256", cancellationToken);
        var destination = new byte[AvifImages.GetPrimaryAv1ByteCount(source, cancellationToken)];
        var length = AvifImages.CopyPrimaryAv1(source, destination, cancellationToken);
        var actual = Convert.ToHexString(SHA256.HashData(destination));

        await Assert.That(length).IsEqualTo(destination.Length);
        await Assert.That(actual).IsEqualTo(expected.Trim());
    }

    /// <summary>Rejects a declared extent that runs beyond the bytes present in the file.</summary>
    /// <param name="cancellationToken">Cancels fixture loading and extraction.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CopyPrimaryAv1_TruncatedPayload_DoesNotWriteOutput(CancellationToken cancellationToken)
    {
        var source = await File.ReadAllBytesAsync(FixturePath(FixtureName), cancellationToken);
        var destination = new byte[AvifImages.GetPrimaryAv1ByteCount(source, cancellationToken)];
        destination.AsSpan().Fill(NoWriteMarker);

        await Assert.That(() => AvifImages.CopyPrimaryAv1(source.AsSpan(..^1), destination, cancellationToken)).Throws<InvalidDataException>();
        await Assert.That(Array.TrueForAll(destination, static value => value == NoWriteMarker)).IsTrue();
    }

    /// <summary>Does not modify a destination that is too short for the complete item.</summary>
    /// <param name="cancellationToken">Cancels fixture loading and extraction.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CopyPrimaryAv1_ShortDestination_DoesNotWriteOutput(CancellationToken cancellationToken)
    {
        var source = await File.ReadAllBytesAsync(FixturePath(FixtureName), cancellationToken);
        var destination = new byte[AvifImages.GetPrimaryAv1ByteCount(source, cancellationToken) - 1];
        destination.AsSpan().Fill(NoWriteMarker);

        await Assert.That(() => AvifImages.CopyPrimaryAv1(source, destination, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(Array.TrueForAll(destination, static value => value == NoWriteMarker)).IsTrue();
    }

    /// <summary>Checks that parse and extraction honor cancellation before reading any boxes.</summary>
    /// <param name="cancellationToken">Cancels fixture loading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task PrimaryItemRead_Canceled_ThrowsOperationCanceled(CancellationToken cancellationToken)
    {
        var source = await File.ReadAllBytesAsync(FixturePath(FixtureName), cancellationToken);
        var canceled = new CancellationToken(canceled: true);

        await Assert.That(() => AvifImages.GetSize(source, canceled)).Throws<OperationCanceledException>();
        await Assert.That(() => AvifImages.CopyPrimaryAv1(source, [], canceled)).Throws<OperationCanceledException>();
    }

    /// <summary>Recognizes a file carrying AVIF only in the compatible brand list.</summary>
    /// <param name="cancellationToken">Cancels fixture loading and parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetSize_CompatibleBrand_ReturnsItemDimensions(CancellationToken cancellationToken)
    {
        var source = await File.ReadAllBytesAsync(FixturePath(FixtureName), cancellationToken);
        var majorBrand = source.AsSpan(sizeof(ulong), sizeof(uint));
        "mif1"u8.CopyTo(majorBrand);

        await Assert.That(ImageDecoders.GetSize(source, cancellationToken)).IsEqualTo(new(Width, Height));
    }

    /// <summary>Rejects a property container whose declared extended size overflows an end offset.</summary>
    /// <param name="cancellationToken">Cancels fixture loading and parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetSize_OverflowingBoxSize_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var source = await File.ReadAllBytesAsync(FixturePath(FixtureName), cancellationToken);
        var typeOffset = source.AsSpan().IndexOf("ipco"u8);
        BinaryPrimitives.WriteUInt32BigEndian(source.AsSpan(typeOffset - sizeof(uint)), 1);
        BinaryPrimitives.WriteInt64BigEndian(source.AsSpan(typeOffset + sizeof(uint)), long.MaxValue);

        await Assert.That(() => ImageDecoders.GetSize(source, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Uses the associated dimensions, then applies a crop before swapping axes.</summary>
    /// <param name="cancellationToken">Cancels metadata parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetSize_CroppedAndRotatedPrimaryItem_ReturnsDisplayDimensions(CancellationToken cancellationToken)
    {
        const int DisplayWidth = 12;
        const int DisplayHeight = 17;
        await Assert.That(ImageDecoders.GetSize(CreateItemContainer(), cancellationToken)).IsEqualTo(new(DisplayWidth, DisplayHeight));
    }

    /// <summary>Copies 64-bit item-data extents in the order declared by the location table.</summary>
    /// <param name="cancellationToken">Cancels extraction.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CopyPrimaryAv1_ReversedItemDataExtents_CopiesInDeclaredOrder(CancellationToken cancellationToken)
    {
        var source = CreateItemContainer();
        var expected = Convert.FromHexString("01020304");
        var destination = new byte[expected.Length];

        await Assert.That(AvifImages.CopyPrimaryAv1(source, destination, cancellationToken)).IsEqualTo(expected.Length);
        await Assert.That(destination.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks all truncations and seeded corruptions of a generated and an independently encoded file.</summary>
    /// <param name="cancellationToken">Cancels fixture loading and the fuzz passes.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task PrimaryItemRead_SeededCorruptions_RejectsOrReturnsBoundedResults(CancellationToken cancellationToken)
    {
        var independent = await File.ReadAllBytesAsync(FixturePath(FixtureName), cancellationToken);
        await Assert.That(Fuzz(independent, cancellationToken)).IsTrue();
        await Assert.That(Fuzz(CreateItemContainer(), cancellationToken)).IsTrue();
    }

    /// <summary>Compares all decoded RGBA pixels against the independent decoder's checksum.</summary>
    /// <param name="name">The monochrome AVIF fixture name.</param>
    /// <param name="cancellationToken">Cancels loading or decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(AverageFixture)]
    [Arguments(PaletteFixture)]
    public async Task Decode_MonochromeReducedStill_MatchesReferenceRedGreenBlueAlpha(string name, CancellationToken cancellationToken)
    {
        var path = FixturePath(name);
        var source = await File.ReadAllBytesAsync(path, cancellationToken);
        var expected = await File.ReadAllTextAsync($"{path}.sha256", cancellationToken);
        var size = ImageDecoders.GetSize(source, cancellationToken);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];

        await Assert.That(ImageDecoders.Decode(source, pixels, cancellationToken)).IsEqualTo(size);
        await Assert.That(Convert.ToHexString(SHA256.HashData(pixels))).IsEqualTo(expected.Trim());
    }

    /// <summary>Rejects the unsupported High profile without writing any pixels.</summary>
    /// <param name="cancellationToken">Cancels fixture loading or decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_HighProfile_DoesNotWritePixels(CancellationToken cancellationToken)
    {
        var source = await File.ReadAllBytesAsync(FixturePath(FixtureName), cancellationToken);
        var size = ImageDecoders.GetSize(source, cancellationToken);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        pixels.AsSpan().Fill(NoWriteMarker);

        await Assert.That(() => ImageDecoders.Decode(source, pixels, cancellationToken)).Throws<NotSupportedException>();
        await Assert.That(pixels.AsSpan().IndexOfAnyExcept(NoWriteMarker)).IsEqualTo(-1);
    }

    /// <summary>Checks the decoder against bounded truncations and deterministic bitstream mutations.</summary>
    /// <param name="name">The monochrome AVIF fixture name.</param>
    /// <param name="cancellationToken">Cancels the fuzz pass.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(AverageFixture)]
    [Arguments(PaletteFixture)]
    public async Task Decode_SeededCorruptions_RejectsOrWritesBoundedPixels(string name, CancellationToken cancellationToken)
    {
        var source = await File.ReadAllBytesAsync(FixturePath(name), cancellationToken);
        var size = ImageDecoders.GetSize(source, cancellationToken);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        var packet = new byte[AvifImages.GetPrimaryAv1ByteCount(source, cancellationToken)];
        _ = AvifImages.CopyPrimaryAv1(source, packet, cancellationToken);
        await Assert.That(FuzzBitstream(packet, size, pixels, cancellationToken)).IsTrue();
    }

    /// <summary>Mutates AV1 payload bytes directly without letting container rejection hide parser failures.</summary>
    /// <param name="packet">A valid compressed AV1 item from an independent encoder.</param>
    /// <param name="size">The dimensions declared by the matching AVIF file.</param>
    /// <param name="pixels">The reusable output buffer.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>True if all attempts preserve output bounds and reject without writing.</returns>
    private static bool FuzzBitstream(byte[] packet, ImageSize size, byte[] pixels, CancellationToken cancellationToken)
    {
        for (var length = 0; length < packet.Length; length++)
        {
            if (!DecodesSafely(packet.AsSpan(0, length), size, pixels, cancellationToken))
            {
                return false;
            }
        }

        var random = new SeededRandom(FuzzSeed);
        var mutated = new byte[packet.Length];
        for (var attempt = 0; attempt < FuzzAttempts; attempt++)
        {
            packet.AsSpan().CopyTo(mutated);
            mutated[random.Next(mutated.Length)] ^= (byte)random.Next(1, byte.MaxValue + 1);
            if (!DecodesSafely(mutated, size, pixels, cancellationToken))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Allows only documented failure types and requires a failed decode to leave the output unchanged.</summary>
    /// <param name="packet">A mutated or truncated AV1 item.</param>
    /// <param name="size">The untransformed dimensions from the original fixture.</param>
    /// <param name="pixels">The reusable, exact-size output buffer.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>True if the attempt succeeds or fails without modifying the output.</returns>
    private static bool DecodesSafely(ReadOnlySpan<byte> packet, ImageSize size, Span<byte> pixels, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        pixels.Fill(NoWriteMarker);
        try
        {
            var target = new Av1RasterTarget(size, size, size.Width);
            Av1StillImage.Decode(packet, in target, pixels, cancellationToken);
            return true;
        }
        catch (Exception error) when (error is InvalidDataException or NotSupportedException)
        {
            return pixels.IndexOfAnyExcept(NoWriteMarker) < 0;
        }
    }

    /// <summary>Checks every truncation and corrupts random fields with a fixed seed and no growing buffers.</summary>
    /// <param name="source">A complete seed input.</param>
    /// <param name="cancellationToken">Cancels the fuzz pass.</param>
    /// <returns>True if all attempts reject safely or produce bounded results.</returns>
    private static bool Fuzz(byte[] source, CancellationToken cancellationToken)
    {
        var mutated = new byte[source.Length];
        var destination = new byte[source.Length];
        for (var length = 0; length < source.Length; length++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!ReadsSafely(source.AsSpan(0, length), destination, cancellationToken))
            {
                return false;
            }
        }

        var random = new SeededRandom(FuzzSeed);
        for (var attempt = 0; attempt < FuzzAttempts; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            source.AsSpan().CopyTo(mutated);
            mutated[random.Next(mutated.Length)] ^= (byte)random.Next(1, byte.MaxValue + 1);
            if (!ReadsSafely(mutated, destination, cancellationToken))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Checks probe and extraction contracts, letting unexpected exception types fail the test.</summary>
    /// <param name="source">One mutated or truncated input.</param>
    /// <param name="destination">Reusable extraction scratch space.</param>
    /// <param name="cancellationToken">Cancels parsing or copying.</param>
    /// <returns>True if probe and extraction handle the input safely.</returns>
    private static bool ReadsSafely(ReadOnlySpan<byte> source, Span<byte> destination, CancellationToken cancellationToken) =>
        ReadsDimensionsSafely(source, cancellationToken) && ExtractsSafely(source, destination, cancellationToken);

    /// <summary>Checks that dimension probing rejects the file or returns positive bounds.</summary>
    /// <param name="source">One mutated or truncated input.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>True if the result obeys the dimension probe contract.</returns>
    private static bool ReadsDimensionsSafely(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        try
        {
            var dimensions = AvifImages.GetSize(source, cancellationToken);
            return dimensions.Width > 0 && dimensions.Height > 0;
        }
        catch (Exception error) when (error is InvalidDataException or NotSupportedException)
        {
            return true;
        }
    }

    /// <summary>Checks that extraction rejects malformed layouts without writing past the destination.</summary>
    /// <param name="source">One mutated or truncated input.</param>
    /// <param name="destination">Reusable extraction scratch space.</param>
    /// <param name="cancellationToken">Cancels parsing or copying.</param>
    /// <returns>True if the result obeys the compressed byte extraction contract.</returns>
    private static bool ExtractsSafely(ReadOnlySpan<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        try
        {
            var length = AvifImages.GetPrimaryAv1ByteCount(source, cancellationToken);
            if (length > destination.Length)
            {
                return true;
            }

            destination.Fill(NoWriteMarker);
            var written = AvifImages.CopyPrimaryAv1(source, destination, cancellationToken);
            return length > 0 && written == length && destination[written..].IndexOfAnyExcept(NoWriteMarker) < 0;
        }
        catch (Exception error) when (error is InvalidDataException or NotSupportedException)
        {
            return true;
        }
    }

    /// <summary>Creates a synthetic box hierarchy with wide IDs, transforms and noncontiguous item data.</summary>
    /// <returns>The encoded container.</returns>
    private static byte[] CreateItemContainer() => Convert.FromHexString(
        "0000001466747970617669660000000061766966" // ftyp
        + "000001186D65746100000000" // meta
        + "000000107069746D0100000000010001" // pitm version 1
        + "0000002769696E66010000000000000100000017696E6665030000000001000100006176303100" // iinf and infe
        + "00000044696C6F6302000000888000000001000100010001000000000000000000010002" // iloc version 2, idat method
        + "0000000000000002000000000000000200000000000000000000000000000002" // ordered offset/length pairs
        + "0000008469707270000000616970636F" // iprp and ipco
        + "0000001469737065000000000000007700000077" // ispe, unused by the primary item
        + "000000146973706500000000000000120000000E" // ispe, associated with the primary item
        + "00000028636C617000000011000000010000000C00000001FFFFFFFF00000002FFFFFFFF00000001" // clap
        + "0000000969726F7401" // irot
        + "0000001B69706D6101000001000000010001000103800280038004" // ipma version 1, 16-bit indices
        + "0000000D69646174AA03040102"); // idat

    /// <summary>Finds an independent encoder fixture in the test output.</summary>
    /// <param name="name">The fixture file name.</param>
    /// <returns>The absolute path to the fixture.</returns>
    private static string FixturePath(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);
}
