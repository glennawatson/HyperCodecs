// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Video.Ffv1;

namespace HyperCodecs.Tests;

/// <summary>Checks encoder output by parsing the stable range-coded RFC 9043 packet syntax.</summary>
internal static class Ffv1PacketTestReader
{
    /// <summary>The size of a CRC-protected version 3 slice footer.</summary>
    private const int FooterBytes = sizeof(uint) + sizeof(uint);

    /// <summary>The maximum number of symbols that make up one quantizer set.</summary>
    private const int Quantizers = 5;

    /// <summary>The number of bits above the footer's error status.</summary>
    private const int StatusBits = 8;

    /// <summary>The expected single quantizer run minus one.</summary>
    private const int QuantizerRun = 127;

    /// <summary>Reads the configuration, checking that the packet and format fields agree.</summary>
    /// <param name="data">The Configuration Record, including its CRC.</param>
    /// <param name="format">The requested frame format.</param>
    /// <returns>The parsed grid dimensions.</returns>
    /// <exception cref="InvalidDataException">The record differs from the expected profile.</exception>
    internal static Ffv1SliceGrid ReadGrid(ReadOnlySpan<byte> data, Ffv1Format format)
    {
        Check(Ffv1Parity.Append(data, 0) == 0);
        var reader = new Ffv1TestRangeReader(data[..^sizeof(uint)]);
        Span<byte> states = stackalloc byte[Ffv1RangeStates.SymbolContexts];
        states.Fill(Ffv1RangeStates.Initial);
        CheckColorParameters(ref reader, states, format);
        var columns = reader.ReadInteger(states, signed: false) + 1;
        var rows = reader.ReadInteger(states, signed: false) + 1;
        Check(reader.ReadInteger(states, signed: false) == 1);
        CheckQuantizers(ref reader);
        Check(!reader.ReadBit(ref states[0]));
        Check(reader.ReadInteger(states, signed: false) == 1);
        Check(reader.ReadInteger(states, signed: false) == 1);
        return new(columns, rows);
    }

    /// <summary>Decodes each slice into separate planes and checks the size and CRC of each slice.</summary>
    /// <param name="packet">The complete coded packet.</param>
    /// <param name="format">The supplied full-frame geometry.</param>
    /// <param name="grid">The quantizer and grid description found in the configuration.</param>
    /// <param name="samples">The planes to fill in contiguous Y, Cb and Cr order, excluding absent planes.</param>
    /// <param name="cancellationToken">Cancels between slices.</param>
    /// <exception cref="InvalidDataException">The packet has unexpected syntax, size, or parity.</exception>
    internal static void ReadPacket(ReadOnlySpan<byte> packet, Ffv1Format format, Ffv1SliceGrid grid, Span<byte> samples, CancellationToken cancellationToken)
    {
        for (var row = grid.Rows - 1; row >= 0; row--)
        {
            for (var column = grid.Columns - 1; column >= 0; column--)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var lengthAndStatus = BinaryPrimitives.ReadUInt32BigEndian(packet[^FooterBytes..]);
                Check((lengthAndStatus & byte.MaxValue) == 0);
                var size = (int)(lengthAndStatus >> StatusBits) + FooterBytes;
                var data = packet[^size..];
                Check(Ffv1Parity.Append(data, 0) == 0);
                ReadSlice(data[..^FooterBytes], format, grid.GetSlice(format, column, row), samples);
                packet = packet[..^size];
            }
        }

        Check(packet.IsEmpty);
    }

    /// <summary>Validates the configuration fields before the slice grid.</summary>
    /// <param name="reader">The arithmetic decoder at the start of the parameters.</param>
    /// <param name="states">The parameter syntax's probability table.</param>
    /// <param name="format">The requested encoder format.</param>
    private static void CheckColorParameters(scoped ref Ffv1TestRangeReader reader, scoped Span<byte> states, Ffv1Format format)
    {
        const int Version = 3;
        const int MicroVersion = 4;
        const int SamplePrecision = 8;
        Check(reader.ReadInteger(states, signed: false) == Version);
        Check(reader.ReadInteger(states, signed: false) == MicroVersion);
        Check(reader.ReadInteger(states, signed: false) == 1);
        Check(reader.ReadInteger(states, signed: false) == 0);
        Check(reader.ReadInteger(states, signed: false) == SamplePrecision);
        Check(reader.ReadBit(ref states[0]) == (format.PixelFormat == Ffv1PixelFormat.LumaChroma444));
        Check(reader.ReadInteger(states, signed: false) == 0);
        Check(reader.ReadInteger(states, signed: false) == 0);
        Check(!reader.ReadBit(ref states[0]));
    }

    /// <summary>Verifies the five zero-valued quantizers advertised by this writer.</summary>
    /// <param name="reader">The arithmetic decoder at the start of the table set.</param>
    private static void CheckQuantizers(scoped ref Ffv1TestRangeReader reader)
    {
        Span<byte> states = stackalloc byte[Ffv1RangeStates.SymbolContexts];
        for (var quantizer = 0; quantizer < Quantizers; quantizer++)
        {
            states.Fill(Ffv1RangeStates.Initial);
            Check(reader.ReadInteger(states, signed: false) == QuantizerRun);
        }
    }

    /// <summary>Checks the header, decodes the planes, and consumes the terminating binary symbol.</summary>
    /// <param name="data">The slice's arithmetic data, without its footer.</param>
    /// <param name="format">The frame format.</param>
    /// <param name="slice">The expected slice bounds.</param>
    /// <param name="samples">The output planes.</param>
    private static void ReadSlice(ReadOnlySpan<byte> data, Ffv1Format format, Ffv1Slice slice, Span<byte> samples)
    {
        var reader = new Ffv1TestRangeReader(data);
        CheckHeader(ref reader, slice);
        Span<byte> states = stackalloc byte[Ffv1RangeStates.SymbolContexts];
        states.Fill(Ffv1RangeStates.Initial);
        var area = format.Width * format.Height;
        ReadPlane(ref reader, states, samples[..area], format.Width, slice);
        if (format.PixelFormat == Ffv1PixelFormat.LumaChroma444)
        {
            states.Fill(Ffv1RangeStates.Initial);
            ReadPlane(ref reader, states, samples.Slice(area, area), format.Width, slice);
            ReadPlane(ref reader, states, samples[^area..], format.Width, slice);
        }

        var sentinelState = (byte)(Ffv1RangeStates.Initial + 1);
        Check(!reader.ReadBit(ref sentinelState));
    }

    /// <summary>Confirms a slice covers exactly one grid cell with no aspect ratio override.</summary>
    /// <param name="reader">The range decoder, before any slice bits are consumed.</param>
    /// <param name="slice">The expected grid coordinates.</param>
    private static void CheckHeader(scoped ref Ffv1TestRangeReader reader, Ffv1Slice slice)
    {
        const int Progressive = 3;
        if (slice.Column == 0 && slice.Row == 0)
        {
            var keyframeState = Ffv1RangeStates.Initial;
            Check(reader.ReadBit(ref keyframeState));
        }

        Span<byte> states = stackalloc byte[Ffv1RangeStates.SymbolContexts];
        states.Fill(Ffv1RangeStates.Initial);
        Check(reader.ReadInteger(states, signed: false) == slice.Column);
        Check(reader.ReadInteger(states, signed: false) == slice.Row);
        Check(reader.ReadInteger(states, signed: false) == 0);
        Check(reader.ReadInteger(states, signed: false) == 0);
        Check(reader.ReadInteger(states, signed: false) == 0);
        Check(reader.ReadInteger(states, signed: false) == 0);
        Check(reader.ReadInteger(states, signed: false) == Progressive);
        Check(reader.ReadInteger(states, signed: false) == 0);
        Check(reader.ReadInteger(states, signed: false) == 0);
    }

    /// <summary>Reconstructs one plane by combining decoded residuals with the scalar median.</summary>
    /// <param name="reader">The arithmetic decoder for the current slice.</param>
    /// <param name="states">The component group's probability states.</param>
    /// <param name="plane">The full-size output plane.</param>
    /// <param name="stride">The full frame width.</param>
    /// <param name="slice">The slice sample rectangle.</param>
    private static void ReadPlane(scoped ref Ffv1TestRangeReader reader, scoped Span<byte> states, Span<byte> plane, int stride, Ffv1Slice slice)
    {
        var start = (slice.Y * stride) + slice.X;
        for (var y = 0; y < slice.Height; y++)
        {
            for (var x = 0; x < slice.Width; x++)
            {
                var index = start + (y * stride) + x;
                var prediction = Predict(plane, index, stride, x, y);
                plane[index] = (byte)(prediction + reader.ReadInteger(states, signed: true));
            }
        }
    }

    /// <summary>Evaluates the median of the left, upper, and gradient estimates.</summary>
    /// <param name="plane">The full-size output plane.</param>
    /// <param name="index">The current sample offset.</param>
    /// <param name="stride">The full frame width.</param>
    /// <param name="x">The current sample's slice column.</param>
    /// <param name="y">The current sample's slice row.</param>
    /// <returns>The predicted value based only on decoded samples.</returns>
    private static int Predict(ReadOnlySpan<byte> plane, int index, int stride, int x, int y)
    {
        if (y == 0)
        {
            return x == 0 ? 0 : plane[index - 1];
        }

        var top = plane[index - stride];
        if (x == 0)
        {
            return top;
        }

        var left = plane[index - 1];
        return Math.Clamp(left + top - plane[index - stride - 1], Math.Min(left, top), Math.Max(left, top));
    }

    /// <summary>Rejects a packet that violates the chosen RFC 9043 profile.</summary>
    /// <param name="matches">Whether the syntax matched the profile.</param>
    /// <exception cref="InvalidDataException">The field did not match the expected value.</exception>
    private static void Check(bool matches)
    {
        if (!matches)
        {
            throw new InvalidDataException("The FFV1 field does not match the expected profile.");
        }
    }
}
