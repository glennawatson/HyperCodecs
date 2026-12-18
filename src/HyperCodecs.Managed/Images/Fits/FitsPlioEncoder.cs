// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images.Fits;

/// <summary>Writes lossless pixel masks using the PLIO instructions in section 6.3 of the FITS convention.</summary>
internal static class FitsPlioEncoder
{
    /// <summary>Encodes native samples directly into the operation's compressed heap.</summary>
    /// <param name="source">The nonempty native tile.</param>
    /// <param name="width">The logical sample width.</param>
    /// <param name="heap">The mutable pooled storage for compressed tiles.</param>
    /// <param name="offset">The start of the tile in the heap.</param>
    /// <param name="token">Cancels encoding between runs.</param>
    /// <returns>The number of compressed bytes.</returns>
    internal static int Encode(ReadOnlySpan<byte> source, int width, ref byte[]? heap, int offset, CancellationToken token)
    {
        var writer = new FitsPlioInstructionWriter(ref heap, offset);
        switch (width)
        {
            case sizeof(byte):
            {
                WriteRuns(source, ref writer, token);
                break;
            }

            case sizeof(short):
            {
                WriteRuns(MemoryMarshal.Cast<byte, short>(source), ref writer, token);
                break;
            }

            case sizeof(int):
            {
                WriteRuns(MemoryMarshal.Cast<byte, int>(source), ref writer, token);
                break;
            }

            default:
            {
                WriteRuns(MemoryMarshal.Cast<byte, long>(source), ref writer, token);
                break;
            }
        }

        return writer.Complete();
    }

    /// <summary>Scans equal values in their original representation and encodes each run once.</summary>
    /// <typeparam name="T">The stored integer type.</typeparam>
    /// <param name="samples">The remaining samples in the tile.</param>
    /// <param name="writer">The heap writer.</param>
    /// <param name="token">Cancels between runs.</param>
    private static void WriteRuns<T>(ReadOnlySpan<T> samples, scoped ref FitsPlioInstructionWriter writer, CancellationToken token)
        where T : unmanaged, IBinaryInteger<T>
    {
        var level = FitsPlioFormat.InitialLevel;
        var zeros = 0;
        while (!samples.IsEmpty)
        {
            token.ThrowIfCancellationRequested();
            var sample = samples[0];
            var count = RunLength(samples, sample);
            samples = samples[count..];
            if (sample == T.Zero)
            {
                zeros = count;
                continue;
            }

            var value = ulong.CreateTruncating(sample);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(value, (ulong)FitsPlioFormat.MaximumLevel, nameof(samples));
            WriteNonzero(ref writer, zeros, count, level, (int)value);
            level = (int)value;
            zeros = 0;
        }

        WriteRun(ref writer, FitsPlioOpcode.Zero, zeros);
    }

    /// <summary>Uses a scalar check for isolated samples and SIMD search for longer runs.</summary>
    /// <typeparam name="T">The stored integer type.</typeparam>
    /// <param name="samples">The nonempty remaining samples.</param>
    /// <param name="value">The first sample value.</param>
    /// <returns>The number of equal leading samples.</returns>
    private static int RunLength<T>(ReadOnlySpan<T> samples, T value)
        where T : unmanaged, IBinaryInteger<T>
    {
        if (samples.Length == 1 || samples[1] != value)
        {
            return 1;
        }

        const int Skipped = 2;
        var next = samples[Skipped..].IndexOfAnyExcept(value);
        return next < 0 ? samples.Length : next + Skipped;
    }

    /// <summary>Combines a nonzero singleton with its preceding zeros or level change when possible.</summary>
    /// <param name="writer">The heap writer.</param>
    /// <param name="zeros">The preceding zero run length.</param>
    /// <param name="count">The length of the nonzero run.</param>
    /// <param name="level">The previous nonzero level.</param>
    /// <param name="value">The nonzero value.</param>
    private static void WriteNonzero(scoped ref FitsPlioInstructionWriter writer, int zeros, int count, int level, int value)
    {
        var delta = value - level;
        if (count == 1 && zeros > 0)
        {
            WriteLevel(ref writer, delta, value);
            var gap = Math.Min(zeros, FitsPlioFormat.DataMask - 1);
            WriteRun(ref writer, FitsPlioOpcode.Zero, zeros - gap);
            writer.Write(FitsPlioOpcode.Point, gap + 1);
            return;
        }

        WriteRun(ref writer, FitsPlioOpcode.Zero, zeros);
        if (count == 1 && delta != 0)
        {
            var distance = Math.Abs(delta);
            if (distance <= FitsPlioFormat.DataMask)
            {
                writer.Write(delta > 0 ? FitsPlioOpcode.RaiseAndWrite : FitsPlioOpcode.LowerAndWrite, distance);
            }
            else
            {
                writer.WriteAbsolute(value, true);
            }

            return;
        }

        WriteLevel(ref writer, delta, value);
        WriteRun(ref writer, FitsPlioOpcode.Repeat, count);
    }

    /// <summary>Changes level using one relative word or two absolute words.</summary>
    /// <param name="writer">The heap writer.</param>
    /// <param name="delta">The signed change from the previous level.</param>
    /// <param name="value">The new absolute level.</param>
    private static void WriteLevel(scoped ref FitsPlioInstructionWriter writer, int delta, int value)
    {
        if (delta == 0)
        {
            return;
        }

        var distance = Math.Abs(delta);
        if (distance <= FitsPlioFormat.DataMask)
        {
            writer.Write(delta > 0 ? FitsPlioOpcode.Raise : FitsPlioOpcode.Lower, distance);
            return;
        }

        writer.WriteAbsolute(value, false);
    }

    /// <summary>Splits runs that exceed the 12-bit operand.</summary>
    /// <param name="writer">The heap writer.</param>
    /// <param name="opcode">The zero or repeat instruction.</param>
    /// <param name="count">The number of samples to write.</param>
    private static void WriteRun(scoped ref FitsPlioInstructionWriter writer, FitsPlioOpcode opcode, int count)
    {
        while (count > 0)
        {
            var next = Math.Min(FitsPlioFormat.DataMask, count);
            writer.Write(opcode, next);
            count -= next;
        }
    }
}
