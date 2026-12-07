// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Fits;

/// <summary>Executes the line-list instructions in FITS Tiled Image Compression Convention section 6.3.</summary>
internal static class FitsPlioDecoder
{
    /// <summary>Decodes one PLIO tile to the logical image's exact sample width.</summary>
    /// <param name="source">The line-list data in FITS table byte order.</param>
    /// <param name="pixels">The exact output tile bytes.</param>
    /// <param name="width">The logical image sample width.</param>
    /// <param name="native">Whether to write native instead of big-endian samples.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <exception cref="InvalidDataException">The line list does not reconstruct a complete tile.</exception>
    internal static void Decode(ReadOnlySpan<byte> source, Span<byte> pixels, int width, bool native, CancellationToken token)
    {
        var instructions = FitsPlioFormat.Instructions(source);
        var output = new OutputFormat(width, FitsPlioFormat.LevelLimit(width), !native && BitConverter.IsLittleEndian);
        var level = FitsPlioFormat.InitialLevel;
        while (!instructions.IsEmpty)
        {
            token.ThrowIfCancellationRequested();
            var word = ReadInstruction(ref instructions);
            var opcode = (FitsPlioOpcode)(word >> FitsPlioFormat.DataBits);
            var data = word & FitsPlioFormat.DataMask;
            if (opcode is FitsPlioOpcode.Zero or FitsPlioOpcode.Repeat or FitsPlioOpcode.Point)
            {
                Emit(ref pixels, opcode, data, level, output);
                continue;
            }

            level = ChangeLevel(ref instructions, opcode, data, level);
            if (opcode is FitsPlioOpcode.RaiseAndWrite or FitsPlioOpcode.LowerAndWrite)
            {
                Emit(ref pixels, FitsPlioOpcode.Repeat, 1, level, output);
            }
        }

        if (!pixels.IsEmpty)
        {
            throw new InvalidDataException("The FITS PLIO line list ends before the tile is filled.");
        }
    }

    /// <summary>Reads a checked instruction word or a second word for an absolute level.</summary>
    /// <param name="source">The remaining bounded instruction bytes.</param>
    /// <returns>The next word with its reserved sign bit clear.</returns>
    /// <exception cref="InvalidDataException">A requested word is missing or has its sign bit set.</exception>
    private static int ReadInstruction(ref ReadOnlySpan<byte> source)
    {
        if (!BinaryPrimitives.TryReadInt16BigEndian(source, out var word) || word < 0)
        {
            throw new InvalidDataException("A FITS PLIO instruction is truncated or has a reserved sign bit.");
        }

        source = source[sizeof(short)..];
        return word;
    }

    /// <summary>Calculates the next nonnegative 24-bit level.</summary>
    /// <param name="source">The remaining instruction bytes.</param>
    /// <param name="opcode">The absolute or relative level instruction.</param>
    /// <param name="data">The operand of the instruction.</param>
    /// <param name="level">The preceding level.</param>
    /// <returns>The new level.</returns>
    /// <exception cref="InvalidDataException">The level lies outside the mask's range.</exception>
    private static int ChangeLevel(ref ReadOnlySpan<byte> source, FitsPlioOpcode opcode, int data, int level)
    {
        var result = opcode switch
        {
            FitsPlioOpcode.Set => (ReadInstruction(ref source) << FitsPlioFormat.DataBits) | data,
            FitsPlioOpcode.Lower or FitsPlioOpcode.LowerAndWrite => level - data,
            _ => level + data,
        };
        return (uint)result <= FitsPlioFormat.MaximumLevel ? result : throw new InvalidDataException("A FITS PLIO level is outside the 24-bit mask range.");
    }

    /// <summary>Emits one run and advances the remaining output.</summary>
    /// <param name="pixels">The remaining bytes in the target tile.</param>
    /// <param name="opcode">The run instruction.</param>
    /// <param name="count">The sample count, including the nonzero point if present.</param>
    /// <param name="level">The current level.</param>
    /// <param name="output">The byte width, range and order of the output samples.</param>
    /// <exception cref="InvalidDataException">The run or level does not fit the output.</exception>
    private static void Emit(ref Span<byte> pixels, FitsPlioOpcode opcode, int count, int level, OutputFormat output)
    {
        var width = output.Width;
        var bytes = count * width;
        if (bytes > pixels.Length || (opcode != FitsPlioOpcode.Zero && level > output.MaxSample))
        {
            throw new InvalidDataException("A FITS PLIO run does not fit the tile or its sample type.");
        }

        var run = pixels[..bytes];
        if (opcode == FitsPlioOpcode.Point)
        {
            if (count == 0)
            {
                throw new InvalidDataException("A FITS PLIO point instruction must emit at least one pixel.");
            }

            run[..^width].Clear();
            FitsSampleStorage.Fill(run[^width..], width, (uint)level, output.Swap);
        }
        else if (opcode == FitsPlioOpcode.Zero)
        {
            run.Clear();
        }
        else
        {
            FitsSampleStorage.Fill(run, width, (uint)level, output.Swap);
        }

        pixels = pixels[bytes..];
    }

    /// <summary>The logical mask representation in the output buffer.</summary>
    /// <param name="Width">The logical bytes per sample.</param>
    /// <param name="MaxSample">The largest label the representation can store.</param>
    /// <param name="Swap">Whether to reverse the host byte order.</param>
    private readonly record struct OutputFormat(int Width, int MaxSample, bool Swap);
}
