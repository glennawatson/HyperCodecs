// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jbig2;

/// <summary>Decodes bi-level refinement bitmaps with either template and typical prediction.</summary>
internal static class RefinementBitmaps
{
    /// <summary>The size of the state array for the largest refinement context.</summary>
    internal const int ContextCount = 0x2000;

    /// <summary>The state count for the ten-pixel template in T.88 section 6.3.5.3.</summary>
    internal const int CompactContextCount = 0x0400;

    /// <summary>The number of decoded bitmap pixels in either template.</summary>
    private const int OutputContextPixels = 4;

    /// <summary>The number of coordinate bytes per template pixel.</summary>
    private const int CoordinateSize = sizeof(ushort);

    /// <summary>The mask to check cancellation periodically within a row.</summary>
    private const int CancellationMask = 0xFFF;

    /// <summary>The number of template coordinate bytes in the output-side neighbourhood.</summary>
    private const int OutputCoordinates = OutputContextPixels * CoordinateSize;

    /// <summary>The number of template coordinate bytes in the largest neighbourhood.</summary>
    private const int MaximumCoordinates = 26;

    /// <summary>The typical context for the compact template in reading order.</summary>
    private const int CompactTypical = 0x008;

    /// <summary>The typical context for the full template in reading order.</summary>
    private const int FullTypical = 0x010;

    /// <summary>Gets the offsets for the compact template in T.88 Figure 16.</summary>
    private static ReadOnlySpan<sbyte> CompactCoordinates => [-1, -1, 0, -1, 1, -1, -1, 0, 0, -1, -1, 0, 0, 0, 1, 0, 0, 1, 1, 1];

    /// <summary>Gets the number of arithmetic contexts for the selected refinement template.</summary>
    /// <param name="settings">The refinement template.</param>
    /// <returns>The number of distinct neighbourhoods.</returns>
    internal static int GetContextCount(RefinementSettings settings) => settings.CompactTemplate ? CompactContextCount : ContextCount;

    /// <summary>Reads settings and consumes the adaptive coordinates, when present.</summary>
    /// <param name="data">The bytes starting at the adaptive offsets or entropy payload, advanced past the offsets.</param>
    /// <param name="compact">Whether the compact template is used.</param>
    /// <param name="typical">Whether typical prediction is enabled.</param>
    /// <returns>The refinement settings.</returns>
    /// <exception cref="InvalidDataException">The adaptive coordinates are missing or point past the current pixel.</exception>
    internal static RefinementSettings ReadSettings(ref ReadOnlySpan<byte> data, bool compact, bool typical)
    {
        if (compact)
        {
            return new(true, typical, 0, 0, 0, 0);
        }

        if (data.Length < sizeof(uint))
        {
            throw new InvalidDataException("The JBIG2 refinement adaptive coordinates are truncated.");
        }

        var x = (sbyte)data[0];
        var y = (sbyte)data[1];
        if (y > 0 || (y == 0 && x >= 0))
        {
            throw new InvalidDataException("A JBIG2 refinement template refers to a pixel not yet decoded.");
        }

        var settings = new RefinementSettings(false, typical, x, y, (sbyte)data[sizeof(ushort)], (sbyte)data[sizeof(uint) - 1]);
        data = data[sizeof(uint)..];
        return settings;
    }

    /// <summary>Decodes refinement pixels from the current state of an arithmetic stream.</summary>
    /// <param name="decoder">The arithmetic stream at the first refinement decision.</param>
    /// <param name="geometry">The sizes and relative origins of the bitmaps.</param>
    /// <param name="settings">The template and typical-prediction settings.</param>
    /// <param name="bitmap">The destination for the refined bitmap.</param>
    /// <param name="reference">The packed reference bitmap.</param>
    /// <param name="contexts">The arithmetic probability states shared by the refinement calls in this segment.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    internal static void Decode(
        scoped ref ArithmeticDecoder decoder,
        RefinementGeometry geometry,
        RefinementSettings settings,
        scoped Span<byte> bitmap,
        scoped ReadOnlySpan<byte> reference,
        scoped Span<byte> contexts,
        CancellationToken cancellationToken)
    {
        bitmap.Clear();
        Span<sbyte> coordinates = stackalloc sbyte[MaximumCoordinates];
        var templateLength = PrepareTemplate(settings, coordinates);
        var template = coordinates[..templateLength];
        var planes = new RefinementPlanes(geometry, bitmap, reference);
        var stride = BilevelBitmap.GetStride(geometry.Size.Width);
        var context = settings.CompactTemplate ? CompactTypical : FullTypical;
        var typical = 0;
        for (var row = 0; row < geometry.Size.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (settings.TypicalPrediction)
            {
                typical ^= decoder.ReadBit(ref contexts[context]);
            }

            DecodeRow(ref decoder, planes, template, bitmap.Slice(row * stride, stride), new(row, typical != 0), contexts, cancellationToken);
        }
    }

    /// <summary>Writes the compact generic refinement decisions for a same-size, aligned reference.</summary>
    /// <param name="encoder">The arithmetic writer for the current refined glyph.</param>
    /// <param name="size">The dimensions shared by both bitmaps.</param>
    /// <param name="bitmap">The packed original glyph.</param>
    /// <param name="reference">The packed reference glyph.</param>
    /// <param name="contexts">The probability states retained for all glyphs in the same text region.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    internal static void EncodeCompact(
        scoped ref ArithmeticEncoder encoder,
        ImageSize size,
        scoped ReadOnlySpan<byte> bitmap,
        scoped ReadOnlySpan<byte> reference,
        scoped Span<byte> contexts,
        CancellationToken cancellationToken)
    {
        var stride = BilevelBitmap.GetStride(size.Width);
        var tailPixels = size.Width - ((stride - 1) * PackedRegionRows.BytePixels);
        var tailMask = (byte)(byte.MaxValue << (PackedRegionRows.BytePixels - tailPixels));
        for (var row = 0; row < size.Height; row++)
        {
            var offset = row * stride;
            var rows = new CompactRows(
                bitmap.Slice(offset, stride),
                row == 0 ? [] : bitmap.Slice(offset - stride, stride),
                reference.Slice(offset, stride),
                row == 0 ? [] : reference.Slice(offset - stride, stride),
                row == size.Height - 1 ? [] : reference.Slice(offset + stride, stride));
            EncodeCompactRow(ref encoder, rows, tailMask, tailPixels, contexts, cancellationToken);
        }
    }

    /// <summary>Encodes a compact-template row using packed rolling windows rather than per-pixel edge checks.</summary>
    /// <param name="encoder">The shared arithmetic stream.</param>
    /// <param name="rows">The output and reference rows that supply the template pixels.</param>
    /// <param name="tailMask">The valid bits in the last byte of every row.</param>
    /// <param name="tailPixels">The number of valid pixels in the last byte.</param>
    /// <param name="contexts">The text region's refinement states.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    private static void EncodeCompactRow(
        scoped ref ArithmeticEncoder encoder,
        scoped CompactRows rows,
        byte tailMask,
        int tailPixels,
        scoped Span<byte> contexts,
        CancellationToken cancellationToken)
    {
        const int BytePixels = PackedRegionRows.BytePixels;
        const int ByteCancellationMask = CancellationMask / BytePixels;
        var previous = ReadPacked(rows.Previous, 0, tailMask);
        var reference = ReadPacked(rows.Reference, 0, tailMask);
        var referenceNext = ReadPacked(rows.ReferenceNext, 0, tailMask);
        var current = 0;
        for (var index = 0; index < rows.Current.Length; index++)
        {
            if ((index & ByteCancellationMask) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            previous = (previous << BytePixels) | ReadPacked(rows.Previous, index + 1, tailMask);
            reference = (reference << BytePixels) | ReadPacked(rows.Reference, index + 1, tailMask);
            referenceNext = (referenceNext << BytePixels) | ReadPacked(rows.ReferenceNext, index + 1, tailMask);
            current = (current << BytePixels) | rows.Current[index];
            var referencePrevious = ReadPacked(rows.ReferencePrevious, index, tailMask);
            var count = index == rows.Current.Length - 1 ? tailPixels : BytePixels;
            EncodeCompactByte(ref encoder, new(current, previous, reference, referencePrevious, referenceNext), count, contexts);
        }
    }

    /// <summary>Combines the template taps and encodes all visible samples of one packed byte.</summary>
    /// <param name="encoder">The shared arithmetic stream.</param>
    /// <param name="windows">The packed row windows aligned to the current byte.</param>
    /// <param name="count">The number of samples to encode.</param>
    /// <param name="contexts">The text region's refinement states.</param>
    private static void EncodeCompactByte(scoped ref ArithmeticEncoder encoder, CompactWindows windows, int count, scoped Span<byte> contexts)
    {
        const int BytePixels = PackedRegionRows.BytePixels;
        const int PreviousContextShift = 7;
        const int LeftContextShift = 6;
        const int ReferencePreviousShift = 5;
        const int ReferenceContextShift = 2;
        const int ThreePixels = 0b111;
        const int TwoPixels = 0b11;
        for (var bit = 0; bit < count; bit++)
        {
            // The context uses output x-1..x+1 above and x-1 on this row, then reference 1/3/2 pixels.
            var shift = BytePixels - 1 - bit;
            var around = shift + BytePixels - 1;
            var top = ((windows.Previous >> around) & ThreePixels) << PreviousContextShift;
            var left = ((windows.Current >> (shift + 1)) & 1) << LeftContextShift;
            var referenceTop = ((windows.ReferencePrevious >> shift) & 1) << ReferencePreviousShift;
            var reference = ((windows.Reference >> around) & ThreePixels) << ReferenceContextShift;
            var bottom = (windows.ReferenceNext >> around) & TwoPixels;
            encoder.WriteBit(ref contexts[top | left | referenceTop | reference | bottom], (windows.Current >> shift) & 1);
        }
    }

    /// <summary>Reads a black-one byte with white extension and no unused padding bits.</summary>
    /// <param name="row">The packed bitmap row, or empty outside the image.</param>
    /// <param name="index">The index of the byte.</param>
    /// <param name="tailMask">The mask of visible bits in the last byte.</param>
    /// <returns>The visible ink bits.</returns>
    private static int ReadPacked(ReadOnlySpan<byte> row, int index, byte tailMask) =>
        index >= row.Length ? 0 : row[index] & (index == row.Length - 1 ? tailMask : byte.MaxValue);

    /// <summary>Copies the chosen template, replacing adaptive positions when present.</summary>
    /// <param name="settings">The selected template and adaptive coordinates.</param>
    /// <param name="coordinates">The destination for coordinate pairs.</param>
    /// <returns>The number of coordinate bytes.</returns>
    private static int PrepareTemplate(RefinementSettings settings, Span<sbyte> coordinates)
    {
        ReadOnlySpan<sbyte> full = [-1, -1, 0, -1, 1, -1, -1, 0, -1, -1, 0, -1, 1, -1, -1, 0, 0, 0, 1, 0, -1, 1, 0, 1, 1, 1];
        if (settings.CompactTemplate)
        {
            var compact = CompactCoordinates;
            compact.CopyTo(coordinates);
            return compact.Length;
        }

        full.CopyTo(coordinates);
        coordinates[0] = settings.OutputX;
        coordinates[1] = settings.OutputY;
        coordinates[OutputCoordinates] = settings.ReferenceX;
        coordinates[OutputCoordinates + 1] = settings.ReferenceY;
        return full.Length;
    }

    /// <summary>Reads all pixels in one refinement row.</summary>
    /// <param name="decoder">The arithmetic decoder.</param>
    /// <param name="planes">The decoded and reference bitmaps.</param>
    /// <param name="template">The prepared offset pairs.</param>
    /// <param name="output">The destination for the current packed row.</param>
    /// <param name="row">The row index and typical prediction state.</param>
    /// <param name="contexts">The state of each arithmetic context.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    private static void DecodeRow(
        scoped ref ArithmeticDecoder decoder,
        scoped RefinementPlanes planes,
        scoped ReadOnlySpan<sbyte> template,
        scoped Span<byte> output,
        Row row,
        scoped Span<byte> contexts,
        CancellationToken cancellationToken)
    {
        for (var column = 0; column < planes.Width; column++)
        {
            if ((column & CancellationMask) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            var bit = row.Typical ? Predict(planes, column, row.Index) : -1;
            if (bit < 0)
            {
                var context = BuildContext(planes, template, column, row.Index);
                bit = decoder.ReadBit(ref contexts[context]);
            }

            BilevelBitmap.Set(output, column, bit);
        }
    }

    /// <summary>Returns the reference pixel if its 3 by 3 neighbourhood has a uniform value.</summary>
    /// <param name="planes">The decoded and reference bitmaps.</param>
    /// <param name="column">The output column index.</param>
    /// <param name="row">The output row index.</param>
    /// <returns>The predicted pixel value, or -1 if the pixel must be decoded explicitly.</returns>
    private static int Predict(scoped RefinementPlanes planes, int column, int row)
    {
        var value = planes.SampleReference(column, row);
        for (var y = row - 1; y <= row + 1; y++)
        {
            for (var x = column - 1; x <= column + 1; x++)
            {
                if (planes.SampleReference(x, y) != value)
                {
                    return -1;
                }
            }
        }

        return value;
    }

    /// <summary>Builds the arithmetic context in reading order, with decoded pixels first.</summary>
    /// <param name="planes">The decoded and reference bitmaps.</param>
    /// <param name="template">The prepared offset pairs.</param>
    /// <param name="column">The output column index.</param>
    /// <param name="row">The output row index.</param>
    /// <returns>The arithmetic context index.</returns>
    private static int BuildContext(scoped RefinementPlanes planes, ReadOnlySpan<sbyte> template, int column, int row)
    {
        var context = 0;
        for (var index = 0; index < OutputCoordinates; index += CoordinateSize)
        {
            context = (context << 1) | planes.SampleOutput(column + template[index], row + template[index + 1]);
        }

        for (var index = OutputCoordinates; index < template.Length; index += CoordinateSize)
        {
            context = (context << 1) | planes.SampleReference(column + template[index], row + template[index + 1]);
        }

        return context;
    }

    /// <summary>The current refinement row's codeword state.</summary>
    /// <param name="Index">The row's output coordinate.</param>
    /// <param name="Typical">Whether to use uniform reference predictions.</param>
    private readonly record struct Row(int Index, bool Typical);

    /// <summary>The five input rows used by the compact refinement template.</summary>
    /// <param name="current">The original glyph row being encoded.</param>
    /// <param name="previous">The previous original glyph row.</param>
    /// <param name="reference">The aligned reference row.</param>
    /// <param name="referencePrevious">The reference row above.</param>
    /// <param name="referenceNext">The reference row below.</param>
    private readonly ref struct CompactRows(
        ReadOnlySpan<byte> current,
        ReadOnlySpan<byte> previous,
        ReadOnlySpan<byte> reference,
        ReadOnlySpan<byte> referencePrevious,
        ReadOnlySpan<byte> referenceNext)
    {
        /// <summary>Gets the original glyph row being encoded.</summary>
        internal ReadOnlySpan<byte> Current { get; } = current;

        /// <summary>Gets the previous original glyph row.</summary>
        internal ReadOnlySpan<byte> Previous { get; } = previous;

        /// <summary>Gets the aligned reference row.</summary>
        internal ReadOnlySpan<byte> Reference { get; } = reference;

        /// <summary>Gets the reference row above.</summary>
        internal ReadOnlySpan<byte> ReferencePrevious { get; } = referencePrevious;

        /// <summary>Gets the reference row below.</summary>
        internal ReadOnlySpan<byte> ReferenceNext { get; } = referenceNext;
    }

    /// <summary>The input windows for one byte of compact refinement decisions.</summary>
    /// <param name="Current">The window ending with the byte being coded.</param>
    /// <param name="Previous">The window with a byte on either side of the previous-row byte.</param>
    /// <param name="Reference">The aligned reference window with one byte on either side.</param>
    /// <param name="ReferencePrevious">The byte above the aligned reference byte.</param>
    /// <param name="ReferenceNext">The reference window below with one byte on either side.</param>
    private readonly record struct CompactWindows(int Current, int Previous, int Reference, int ReferencePrevious, int ReferenceNext);
}
