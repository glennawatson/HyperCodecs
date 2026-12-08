// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Tests;

/// <summary>Independently reads the ProRes packets produced during tests.</summary>
internal static class ProResTestFrameReader
{
    /// <summary>The offset of the frame header.</summary>
    private const int FrameHeader = 8;

    /// <summary>The absolute offset of the luma width.</summary>
    private const int WidthOffset = 16;

    /// <summary>The absolute offset of the picture height.</summary>
    private const int HeightOffset = 18;

    /// <summary>The size of a macroblock side in luma samples.</summary>
    private const int MacroblockSide = 16;

    /// <summary>The shift of the five-bit header size field.</summary>
    private const int HeaderShift = 3;

    /// <summary>The shift of the logarithmic slice width field.</summary>
    private const int DesiredWidthShift = 4;

    /// <summary>The mask of the logarithmic slice width field after shifting.</summary>
    private const int DesiredWidthMask = 0x03;

    /// <summary>The slice count offset in a picture header.</summary>
    private const int SliceCountPosition = 5;

    /// <summary>The target slice width field offset in the picture header.</summary>
    private const int SliceWidthPosition = 7;

    /// <summary>The byte offset of luma data length in each slice header.</summary>
    private const int LumaLengthPosition = 2;

    /// <summary>The byte offset of blue chroma data length in each slice header.</summary>
    private const int ChromaBlueLengthPosition = 4;

    /// <summary>The last exponent-free quantization index.</summary>
    private const int DirectScaleLimit = 128;

    /// <summary>The scale increment of indices in the high range.</summary>
    private const int ExponentScaleStep = 4;

    /// <summary>Reconstructs the display area from SMPTE RDD 36 picture, slice and component structures.</summary>
    /// <param name="frame">The exact coded frame supplied by the test.</param>
    /// <param name="cancellationToken">Cancels reading between slices.</param>
    /// <returns>The reconstructed 10-bit planes.</returns>
    /// <exception cref="InvalidDataException">Slice lengths do not exactly cover the test picture.</exception>
    internal static ProResTestFrame Read(ReadOnlySpan<byte> frame, CancellationToken cancellationToken)
    {
        var width = BinaryPrimitives.ReadUInt16BigEndian(frame[WidthOffset..]);
        var height = BinaryPrimitives.ReadUInt16BigEndian(frame[HeightOffset..]);
        var chromaWidth = (width + 1) >> 1;
        var result = new ProResTestFrame(width, height, new ushort[width * height], new ushort[chromaWidth * height], new ushort[chromaWidth * height]);
        var pictureOffset = FrameHeader + BinaryPrimitives.ReadUInt16BigEndian(frame[FrameHeader..]);
        var picture = frame[pictureOffset..];
        var remaining = ReadSlices(picture, result, cancellationToken);
        if (!remaining.IsEmpty || BinaryPrimitives.ReadUInt32BigEndian(frame) != frame.Length
            || BinaryPrimitives.ReadUInt32BigEndian(picture[1..]) != picture.Length)
        {
            throw new InvalidDataException("The slice table does not describe the exact test frame size.");
        }

        return result;
    }

    /// <summary>Reads each declared slice and reconstructs its displayed pixels.</summary>
    /// <param name="picture">The coded picture.</param>
    /// <param name="target">The destination frame planes.</param>
    /// <param name="cancellationToken">Cancels reading between slices.</param>
    /// <returns>The unused bytes after the final slice.</returns>
    private static ReadOnlySpan<byte> ReadSlices(ReadOnlySpan<byte> picture, ProResTestFrame target, CancellationToken cancellationToken)
    {
        var macroblockColumns = (target.Width + MacroblockSide - 1) / MacroblockSide;
        var macroblockRows = (target.Height + MacroblockSide - 1) / MacroblockSide;
        var desiredWidth = 1 << ((picture[SliceWidthPosition] >> DesiredWidthShift) & DesiredWidthMask);
        var count = BinaryPrimitives.ReadUInt16BigEndian(picture[SliceCountPosition..]);
        var table = picture.Slice(picture[0] >> HeaderShift, count * sizeof(ushort));
        var slices = picture[((picture[0] >> HeaderShift) + table.Length)..];
        for (var row = 0; row < macroblockRows; row++)
        {
            ReadRow(target, desiredWidth, macroblockColumns, row, ref table, ref slices, cancellationToken);
        }

        return slices;
    }

    /// <summary>Advances through the entries of one macroblock row in picture order.</summary>
    /// <param name="target">The reconstructed planes.</param>
    /// <param name="desiredWidth">The first slice width attempted at the start of the row.</param>
    /// <param name="columns">The row width in macroblocks.</param>
    /// <param name="row">The current macroblock row.</param>
    /// <param name="table">The remaining slice size entries.</param>
    /// <param name="slices">The remaining slices.</param>
    /// <param name="cancellationToken">Cancels reading between slices.</param>
    private static void ReadRow(
        ProResTestFrame target,
        int desiredWidth,
        int columns,
        int row,
        ref ReadOnlySpan<byte> table,
        ref ReadOnlySpan<byte> slices,
        CancellationToken cancellationToken)
    {
        for (var column = 0; column < columns; column += desiredWidth)
        {
            cancellationToken.ThrowIfCancellationRequested();
            while (desiredWidth > columns - column)
            {
                desiredWidth >>= 1;
            }

            var length = BinaryPrimitives.ReadUInt16BigEndian(table);
            var encoded = slices[..length];
            var index = encoded[1];
            var scale = index <= DirectScaleLimit ? index : DirectScaleLimit + ((index - DirectScaleLimit) * ExponentScaleStep);
            RenderSlice(encoded, target, new(column, row, desiredWidth, scale));
            table = table[sizeof(ushort)..];
            slices = slices[length..];
        }
    }

    /// <summary>Reads the lengths and reconstructs the three slice components.</summary>
    /// <param name="encoded">The coded slice.</param>
    /// <param name="frame">The reconstructed frame.</param>
    /// <param name="slice">The slice geometry and quantization scale.</param>
    private static void RenderSlice(ReadOnlySpan<byte> encoded, ProResTestFrame frame, ProResTestSlice slice)
    {
        const int LumaBlockColumns = 2;
        var lumaLength = BinaryPrimitives.ReadUInt16BigEndian(encoded[LumaLengthPosition..]);
        var blueLength = BinaryPrimitives.ReadUInt16BigEndian(encoded[ChromaBlueLengthPosition..]);
        var data = encoded[(encoded[0] >> HeaderShift)..];
        var chromaWidth = (frame.Width + 1) >> 1;
        ProResTestInverseDiscreteCosineTransform.Render(data[..lumaLength], slice, LumaBlockColumns, frame.Width, frame.Luma);
        ProResTestInverseDiscreteCosineTransform.Render(data.Slice(lumaLength, blueLength), slice, 1, chromaWidth, frame.ChromaBlue);
        ProResTestInverseDiscreteCosineTransform.Render(data[(lumaLength + blueLength)..], slice, 1, chromaWidth, frame.ChromaRed);
    }
}
