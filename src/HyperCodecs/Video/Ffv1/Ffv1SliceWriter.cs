// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Video.Ffv1;

/// <summary>Writes a complete CRC-protected slice under RFC 9043 sections 4.4 through 4.9.</summary>
internal static class Ffv1SliceWriter
{
    /// <summary>The code for a frame with progressive row order.</summary>
    private const int Progressive = 3;

    /// <summary>The position of the 24-bit slice length above the error status byte.</summary>
    private const int LengthShift = 8;

    /// <summary>The bytes used by the length, status and parity at the end of a slice.</summary>
    private const int FooterBytes = sizeof(uint) + sizeof(uint);

    /// <summary>Writes one header, its packed residuals and the footer without seeking.</summary>
    /// <param name="planes">The complete input planes.</param>
    /// <param name="format">The agreed frame geometry and plane layout.</param>
    /// <param name="slice">The grid coordinates and exact sample bounds.</param>
    /// <param name="destination">The writer receiving the next slice.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    internal static void Write(scoped Ffv1Planes<byte> planes, Ffv1Format format, Ffv1Slice slice, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Span<byte> buffer = stackalloc byte[Ffv1Encoder.RangeWriteBatch];
        var coder = new Ffv1RangeWriter(destination, buffer);
        WriteHeader(ref coder, slice);
        if (format.Coding == Ffv1Coding.GolombRice)
        {
            WriteSentinel(ref coder);
            var bits = new Ffv1RiceBitWriter(destination, buffer, coder.WrittenCount, coder.Parity);
            WriteRiceContent(ref bits, planes, format, slice, cancellationToken);
            bits.Finish();
            WriteFooter(destination, bits.WrittenCount, bits.Parity);
            return;
        }

        WriteContent(ref coder, planes, format, slice, cancellationToken);
        WriteSentinel(ref coder);
        WriteFooter(destination, coder.WrittenCount, coder.Parity);
    }

    /// <summary>Appends a range-coded high-precision slice with its CRC.</summary>
    /// <param name="planes">The high-precision source planes.</param>
    /// <param name="format">The agreed frame geometry and precision.</param>
    /// <param name="slice">The grid coordinates and exact sample bounds.</param>
    /// <param name="destination">The writer receiving the next slice.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    internal static void WriteWide(scoped Ffv1Planes<ushort> planes, Ffv1Format format, Ffv1Slice slice, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Span<byte> buffer = stackalloc byte[Ffv1Encoder.RangeWriteBatch];
        var coder = new Ffv1RangeWriter(destination, buffer);
        WriteHeader(ref coder, slice);
        Ffv1WideEncoder.WriteContent(ref coder, planes, format, slice, cancellationToken);
        WriteSentinel(ref coder);
        WriteFooter(destination, coder.WrittenCount, coder.Parity);
    }

    /// <summary>Terminates the arithmetic data with the RFC 9043 §3.8.1.1.1 sentinel.</summary>
    /// <param name="coder">The arithmetic writer at the transition to Rice data or to the footer.</param>
    private static void WriteSentinel(scoped ref Ffv1RangeWriter coder)
    {
        var sentinelState = (byte)(Ffv1RangeStates.Initial + 1);
        coder.WriteBit(ref sentinelState, false);
        coder.Finish();
    }

    /// <summary>Records the slice grid position and marks the first slice's containing frame as a keyframe.</summary>
    /// <param name="coder">The freshly initialized range writer for this slice.</param>
    /// <param name="slice">The grid position; each slice covers exactly one cell.</param>
    private static void WriteHeader(scoped ref Ffv1RangeWriter coder, Ffv1Slice slice)
    {
        if (slice.Column == 0 && slice.Row == 0)
        {
            var keyframeState = Ffv1RangeStates.Initial;
            coder.WriteBit(ref keyframeState, true);
        }

        Span<byte> states = stackalloc byte[Ffv1RangeStates.SymbolContexts];
        states.Fill(Ffv1RangeStates.Initial);
        coder.WriteInteger(states, slice.Column, signed: false);
        coder.WriteInteger(states, slice.Row, signed: false);
        coder.WriteInteger(states, 0, signed: false); // Width of one grid cell.
        coder.WriteInteger(states, 0, signed: false); // Height of one grid cell.
        coder.WriteInteger(states, 0, signed: false); // Luma quantizer set index.
        coder.WriteInteger(states, 0, signed: false); // Version 3 includes the chroma index even for grayscale.
        coder.WriteInteger(states, Progressive, signed: false);
        coder.WriteInteger(states, 0, signed: false); // Unknown sample aspect ratio numerator.
        coder.WriteInteger(states, 0, signed: false); // Unknown sample aspect ratio denominator.
    }

    /// <summary>Writes YCbCr color-space planes in their entirety, in plane order.</summary>
    /// <param name="coder">The arithmetic writer following the slice header.</param>
    /// <param name="planes">The input plane views.</param>
    /// <param name="format">The frame dimensions and plane layout.</param>
    /// <param name="slice">The sample rectangle.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    private static void WriteContent(scoped ref Ffv1RangeWriter coder, scoped Ffv1Planes<byte> planes, Ffv1Format format, Ffv1Slice slice, CancellationToken cancellationToken)
    {
        Span<byte> states = stackalloc byte[Ffv1RangeStates.SymbolContexts];
        states.Fill(Ffv1RangeStates.Initial);
        WritePlane(ref coder, states, planes.Y, format.Width, slice, cancellationToken);
        if (format.PixelFormat == Ffv1PixelFormat.Gray8)
        {
            return;
        }

        // Section 3.6 uses one context model for both color-difference planes.
        states.Fill(Ffv1RangeStates.Initial);
        WritePlane(ref coder, states, planes.ChromaBlue, format.Width, slice, cancellationToken);
        WritePlane(ref coder, states, planes.ChromaRed, format.Width, slice, cancellationToken);
    }

    /// <summary>Writes the luma and optional chroma planes in Golomb-Rice coding order.</summary>
    /// <param name="bits">The slice's bit writer after its arithmetic sentinel.</param>
    /// <param name="planes">The input planes in frame order.</param>
    /// <param name="format">The frame dimensions and pixel format.</param>
    /// <param name="slice">The slice's source rectangle.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    private static void WriteRiceContent(scoped ref Ffv1RiceBitWriter bits, scoped Ffv1Planes<byte> planes, Ffv1Format format, Ffv1Slice slice, CancellationToken cancellationToken)
    {
        var state = Ffv1RiceState.Initial;
        Ffv1RiceEncoder.WritePlane(ref bits, planes.Y, format.Width, slice, ref state, cancellationToken);
        if (format.PixelFormat == Ffv1PixelFormat.Gray8)
        {
            return;
        }

        state = Ffv1RiceState.Initial;
        Ffv1RiceEncoder.WritePlane(ref bits, planes.ChromaBlue, format.Width, slice, ref state, cancellationToken);
        Ffv1RiceEncoder.WritePlane(ref bits, planes.ChromaRed, format.Width, slice, ref state, cancellationToken);
    }

    /// <summary>Writes one plane using only data within the co-located slice.</summary>
    /// <param name="coder">The slice's arithmetic writer.</param>
    /// <param name="states">The probability states for this component group.</param>
    /// <param name="plane">The entire component plane in row order.</param>
    /// <param name="stride">The number of samples in a full frame row.</param>
    /// <param name="slice">The sample rectangle.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    private static void WritePlane(scoped ref Ffv1RangeWriter coder, scoped Span<byte> states, scoped ReadOnlySpan<byte> plane, int stride, Ffv1Slice slice, CancellationToken cancellationToken)
    {
        var offset = (slice.Y * stride) + slice.X;
        var above = plane.Slice(offset, slice.Width);
        cancellationToken.ThrowIfCancellationRequested();
        WriteFirstRow(ref coder, states, above);

        Span<byte> scratch = stackalloc byte[Ffv1SliceGrid.MaximumSliceEdge];
        var residuals = scratch[..slice.Width];
        for (var row = 1; row < slice.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            offset += stride;
            var current = plane.Slice(offset, slice.Width);
            Ffv1Prediction.Subtract(current, above, residuals, Vector128.IsHardwareAccelerated);
            foreach (var residual in residuals)
            {
                coder.WriteInteger(states, (sbyte)residual, signed: true);
            }

            above = current;
        }
    }

    /// <summary>Encodes the top row where both upper and diagonal neighbors are zero.</summary>
    /// <param name="coder">The slice's arithmetic writer.</param>
    /// <param name="states">The probability states at the start of this plane.</param>
    /// <param name="row">The first sample row in this slice.</param>
    private static void WriteFirstRow(scoped ref Ffv1RangeWriter coder, scoped Span<byte> states, scoped ReadOnlySpan<byte> row)
    {
        byte left = 0;
        foreach (var sample in row)
        {
            coder.WriteInteger(states, (sbyte)(sample - left), signed: true);
            left = sample;
        }
    }

    /// <summary>Completes the length and verifies the slice by a zero-remainder CRC.</summary>
    /// <param name="destination">The frame writer at the end of the arithmetic payload.</param>
    /// <param name="length">The payload length, excluding the entire footer.</param>
    /// <param name="parity">The arithmetic payload's CRC remainder.</param>
    private static void WriteFooter(IBufferWriter<byte> destination, int length, uint parity)
    {
        var footer = destination.GetSpan(FooterBytes)[..FooterBytes];
        BinaryPrimitives.WriteUInt32BigEndian(footer, (uint)length << LengthShift);
        var remainder = Ffv1Parity.Append(footer[..sizeof(uint)], parity);
        BinaryPrimitives.WriteUInt32BigEndian(footer[sizeof(uint)..], remainder);
        destination.Advance(FooterBytes);
    }
}
