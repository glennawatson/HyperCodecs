// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.Images;
using HyperCodecs.Images.Jbig;

namespace HyperCodecs.Tests;

/// <summary>Writes a standalone JBIG1 stream from binary samples with the options that the product encoder never uses.</summary>
internal static class JbigTestStream
{
    /// <summary>The offset of the number of bit planes in the header.</summary>
    private const int PlaneOffset = 2;

    /// <summary>The offset of the width in the header.</summary>
    private const int WidthOffset = 4;

    /// <summary>The offset of the height in the header.</summary>
    private const int HeightOffset = 8;

    /// <summary>The offset of the stripe height in the header.</summary>
    private const int StripeRowsOffset = 12;

    /// <summary>The offset of the horizontal adaptive pixel limit in the header.</summary>
    private const int MaximumXOffset = 16;

    /// <summary>The offset of the vertical adaptive pixel limit in the header.</summary>
    private const int MaximumYOffset = 17;

    /// <summary>The offset of the coding options in the header.</summary>
    private const int OptionsOffset = 19;

    /// <summary>The marker code of an adaptive template change.</summary>
    private const byte MoveCode = 0x06;

    /// <summary>The number of bytes of scratch space for one stripe.</summary>
    private const int ScratchBytes = 256;

    /// <summary>The number of bits that the current row contributes to a three-line context.</summary>
    private const int ThreeLineCurrentBits = 2;

    /// <summary>The number of bits that the current row contributes to a two-line context.</summary>
    private const int TwoLineCurrentBits = 4;

    /// <summary>The number of bits that the previous and current rows contribute to a three-line context.</summary>
    private const int ThreeLineRecentBits = 7;

    /// <summary>The three-line template mask for the previous row.</summary>
    private const int ThreeLinePreviousMask = 0x1f;

    /// <summary>The two-line template mask for the previous row.</summary>
    private const int TwoLinePreviousMask = 0x3f;

    /// <summary>The mask for the oldest row bits.</summary>
    private const int OlderMask = 0x07;

    /// <summary>The distance from the previous row's right edge to the pixel being coded.</summary>
    private const int PreviousRight = 2;

    /// <summary>The context that codes typical prediction in the three-line template.</summary>
    private const int ThreeLineTypicalContext = 0x0e5;

    /// <summary>The context that codes typical prediction in the two-line template.</summary>
    private const int TwoLineTypicalContext = 0x195;

    /// <summary>The changes that apply after the first stripe.</summary>
    private static readonly JbigTemplateMove[] NoMoves = [];

    /// <summary>Codes a bilevel image.</summary>
    /// <param name="samples">The samples, one byte each, where one is black.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="options">The coding options.</param>
    /// <param name="cancellationToken">Cancels coding.</param>
    /// <returns>The complete image entity.</returns>
    internal static byte[] Encode(ReadOnlySpan<byte> samples, ImageSize size, JbigTestStreamOptions options, CancellationToken cancellationToken)
    {
        var destination = new ArrayBufferWriter<byte>();
        WriteHeader(destination.GetSpan(JbigHeader.ByteCount)[..JbigHeader.ByteCount], size, options);
        destination.Advance(JbigHeader.ByteCount);
        Span<byte> states = stackalloc byte[JbigBaseLayer.ContextCount];
        states.Clear();
        Span<byte> scratch = stackalloc byte[ScratchBytes];
        var typicalState = false;
        var move = default(JbigTemplateMove);
        for (var first = 0; first < size.Height; first += options.StripeRows)
        {
            if (first == 0)
            {
                WriteMoves(destination, options.Moves);
            }

            var output = new JbigStripeWriter(destination, scratch, cancellationToken);
            var coder = new JbigArithmeticEncoder(output, states);
            var template = new Template(samples, size.Width, options.TwoLine);
            var moves = first == 0 ? options.Moves : NoMoves;
            var end = Math.Min(first + options.StripeRows, size.Height);
            for (var row = first; row < end; row++)
            {
                foreach (var candidate in moves)
                {
                    if (candidate.Row == row - first)
                    {
                        move = candidate;
                    }
                }

                typicalState = WriteRow(ref coder, template, row, move, options, typicalState);
            }

            coder.Finish();
            destination.Write([JbigMarkers.Escape, JbigMarkers.End]);
        }

        return destination.WrittenSpan.ToArray();
    }

    /// <summary>Writes the 20-byte header for a single plane.</summary>
    /// <param name="header">The header bytes to fill.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="options">The coding options.</param>
    private static void WriteHeader(Span<byte> header, ImageSize size, JbigTestStreamOptions options)
    {
        header.Clear();
        header[PlaneOffset] = 1;
        BinaryPrimitives.WriteUInt32BigEndian(header[WidthOffset..], (uint)size.Width);
        BinaryPrimitives.WriteUInt32BigEndian(header[HeightOffset..], (uint)size.Height);
        BinaryPrimitives.WriteUInt32BigEndian(header[StripeRowsOffset..], (uint)options.StripeRows);
        header[MaximumXOffset] = options.MaximumX;
        header[MaximumYOffset] = options.MaximumY;
        header[OptionsOffset] = (byte)((options.TwoLine ? JbigHeader.TwoLine : 0) | (options.Typical ? JbigHeader.Typical : 0));
    }

    /// <summary>Writes the adaptive template change markers that precede a stripe.</summary>
    /// <param name="destination">The coded output.</param>
    /// <param name="moves">The changes to write.</param>
    private static void WriteMoves(ArrayBufferWriter<byte> destination, IReadOnlyList<JbigTemplateMove> moves)
    {
        foreach (var move in moves)
        {
            destination.Write([JbigMarkers.Escape, MoveCode]);
            BinaryPrimitives.WriteUInt32BigEndian(destination.GetSpan(sizeof(uint)), move.Row);
            destination.Advance(sizeof(uint));
            destination.Write([(byte)-move.X, (byte)move.Y]);
        }
    }

    /// <summary>Codes one row, with its typical prediction flag when enabled.</summary>
    /// <param name="coder">The arithmetic coder.</param>
    /// <param name="template">The samples and template shape.</param>
    /// <param name="row">The row to code.</param>
    /// <param name="move">The adaptive pixel position in force.</param>
    /// <param name="options">The coding options.</param>
    /// <param name="typicalState">Whether the previous row was predicted.</param>
    /// <returns>Whether this row was predicted.</returns>
    private static bool WriteRow(scoped ref JbigArithmeticEncoder coder, Template template, int row, JbigTemplateMove move, JbigTestStreamOptions options, bool typicalState)
    {
        if (options.Typical)
        {
            var target = template.Row(row);
            var previous = template.Row(row - 1);
            var typical = previous.IsEmpty ? target.IndexOfAnyExcept((byte)0) < 0 : target.SequenceEqual(previous);
            coder.Write(options.TwoLine ? TwoLineTypicalContext : ThreeLineTypicalContext, typical == typicalState ? 1 : 0);
            if (typical)
            {
                return true;
            }
        }

        WritePixels(ref coder, template, row, move);
        return false;
    }

    /// <summary>Codes the pixels of one row with the decoder's context formation.</summary>
    /// <param name="coder">The arithmetic coder.</param>
    /// <param name="template">The samples and template shape.</param>
    /// <param name="row">The row to code.</param>
    /// <param name="move">The adaptive pixel position in force.</param>
    private static void WritePixels(scoped ref JbigArithmeticEncoder coder, Template template, int row, JbigTemplateMove move)
    {
        var target = template.Row(row);
        var previous = template.Row(row - 1);
        var older = template.TwoLine ? [] : template.Row(row - JbigBaseLayer.OldRowDistance);
        var adaptive = template.Row(row - move.Y);
        var useDefault = move is { X: 0, Y: 0 };
        var rowBits = template.TwoLine ? TwoLineCurrentBits : ThreeLineCurrentBits;
        var precedingMask = template.TwoLine ? TwoLinePreviousMask : ThreeLinePreviousMask;
        var historyMask = (1 << rowBits) - 1;
        var prior = (Read(previous, 0) << 1) | Read(previous, 1);
        var oldest = Read(older, 0);
        var history = 0;
        for (var x = 0; x < target.Length; x++)
        {
            prior = ((prior << 1) | Read(previous, x + PreviousRight)) & precedingMask;
            oldest = ((oldest << 1) | Read(older, x + 1)) & OlderMask;
            var adjusted = useDefault ? prior : (prior & ~1) | Read(adaptive, x + move.X);
            coder.Write((oldest << ThreeLineRecentBits) | (adjusted << rowBits) | history, target[x]);
            history = ((history << 1) | target[x]) & historyMask;
        }
    }

    /// <summary>Reads a sample, using white outside the row.</summary>
    /// <param name="row">The row.</param>
    /// <param name="column">The column.</param>
    /// <returns>The sample.</returns>
    private static int Read(ReadOnlySpan<byte> row, int column) => (uint)column < (uint)row.Length ? row[column] : 0;

    /// <summary>The samples and the shape of the template.</summary>
    /// <param name="samples">The image samples.</param>
    /// <param name="width">The image width.</param>
    /// <param name="twoLine">Whether the two-line template is in use.</param>
    private readonly ref struct Template(ReadOnlySpan<byte> samples, int width, bool twoLine)
    {
        /// <summary>The image samples.</summary>
        private readonly ReadOnlySpan<byte> _samples = samples;

        /// <summary>The image width.</summary>
        private readonly int _width = width;

        /// <summary>Gets a value indicating whether the two-line template is in use.</summary>
        internal bool TwoLine { get; } = twoLine;

        /// <summary>Gets a row of samples.</summary>
        /// <param name="row">The row index.</param>
        /// <returns>The row, or an empty span above the image.</returns>
        internal ReadOnlySpan<byte> Row(int row) => row < 0 ? [] : _samples.Slice(row * _width, _width);
    }
}
