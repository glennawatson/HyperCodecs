// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images.Webp;

/// <summary>Decodes the separate alpha plane in RFC 9649 §2.7.1.2.</summary>
internal static class WebpAlpha
{
    /// <summary>The mask of the two-bit ALPH compression and filter fields.</summary>
    private const int FieldMask = 0x03;

    /// <summary>The position of the filter field in the ALPH chunk header.</summary>
    private const int FilterShift = 2;

    /// <summary>Reconstructs alpha directly in the decoded RGBA canvas.</summary>
    /// <param name="payload">The ALPH chunk including its one-byte header.</param>
    /// <param name="size">The dimensions of the associated VP8 frame.</param>
    /// <param name="output">The four-byte-per-pixel frame buffer.</param>
    /// <param name="cancellationToken">Cancels lossless decoding and reconstruction.</param>
    /// <exception cref="InvalidDataException">The alpha payload is truncated or uses a reserved compression method.</exception>
    internal static void Decode(ReadOnlySpan<byte> payload, ImageSize size, Span<byte> output, CancellationToken cancellationToken)
    {
        if (payload.Length <= 1)
        {
            throw new InvalidDataException("Missing WebP alpha pixels.");
        }

        // Reserved bits are ignored, and the preprocessing field is advisory.
        var compression = payload[0] & FieldMask;
        var filter = (payload[0] >> FilterShift) & FieldMask;
        var residuals = payload[1..];
        switch (compression)
        {
            case 0:
            {
                WriteRaw(residuals, size, filter, output, cancellationToken);
                break;
            }

            case 1:
            {
                WriteCompressed(residuals, size, filter, output, cancellationToken);
                break;
            }

            default:
            {
                throw new InvalidDataException("Invalid WebP alpha compression method.");
            }
        }
    }

    /// <summary>Validates and applies the uncompressed alpha residuals.</summary>
    /// <param name="residuals">The one-byte-per-pixel residuals.</param>
    /// <param name="size">The dimensions of the colour image.</param>
    /// <param name="filter">The predictor method in RFC 9649 §2.7.1.2.</param>
    /// <param name="output">The existing RGBA canvas.</param>
    /// <param name="cancellationToken">Cancels processing between rows.</param>
    /// <exception cref="InvalidDataException">The residual count differs from the number of pixels.</exception>
    private static void WriteRaw(ReadOnlySpan<byte> residuals, ImageSize size, int filter, Span<byte> output, CancellationToken cancellationToken)
    {
        if (residuals.Length != size.Width * size.Height)
        {
            throw new InvalidDataException("The WebP alpha plane size differs from the colour image.");
        }

        WebpAlphaFilters.Apply(residuals, size, filter, output, cancellationToken);
    }

    /// <summary>Decodes headerless VP8L and extracts alpha residuals from its green channel.</summary>
    /// <param name="payload">The compressed VP8L data without the image header.</param>
    /// <param name="size">The implicit dimensions given by the colour image.</param>
    /// <param name="filter">The predictor method in RFC 9649 §2.7.1.2.</param>
    /// <param name="output">The existing RGBA canvas.</param>
    /// <param name="cancellationToken">Cancels decoding and reconstruction.</param>
    private static void WriteCompressed(ReadOnlySpan<byte> payload, ImageSize size, int filter, Span<byte> output, CancellationToken cancellationToken)
    {
        var count = size.Width * size.Height;
        var storage = ArrayPool<uint>.Shared.Rent(count);
        try
        {
            var pixels = storage.AsSpan(0, count);
            var bits = new WebpBits(payload);
            WebpTransforms.Decode(ref bits, size, pixels, cancellationToken);
            var residuals = MemoryMarshal.AsBytes(pixels)[..count];
            for (var row = 0; row < size.Height; row++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var end = (row + 1) * size.Width;
                for (var pixel = row * size.Width; pixel < end; pixel++)
                {
                    // Writes proceed below future source words, so extraction can reuse the same buffer.
                    residuals[pixel] = (byte)(pixels[pixel] >> WebpAlphaRedGreenBlue.GreenShift);
                }
            }

            WebpAlphaFilters.Apply(residuals, size, filter, output, cancellationToken);
        }
        finally
        {
            ArrayPool<uint>.Shared.Return(storage);
        }
    }
}
