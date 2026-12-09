// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

#if WINDOWS
using System.Buffers;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Platform.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks the optional Windows imaging path against the independent managed path.</summary>
public sealed class WicImageCodecsTests
{
    /// <summary>The synthetic raster's width, in pixels.</summary>
    private const int Width = 3;

    /// <summary>The synthetic raster's height, in pixels.</summary>
    private const int Height = 2;

    /// <summary>The guard byte that must remain untouched past the final decoded pixel.</summary>
    private const byte Guard = 0xEB;

    /// <summary>The dimensions of the small unequal-channel reference raster.</summary>
    private static readonly ImageSize Size = new(Width, Height);

    /// <summary>Gets the exact top-down, straight RGBA pixels, including partial and zero opacity.</summary>
    private static ReadOnlySpan<byte> Reference =>
        [0x01, 0x16, 0x02, 0xFF, 0xA0, 0x1A, 0xEA, 0x80, 0x00, 0x00, 0x00, 0x00,
         0x3A, 0xAA, 0xEF, 0xFF, 0x17, 0x43, 0x08, 0xAA, 0xA8, 0x4F, 0xFF, 0xFF];

    /// <summary>Checks the first frame dimensions and unpadded RGBA pixels from independently constructed files.</summary>
    /// <param name="format">The managed encoder used to construct the input.</param>
    /// <param name="cancellationToken">Cancels encoding and native decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(ImageFileFormat.Png)]
    [Arguments(ImageFileFormat.Tiff)]
    public async Task TryDecode_ManagedLosslessFrame_CopiesOnlyStraightRgba(ImageFileFormat format, CancellationToken cancellationToken)
    {
        var input = MakeInput(format, cancellationToken);
        var identified = PlatformImageCodecs.TryGetSize(input, out var size, out var reason, cancellationToken);
        RequireCodec(reason);
        await Assert.That(identified).IsTrue();
        await Assert.That(size).IsEqualTo(Size);

        var pixels = new byte[size.RedGreenBlueAlphaByteCount + 1];
        pixels[^1] = Guard;
        var decoded = PlatformImageCodecs.TryDecode(input, pixels, out var decodedSize, out reason, cancellationToken);
        RequireCodec(reason);
        await Assert.That(decoded).IsTrue();
        await Assert.That(decodedSize).IsEqualTo(Size);
        await Assert.That(pixels.AsSpan(0, size.RedGreenBlueAlphaByteCount).SequenceEqual(Reference)).IsTrue();
        await Assert.That(pixels[^1]).IsEqualTo(Guard);
    }

    /// <summary>Checks that the managed reader recovers all straight channels from a Windows lossless encoding.</summary>
    /// <param name="format">The lossless Windows encoder under test.</param>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(ImageFileFormat.Png)]
    [Arguments(ImageFileFormat.Tiff)]
    public async Task TryEncode_LosslessFrame_PreservesStraightAlpha(ImageFileFormat format, CancellationToken cancellationToken)
    {
        var writer = new ArrayBufferWriter<byte>();
        var encoded = PlatformImageCodecs.TryEncode(format, Reference, Size, writer, out var reason, cancellationToken);
        RequireCodec(reason);
        await Assert.That(encoded).IsTrue();
        var decoded = ImageDecoders.Load(writer.WrittenMemory, cancellationToken);
        await Assert.That(decoded.Size).IsEqualTo(Size);
        await Assert.That(decoded.Pixels.Span.SequenceEqual(Reference)).IsTrue();
    }

    /// <summary>Checks that the BGR JPEG path drops alpha without substituting black for a transparent sample.</summary>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryEncode_JpegFrame_EncodesAnOpaqueMidGray(CancellationToken cancellationToken)
    {
        const int Side = 8;
        const byte MidGray = 0x80;
        var size = new ImageSize(Side, Side);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        for (var index = 0; index < pixels.Length; index += sizeof(uint))
        {
            pixels.AsSpan(index, sizeof(uint) - 1).Fill(MidGray);
        }

        var writer = new ArrayBufferWriter<byte>();
        var encoded = PlatformImageCodecs.TryEncode(ImageFileFormat.Jpeg, pixels, size, writer, out var reason, cancellationToken);
        RequireCodec(reason);
        await Assert.That(encoded).IsTrue();
        var decoded = ImageDecoders.Load(writer.WrittenMemory, cancellationToken);
        await Assert.That(decoded.Pixels.Span[..sizeof(uint)].SequenceEqual([MidGray, MidGray, MidGray, byte.MaxValue])).IsTrue();
    }

    /// <summary>Checks that rejecting a short caller buffer leaves every byte untouched.</summary>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryDecode_ShortDestination_DoesNotCopyPixels(CancellationToken cancellationToken)
    {
        var input = MakeInput(ImageFileFormat.Png, cancellationToken);
        RequireSize(input, cancellationToken);
        var destination = new byte[1];
        destination[0] = Guard;
        await Assert.That(() => PlatformImageCodecs.TryDecode(input, destination, out _, out _, cancellationToken))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(destination[0]).IsEqualTo(Guard);
    }

    /// <summary>Checks cancellation before consulting the native registry or advancing the output.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryEncode_Canceled_LeavesTheWriterEmpty()
    {
        var writer = new ArrayBufferWriter<byte>();
        var canceled = new CancellationToken(canceled: true);
        await Assert.That(() => PlatformImageCodecs.TryEncode(ImageFileFormat.Png, Reference, Size, writer, out _, canceled))
            .Throws<OperationCanceledException>();
        await Assert.That(writer.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks bounded decoding of generated prefixes and single-byte changes to a synthetic PNG.</summary>
    /// <param name="cancellationToken">Cancels each property sample.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryDecode_MutatedInput_StaysWithinDestination(CancellationToken cancellationToken)
    {
        const int Iterations = 192;
        var input = MakeInput(ImageFileFormat.Png, cancellationToken);
        RequireSize(input, cancellationToken);
        var sample = Gen.Select(
            Gen.Int[0, input.Length - 1],
            Gen.Byte[1, byte.MaxValue],
            Gen.Bool,
            static (index, mask, truncate) => new Mutation(index, mask, truncate));
        sample.Sample(mutation => StaysWithinDestination(input, mutation, cancellationToken), iter: Iterations, threads: 1);
        await Assert.That(input.Length).IsGreaterThan(Size.RedGreenBlueAlphaByteCount);
    }

    /// <summary>Constructs a fixture independently of the Windows encoder.</summary>
    /// <param name="format">The managed encoder to use.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>The encoded bytes.</returns>
    private static byte[] MakeInput(ImageFileFormat format, CancellationToken cancellationToken)
    {
        var writer = new ArrayBufferWriter<byte>();
        ImageEncoders.Encode(format, Reference, Size, writer, cancellationToken);
        return writer.WrittenSpan.ToArray();
    }

    /// <summary>Verifies that the known-good input can reach the actual native decoder.</summary>
    /// <param name="input">The synthetic encoded PNG.</param>
    /// <param name="cancellationToken">Cancels the size read.</param>
    /// <exception cref="InvalidOperationException">The Windows backend did not report the reference dimensions.</exception>
    private static void RequireSize(ReadOnlySpan<byte> input, CancellationToken cancellationToken)
    {
        var identified = PlatformImageCodecs.TryGetSize(input, out var observed, out var reason, cancellationToken);
        RequireCodec(reason);
        if (!identified || observed != Size)
        {
            throw new InvalidOperationException("Windows did not recognize the reference frame dimensions.");
        }
    }

    /// <summary>Skips only for unavailability, not for a decode or encode error.</summary>
    /// <param name="reason">The failure message from the Windows backend.</param>
    /// <exception cref="InvalidOperationException">Windows failed despite the built-in codec being present.</exception>
    private static void RequireCodec(string? reason)
    {
        if (reason is null)
        {
            return;
        }

        // REGDB_E_CLASSNOTREG: Wine registers no decoder for CLSID_WICPngDecoder2 (E018945B), which Windows 8 and later have.
        if (reason.EndsWith("(0x80040154).", StringComparison.Ordinal))
        {
            Skip.Test(reason);
        }

        throw new InvalidOperationException(reason);
    }

    /// <summary>Decodes one generated input into the original raster extent and checks its following guard.</summary>
    /// <param name="input">The original synthetic fixture.</param>
    /// <param name="mutation">The truncation or byte mutation.</param>
    /// <param name="cancellationToken">Cancels the targeted native read.</param>
    /// <returns>Whether the failure or copied frame stayed within the allotted extent.</returns>
    private static bool StaysWithinDestination(byte[] input, Mutation mutation, CancellationToken cancellationToken)
    {
        var candidate = input.ToArray();
        candidate[mutation.Offset] ^= mutation.Mask;
        var length = mutation.Truncate ? mutation.Offset : candidate.Length;
        var output = new byte[Size.RedGreenBlueAlphaByteCount + 1];
        output[^1] = Guard;
        try
        {
            var success = PlatformImageCodecs.TryDecode(candidate.AsSpan(0, length), output.AsSpan(0, Size.RedGreenBlueAlphaByteCount), out var size, out var reason, cancellationToken);
            return output[^1] == Guard && (success ? reason is null && size.RedGreenBlueAlphaByteCount <= Size.RedGreenBlueAlphaByteCount : reason is not null && size == default);
        }
        catch (ArgumentOutOfRangeException exception) when (exception.ParamName == "destination")
        {
            return output[^1] == Guard;
        }
    }

    /// <summary>A bounded mutation of a synthetic encoded image.</summary>
    /// <param name="Offset">The one-byte offset or retained prefix length.</param>
    /// <param name="Mask">The nonzero bit mask to apply when not truncating.</param>
    /// <param name="Truncate">Whether to use only the prefix before the offset.</param>
    private readonly record struct Mutation(int Offset, byte Mask, bool Truncate);
}
#endif
