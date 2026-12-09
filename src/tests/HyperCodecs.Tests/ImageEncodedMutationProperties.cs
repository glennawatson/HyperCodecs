// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Mutates and truncates files written by the encoders of formats that have no stored fixture.</summary>
public sealed class ImageEncodedMutationProperties
{
    /// <summary>The width of the seed image.</summary>
    private const int Width = 7;

    /// <summary>The height of the seed image.</summary>
    private const int Height = 5;

    /// <summary>The multiplier that spreads the seed pixel values.</summary>
    private const int Stride = 37;

    /// <summary>The sample count for each format.</summary>
    private const int Samples = 96;

    /// <summary>The most bytes changed in one sample.</summary>
    private const int MaximumChanges = 3;

    /// <summary>The guard length at each end of the passed output span.</summary>
    private const int GuardLength = 16;

    /// <summary>The byte left outside the output span.</summary>
    private const byte Guard = 0xA5;

    /// <summary>The largest raster the test decodes after a mutation.</summary>
    private const int MaximumPixels = 262_144;

    /// <summary>Changes up to three bytes and truncates, then checks rejection or bounded output.</summary>
    /// <param name="format">The format to write and mutate.</param>
    /// <param name="cancellationToken">Cancels generation and decoding.</param>
    [Test]
    [Arguments(ImageFileFormat.Bmp)]
    [Arguments(ImageFileFormat.Ktx)]
    [Arguments(ImageFileFormat.Ktx2)]
    [Arguments(ImageFileFormat.Radiance)]
    [Arguments(ImageFileFormat.Fits)]
    [Arguments(ImageFileFormat.Dds)]
    [Arguments(ImageFileFormat.Png)]
    [Arguments(ImageFileFormat.Webp)]
    [Arguments(ImageFileFormat.Pcx)]
    [Arguments(ImageFileFormat.Tga)]
    [Arguments(ImageFileFormat.Qoi)]
    [Arguments(ImageFileFormat.Psd)]
    public void MutatedAndTruncatedFiles_RejectOrKeepOutputBounded(ImageFileFormat format, CancellationToken cancellationToken)
    {
        var encoded = Encode(format, cancellationToken);
        var last = encoded.Length - 1;
        var change = Gen.Select(Gen.Int[0, last], Gen.Byte[1, byte.MaxValue], static (offset, mask) => new Change(offset, mask));
        var mutations = Gen.Select(
            change.Array[1, MaximumChanges],
            Gen.Int[0, last],
            Gen.Bool,
            (changes, length, truncate) => new Mutation(changes, truncate ? length : encoded.Length));
        mutations.Sample(mutation => KeepsOutputBounded(Apply(encoded, mutation), cancellationToken), iter: Samples, threads: 1);
    }

    /// <summary>Writes the seed image in the requested format.</summary>
    /// <param name="format">The format to write.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>The encoded file.</returns>
    private static byte[] Encode(ImageFileFormat format, CancellationToken cancellationToken)
    {
        var pixels = new byte[Width * Height * ImageSize.PixelBytes];
        for (var offset = 0; offset < pixels.Length; offset += ImageSize.PixelBytes)
        {
            var gray = (byte)((offset * Stride) ^ (offset >> 2));
            pixels.AsSpan(offset, ImageSize.PixelBytes).Fill(gray);
            pixels[offset + ImageSize.PixelBytes - 1] = byte.MaxValue;
        }

        var writer = new ArrayBufferWriter<byte>();
        ImageEncoders.Encode(format, pixels, new(Width, Height), writer, cancellationToken);
        return writer.WrittenSpan.ToArray();
    }

    /// <summary>Applies the byte changes and the truncation.</summary>
    /// <param name="encoded">The unchanged file.</param>
    /// <param name="mutation">The changes and retained length.</param>
    /// <returns>The mutated prefix.</returns>
    private static byte[] Apply(byte[] encoded, Mutation mutation)
    {
        var candidate = encoded.ToArray();
        foreach (var change in mutation.Changes)
        {
            candidate[change.Offset] ^= change.Mask;
        }

        return candidate.AsSpan(0, mutation.Length).ToArray();
    }

    /// <summary>Probes and decodes the candidate and checks the output guards.</summary>
    /// <param name="source">The mutated file.</param>
    /// <param name="cancellationToken">Cancels probing and decoding.</param>
    /// <returns>Whether the result stays within the declared bounds.</returns>
    private static bool KeepsOutputBounded(byte[] source, CancellationToken cancellationToken)
    {
        ImageSize size;
        try
        {
            size = ImageDecoders.GetSize(source, cancellationToken);
        }
        catch (Exception error) when (error is InvalidDataException or NotSupportedException)
        {
            return true;
        }

        if (size.Width <= 0 || size.Height <= 0)
        {
            return false;
        }

        if ((long)size.Width * size.Height > MaximumPixels)
        {
            return true;
        }

        var length = size.RedGreenBlueAlphaByteCount;
        var output = new byte[length + GuardLength + GuardLength];
        output.AsSpan().Fill(Guard);
        try
        {
            if (ImageDecoders.Decode(source, output.AsSpan(GuardLength, length), cancellationToken) != size)
            {
                return false;
            }
        }
        catch (Exception error) when (error is InvalidDataException or NotSupportedException)
        {
            // Both errors are documented rejection paths; the buffer guards still have to be intact.
        }

        return output.AsSpan(0, GuardLength).IndexOfAnyExcept(Guard) < 0
            && output.AsSpan(GuardLength + length).IndexOfAnyExcept(Guard) < 0;
    }

    /// <summary>One byte change.</summary>
    /// <param name="Offset">The byte to alter.</param>
    /// <param name="Mask">The bits to flip.</param>
    private readonly record struct Change(int Offset, byte Mask);

    /// <summary>A set of byte changes and the length to keep.</summary>
    /// <param name="Changes">The byte changes.</param>
    /// <param name="Length">The number of bytes to retain.</param>
    private readonly record struct Mutation(Change[] Changes, int Length);
}
