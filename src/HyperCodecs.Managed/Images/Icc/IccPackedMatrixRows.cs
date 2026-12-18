// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Icc;

/// <summary>Preprojects each finite component value of compact red-green-blue rows into linear sRGB.</summary>
internal static class IccPackedMatrixRows
{
    /// <summary>The largest supported byte-domain table per component.</summary>
    private const int MaximumCodes = IccPackedGrayRows.MaximumCodes;

    /// <summary>The three input components and colour contributions.</summary>
    private const int Channels = IccLookupColorLookupTable.ProfileConnectionSpaceChannels;

    /// <summary>Writes the row by summing the three precomputed red-green-blue contributions for each pixel.</summary>
    /// <param name="row">The validated packed row and opacity.</param>
    /// <param name="destination">The straight blue-green-red-alpha output.</param>
    /// <param name="transform">The red-green-blue matrix and curves.</param>
    /// <param name="samples">The bounded raw sample cursor and its decode ranges.</param>
    /// <param name="token">Cancels the conversion.</param>
    [SkipLocalsInit]
    internal static void Write(
        scoped IccPackedRow row,
        Span<byte> destination,
        scoped in IccMatrixTransform transform,
        scoped ref IccPackedSamples samples,
        CancellationToken token)
    {
        Span<Vector256<double>> workspace = stackalloc Vector256<double>[Channels * MaximumCodes];
        var levels = samples.CodeCount;
        var red = workspace[..levels];
        var green = workspace.Slice(levels, levels);
        var blue = workspace.Slice(levels + levels, levels);
        Build(transform.FirstColumn, red, 0, ref samples);
        Build(transform.GreenColumn, green, 1, ref samples);
        Build(transform.BlueColumn, blue, Channels - 1, ref samples);
        var opacity = row.Opacity;
        for (var index = 0; index < row.PixelCount; index++)
        {
            token.ThrowIfCancellationRequested();
            var redGreenBlue = red[samples.ReadCode()] + green[samples.ReadCode()] + blue[samples.ReadCode()];
            var alpha = opacity.IsEmpty ? byte.MaxValue : opacity[index];
            BinaryPrimitives.WriteUInt32LittleEndian(destination, IccSrgb.PackBlueGreenRedAlpha(redGreenBlue, alpha));
            destination = destination[sizeof(uint)..];
        }
    }

    /// <summary>Calculates the contribution of each level for one decoded device component.</summary>
    /// <param name="column">The tone curve and relative XYZ column.</param>
    /// <param name="table">The output at each source code.</param>
    /// <param name="channel">The decoded device channel.</param>
    /// <param name="samples">The reader supplying component normalization.</param>
    private static void Build(IccMatrixColumn column, scoped Span<Vector256<double>> table, int channel, scoped ref IccPackedSamples samples)
    {
        var projected = IccSrgb.Project(column.Colorant);
        for (var code = 0; code < table.Length; code++)
        {
            table[code] = projected * column.Curve.Evaluate(samples.Normalize(code, channel));
        }
    }
}
