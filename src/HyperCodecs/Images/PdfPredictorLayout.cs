// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images;

/// <summary>Holds validated byte strides and the unpadded sample count.</summary>
/// <param name="RowBytes">The number of original bytes per row.</param>
/// <param name="EncodedRowBytes">The number of predicted bytes per row.</param>
/// <param name="PixelBytes">The rounded size of a pixel for PNG filtering.</param>
/// <param name="SampleCount">The number of components in a row, excluding padding.</param>
internal readonly record struct PdfPredictorLayout(int RowBytes, int EncodedRowBytes, int PixelBytes, long SampleCount)
{
    /// <summary>The number of bits in a byte.</summary>
    internal const int ByteBits = 8;

    /// <summary>The number of bits in a big-endian word.</summary>
    internal const int WordBits = 16;

    /// <summary>The number of row bytes to process between cancellation checks.</summary>
    internal const int RecoveryChunkBytes = 4096;

    /// <summary>Calculates the strides without overflowing a span's maximum size.</summary>
    /// <param name="options">The predictor and unpacked dimensions.</param>
    /// <returns>The validated layout for one row.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The sample layout or predictor is not supported.</exception>
    internal static PdfPredictorLayout Create(PdfPredictorOptions options)
    {
        const int TwoBits = 2;
        const int FourBits = 4;
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.Columns);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.Colors);
        if (options.BitsPerComponent is not (1 or TwoBits or FourBits or ByteBits or WordBits))
        {
            throw new ArgumentOutOfRangeException(nameof(options), "The component depth must be 1, 2, 4, 8 or 16 bits.");
        }

        var tagBytes = CountTagBytes(options.Predictor);
        var samples = (long)options.Columns * options.Colors;
        ArgumentOutOfRangeException.ThrowIfGreaterThan(samples, (long)(int.MaxValue - tagBytes) * ByteBits / options.BitsPerComponent, nameof(options));
        var rowBytes = BytesFor(samples * options.BitsPerComponent);
        return new(rowBytes, rowBytes + tagBytes, BytesFor((long)options.Colors * options.BitsPerComponent), samples);
    }

    /// <summary>Returns the length of the row tag used by this predictor.</summary>
    /// <param name="predictor">The configured PDF predictor.</param>
    /// <returns>One for PNG and zero for TIFF or no prediction.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The predictor is not a PDF predictor value.</exception>
    private static int CountTagBytes(PdfImagePredictor predictor) => predictor switch
    {
        PdfImagePredictor.None or PdfImagePredictor.TiffHorizontal => 0,
        >= PdfImagePredictor.PngNone and <= PdfImagePredictor.PngOptimum => 1,
        _ => throw new ArgumentOutOfRangeException(nameof(predictor), predictor, "Unknown PDF predictor."),
    };

    /// <summary>Rounds the provided bit count up to whole bytes.</summary>
    /// <param name="bits">The validated number of bits.</param>
    /// <returns>The number of occupied bytes.</returns>
    private static int BytesFor(long bits) => (int)((bits + ByteBits - 1) / ByteBits);
}
