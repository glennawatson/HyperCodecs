// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Icc;

/// <summary>Reads and evaluates the rectangular ICC.1 lut8Type and lut16Type pipelines.</summary>
internal static class IccLegacyLookup
{
    /// <summary>The size of the lut8Type prefix with its nine matrix entries.</summary>
    private const int ShortHeader = 48;

    /// <summary>The size of the lut16Type prefix, including its two table lengths.</summary>
    private const int LongHeader = ShortHeader + sizeof(ushort) + sizeof(ushort);

    /// <summary>Where the matrix begins in both tag layouts.</summary>
    private const int MatrixOffset = 12;

    /// <summary>The offset of the input channel count.</summary>
    private const int InputOffset = 8;

    /// <summary>The offset of the output channel count.</summary>
    private const int OutputOffset = 9;

    /// <summary>The offset of the uniform colour lookup table axis length.</summary>
    private const int GridOffset = 10;

    /// <summary>Checks and borrows the three tables of a legacy ICC tag.</summary>
    /// <param name="tag">The entire A2B tag, including the type signature.</param>
    /// <param name="expectedChannels">The number of inputs indicated by the data space.</param>
    /// <param name="xyzInput">Whether the input is XYZ and the optional matrix applies.</param>
    /// <returns>The validated pipeline with its profile bytes borrowed.</returns>
    /// <exception cref="InvalidDataException">The tag header, channel count or table bounds are invalid.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static IccLegacyLookupPipeline Read(ReadOnlySpan<byte> tag, int expectedChannels, bool xyzInput) =>
        Read(tag, expectedChannels, IccLookupColorLookupTable.ProfileConnectionSpaceChannels, xyzInput);

    /// <summary>Measures legacy tone tables and colour lookup table for either transform direction.</summary>
    /// <param name="tag">The entire lookup tag.</param>
    /// <param name="inputs">The expected input channel count.</param>
    /// <param name="outputs">The expected output channel count.</param>
    /// <param name="xyzInput">Whether the optional input XYZ matrix applies.</param>
    /// <returns>The validated stages borrowing their wire data.</returns>
    /// <exception cref="InvalidDataException">The tag header or element lengths are invalid.</exception>
    internal static IccLegacyLookupPipeline Read(ReadOnlySpan<byte> tag, int inputs, int outputs, bool xyzInput)
    {
        var bytes = tag[..sizeof(uint)].SequenceEqual("mft1"u8) ? 1 : sizeof(ushort);
        var header = bytes == 1 ? ShortHeader : LongHeader;
        if (tag.Length < header || tag[InputOffset] != inputs || tag[OutputOffset] != outputs)
        {
            throw new InvalidDataException("The ICC lookup header does not match the profile colour spaces.");
        }

        var grid = tag[GridOffset];
        var shape = ReadShape(tag, inputs, bytes, xyzInput);
        var inputLength = shape.InputEntries * inputs * bytes;
        var outputLength = shape.OutputEntries * outputs * bytes;
        var available = tag.Length - header - inputLength - outputLength;
        var lookupLength = MeasureGrid(grid, inputs, available, outputs * bytes);
        var input = tag.Slice(header, inputLength);
        var colorLookupTable = tag.Slice(header + inputLength, lookupLength);
        var output = tag.Slice(header + inputLength + lookupLength, outputLength);
        var matrix = xyzInput ? IccRedGreenBlueMatrix.Read(tag[MatrixOffset..]) : default;
        return new(input, new(colorLookupTable, bytes, grid, []), output, shape, matrix);
    }

    /// <summary>Evaluates the matrix, input tables, colour lookup table and output tables in ICC wire order.</summary>
    /// <param name="pipeline">The validated legacy lookup stages.</param>
    /// <param name="values">The caller's supplied device values.</param>
    /// <returns>The interpolated, normalized profile connection space codes.</returns>
    [SkipLocalsInit]
    internal static Vector128<float> Evaluate(scoped in IccLegacyLookupPipeline pipeline, ReadOnlySpan<float> values)
    {
        var shape = pipeline.Shape;
        Span<float> coordinates = stackalloc float[IccLookupColorLookupTable.MaximumChannels];
        Span<IccLookupAxis> axes = stackalloc IccLookupAxis[IccLookupColorLookupTable.MaximumChannels];
        return Evaluate(pipeline, values, coordinates[..shape.Channels], axes[..shape.Channels]);
    }

    /// <summary>Evaluates the pipeline using the active portion of an existing row workspace.</summary>
    /// <param name="pipeline">The validated legacy lookup stages.</param>
    /// <param name="values">The normalized device values.</param>
    /// <param name="coordinates">Scratch for each transformed device coordinate.</param>
    /// <param name="axes">The cells for colour lookup table interpolation.</param>
    /// <returns>The interpolated, normalized profile connection space codes.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector128<float> Evaluate(scoped in IccLegacyLookupPipeline pipeline, ReadOnlySpan<float> values, Span<float> coordinates, Span<IccLookupAxis> axes)
    {
        ReadInput(pipeline, values, coordinates);
        var color = IccLookupColorLookupTable.Sample(pipeline.ColorLookupTable, coordinates, axes);
        return ReadOutput(pipeline, color);
    }

    /// <summary>Builds the colour lookup table coordinate for each possible packed byte, once per row.</summary>
    /// <param name="pipeline">The input tone tables and colour lookup table geometry.</param>
    /// <param name="table">The caller's table of possible coordinates.</param>
    /// <param name="token">Cancels preparation between device channels.</param>
    internal static void PrepareByteTable(scoped in IccLegacyLookupPipeline pipeline, Span<IccLookupByteCell> table, CancellationToken token)
    {
        const int Values = byte.MaxValue + 1;
        const float Unit = 1F / byte.MaxValue;
        var shape = pipeline.Shape;
        var bytes = shape.Bytes;
        var entries = shape.InputEntries;
        var stride = bytes * IccLookupColorLookupTable.ProfileConnectionSpaceChannels;
        for (var channel = shape.Channels - 1; channel >= 0; channel--)
        {
            token.ThrowIfCancellationRequested();
            var points = pipeline.ColorLookupTable.Points(channel);
            var destination = table.Slice(channel * Values, Values);
            var curve = pipeline.Input.Slice(channel * entries * bytes, entries * bytes);
            for (var sample = 0; sample < destination.Length; sample++)
            {
                var value = Interpolate(curve, entries, bytes, sample * Unit);
                destination[sample] = IccLookupColorLookupTable.SelectCell(value, points, stride);
            }

            stride *= points;
        }
    }

    /// <summary>Applies the output curves to an interpolated colour lookup table value.</summary>
    /// <param name="pipeline">The validated output tone tables.</param>
    /// <param name="color">The interpolated coordinates in the output curves.</param>
    /// <returns>The normalized profile connection space codes.</returns>
    internal static Vector128<float> ReadOutput(scoped in IccLegacyLookupPipeline pipeline, Vector128<float> color)
    {
        var shape = pipeline.Shape;
        var stride = shape.OutputEntries * shape.Bytes;
        var output = pipeline.Output;
        return Vector128.Create(
            Interpolate(output, shape.OutputEntries, shape.Bytes, color.GetElement(0)),
            Interpolate(output[stride..], shape.OutputEntries, shape.Bytes, color.GetElement(1)),
            Interpolate(output[(stride + stride)..], shape.OutputEntries, shape.Bytes, color.GetElement(IccLookupColorLookupTable.ProfileConnectionSpaceChannels - 1)),
            0);
    }

    /// <summary>Applies one legacy output tone table per device channel.</summary>
    /// <param name="pipeline">The validated legacy stages.</param>
    /// <param name="components">Interpolated device values, replaced with the final tone responses.</param>
    internal static void ReadOutput(scoped in IccLegacyLookupPipeline pipeline, Span<float> components)
    {
        var bytes = pipeline.Shape.Bytes;
        var entries = pipeline.Shape.OutputEntries;
        var stride = entries * bytes;
        var tables = pipeline.Output;
        for (var index = 0; index < components.Length; index++)
        {
            components[index] = Interpolate(tables[(index * stride)..], entries, bytes, components[index]);
        }
    }

    /// <summary>Applies the optional XYZ matrix and samples the input curves.</summary>
    /// <param name="pipeline">The wire data and input layout.</param>
    /// <param name="source">The input values.</param>
    /// <param name="coordinates">The colour lookup table inputs to fill.</param>
    internal static void ReadInput(scoped in IccLegacyLookupPipeline pipeline, ReadOnlySpan<float> source, Span<float> coordinates)
    {
        var shape = pipeline.Shape;
        var entries = shape.InputEntries;
        var stride = entries * shape.Bytes;
        var curves = pipeline.Input;
        if (shape.XyzInput)
        {
            var xyz = pipeline.Matrix.Multiply(source[0], source[1], source[IccLookupColorLookupTable.ProfileConnectionSpaceChannels - 1]);
            coordinates[0] = Interpolate(curves, entries, shape.Bytes, (float)xyz.X);
            coordinates[1] = Interpolate(curves[stride..], entries, shape.Bytes, (float)xyz.Y);
            coordinates[IccLookupColorLookupTable.ProfileConnectionSpaceChannels - 1] = Interpolate(curves[(stride + stride)..], entries, shape.Bytes, (float)xyz.Z);
            return;
        }

        for (var index = 0; index < coordinates.Length; index++)
        {
            coordinates[index] = Interpolate(curves[(index * stride)..], entries, shape.Bytes, source[index]);
        }
    }

    /// <summary>Reads the fixed or explicit input and output tone table lengths.</summary>
    /// <param name="source">The legacy tag.</param>
    /// <param name="channels">The number of input channels.</param>
    /// <param name="bytes">The byte width of a table entry.</param>
    /// <param name="xyzInput">Whether the optional matrix applies.</param>
    /// <returns>The lengths in entries, per channel.</returns>
    /// <exception cref="InvalidDataException">A 16-bit table has an invalid entry count.</exception>
    private static IccLegacyLookupShape ReadShape(ReadOnlySpan<byte> source, int channels, int bytes, bool xyzInput)
    {
        const int FixedEntries = byte.MaxValue + 1;
        const int MinimumEntries = 2;
        const int MaximumEntries = 4096;
        if (bytes == 1)
        {
            return new(FixedEntries, FixedEntries, channels, bytes, xyzInput);
        }

        var input = BinaryPrimitives.ReadUInt16BigEndian(source[ShortHeader..]);
        var output = BinaryPrimitives.ReadUInt16BigEndian(source[(ShortHeader + sizeof(ushort))..]);
        return input is >= MinimumEntries and <= MaximumEntries && output is >= MinimumEntries and <= MaximumEntries
            ? new(input, output, channels, bytes, xyzInput)
            : throw new InvalidDataException("The ICC lut16Type table entry count is invalid.");
    }

    /// <summary>Bounds repeated grid multiplication against the tag before slicing any table.</summary>
    /// <param name="points">The number of nodes along each axis.</param>
    /// <param name="channels">The count of device-input axes.</param>
    /// <param name="available">The remaining bytes after reserving the tone tables.</param>
    /// <param name="nodeBytes">The colour lookup table bytes per complete node.</param>
    /// <returns>The complete colour lookup table length.</returns>
    /// <exception cref="InvalidDataException">The grid is incomplete or cannot fit inside the tag.</exception>
    private static int MeasureGrid(int points, int channels, int available, int nodeBytes)
    {
        const int MinimumPoints = 2;
        var length = nodeBytes;
        if (points < MinimumPoints)
        {
            throw new InvalidDataException("The ICC lookup grid must have at least two nodes on each axis.");
        }

        var bound = available / points;
        for (var axis = 0; axis < channels; axis++)
        {
            if (length > bound)
            {
                throw new InvalidDataException("The ICC lookup tables extend beyond the tag.");
            }

            length *= points;
        }

        return length;
    }

    /// <summary>Linearly samples one normalized tone table, including its endpoints.</summary>
    /// <param name="table">The table starting at this channel.</param>
    /// <param name="entries">The number of entries in the channel.</param>
    /// <param name="bytes">The byte width of each entry.</param>
    /// <param name="value">The input value in the table's domain.</param>
    /// <returns>The interpolated table response.</returns>
    private static float Interpolate(ReadOnlySpan<byte> table, int entries, int bytes, float value)
    {
        var position = IccLookupColorLookupTable.Unit(value) * (entries - 1);
        var lower = (int)position;
        var offset = lower * bytes;
        var first = IccLookupColorLookupTable.ReadUnit(table, offset, bytes);
        var fraction = position - lower;
        return fraction <= 0 ? first : first + ((IccLookupColorLookupTable.ReadUnit(table, offset + bytes, bytes) - first) * fraction);
    }
}
