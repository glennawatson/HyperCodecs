// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Icc;

/// <summary>Bounds the elements and validates the processing combinations in ICC.1 sections 10.12 and 10.13.</summary>
internal static class IccLookupTableStageReader
{
    /// <summary>The largest number of curve definitions in the three stages.</summary>
    internal const int MaximumCurves = IccLookupColorLookupTable.MaximumChannels + ProfileConnectionSpace + ProfileConnectionSpace;

    /// <summary>The three channels of an ICC.1 connection space.</summary>
    private const int ProfileConnectionSpace = IccLookupColorLookupTable.ProfileConnectionSpaceChannels;

    /// <summary>The first byte after the tag's offsets.</summary>
    private const int HeaderBytes = 32;

    /// <summary>The byte offset of the input channel count.</summary>
    private const int InputCount = 8;

    /// <summary>The byte offset of the first stage offset.</summary>
    private const int BOffset = 12;

    /// <summary>The count of grid sizes preceding the colour lookup table precision.</summary>
    private const int GridDimensions = 16;

    /// <summary>The prefix length of a colour lookup table element.</summary>
    private const int GridHeader = GridDimensions + sizeof(uint);

    /// <summary>The bytes in the matrix before its fixed-point biases.</summary>
    private const int MatrixCoefficients = IccLookupColorLookupTable.ProfileConnectionSpaceChannels * IccLookupColorLookupTable.ProfileConnectionSpaceChannels * sizeof(int);

    /// <summary>The complete matrix length, including the three biases.</summary>
    private const int MatrixBytes = MatrixCoefficients + (IccLookupColorLookupTable.ProfileConnectionSpaceChannels * sizeof(int));

    /// <summary>Validates one lookup table and retains the offsets for evaluating its stages.</summary>
    /// <param name="tag">The complete lookup tag.</param>
    /// <param name="channels">The number of channels declared by the profile's device space.</param>
    /// <param name="reverse">Whether to convert from profile connection space to device space.</param>
    /// <param name="token">Cancels parsing.</param>
    /// <returns>The validated borrowed pipeline.</returns>
    /// <exception cref="InvalidDataException">The tag has invalid or truncated elements.</exception>
    internal static IccLookupTableStages Read(ReadOnlySpan<byte> tag, int channels, bool reverse, CancellationToken token)
    {
        var inputs = reverse ? ProfileConnectionSpace : channels;
        var outputs = reverse ? channels : ProfileConnectionSpace;
        var offsets = ReadOffsets(tag, inputs, outputs);
        var grid = offsets.Grid == 0 ? default : ReadGrid(tag[offsets.Grid..offsets.Limit(offsets.Grid, tag.Length)], inputs, outputs);
        var matrix = offsets.Matrix == 0 ? [] : tag[offsets.Matrix..offsets.Limit(offsets.Matrix, tag.Length)];
        if (offsets.Matrix != 0 && matrix.Length < MatrixBytes)
        {
            throw new InvalidDataException("The ICC lookup matrix is truncated.");
        }

        var coefficients = matrix.IsEmpty ? default : IccRedGreenBlueMatrix.Read(matrix);
        var bias = matrix.IsEmpty ? default : ReadBias(matrix[MatrixCoefficients..]);
        var pipeline = new IccLookupTableStages(tag, offsets, channels, grid, coefficients, bias);
        ReadCurves(pipeline, offsets.DeviceCurves, channels, [], token);
        ReadCurves(pipeline, offsets.MatrixCurves, ProfileConnectionSpace, [], token);
        ReadCurves(pipeline, offsets.ProfileConnectionSpaceCurves, ProfileConnectionSpace, [], token);
        return pipeline;
    }

    /// <summary>Loads the active B, M and A curves into reusable scratch.</summary>
    /// <param name="pipeline">The bounded ICC lookup.</param>
    /// <param name="curves">At least MaxCurves descriptions in B, M and A order.</param>
    /// <param name="token">Cancels preparation.</param>
    internal static void Prepare(scoped in IccLookupTableStages pipeline, Span<IccCurveDefinition> curves, CancellationToken token)
    {
        var offsets = pipeline.Offsets;
        ReadCurves(pipeline, offsets.ProfileConnectionSpaceCurves, ProfileConnectionSpace, curves[..ProfileConnectionSpace], token);
        ReadCurves(pipeline, offsets.MatrixCurves, ProfileConnectionSpace, curves.Slice(ProfileConnectionSpace, ProfileConnectionSpace), token);
        ReadCurves(pipeline, offsets.DeviceCurves, pipeline.Channels, curves[(ProfileConnectionSpace + ProfileConnectionSpace)..], token);
    }

    /// <summary>Reads a curve set up to the next stage boundary.</summary>
    /// <param name="pipeline">The source tag and its stage offsets.</param>
    /// <param name="offset">The beginning of the curve set, or zero if omitted.</param>
    /// <param name="count">The number of curves required by the channel layout.</param>
    /// <param name="destination">Receives validated curve descriptions, or is empty for validation only.</param>
    /// <param name="token">Cancels parsing between curves.</param>
    /// <exception cref="InvalidDataException">The padding between curves is invalid.</exception>
    private static void ReadCurves(scoped in IccLookupTableStages pipeline, int offset, int count, Span<IccCurveDefinition> destination, CancellationToken token)
    {
        if (offset == 0)
        {
            return;
        }

        const int Mask = sizeof(uint) - 1;
        var source = pipeline.Tag[..pipeline.Offsets.Limit(offset, pipeline.Tag.Length)];
        for (var channel = 0; channel < count; channel++)
        {
            var curve = IccCurveReader.ReadDefinition(source, offset, token, out var size);
            if (!destination.IsEmpty)
            {
                destination[channel] = curve;
            }

            var end = offset + size;
            if (channel + 1 == count)
            {
                break;
            }

            var padding = -end & Mask;
            if (source.Length - end < padding || source.Slice(end, padding).ContainsAnyExcept((byte)0))
            {
                throw new InvalidDataException("The ICC lookup curve padding is malformed.");
            }

            offset = end + padding;
        }
    }

    /// <summary>Reads and checks the permitted combinations of A, colour lookup table, M, matrix and B.</summary>
    /// <param name="tag">The complete type data.</param>
    /// <param name="inputs">The input channel count.</param>
    /// <param name="outputs">The output channel count.</param>
    /// <returns>The validated stage starts.</returns>
    /// <exception cref="InvalidDataException">The header or stage combination is invalid.</exception>
    private static IccLookupTableOffsets ReadOffsets(ReadOnlySpan<byte> tag, int inputs, int outputs)
    {
        const int MatrixOffset = BOffset + sizeof(uint);
        const int MOffset = MatrixOffset + sizeof(uint);
        const int GridOffset = MOffset + sizeof(uint);
        const int AOffset = GridOffset + sizeof(uint);
        if (tag.Length < HeaderBytes || tag[InputCount] != inputs || tag[InputCount + 1] != outputs || !HasClearReservedFields(tag))
        {
            throw new InvalidDataException("The ICC lookup header does not match the profile colour spaces.");
        }

        var offsets = new IccLookupTableOffsets(ReadOffset(tag, BOffset), ReadOffset(tag, MatrixOffset), ReadOffset(tag, MOffset), ReadOffset(tag, GridOffset), ReadOffset(tag, AOffset));
        if (!HasStages(offsets, inputs == outputs) || offsets.SharesCurveStart(offsets.Matrix) || offsets.SharesCurveStart(offsets.Grid)
            || (offsets.Matrix != 0 && offsets.Matrix == offsets.Grid))
        {
            throw new InvalidDataException("The ICC lookup tag has incompatible processing stages.");
        }

        return offsets;
    }

    /// <summary>Checks the two reserved fields in the AToB header.</summary>
    /// <param name="tag">The complete header.</param>
    /// <returns>Whether both fields are zero.</returns>
    private static bool HasClearReservedFields(ReadOnlySpan<byte> tag) => BinaryPrimitives.ReadUInt32BigEndian(tag[sizeof(uint)..]) == 0
        && BinaryPrimitives.ReadUInt16BigEndian(tag[(InputCount + sizeof(ushort))..]) == 0;

    /// <summary>Checks the required stage pairs and whether a grid provides channel conversion.</summary>
    /// <param name="offsets">The stage starts.</param>
    /// <param name="sameWidth">Whether the input and output channel counts match.</param>
    /// <returns>Whether the stage combination is legal.</returns>
    private static bool HasStages(IccLookupTableOffsets offsets, bool sameWidth) => offsets.ProfileConnectionSpaceCurves != 0
        && ((offsets.Grid != 0) == (offsets.DeviceCurves != 0)) && ((offsets.Matrix != 0) == (offsets.MatrixCurves != 0))
        && (offsets.Grid != 0 || sameWidth);

    /// <summary>Checks one four-byte-aligned processing stage offset.</summary>
    /// <param name="tag">The complete tag.</param>
    /// <param name="field">The position of the offset field.</param>
    /// <returns>The stage start, or zero for an absent stage.</returns>
    /// <exception cref="InvalidDataException">The offset is not aligned or falls outside the tag.</exception>
    private static int ReadOffset(ReadOnlySpan<byte> tag, int field)
    {
        var offset = BinaryPrimitives.ReadUInt32BigEndian(tag[field..]);
        if (offset != 0 && (offset < HeaderBytes || offset >= (uint)tag.Length || offset % sizeof(uint) != 0))
        {
            throw new InvalidDataException("An ICC lookup stage points outside the tag or is not aligned.");
        }

        return (int)offset;
    }

    /// <summary>Validates the variable-size colour lookup table and its 8-bit or 16-bit node encoding.</summary>
    /// <param name="element">The bounded grid element.</param>
    /// <param name="channels">The number of grid axes.</param>
    /// <param name="outputs">The number of samples per node.</param>
    /// <returns>The bounded grid.</returns>
    /// <exception cref="InvalidDataException">The layout or table is invalid.</exception>
    private static IccLookupGrid ReadGrid(ReadOnlySpan<byte> element, int channels, int outputs)
    {
        if (element.Length < GridHeader || element[GridDimensions] is not (1 or sizeof(ushort))
            || element[channels..GridDimensions].ContainsAnyExcept((byte)0) || element[(GridDimensions + 1)..GridHeader].ContainsAnyExcept((byte)0))
        {
            throw new InvalidDataException("The ICC grid header is invalid.");
        }

        const int MinimumPoints = 2;
        var precision = element[GridDimensions];
        var dimensions = element[..channels];
        var values = element[GridHeader..];
        var size = precision * outputs;
        foreach (var points in dimensions)
        {
            if (points < MinimumPoints || size > values.Length / points)
            {
                throw new InvalidDataException("The ICC grid is truncated or has an invalid dimension.");
            }

            size *= points;
        }

        return new(values[..size], precision, 0, dimensions);
    }

    /// <summary>Reads the three signed offsets after the linear matrix coefficients.</summary>
    /// <param name="source">The bytes beginning at the first bias.</param>
    /// <returns>The three matrix biases.</returns>
    private static IccXyz ReadBias(ReadOnlySpan<byte> source) => new(
        IccCurveReader.ReadFixedPoint(source),
        IccCurveReader.ReadFixedPoint(source[sizeof(int)..]),
        IccCurveReader.ReadFixedPoint(source[(sizeof(int) + sizeof(int))..]));
}
