// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Security.Cryptography;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks JPEG 2000 decoding against independent OpenJPEG output.</summary>
public sealed class Jpeg2000Tests
{
    /// <summary>The grayscale gradient stored in a JP2 file.</summary>
    private const string Jp2 = "image-jpeg2000.jp2";

    /// <summary>The grayscale gradient stored as a raw codestream.</summary>
    private const string J2k = "image-jpeg2000.j2k";

    /// <summary>The JP2 test image with an explicit straight opacity channel.</summary>
    private const string Alpha = "image-jpeg2000-alpha.jp2";

    /// <summary>A midpoint-gray JP2 file with no significant coefficients.</summary>
    private const string Flat = "image-jpeg2000-flat.jp2";

    /// <summary>A grayscale JP2 file with two reversible decompositions.</summary>
    private const string Wave = "image-jpeg2000-wave.jp2";

    /// <summary>A three-component JP2 file with two reversible decompositions.</summary>
    private const string Color = "image-jpeg2000-color.jp2";

    /// <summary>The width of the original gradient.</summary>
    private const int Width = 57;

    /// <summary>The height of the original gradient.</summary>
    private const int Height = 43;

    /// <summary>The width of the constant-gray image.</summary>
    private const int FlatWidth = 19;

    /// <summary>The height of the constant-gray image.</summary>
    private const int FlatHeight = 11;

    /// <summary>The width of the decomposed grayscale fixture.</summary>
    private const int WaveWidth = 83;

    /// <summary>The height of the decomposed grayscale fixture.</summary>
    private const int WaveHeight = 73;

    /// <summary>The width of the RGB image.</summary>
    private const int ColorWidth = 63;

    /// <summary>The height of the RGB image.</summary>
    private const int ColorHeight = 55;

    /// <summary>The width of the independent straight-opacity fixture.</summary>
    private const int AlphaWidth = 43;

    /// <summary>The height of the independent straight-opacity fixture.</summary>
    private const int AlphaHeight = 37;

    /// <summary>The supported grid that exercises pooled packet and tag-tree storage.</summary>
    private const int LargeGrid = 17;

    /// <summary>Checks dimensions, all RGBA bytes, and the byte past the output.</summary>
    /// <param name="name">The OpenJPEG fixture.</param>
    /// <param name="width">The expected width.</param>
    /// <param name="height">The expected height.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Jp2, Width, Height)]
    [Arguments(J2k, Width, Height)]
    [Arguments(Flat, FlatWidth, FlatHeight)]
    [Arguments(Wave, WaveWidth, WaveHeight)]
    [Arguments(Color, ColorWidth, ColorHeight)]
    [Arguments(Alpha, AlphaWidth, AlphaHeight)]
    public async Task LosslessPixelsMatchOpenJpeg(string name, int width, int height)
    {
        const byte Tail = 0xA5;
        var token = CancellationToken.None;
        var path = Fixture(name);
        var source = await File.ReadAllBytesAsync(path, token);
        var checksum = await File.ReadAllTextAsync($"{path}.sha256", token);
        var expected = new ImageSize(width, height);
        var length = expected.RedGreenBlueAlphaByteCount;
        var output = new byte[length + 1];
        output[^1] = Tail;

        await Assert.That(ImageDecoders.GetSize(source, token)).IsEqualTo(expected);
        await Assert.That(ImageDecoders.Decode(source, output, token)).IsEqualTo(expected);
        await Assert.That(Convert.ToHexString(SHA256.HashData(output.AsSpan(0, length)))).IsEqualTo(checksum.Trim());
        await Assert.That(output[^1]).IsEqualTo(Tail);
    }

    /// <summary>Validates nested tag paths, empty blocks and a clipped contributing block through the public decoder.</summary>
    /// <param name="columns">The number of code-block columns.</param>
    /// <param name="rows">The number of code-block rows.</param>
    /// <param name="cancellationToken">Cancels reading and verifying both pictures.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x02, 0x02)]
    [Arguments(0x03, 0x05)]
    [Arguments(LargeGrid, 0x09)]
    public async Task DecodeMultiBlockTile_PreservesTheIncludedEdgeBlock(int columns, int rows, CancellationToken cancellationToken)
    {
        const byte Guard = 0xA5;
        var source = await File.ReadAllBytesAsync(Fixture(J2k), cancellationToken).ConfigureAwait(false);
        var block = ImageDecoders.Load(source, cancellationToken);
        var encoded = Jpeg2000MultiBlockInput.Build(source, new(columns, rows), cancellationToken);
        var pixels = new byte[encoded.Size.RedGreenBlueAlphaByteCount + 1];
        pixels[^1] = Guard;

        await Assert.That(ImageDecoders.Decode(encoded.Data, pixels, cancellationToken)).IsEqualTo(encoded.Size);
        await Assert.That(MatchesTile(pixels, encoded, block, cancellationToken)).IsTrue();
        await Assert.That(pixels[^1]).IsEqualTo(Guard);
    }

    /// <summary>Mutates packet header bits in a multi-block tile and checks the destination boundary.</summary>
    /// <param name="cancellationToken">Cancels generation and parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task MultiBlockPacketMutations_StayWithinTheTile(CancellationToken cancellationToken)
    {
        const string Seed = "0N0XIzNsQ0O2";
        const int Count = 96;
        const int PacketPrefixBytes = 24;
        const int Rows = 5;
        const int Columns = 9;
        const byte Guard = 0xB4;
        var source = await File.ReadAllBytesAsync(Fixture(J2k), cancellationToken).ConfigureAwait(false);
        var sample = Jpeg2000MultiBlockInput.Build(source, new(Columns, Rows), cancellationToken);
        var output = new byte[sample.Size.RedGreenBlueAlphaByteCount + 1];
        output[^1] = Guard;
        Gen.Select(
            Gen.Int[sample.PacketOffset, sample.PacketOffset + PacketPrefixBytes - 1],
            Gen.Byte[1, byte.MaxValue],
            static (offset, mask) => new Mutation(offset, mask))
            .Sample(
                mutation =>
                {
                    sample.Data[mutation.Offset] ^= mutation.Mask;
                    try
                    {
                        CheckMutation(sample.Data, output, cancellationToken);
                        return output[^1] == Guard;
                    }
                    finally
                    {
                        sample.Data[mutation.Offset] ^= mutation.Mask;
                    }
                },
                seed: Seed,
                iter: Count,
                threads: 1);
        await Assert.That(output[^1]).IsEqualTo(Guard);
    }

    /// <summary>Rejects a JP2 signature with no image header.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RejectsIncompleteHeader()
    {
        byte[] signature = [0x00, 0x00, 0x00, 0x0C, 0x6A, 0x50, 0x20, 0x20, 0x0D, 0x0A, 0x87, 0x0A];
        await Assert.That(() => ImageDecoders.GetSize(signature, CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a destination too small for the dimensions in the codestream.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RejectsShortDestination()
    {
        var token = CancellationToken.None;
        var source = await File.ReadAllBytesAsync(Fixture(J2k), token);
        var size = new ImageSize(Width, Height);
        var destination = new byte[size.RedGreenBlueAlphaByteCount - 1];
        await Assert.That(() => ImageDecoders.Decode(source, destination, token)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Checks the reversible component transform across an intrinsic vector and its scalar remainder.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReversibleComponentTransformMatchesAnnexG()
    {
        const int Pixels = 5;
        const int Components = 3;
        const int Luminance = -30;
        const int BlueDifference = -78;
        const int RedDifference = 109;
        var planes = new int[Pixels * Components];
        planes.AsSpan(0, Pixels).Fill(Luminance);
        planes.AsSpan(Pixels, Pixels).Fill(BlueDifference);
        planes.AsSpan(Pixels + Pixels).Fill(RedDifference);
        var output = new byte[new ImageSize(Pixels, 1).RedGreenBlueAlphaByteCount];
        Jpeg2000Pixels.PackTile(planes, new(Pixels, 1), true, output, Pixels, CancellationToken.None);
        await Assert.That(output.AsSpan().SequenceEqual<byte>(
            [0xC8, 0x5B, 0x0D, 0xFF, 0xC8, 0x5B, 0x0D, 0xFF, 0xC8, 0x5B, 0x0D, 0xFF, 0xC8, 0x5B, 0x0D, 0xFF, 0xC8, 0x5B, 0x0D, 0xFF])).IsTrue();
    }

    /// <summary>Mutates and truncates real JPEG 2000 images with bounded inputs and a reused output buffer.</summary>
    /// <param name="name">The input fixture.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Jp2)]
    [Arguments(J2k)]
    [Arguments(Wave)]
    [Arguments(Color)]
    [Arguments(Alpha)]
    public async Task BoundedDeterministicMutations(string name)
    {
        const int Cases = 96;
        const int ByteBits = 8;
        const int Side = 128;
        var token = CancellationToken.None;
        var source = await File.ReadAllBytesAsync(Fixture(name), token);
        var output = new byte[new ImageSize(Side, Side).RedGreenBlueAlphaByteCount + 1];
        var input = source.ToArray();
        for (var index = 0; index < Cases; index++)
        {
            var offset = index * (source.Length - 1) / (Cases - 1);
            input[offset] ^= (byte)(1 << (index % ByteBits));
            CheckMutation(input, output, token);
            input[offset] = source[offset];
            CheckMutation(input.AsMemory(0, offset), output, token);
        }

        await Assert.That(output[^1]).IsEqualTo((byte)0);
    }

    /// <summary>Accepts valid mutations and handles only the decoder's documented input failures.</summary>
    /// <param name="input">The altered bytes.</param>
    /// <param name="output">The fixed-size output buffer.</param>
    /// <param name="token">Cancels the operation.</param>
    private static void CheckMutation(ReadOnlyMemory<byte> input, byte[] output, CancellationToken token)
    {
        try
        {
            var size = ImageDecoders.GetSize(input.Span, token);
            if (size.RedGreenBlueAlphaByteCount < output.Length)
            {
                _ = ImageDecoders.Decode(input, output, token);
            }
        }
        catch (Exception exception) when (exception is InvalidDataException or NotSupportedException)
        {
            // A mutation can destroy the signature or encode an unsupported profile.
        }
    }

    /// <summary>Checks every untouched and decoded pixel in the expanded tile.</summary>
    /// <param name="pixels">The decoded tile.</param>
    /// <param name="encoded">The position of the sole contributing block.</param>
    /// <param name="block">The independently checked block in its original dimensions.</param>
    /// <param name="cancellationToken">Cancels verification between rows.</param>
    /// <returns>Whether all pixels match the expected placement.</returns>
    private static bool MatchesTile(ReadOnlySpan<byte> pixels, Jpeg2000MultiBlockInputSample encoded, RedGreenBlueAlphaImage block, CancellationToken cancellationToken)
    {
        const uint MidGray = 0xFF808080U;
        var stride = encoded.Size.Width * ImageSize.PixelBytes;
        var blockStride = block.Size.Width * ImageSize.PixelBytes;
        var blockStart = encoded.X * ImageSize.PixelBytes;
        for (var y = 0; y < encoded.Size.Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = pixels.Slice(y * stride, stride);
            var gray = y < encoded.Y ? row : row[..blockStart];
            for (var offset = 0; offset < gray.Length; offset += ImageSize.PixelBytes)
            {
                if (BinaryPrimitives.ReadUInt32LittleEndian(gray[offset..]) != MidGray)
                {
                    return false;
                }
            }

            if (y >= encoded.Y && !row[blockStart..].SequenceEqual(block.Pixels.Span.Slice((y - encoded.Y) * blockStride, blockStride)))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Finds an image fixture alongside the test assembly.</summary>
    /// <param name="name">The fixture file name.</param>
    /// <returns>The input path.</returns>
    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    /// <summary>The byte position and the bits to flip.</summary>
    /// <param name="Offset">The packet byte position.</param>
    /// <param name="Mask">The bits to toggle.</param>
    private readonly record struct Mutation(int Offset, byte Mask);
}
