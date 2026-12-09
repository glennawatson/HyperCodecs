// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Security.Cryptography;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks JPEG XL stills against the libjxl reference decoder.</summary>
public sealed class JpegXlImageTests
{
    /// <summary>The common fixture width.</summary>
    private const int Width = 37;

    /// <summary>The common fixture height.</summary>
    private const int Height = 25;

    /// <summary>The lossless RGB fixture with straight alpha.</summary>
    private const string AlphaFile = "alpha.jxl";

    /// <summary>Checks that lossless Modular samples are unchanged.</summary>
    /// <param name="name">The fixture name suffix.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(AlphaFile)]
    [Arguments("gray.jxl")]
    public async Task Decode_Modular_MatchesReference(string name, CancellationToken cancellationToken)
    {
        var path = Fixture(name);
        var source = await File.ReadAllBytesAsync(path, cancellationToken);
        var reference = await File.ReadAllTextAsync($"{path}.sha256", cancellationToken);
        var size = ImageDecoders.GetSize(source, cancellationToken);
        await Assert.That(size).IsEqualTo(new(Width, Height));
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        var decoded = ImageDecoders.Decode(source, pixels, cancellationToken);
        await Assert.That(decoded).IsEqualTo(size);
        await Assert.That(Convert.ToHexString(SHA256.HashData(pixels))).IsEqualTo(reference.Trim());
    }

    /// <summary>Checks that the boxed and split codestreams preserve the same samples.</summary>
    /// <param name="split">Whether to store the codestream across partial boxes.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Decode_BoxedModular_MatchesReference(bool split, CancellationToken cancellationToken)
    {
        var path = Fixture(AlphaFile);
        var codestream = await File.ReadAllBytesAsync(path, cancellationToken);
        var reference = await File.ReadAllTextAsync($"{path}.sha256", cancellationToken);
        var source = Wrap(codestream, split);
        var size = new ImageSize(Width, Height);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        var actualSize = ImageDecoders.GetSize(source, cancellationToken);
        var decodedSize = ImageDecoders.Decode(source, pixels, cancellationToken);
        await Assert.That(actualSize).IsEqualTo(size);
        await Assert.That(decodedSize).IsEqualTo(size);
        await Assert.That(Convert.ToHexString(SHA256.HashData(pixels))).IsEqualTo(reference.Trim());
    }

    /// <summary>Reads VarDCT dimensions without claiming to decode VarDCT pixels.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_VariableDiscreteCosineTransform_ReportsUnsupported(CancellationToken cancellationToken)
    {
        var source = await File.ReadAllBytesAsync(Fixture("vardct.jxl"), cancellationToken);
        var size = new ImageSize(Width, Height);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        var actualSize = ImageDecoders.GetSize(source, cancellationToken);
        await Assert.That(actualSize).IsEqualTo(size);
        await Assert.That(() => ImageDecoders.Decode(source, pixels, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects a complete signature without a codestream header.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetSize_MissingHeader_ThrowsInvalidData()
    {
        byte[] source = [0xFF, 0x0A];
        await Assert.That(() => ImageDecoders.GetSize(source, CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects an incomplete frame without publishing any output.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_TruncatedFrame_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var source = await File.ReadAllBytesAsync(Fixture(AlphaFile), cancellationToken);
        var size = new ImageSize(Width, Height);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        var truncated = source.AsMemory(0, source.Length / sizeof(ushort));
        await Assert.That(() => ImageDecoders.Decode(truncated, pixels, cancellationToken)).Throws<InvalidDataException>();
        await Assert.That(pixels.AsSpan().ContainsAnyExcept((byte)0)).IsFalse();
    }

    /// <summary>Rejects a destination too small to hold the image.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_ShortBuffer_ThrowsArgumentException(CancellationToken cancellationToken)
    {
        var source = await File.ReadAllBytesAsync(Fixture(AlphaFile), cancellationToken);
        var size = new ImageSize(Width, Height);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount - 1];
        await Assert.That(() => ImageDecoders.Decode(source, pixels, cancellationToken)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Checks deterministic single-bit mutations over the complete compressed image.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_SingleBitMutations_ReportsOnlyExpectedFailures(CancellationToken cancellationToken)
    {
        const int Trials = 64;
        const int Seed = 347;
        const int ByteBits = 8;
        var source = await File.ReadAllBytesAsync(Fixture(AlphaFile), cancellationToken);
        var size = new ImageSize(Width, Height);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        var random = new SeededRandom(Seed);
        for (var trial = 0; trial < Trials; trial++)
        {
            var offset = random.Next(source.Length);
            var mask = (byte)(1 << random.Next(ByteBits));
            source[offset] ^= mask;
            try
            {
                if (ImageDecoders.GetSize(source, cancellationToken) == size)
                {
                    var decoded = ImageDecoders.Decode(source, output, cancellationToken);
                    await Assert.That(decoded).IsEqualTo(size);
                }
            }
            catch (Exception error) when (error is InvalidDataException or NotSupportedException)
            {
                // A corrupted image may be invalid or appear to use a coding tool outside the supported subset.
            }
            finally
            {
                source[offset] ^= mask;
            }
        }
    }

    /// <summary>Finds a fixture beside the test assembly.</summary>
    /// <param name="suffix">The fixture name suffix.</param>
    /// <returns>The fixture path.</returns>
    private static string Fixture(string suffix) => Path.Combine(AppContext.BaseDirectory, "Fixtures", $"image-jpeg-xl-{suffix}");

    /// <summary>Wraps a bare codestream in either full or partial codestream boxes.</summary>
    /// <param name="codestream">The encoded image.</param>
    /// <param name="split">Whether to split the codestream.</param>
    /// <returns>The JPEG XL file bytes.</returns>
    private static byte[] Wrap(ReadOnlySpan<byte> codestream, bool split)
    {
        using var output = new MemoryStream();
        byte[] signature = [0x0D, 0x0A, 0x87, 0x0A];
        WriteBox(output, "JXL "u8, signature);
        WriteBox(output, "ftyp"u8, "jxl \0\0\0\0jxl "u8);
        if (!split)
        {
            WriteBox(output, "jxlc"u8, codestream);
            return output.ToArray();
        }

        const uint LastPart = 0x80000001;
        const int FreeLength = 80;
        WriteBox(output, "jxlp"u8, [0, 0, 0, 0, codestream[0]]);
        WriteBox(output, "free"u8, new byte[FreeLength]);
        var finalPart = new byte[sizeof(uint) + codestream.Length - 1];
        BinaryPrimitives.WriteUInt32BigEndian(finalPart, LastPart);
        codestream[1..].CopyTo(finalPart.AsSpan(sizeof(uint)));
        WriteBox(output, "jxlp"u8, finalPart);
        return output.ToArray();
    }

    /// <summary>Writes a big-endian JPEG XL file box.</summary>
    /// <param name="destination">The JPEG XL test file.</param>
    /// <param name="type">The four-byte box type.</param>
    /// <param name="payload">The box contents.</param>
    private static void WriteBox(Stream destination, ReadOnlySpan<byte> type, ReadOnlySpan<byte> payload)
    {
        Span<byte> header = stackalloc byte[sizeof(ulong)];
        BinaryPrimitives.WriteUInt32BigEndian(header, (uint)(header.Length + payload.Length));
        type.CopyTo(header[sizeof(uint)..]);
        destination.Write(header);
        destination.Write(payload);
    }
}
