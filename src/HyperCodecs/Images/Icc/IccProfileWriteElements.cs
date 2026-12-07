// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;

namespace HyperCodecs.Images.Icc;

/// <summary>Writes ICC v2.2 values and matrix profile elements.</summary>
internal static class IccProfileWriteElements
{
    /// <summary>The payload size of one XYZ number.</summary>
    internal const int XyzBytes = 3 * sizeof(int);

    /// <summary>The curve sample count preceding the 16-bit entries.</summary>
    internal const int CurveCountBytes = sizeof(uint);

    /// <summary>Space consumed by an ASCII null terminator.</summary>
    internal const int TerminatorBytes = 1;

    /// <summary>The payload size of a description excluding its ASCII characters.</summary>
    internal const int DescriptionOverhead = sizeof(uint) + TerminatorBytes + UnicodeHeaderBytes + ScriptCodeHeaderBytes + ScriptCodeBytes;

    /// <summary>The Unicode language and character count fields.</summary>
    private const int UnicodeHeaderBytes = 2 * sizeof(uint);

    /// <summary>The ScriptCode code and character count fields.</summary>
    private const int ScriptCodeHeaderBytes = sizeof(ushort) + sizeof(byte);

    /// <summary>The fixed storage for an optional ScriptCode string.</summary>
    private const int ScriptCodeBytes = 67;

    /// <summary>The divisor of a signed 15.16 number.</summary>
    private const double FixedPoint = 65_536.0;

    /// <summary>The largest nonnegative tristimulus value that can be encoded.</summary>
    private const double MaximumXyz = int.MaxValue / FixedPoint;

    /// <summary>The maximum number of curve values or text characters processed between cancellation checks.</summary>
    private const int ValuesPerBlock = 4_096;

    /// <summary>Writes an invariant ASCII description with empty Unicode and ScriptCode descriptions.</summary>
    /// <param name="payload">The description payload after its reserved word.</param>
    /// <param name="text">The invariant profile name.</param>
    /// <param name="cancellationToken">Cancels text encoding.</param>
    internal static void WriteDescription(Span<byte> payload, string text, CancellationToken cancellationToken)
    {
        BinaryPrimitives.WriteUInt32BigEndian(payload, (uint)text.Length + TerminatorBytes);
        WriteAscii(payload[sizeof(uint)..], text, cancellationToken);
        payload[(sizeof(uint) + text.Length)..].Clear();
    }

    /// <summary>Writes null-terminated ASCII copyright text.</summary>
    /// <param name="payload">The text payload after its reserved word.</param>
    /// <param name="text">The copyright information.</param>
    /// <param name="cancellationToken">Cancels text encoding.</param>
    internal static void WriteCopyright(Span<byte> payload, string text, CancellationToken cancellationToken)
    {
        WriteAscii(payload, text, cancellationToken);
        payload[^1] = 0;
    }

    /// <summary>Writes the three nonnegative signed 15.16 XYZ components.</summary>
    /// <param name="payload">The XYZ number storage.</param>
    /// <param name="color">The tristimulus value.</param>
    internal static void WriteXyz(Span<byte> payload, IccXyz color)
    {
        var (x, y, z) = color;
        WriteFixedPoint(payload, x);
        WriteFixedPoint(payload[sizeof(int)..], y);
        WriteFixedPoint(payload[(XyzBytes - sizeof(int))..], z);
    }

    /// <summary>Writes a curve count followed by the unsigned big-endian entries.</summary>
    /// <param name="payload">The curve payload after its reserved word.</param>
    /// <param name="entries">The encoded gamma or samples.</param>
    /// <param name="cancellationToken">Cancels curve encoding.</param>
    internal static void WriteCurve(Span<byte> payload, ReadOnlySpan<ushort> entries, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (entries.Length == 1)
        {
            ArgumentOutOfRangeException.ThrowIfZero(entries[0], nameof(entries));
        }

        BinaryPrimitives.WriteUInt32BigEndian(payload, (uint)entries.Length);
        var samples = MemoryMarshal.Cast<byte, ushort>(payload[CurveCountBytes..]);
        while (!entries.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = Math.Min(entries.Length, ValuesPerBlock);
            WriteBigEndianWords(entries[..count], samples[..count]);
            entries = entries[count..];
            samples = samples[count..];
        }
    }

    /// <summary>Writes an ordered sequence of 16-bit values in network byte order.</summary>
    /// <param name="source">Values in native byte order.</param>
    /// <param name="destination">Storage for the big-endian representation.</param>
    internal static void WriteBigEndianWords(ReadOnlySpan<ushort> source, Span<ushort> destination)
    {
        // The BCL reverses bulk values with SIMD where available and uses scalar writes otherwise.
        if (BitConverter.IsLittleEndian)
        {
            BinaryPrimitives.ReverseEndianness(source, destination);
        }
        else
        {
            source.CopyTo(destination);
        }
    }

    /// <summary>Transcodes ASCII without replacement or embedded terminators.</summary>
    /// <param name="destination">Storage for the ASCII bytes.</param>
    /// <param name="text">The source text, excluding its terminator.</param>
    /// <param name="cancellationToken">Cancels text encoding.</param>
    /// <exception cref="ArgumentException">The text contains a null character or a non-ASCII code unit.</exception>
    private static void WriteAscii(Span<byte> destination, ReadOnlySpan<char> text, CancellationToken cancellationToken)
    {
        while (!text.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = Math.Min(text.Length, ValuesPerBlock);
            var block = text[..count];
            if (block.Contains('\0') || Ascii.FromUtf16(block, destination[..count], out _) != OperationStatus.Done)
            {
                throw new ArgumentException("ICC v2 profile strings must contain only non-null ASCII characters.", nameof(text));
            }

            text = text[count..];
            destination = destination[count..];
        }
    }

    /// <summary>Writes a nonnegative XYZ component as signed 15.16 fixed point.</summary>
    /// <param name="destination">The four-byte field.</param>
    /// <param name="value">The component value before rounding.</param>
    /// <exception cref="ArgumentOutOfRangeException">The component is NaN or outside the representable range.</exception>
    private static void WriteFixedPoint(Span<byte> destination, double value)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(value, double.NaN);
        ArgumentOutOfRangeException.ThrowIfNegative(value);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(value, MaximumXyz);
        BinaryPrimitives.WriteInt32BigEndian(destination, (int)Math.Round(value * FixedPoint));
    }
}
