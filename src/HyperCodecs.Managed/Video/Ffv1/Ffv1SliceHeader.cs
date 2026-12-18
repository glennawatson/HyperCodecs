// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Ffv1;

/// <summary>The region and quantizer indexes carried by a version 3 slice header.</summary>
/// <param name="Region">The slice rectangle in the configured grid.</param>
/// <param name="LumaSet">The luma quantizer index.</param>
/// <param name="ChromaSet">The quantizer index shared by both chroma planes.</param>
internal readonly record struct Ffv1SliceHeader(Ffv1SliceRegion Region, int LumaSet, int ChromaSet)
{
    /// <summary>The largest exponent needed for geometry or aspect ratio fields.</summary>
    private const int GeometryExponent = 30;

    /// <summary>The largest exponent needed for a quantizer index.</summary>
    private const int QuantizerExponent = 2;

    /// <summary>The highest picture-structure value listed by the standard.</summary>
    private const int Progressive = 3;

    /// <summary>Decodes and validates a header under RFC 9043 §4.6.</summary>
    /// <param name="reader">The arithmetic decoder after any keyframe flag.</param>
    /// <param name="configuration">The declared grid and quantizers.</param>
    /// <returns>The selected region and models.</returns>
    /// <exception cref="InvalidDataException">A field falls outside the stated limits.</exception>
    internal static Ffv1SliceHeader Read(ref Ffv1RangeReader reader, Ffv1DecodingConfiguration configuration)
    {
        Span<byte> states = stackalloc byte[Ffv1RangeStates.SymbolContexts];
        states.Fill(Ffv1RangeStates.Initial);
        var region = ReadRegion(ref reader, states, configuration.Grid);
        var luma = reader.ReadInteger(states, signed: false, QuantizerExponent);
        var chroma = reader.ReadInteger(states, signed: false, QuantizerExponent);
        var structure = reader.ReadInteger(states, signed: false, QuantizerExponent);
        _ = reader.ReadInteger(states, signed: false, GeometryExponent); // Sample aspect ratio numerator.
        _ = reader.ReadInteger(states, signed: false, GeometryExponent); // Sample aspect ratio denominator.
        if (luma >= configuration.Quantizers.Length || chroma >= configuration.Quantizers.Length || structure > Progressive || !reader.IsValid)
        {
            throw new InvalidDataException("The FFV1 slice header is invalid.");
        }

        return new(region, luma, chroma);
    }

    /// <summary>Reads and bounds the dimensions in slice-grid units.</summary>
    /// <param name="reader">The arithmetic decoder.</param>
    /// <param name="states">The slice header's probabilities.</param>
    /// <param name="grid">The grid advertised by the configuration.</param>
    /// <returns>The checked region.</returns>
    /// <exception cref="InvalidDataException">The region does not fit in the grid.</exception>
    private static Ffv1SliceRegion ReadRegion(ref Ffv1RangeReader reader, scoped Span<byte> states, Ffv1SliceGrid grid)
    {
        var column = reader.ReadInteger(states, signed: false, GeometryExponent);
        var row = reader.ReadInteger(states, signed: false, GeometryExponent);
        var width = reader.ReadInteger(states, signed: false, GeometryExponent);
        var height = reader.ReadInteger(states, signed: false, GeometryExponent);
        if (column >= grid.Columns || row >= grid.Rows || width >= grid.Columns - column || height >= grid.Rows - row)
        {
            throw new InvalidDataException("An FFV1 slice lies outside its declared grid.");
        }

        return new(column, row, width + 1, height + 1);
    }
}
