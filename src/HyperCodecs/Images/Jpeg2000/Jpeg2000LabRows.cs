// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperCodecs.Images.Icc;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Converts the JPX CIELab enumeration into straight sRGB without an intermediate image.</summary>
internal static class Jpeg2000LabRows
{
    /// <summary>The Lab default ranges for L*, a* and b* (T.801 M.11.7.4.1).</summary>
    private const double LightnessRange = 100;

    /// <summary>The default a* range.</summary>
    private const double RedGreenRange = 170;

    /// <summary>The default b* range.</summary>
    private const double YellowBlueRange = 200;

    /// <summary>The default unsigned a* offset as a fraction of the number of codes.</summary>
    private const double RedGreenOffset = 0.5;

    /// <summary>The default unsigned b* offset as a fraction of the number of codes.</summary>
    private const double YellowBlueOffset = 0.375;

    /// <summary>Converts one routed Lab row into sRGB.</summary>
    /// <param name="source">The mapped colour and alpha samples.</param>
    /// <param name="layout">The selected Lab parameters and optional source white.</param>
    /// <param name="destination">Receives the first three bytes per reference column.</param>
    /// <param name="stride">The distance between pixels in the destination.</param>
    /// <param name="premultiplied">Whether opacity must be divided out of the colour codes.</param>
    /// <param name="token">Cancels between groups of pixels.</param>
    /// <exception cref="InvalidDataException">The opacity channel is signed.</exception>
    internal static void Write(scoped in Jpeg2000LabRowChannels source, in Jpeg2000CieLabLayout layout, Span<byte> destination, int stride, bool premultiplied, CancellationToken token)
    {
        if (source.Alpha.Bias != 0)
        {
            throw new InvalidDataException("JPX CIELab opacity samples must be unsigned.");
        }

        var parameters = layout.Parameters;
        var ranges = new Jpeg2000LabRanges(
            Jpeg2000LabRange.Create(source.Lightness, parameters?.Lightness, LightnessRange, 0),
            Jpeg2000LabRange.Create(source.GreenRed, parameters?.A, RedGreenRange, RedGreenOffset),
            Jpeg2000LabRange.Create(source.BlueYellow, parameters?.B, YellowBlueRange, YellowBlueOffset));
        var projection = Jpeg2000LabIlluminants.Get(layout);
        var width = destination.Length / stride;
        var vectorEnd = Jpeg2000LabVectors.Write(source, ranges, projection, destination, stride, premultiplied, token);
        for (var x = vectorEnd; x < width; x++)
        {
            Jpeg2000RowWriter.CheckCancellation(x, token);
            WritePixel(source, ranges, projection, destination[(x * stride)..], x, premultiplied);
        }
    }

    /// <summary>Projects one pixel using the original channel precision.</summary>
    /// <param name="source">The mapped colour and alpha samples.</param>
    /// <param name="ranges">The affine transforms into physical Lab.</param>
    /// <param name="projection">The adapted transform to linear RGB.</param>
    /// <param name="destination">The output starting at this pixel.</param>
    /// <param name="x">The reference column.</param>
    /// <param name="premultiplied">Whether opacity is associated with the colour samples.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void WritePixel(scoped in Jpeg2000LabRowChannels source, in Jpeg2000LabRanges ranges, in Jpeg2000LabProjection projection, Span<byte> destination, int x, bool premultiplied)
    {
        var opacity = premultiplied ? source.Alpha.Magnitude(x) : 1;
        if (opacity == 0)
        {
            destination[..PackedRedGreenBlueSamples.PixelBytes].Clear();
            return;
        }

        var inverse = premultiplied ? source.Alpha.Maximum / (double)opacity : 1;
        var relative = IccLookupProfileConnectionSpace.FromLabRelative(
            ranges.Lightness.Decode(source.Lightness.Read(x), inverse),
            ranges.A.Decode(source.GreenRed.Read(x), inverse),
            ranges.B.Decode(source.BlueYellow.Read(x), inverse));
        var linear = (projection.X * relative.X) + (projection.Y * relative.Y) + (projection.Z * relative.Z);
        IccSrgb.WriteLinearRedGreenBlue(linear, destination);
    }
}
