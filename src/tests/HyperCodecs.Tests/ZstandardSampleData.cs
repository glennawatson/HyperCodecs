// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Text;

namespace HyperCodecs.Tests;

/// <summary>Builds the same bytes on every machine, so a stored frame can be compared with its original.</summary>
internal static class ZstandardSampleData
{
    /// <summary>The size of one record in the records pattern.</summary>
    private const int RecordSize = 24;

    /// <summary>The offset of the type byte in a record.</summary>
    private const int RecordTypeOffset = 4;

    /// <summary>The offset of the value in a record.</summary>
    private const int RecordValueOffset = 8;

    /// <summary>The offset of the trailing byte in a record.</summary>
    private const int RecordTrailerOffset = 16;

    /// <summary>The number of values the trailing record byte cycles through.</summary>
    private const int TrailerCycle = 7;

    /// <summary>The share of records that carry the second type, as one in this many.</summary>
    private const int SecondTypeOneIn = 4;

    /// <summary>The number of values a record's value is drawn from.</summary>
    private const int ValueChoices = 4;

    /// <summary>The scale of a record's value.</summary>
    private const int ValueScale = 1000;

    /// <summary>The share of text words that end in a new line, as one in this many.</summary>
    private const int NewLineOneIn = 9;

    /// <summary>The multiplier that walks the pattern vocabulary.</summary>
    private const int PatternStep = 7;

    /// <summary>The increment that walks the pattern vocabulary.</summary>
    private const int PatternOffset = 3;

    /// <summary>The share of pattern steps that jump to a random word, as one in this many.</summary>
    private const int PatternJumpOneIn = 24;

    /// <summary>The pattern words that end a line, as one in this many.</summary>
    private const int PatternLineEvery = 5;

    /// <summary>The shortest stretch of text or noise in the mixed pattern.</summary>
    private const int MixedMinimumRun = 50;

    /// <summary>The number of different stretch lengths in the mixed pattern.</summary>
    private const int MixedRunChoices = 600;

    /// <summary>The shift that keeps the high bits of the generator state.</summary>
    private const int StateShift = 33;

    /// <summary>The seed mixed with the pattern number.</summary>
    private const ulong Seed = 0x9E3779B97F4A7C15UL;

    /// <summary>The multiplier of the linear congruential generator.</summary>
    private const ulong Multiplier = 6_364_136_223_846_793_005UL;

    /// <summary>The increment of the linear congruential generator.</summary>
    private const ulong Increment = 1_442_695_040_888_963_407UL;

    /// <summary>The vocabulary of the text patterns, which is never changed.</summary>
    private static readonly string[] Words =
    [
        "alpha", "bravo", "charlie", "delta", "echo", "foxtrot", "golf", "hotel", "india", "juliet", "kilo", "lima", "mike",
        "november", "oscar", "papa", "quebec", "romeo", "sierra", "tango", "uniform", "victor", "whiskey", "xray", "yankee",
        "zulu", "compression", "frame", "literal", "sequence", "offset", "window",
    ];

    /// <summary>Builds a byte pattern.</summary>
    /// <param name="kind">The pattern.</param>
    /// <param name="length">The number of bytes.</param>
    /// <returns>The bytes.</returns>
    internal static byte[] Create(ZstandardSampleKind kind, int length)
    {
        var data = new byte[length];
        var state = Seed ^ (ulong)kind;
        switch (kind)
        {
            case ZstandardSampleKind.Text:
            {
                FillText(data, ref state);
                break;
            }

            case ZstandardSampleKind.Records:
            {
                FillRecords(data, ref state);
                break;
            }

            case ZstandardSampleKind.Mixed:
            {
                FillMixed(data, ref state);
                break;
            }

            case ZstandardSampleKind.Noise:
            {
                FillNoise(data, ref state);
                break;
            }

            case ZstandardSampleKind.Pattern:
            {
                FillPattern(data, ref state);
                break;
            }

            default:
            {
                break;
            }
        }

        return data;
    }

    /// <summary>Advances the generator.</summary>
    /// <param name="state">The generator state.</param>
    /// <returns>The next number.</returns>
    private static uint Next(ref ulong state)
    {
        state = (state * Multiplier) + Increment;
        return (uint)(state >> StateShift);
    }

    /// <summary>Copies as much of a word as fits.</summary>
    /// <param name="data">The destination.</param>
    /// <param name="index">The position to write at.</param>
    /// <param name="word">The word and its separator.</param>
    /// <returns>The position after the copied bytes.</returns>
    private static int CopyWord(Span<byte> data, int index, string word)
    {
        var bytes = Encoding.ASCII.GetBytes(word);
        var take = Math.Min(bytes.Length, data.Length - index);
        bytes.AsSpan(0, take).CopyTo(data[index..]);
        return index + take;
    }

    /// <summary>Fills the data with random vocabulary words.</summary>
    /// <param name="data">The destination.</param>
    /// <param name="state">The generator state.</param>
    private static void FillText(Span<byte> data, ref ulong state)
    {
        var words = Words.AsSpan();
        var index = 0;
        while (index < data.Length)
        {
            var word = words[(int)(Next(ref state) % (uint)words.Length)];
            var separator = Next(ref state) % NewLineOneIn == 0 ? "\n" : " ";
            index = CopyWord(data, index, word + separator);
        }
    }

    /// <summary>Fills the data with records.</summary>
    /// <param name="data">The destination.</param>
    /// <param name="state">The generator state.</param>
    private static void FillRecords(Span<byte> data, ref ulong state)
    {
        for (var offset = 0; offset + RecordSize <= data.Length; offset += RecordSize)
        {
            var index = offset / RecordSize;
            BinaryPrimitives.WriteUInt32LittleEndian(data[offset..], (uint)index);
            data[offset + RecordTypeOffset] = (byte)(Next(ref state) % SecondTypeOneIn == 0 ? 1 : 0);
            BinaryPrimitives.WriteUInt64LittleEndian(data[(offset + RecordValueOffset)..], (ulong)(Next(ref state) % ValueChoices) * ValueScale);
            data[offset + RecordTrailerOffset] = (byte)(index % TrailerCycle);
        }
    }

    /// <summary>Fills the data with words that mostly follow a fixed order.</summary>
    /// <param name="data">The destination.</param>
    /// <param name="state">The generator state.</param>
    private static void FillPattern(Span<byte> data, ref ulong state)
    {
        var words = Words.AsSpan();
        var index = 0;
        var cursor = 0;
        while (index < data.Length)
        {
            var jump = Next(ref state) % PatternJumpOneIn == 0 ? (int)(Next(ref state) % (uint)words.Length) : 0;
            cursor = ((cursor * PatternStep) + PatternOffset + jump) % words.Length;
            var separator = cursor % PatternLineEvery == 0 ? "\n" : " ";
            index = CopyWord(data, index, words[cursor] + separator);
        }
    }

    /// <summary>Fills the data with random bytes.</summary>
    /// <param name="data">The destination.</param>
    /// <param name="state">The generator state.</param>
    private static void FillNoise(Span<byte> data, ref ulong state)
    {
        for (var index = 0; index < data.Length; index++)
        {
            data[index] = (byte)Next(ref state);
        }
    }

    /// <summary>Fills the data with stretches of text and stretches of noise.</summary>
    /// <param name="data">The destination.</param>
    /// <param name="state">The generator state.</param>
    private static void FillMixed(Span<byte> data, ref ulong state)
    {
        var text = Create(ZstandardSampleKind.Text, data.Length);
        var index = 0;
        while (index < data.Length)
        {
            var run = (int)(Next(ref state) % MixedRunChoices) + MixedMinimumRun;
            var take = Math.Min(run, data.Length - index);
            if ((Next(ref state) & 1) == 0)
            {
                text.AsSpan(index, take).CopyTo(data[index..]);
            }
            else
            {
                FillNoise(data.Slice(index, take), ref state);
            }

            index += take;
        }
    }
}
