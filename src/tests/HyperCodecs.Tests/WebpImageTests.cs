// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Security.Cryptography;
using HyperCodecs.Images;
using HyperCodecs.Images.Webp;

namespace HyperCodecs.Tests;

/// <summary>Checks WebP decoding against files and pixels produced by libwebp through ImageMagick.</summary>
public class WebpImageTests
{
    /// <summary>The width of the reference images.</summary>
    private const int Width = 257;

    /// <summary>The height of the reference images.</summary>
    private const int Height = 193;

    /// <summary>The width of the unfiltered VP8 fixture.</summary>
    private const int Vp8Width = 32;

    /// <summary>The height of the unfiltered VP8 fixture.</summary>
    private const int Vp8Height = 24;

    /// <summary>The name of the lossless WebP fixture.</summary>
    private const string Lossless = "image-webp-lossless.webp";

    /// <summary>The name of the independently encoded unfiltered VP8 fixture.</summary>
    private const string Unfiltered = "image-webp-vp8-unfiltered.webp";

    /// <summary>The size of the RIFF form header.</summary>
    private const int FormHeaderBytes = 12;

    /// <summary>The size of a RIFF chunk header.</summary>
    private const int ChunkHeaderBytes = 8;

    /// <summary>The size of the VP8L signature and packed canvas header.</summary>
    private const int LosslessHeaderBytes = 5;

    /// <summary>The maximum number of mutated payloads to try.</summary>
    private const int MutationCount = 128;

    /// <summary>The number of bits in one byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The seed for selecting reproducible bit positions.</summary>
    private const int MutationSeed = 0x159482BD;

    /// <summary>Compares the packed RGBA result with the independently decoded frame.</summary>
    /// <param name="fileName">The encoded fixture.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(Lossless)]
    [Arguments("image-webp-animated.webp")]
    public async Task DecodeMatchesReference(string fileName)
    {
        var token = CancellationToken.None;
        var path = Fixture(fileName);
        var data = await File.ReadAllBytesAsync(path, token);
        var reference = await File.ReadAllTextAsync($"{path}.sha256", token);
        var size = ImageDecoders.GetSize(data, token);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount + 1];
        pixels[^1] = byte.MaxValue;

        var decoded = ImageDecoders.Decode(data, pixels, token);
        var actual = SHA256.HashData(pixels.AsSpan(0, size.RedGreenBlueAlphaByteCount));

        await Assert.That(size).IsEqualTo(new(Width, Height));
        await Assert.That(decoded).IsEqualTo(size);
        await Assert.That(Convert.ToHexString(actual)).IsEqualTo(reference.Trim());
        await Assert.That(pixels[^1]).IsEqualTo(byte.MaxValue);
    }

    /// <summary>Reads VP8 dimensions independently of the supported decode profile.</summary>
    /// <param name="fileName">The independently encoded VP8 fixture.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments("image-webp-lossy.webp")]
    [Arguments("image-webp-opaque.webp")]
    public async Task ReadsLossyHeader(string fileName)
    {
        var token = CancellationToken.None;
        var data = await File.ReadAllBytesAsync(Fixture(fileName), token);
        var size = ImageDecoders.GetSize(data, token);
        await Assert.That(size).IsEqualTo(new(Width, Height));
    }

    /// <summary>Reconstructs an unfiltered VP8 keyframe against libwebp's RGBA output.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task DecodesUnfilteredVp8()
    {
        var token = CancellationToken.None;
        var data = await File.ReadAllBytesAsync(Fixture(Unfiltered), token);
        var reference = await File.ReadAllBytesAsync(Fixture("image-webp-vp8-unfiltered.rgba"), token);
        var size = new ImageSize(Vp8Width, Vp8Height);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        var decoded = ImageDecoders.Decode(data, output, token);
        await Assert.That(decoded).IsEqualTo(size);
        await Assert.That(reference.Length).IsEqualTo(output.Length);

        // The two BT.601 conversions round at different fixed-point precisions.
        var maximum = 0;
        for (var index = 0; index < output.Length; index++)
        {
            maximum = Math.Max(maximum, Math.Abs(reference[index] - output[index]));
        }

        await Assert.That(maximum <= 1).IsTrue();
    }

    /// <summary>Rejects a VP8 coding mode outside the supported keyframe profile.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task RejectsUnsupportedVp8Profile()
    {
        var token = CancellationToken.None;
        var data = await File.ReadAllBytesAsync(Fixture("image-webp-lossy.webp"), token);
        var size = ImageDecoders.GetSize(data, token);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(() => ImageDecoders.Decode(data, output, token)).Throws<NotSupportedException>();
    }

    /// <summary>Checks RFC 9649 separate alpha on an independently encoded VP8 colour frame.</summary>
    /// <param name="compressed">Whether ALPH uses the headerless VP8L stream.</param>
    /// <param name="cancellationToken">Cancels reading and decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DecodeVp8Alpha_PreservesColourAndAppliesOpacity(bool compressed, CancellationToken cancellationToken)
    {
        const byte Opacity = 0xAD;
        var source = await File.ReadAllBytesAsync(Fixture(Unfiltered), cancellationToken).ConfigureAwait(false);
        var dimensions = new ImageSize(Vp8Width, Vp8Height);
        var redGreenBlueAlpha = new byte[dimensions.RedGreenBlueAlphaByteCount];
        _ = ImageDecoders.Decode(source, redGreenBlueAlpha, cancellationToken);
        var payload = compressed ? new byte[] { 1, 0x68, 0x6B, 0x44, 0x04 } : new byte[(Vp8Width * Vp8Height) + 1];
        if (!compressed)
        {
            payload.AsSpan(1).Fill(Opacity);
        }

        var withAlpha = WithSeparateAlpha(source, payload);
        var frame = ImageDecoders.Load(withAlpha, cancellationToken);
        for (var offset = ImageSize.PixelBytes - 1; offset < redGreenBlueAlpha.Length; offset += ImageSize.PixelBytes)
        {
            redGreenBlueAlpha[offset] = Opacity;
        }

        await Assert.That(frame.Size).IsEqualTo(dimensions);
        await Assert.That(frame.Pixels.Span.SequenceEqual(redGreenBlueAlpha)).IsTrue();
    }

    /// <summary>Compares a compressed transparency plane to an independent libwebp decode.</summary>
    /// <param name="cancellationToken">Cancels reading and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeAlpha_IndependentlyEncodedPlane_MatchesEverySample(CancellationToken cancellationToken)
    {
        const string ExpectedSha256 = "8E0D7D0A5A1E477377A5134F83951DEFE311B97A94B12E3B63528442BCC18C32";
        var data = await File.ReadAllBytesAsync(Fixture("image-webp-lossy.webp"), cancellationToken).ConfigureAwait(false);
        var layout = WebpContainer.Read(data, cancellationToken);
        var output = new byte[layout.Size.RedGreenBlueAlphaByteCount];
        WebpAlpha.Decode(layout.Alpha.Payload(data), layout.Size, output, cancellationToken);
        var alpha = new byte[layout.Size.Width * layout.Size.Height];
        for (var index = 0; index < alpha.Length; index++)
        {
            alpha[index] = output[((index + 1) * ImageSize.PixelBytes) - 1];
        }

        await Assert.That(Convert.ToHexString(SHA256.HashData(alpha))).IsEqualTo(ExpectedSha256);
    }

    /// <summary>Rejects a truncated RIFF chunk rather than consuming out-of-range data.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task RejectsTruncatedFile()
    {
        var token = CancellationToken.None;
        var data = await File.ReadAllBytesAsync(Fixture(Lossless), token);
        var length = new ImageSize(Width, Height).RedGreenBlueAlphaByteCount;
        var output = new byte[length];
        await Assert.That(() => ImageDecoders.GetSize(data.AsSpan(0, data.Length - 1), token)).Throws<InvalidDataException>();
        await Assert.That(() => ImageDecoders.Decode(data.AsMemory(0, data.Length - 1), output, token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects an incomplete VP8L bitstream with valid chunk framing and dimensions.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task RejectsMissingLosslessPixels()
    {
        var token = CancellationToken.None;
        var source = await File.ReadAllBytesAsync(Fixture(Lossless), token);
        const int headerLength = FormHeaderBytes + ChunkHeaderBytes + LosslessHeaderBytes;
        var data = new byte[headerLength + 1];
        source.AsSpan(0, headerLength).CopyTo(data);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(sizeof(uint)), data.Length - ChunkHeaderBytes);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(FormHeaderBytes + sizeof(uint)), LosslessHeaderBytes);
        var size = ImageDecoders.GetSize(data, token);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(() => ImageDecoders.Decode(data, output, token)).Throws<InvalidDataException>();
    }

    /// <summary>Checks nearby malformed entropy streams without mutating the declared buffer dimensions.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task HandlesDeterministicBitstreamMutations()
    {
        var token = CancellationToken.None;
        var data = await File.ReadAllBytesAsync(Fixture(Lossless), token);
        var size = ImageDecoders.GetSize(data, token);
        var output = new byte[size.RedGreenBlueAlphaByteCount + 1];
        output[^1] = byte.MaxValue;
        var random = new SeededRandom(MutationSeed);
        var rejected = 0;
        for (var mutation = 0; mutation < MutationCount; mutation++)
        {
            var position = random.Next(FormHeaderBytes + ChunkHeaderBytes + LosslessHeaderBytes, data.Length - 1);
            var difference = (byte)(1 << random.Next(ByteBits));
            data[position] ^= difference;
            try
            {
                var decoded = ImageDecoders.Decode(data, output, token);
                await Assert.That(decoded).IsEqualTo(size);
            }
            catch (InvalidDataException)
            {
                rejected++;
            }

            data[position] ^= difference;
        }

        await Assert.That(rejected > 0).IsTrue();
        await Assert.That(output[^1]).IsEqualTo(byte.MaxValue);
    }

    /// <summary>Rejects a destination that is one byte too short.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task RejectsShortDestination()
    {
        var token = CancellationToken.None;
        var data = await File.ReadAllBytesAsync(Fixture(Lossless), token);
        var size = ImageDecoders.GetSize(data, token);
        var output = new byte[size.RedGreenBlueAlphaByteCount - 1];
        await Assert.That(() => ImageDecoders.Decode(data, output, token)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Propagates cancellation through the public image reader.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task PropagatesCancellation()
    {
        var data = await File.ReadAllBytesAsync(Fixture(Lossless), CancellationToken.None);
        var token = new CancellationToken(canceled: true);
        await Assert.That(() => ImageDecoders.GetSize(data, token)).Throws<OperationCanceledException>();
        await Assert.That(() => ImageDecoders.Decode(data, [], token)).Throws<OperationCanceledException>();
    }

    /// <summary>Finds a fixture alongside the test assembly.</summary>
    /// <param name="fileName">The fixture file name.</param>
    /// <returns>The fixture path.</returns>
    private static string Fixture(string fileName) => Path.Combine(AppContext.BaseDirectory, "Fixtures", fileName);

    /// <summary>Wraps the existing lossy image chunk in a VP8X container with preceding ALPH.</summary>
    /// <param name="source">The short RIFF form with a single VP8 chunk.</param>
    /// <param name="alpha">The separate ALPH payload.</param>
    /// <returns>The complete extended WebP file.</returns>
    private static byte[] WithSeparateAlpha(ReadOnlySpan<byte> source, ReadOnlySpan<byte> alpha)
    {
        const int ExtendedPayloadBytes = 10;
        const int AlphaFlag = 0x10;
        const int WidthField = 4;
        const int HeightField = 7;
        const int ExtendedChunkBytes = ChunkHeaderBytes + ExtendedPayloadBytes;
        var alphaChunkBytes = ChunkHeaderBytes + alpha.Length + (alpha.Length & 1);
        var data = new byte[source.Length + ExtendedChunkBytes + alphaChunkBytes];
        source[..FormHeaderBytes].CopyTo(data);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(sizeof(uint)), data.Length - ChunkHeaderBytes);
        var extended = data.AsSpan(FormHeaderBytes, ExtendedChunkBytes);
        BinaryPrimitives.WriteUInt32LittleEndian(extended, WebpChunk.Extended);
        BinaryPrimitives.WriteInt32LittleEndian(extended[sizeof(uint)..], ExtendedPayloadBytes);
        extended[ChunkHeaderBytes] = AlphaFlag;
        extended[ChunkHeaderBytes + WidthField] = Vp8Width - 1;
        extended[ChunkHeaderBytes + HeightField] = Vp8Height - 1;
        var alphaChunk = data.AsSpan(FormHeaderBytes + ExtendedChunkBytes, alphaChunkBytes);
        BinaryPrimitives.WriteUInt32LittleEndian(alphaChunk, WebpChunk.Alpha);
        BinaryPrimitives.WriteInt32LittleEndian(alphaChunk[sizeof(uint)..], alpha.Length);
        alpha.CopyTo(alphaChunk[ChunkHeaderBytes..]);
        source[FormHeaderBytes..].CopyTo(data.AsSpan(FormHeaderBytes + ExtendedChunkBytes + alphaChunkBytes));
        return data;
    }
}
