// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>The coefficient interval and successive approximation of a JPEG discrete cosine transform scan.</summary>
/// <param name="Start">The first coefficient in zigzag order.</param>
/// <param name="End">The last coefficient in zigzag order.</param>
/// <param name="High">The preceding approximation bit, or zero for a first scan.</param>
/// <param name="Low">The approximation bit carried by the scan.</param>
internal readonly record struct JpegDiscreteCosineTransformSpectral(int Start, int End, int High, int Low)
{
    /// <summary>The component ID and packed average/AC selector in a scan header.</summary>
    internal const int SelectorBytes = 2;

    /// <summary>The highest successive approximation position specified in Annex G.</summary>
    internal const int ApproximationLimit = 13;

    /// <summary>The scan component count and the fields following the selectors.</summary>
    private const int HeaderBytes = 4;

    /// <summary>Reads the spectral selection and validates its shape for the current process.</summary>
    /// <param name="header">The scan marker payload.</param>
    /// <param name="componentCount">The frame's component count.</param>
    /// <param name="progressive">Whether the frame splits coefficients between scans.</param>
    /// <returns>The coefficient range and approximation for this scan.</returns>
    /// <exception cref="InvalidDataException">The header or coefficient range is invalid for the frame process.</exception>
    internal static JpegDiscreteCosineTransformSpectral Read(ReadOnlySpan<byte> header, int componentCount, bool progressive)
    {
        if (header.Length < HeaderBytes || header[0] < 1 || header[0] > componentCount
            || header.Length != HeaderBytes + (header[0] * SelectorBytes))
        {
            throw new InvalidDataException("Invalid JPEG DCT scan header.");
        }

        var approximation = header[^1];
        var spectral = new JpegDiscreteCosineTransformSpectral(header[^(HeaderBytes - 1)], header[^SelectorBytes], approximation >> JpegHeader.NibbleBits, approximation & JpegHeader.NibbleMask);
        if (progressive)
        {
            spectral.ValidateProgressive(header[0]);
        }
        else if (spectral != new JpegDiscreteCosineTransformSpectral(0, JpegDiscreteCosineTransformOrder.Coefficients - 1, 0, 0))
        {
            throw new InvalidDataException("Invalid JPEG sequential coefficient range.");
        }

        return spectral;
    }

    /// <summary>Checks progressive band boundaries and refinement position.</summary>
    /// <param name="components">The number of components in the current scan.</param>
    /// <exception cref="InvalidDataException">The band mixes detail and average data or uses an invalid refinement position.</exception>
    private void ValidateProgressive(int components)
    {
        if (End < Start || End >= JpegDiscreteCosineTransformOrder.Coefficients || Low > ApproximationLimit || (High != 0 && High != Low + 1))
        {
            throw new InvalidDataException("Invalid progressive JPEG coefficient range or approximation.");
        }

        if (Start == 0 ? End != 0 : components != 1)
        {
            throw new InvalidDataException("Progressive JPEG AC and DC coefficients require separate scans.");
        }
    }
}
