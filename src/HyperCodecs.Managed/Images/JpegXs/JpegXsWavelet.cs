// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegXs;

/// <summary>Builds subband geometry and reconstructs JPEG XS wavelet planes.</summary>
internal static class JpegXsWavelet
{
    /// <summary>The highest band count for one component.</summary>
    internal const int MaximumBands = 1 + JpegXsHeader.MaximumHorizontal + (JpegXsHeader.MaximumVertical << 1);

    /// <summary>The maximum number of distinct wavelet stages.</summary>
    internal const int MaximumStages = JpegXsHeader.MaximumHorizontal;

    /// <summary>The number of high-frequency bands in a combined horizontal and vertical split.</summary>
    private const int SplitBands = 3;

    /// <summary>The shift for the inverse wavelet update step.</summary>
    private const int UpdateShift = 2;

    /// <summary>The integer rounding offset for the update step.</summary>
    private const int UpdateRound = 1 << (UpdateShift - 1);

    /// <summary>Returns the number of bands in one component.</summary>
    /// <param name="picture">The picture parameters.</param>
    /// <returns>The band count.</returns>
    internal static int BandCount(in JpegXsPicture picture) => 1 + picture.Coding.Horizontal + (picture.Coding.Vertical << 1);

    /// <summary>Maps wavelet bands to their packed coefficient rectangles.</summary>
    /// <param name="picture">The picture parameters.</param>
    /// <param name="bands">The band rectangles from lowest to highest frequency.</param>
    /// <param name="stages">The low-frequency dimensions before each split.</param>
    internal static void Build(in JpegXsPicture picture, Span<JpegXsBand> bands, Span<ImageSize> stages)
    {
        var band = bands.Length - 1;
        var width = picture.Size.Width;
        var height = picture.Size.Height;
        for (var stage = 0; stage < picture.Coding.Horizontal; stage++)
        {
            stages[stage] = new(width, height);
            var lowWidth = (width + 1) >> 1;
            var highWidth = width >> 1;
            if (stage < picture.Coding.Vertical)
            {
                var lowHeight = (height + 1) >> 1;
                var highHeight = height >> 1;
                var rows = 1 << (picture.Coding.Vertical - stage - 1);
                WriteSplit(bands.Slice(band - SplitBands + 1, SplitBands), lowWidth, highWidth, lowHeight, highHeight, rows);
                band -= SplitBands;
                height = lowHeight;
            }
            else
            {
                bands[band] = new(lowWidth, 0, highWidth, height, 1);
                band--;
            }

            width = lowWidth;
        }

        bands[0] = new(0, 0, width, height, 1);
        ValidateBands(bands);
    }

    /// <summary>Reconstructs one component plane in place.</summary>
    /// <param name="plane">The packed coefficient plane.</param>
    /// <param name="picture">The picture parameters.</param>
    /// <param name="stages">The low-frequency dimensions before each split.</param>
    /// <param name="scratch">A temporary line large enough for either dimension.</param>
    /// <param name="cancellationToken">Cancels wavelet reconstruction.</param>
    internal static void Reconstruct(Span<int> plane, in JpegXsPicture picture, ReadOnlySpan<ImageSize> stages, Span<int> scratch, CancellationToken cancellationToken)
    {
        var stride = picture.Size.Width;
        for (var stage = picture.Coding.Horizontal - 1; stage >= 0; stage--)
        {
            var (width, height) = stages[stage];
            ApplyHorizontal(plane, stride, width, height, scratch, cancellationToken);
            if (stage < picture.Coding.Vertical)
            {
                ApplyVertical(plane, stride, width, height, scratch, cancellationToken);
            }
        }
    }

    /// <summary>Stores the high-horizontal, high-vertical and diagonal bands of one split.</summary>
    /// <param name="bands">The three high-frequency bands.</param>
    /// <param name="lowWidth">The low-frequency width.</param>
    /// <param name="highWidth">The high-frequency width.</param>
    /// <param name="lowHeight">The low-frequency height.</param>
    /// <param name="highHeight">The high-frequency height.</param>
    /// <param name="rows">The band rows in a full precinct.</param>
    private static void WriteSplit(Span<JpegXsBand> bands, int lowWidth, int highWidth, int lowHeight, int highHeight, int rows)
    {
        bands[0] = new(lowWidth, 0, highWidth, lowHeight, rows);
        bands[1] = new(0, lowHeight, lowWidth, highHeight, rows);
        bands[^1] = new(lowWidth, lowHeight, highWidth, highHeight, rows);
    }

    /// <summary>Rejects decomposition depths that cannot fit the picture.</summary>
    /// <param name="bands">The subband rectangles.</param>
    /// <exception cref="InvalidDataException">A subband has no samples.</exception>
    private static void ValidateBands(ReadOnlySpan<JpegXsBand> bands)
    {
        foreach (var band in bands)
        {
            if (band.Width == 0 || band.Height == 0)
            {
                throw new InvalidDataException("JPEG XS decomposition creates an empty band.");
            }
        }
    }

    /// <summary>Reconstructs the horizontal lines of a wavelet stage.</summary>
    /// <param name="plane">The packed coefficient plane.</param>
    /// <param name="stride">The plane stride.</param>
    /// <param name="width">The stage width.</param>
    /// <param name="height">The stage height.</param>
    /// <param name="scratch">The temporary line.</param>
    /// <param name="cancellationToken">Cancels reconstruction.</param>
    private static void ApplyHorizontal(Span<int> plane, int stride, int width, int height, Span<int> scratch, CancellationToken cancellationToken)
    {
        for (var row = 0; row < height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var line = plane.Slice(row * stride, width);
            InvertLine(line, 1, width, scratch);
            scratch[..width].CopyTo(line);
        }
    }

    /// <summary>Reconstructs the vertical lines of a wavelet stage.</summary>
    /// <param name="plane">The packed coefficient plane.</param>
    /// <param name="stride">The plane stride.</param>
    /// <param name="width">The stage width.</param>
    /// <param name="height">The stage height.</param>
    /// <param name="scratch">The temporary line.</param>
    /// <param name="cancellationToken">Cancels reconstruction.</param>
    private static void ApplyVertical(Span<int> plane, int stride, int width, int height, Span<int> scratch, CancellationToken cancellationToken)
    {
        for (var column = 0; column < width; column++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var line = plane[column..];
            InvertLine(line, stride, height, scratch);
            for (var row = 0; row < height; row++)
            {
                line[row * stride] = scratch[row];
            }
        }
    }

    /// <summary>Inverts one reversible 5/3 wavelet line with symmetric boundaries.</summary>
    /// <param name="input">The low and high coefficients in split order.</param>
    /// <param name="stride">The distance between coefficients.</param>
    /// <param name="length">The line length.</param>
    /// <param name="output">The reconstructed line.</param>
    private static void InvertLine(ReadOnlySpan<int> input, int stride, int length, Span<int> output)
    {
        var lowCount = (length + 1) >> 1;
        var highCount = length >> 1;
        for (var index = 0; index < lowCount; index++)
        {
            var left = input[(lowCount + Math.Max(index - 1, 0)) * stride];
            var right = input[(lowCount + Math.Min(index, highCount - 1)) * stride];
            output[index << 1] = input[index * stride] - ((left + right + UpdateRound) >> UpdateShift);
        }

        for (var index = 0; index < highCount; index++)
        {
            var left = output[index << 1];
            var right = output[Math.Min(index + 1, lowCount - 1) << 1];
            output[(index << 1) + 1] = input[(lowCount + index) * stride] + ((left + right) >> 1);
        }
    }
}
