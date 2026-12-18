// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;
using HyperCodecs.Images.Jbig2;

namespace HyperCodecs.Images;

/// <summary>Reads dimensions and decodes JBIG2 generic regions, halftones and arithmetic or Huffman text with symbol refinements.</summary>
public static class Jbig2Images
{
    /// <summary>Reads the dimensions of a page without decoding its regions.</summary>
    /// <param name="source">The complete sequential or random-access file.</param>
    /// <param name="pageNumber">The one-based JBIG2 page association, which may have gaps.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The output dimensions in pixels.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ImageSize GetSize(ReadOnlySpan<byte> source, uint pageNumber, CancellationToken cancellationToken) =>
        Pages.Read(source, pageNumber, false, cancellationToken).Information.Size;

    /// <summary>Decodes a standalone JBIG2 page.</summary>
    /// <param name="source">The complete sequential or random-access file.</param>
    /// <param name="pageNumber">The one-based JBIG2 page association, which may have gaps.</param>
    /// <param name="destination">The destination for packed top-down opaque RGBA8 pixels.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The decoded dimensions.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ImageSize Decode(ReadOnlySpan<byte> source, uint pageNumber, Span<byte> destination, CancellationToken cancellationToken) =>
        DecodeCore(new(source, default), pageNumber, false, false, destination, cancellationToken);

    /// <summary>Reads the dimensions of a page from adjacent embedded JBIG2 segments.</summary>
    /// <param name="source">The segments in processing order, without a standalone file header.</param>
    /// <param name="pageNumber">The one-based JBIG2 page association.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The output dimensions in pixels.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ImageSize GetEmbeddedSize(ReadOnlySpan<byte> source, uint pageNumber, CancellationToken cancellationToken) =>
        Pages.Read(source, pageNumber, true, cancellationToken).Information.Size;

    /// <summary>Decodes an embedded JBIG2 page.</summary>
    /// <param name="source">The segments in processing order, without a standalone file header.</param>
    /// <param name="pageNumber">The one-based JBIG2 page association.</param>
    /// <param name="destination">The destination for packed top-down opaque RGBA8 pixels.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The decoded dimensions.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ImageSize DecodeEmbedded(ReadOnlySpan<byte> source, uint pageNumber, Span<byte> destination, CancellationToken cancellationToken) =>
        DecodeCore(new(source, default), pageNumber, true, false, destination, cancellationToken);

    /// <summary>Decodes an embedded JBIG2 page directly to packed one-bit PDF samples.</summary>
    /// <param name="source">The page segments, without a standalone file header.</param>
    /// <param name="globals">The separate page-zero segments, or an empty span.</param>
    /// <param name="pageNumber">The one-based JBIG2 page association.</param>
    /// <param name="destination">Receives byte-aligned rows, most significant bit first, with zero for black and one for white. Unused bits are cleared.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The decoded dimensions.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ImageSize DecodeEmbeddedBilevel(
        ReadOnlySpan<byte> source,
        ReadOnlySpan<byte> globals,
        uint pageNumber,
        Span<byte> destination,
        CancellationToken cancellationToken) =>
        DecodeCore(new(source, globals), pageNumber, true, true, destination, cancellationToken);

    /// <summary>Decodes the sole embedded JBIG2 page with dimensions supplied by the enclosing PDF image.</summary>
    /// <param name="source">The page segments, without a standalone file header.</param>
    /// <param name="globals">The separate page-zero segments, or an empty span.</param>
    /// <param name="size">The expected width and height from the image dictionary.</param>
    /// <param name="destination">Receives byte-aligned PDF samples, most significant bit first, with zero for black and one for white.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <exception cref="InvalidDataException">The stream has multiple pages or its dimensions differ from the expected size.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void DecodeEmbeddedBilevel(
        ReadOnlySpan<byte> source,
        ReadOnlySpan<byte> globals,
        ImageSize size,
        Span<byte> destination,
        CancellationToken cancellationToken) => DecodeEmbeddedBilevel(source, globals, size, destination, Jbig2PdfReadMode.Strict, cancellationToken);

    /// <summary>Decodes the sole embedded JBIG2 page using the selected PDF compatibility mode.</summary>
    /// <param name="source">The page segments, without a standalone file header.</param>
    /// <param name="globals">The separate page-zero segments, or an empty span.</param>
    /// <param name="size">The expected dimensions from the image dictionary.</param>
    /// <param name="destination">Receives packed PDF samples, with zero for black and one for white.</param>
    /// <param name="mode">The permitted recovery for an invalid halftone index or missing segment header.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <exception cref="InvalidDataException">The stream has multiple pages or its dimensions differ from the expected size.</exception>
    public static void DecodeEmbeddedBilevel(
        ReadOnlySpan<byte> source,
        ReadOnlySpan<byte> globals,
        ImageSize size,
        Span<byte> destination,
        Jbig2PdfReadMode mode,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)mode, (uint)Jbig2PdfReadMode.Compatible);
        var sources = new Jbig2Sources(source, globals, mode);
        if (mode == Jbig2PdfReadMode.Compatible && !source.IsEmpty && source.Length < Jbig2Encoder.SegmentHeaderLength)
        {
            WriteMissingPage(sources, size, destination, cancellationToken);
            return;
        }

        var page = Pages.Read(source, null, true, cancellationToken);
        if (page.Information.Size != size)
        {
            throw new InvalidDataException("The JBIG2 page dimensions differ from the embedding image.");
        }

        _ = Draw(sources, page, true, true, destination, cancellationToken);
    }

    /// <summary>Writes a lossless JBIG2 page as embedded segments without requiring a shared stream.</summary>
    /// <param name="pixels">The exact byte-aligned one-bit rows, most significant bit first, with zero for black and one for white. Unused bits are ignored.</param>
    /// <param name="size">The positive page dimensions.</param>
    /// <param name="destination">Receives the page information and lossless doubly modified read region.</param>
    /// <param name="cancellationToken">Cancels encoding. Cancellation during output may leave a partial stream.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodeEmbeddedBilevel(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        Jbig2Encoder.EncodeEmbedded(pixels, size, destination, cancellationToken);

    /// <summary>Writes an embedded JBIG2 page using lossless generic arithmetic coding and typical-line prediction.</summary>
    /// <param name="pixels">The exact byte-aligned one-bit rows, most significant bit first, with zero for black and one for white. Unused bits are ignored.</param>
    /// <param name="size">The positive page dimensions.</param>
    /// <param name="destination">Receives the page information and lossless arithmetic region.</param>
    /// <param name="cancellationToken">Cancels encoding. Cancellation during output may leave a partial stream.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodeArithmeticEmbeddedBilevel(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        Jbig2Encoder.EncodeArithmeticEmbedded(pixels, size, destination, cancellationToken);

    /// <summary>Writes lossless embedded JBIG2 pages using one shared dictionary of exact bilevel symbols.</summary>
    /// <param name="pages">The packed PDF images. Supply a different output writer for each image.</param>
    /// <param name="globals">Receives the shared <c>JBIG2Globals</c> stream. No global data is written for blank batches or independent doubly modified read pages.</param>
    /// <param name="cancellationToken">Cancels encoding. Cancellation during output may leave partial streams.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodeSharedEmbeddedBilevel(ReadOnlySpan<Jbig2BilevelPage> pages, IBufferWriter<byte> globals, CancellationToken cancellationToken) =>
        _ = SharedBilevelEncoding.Encode(pages, globals, selectSmallest: false, maximumDifferentPixels: 0, cancellationToken);

    /// <summary>Chooses lossless doubly modified read, arithmetic, or shared-symbol segments to minimize the total encoded size.</summary>
    /// <param name="pages">The packed PDF images. Supply a different output writer for each image.</param>
    /// <param name="globals">Receives the shared <c>JBIG2Globals</c> stream only if it saves more than it costs.</param>
    /// <param name="cancellationToken">Cancels encoding. Cancellation during output may leave partial streams.</param>
    /// <returns>True when the caller should attach the resulting globals stream to the PDF images.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool EncodeSmallestEmbeddedBilevel(ReadOnlySpan<Jbig2BilevelPage> pages, IBufferWriter<byte> globals, CancellationToken cancellationToken) =>
        SharedBilevelEncoding.Encode(pages, globals, selectSmallest: true, maximumDifferentPixels: 0, cancellationToken) != Jbig2BilevelEncoding.Independent;

    /// <summary>Writes embedded JBIG2 pages, allowing approximately matching glyphs to share a bitmap.</summary>
    /// <param name="pages">The packed PDF images, each with a distinct output writer.</param>
    /// <param name="globals">Receives the shared dictionary only if it reduces the batch size relative to independently encoded pages.</param>
    /// <param name="maximumDifferentPixelsPerSymbol">The allowed pixel difference per glyph. Zero preserves all pixels. A nonzero limit does not protect character identity.</param>
    /// <param name="cancellationToken">Cancels encoding. Cancellation during output may leave partial streams.</param>
    /// <returns>Whether the batch uses globals and whether any emitted page contains substitutions.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Jbig2BilevelEncoding EncodeApproximateEmbeddedBilevel(
        ReadOnlySpan<Jbig2BilevelPage> pages,
        IBufferWriter<byte> globals,
        int maximumDifferentPixelsPerSymbol,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maximumDifferentPixelsPerSymbol);
        return SharedBilevelEncoding.Encode(pages, globals, selectSmallest: true, maximumDifferentPixelsPerSymbol, cancellationToken);
    }

    /// <summary>Encodes packed PDF pages losslessly using independent regions or shared glyphs with refinement.</summary>
    /// <param name="pages">The white-one packed samples and writer for each PDF image.</param>
    /// <param name="globals">Receives a shared dictionary only when it reduces the total size.</param>
    /// <param name="maximumDifferentPixelsPerSymbol">The maximum difference between a glyph and a same-size reference. Zero disables refinement.</param>
    /// <param name="cancellationToken">Cancels symbol discovery, coding and writing.</param>
    /// <returns>Whether the encoded pages use a shared dictionary.</returns>
    public static Jbig2BilevelEncoding EncodeRefinedEmbeddedBilevel(
        ReadOnlySpan<Jbig2BilevelPage> pages,
        IBufferWriter<byte> globals,
        int maximumDifferentPixelsPerSymbol,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maximumDifferentPixelsPerSymbol);
        return SharedBilevelEncoding.Encode(pages, globals, selectSmallest: true, maximumDifferentPixelsPerSymbol, SharedBilevelRefinement.Text, cancellationToken);
    }

    /// <summary>Encodes packed PDF pages losslessly and may share a separate dictionary of refined glyphs.</summary>
    /// <param name="pages">The packed PDF samples and their corresponding output writers.</param>
    /// <param name="globals">Receives the dictionaries only when they reduce the total encoded size.</param>
    /// <param name="maximumDifferentPixelsPerSymbol">The allowed difference between a glyph and a same-size base reference. Zero disables refinement.</param>
    /// <param name="cancellationToken">Cancels symbol discovery, coding and writing.</param>
    /// <returns>Whether the encoded pages use shared dictionaries.</returns>
    public static Jbig2BilevelEncoding EncodeDictionaryRefinedEmbeddedBilevel(
        ReadOnlySpan<Jbig2BilevelPage> pages,
        IBufferWriter<byte> globals,
        int maximumDifferentPixelsPerSymbol,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maximumDifferentPixelsPerSymbol);
        return SharedBilevelEncoding.Encode(pages, globals, selectSmallest: true, maximumDifferentPixelsPerSymbol, SharedBilevelRefinement.Dictionary, cancellationToken);
    }

    /// <summary>Resolves a page and draws its regions in segment order.</summary>
    /// <param name="sources">The JBIG2 file or embedded page and shared segments.</param>
    /// <param name="pageNumber">The one-based JBIG2 page association.</param>
    /// <param name="embedded">True when the source omits the standalone file header.</param>
    /// <param name="packed">Whether to preserve packed bilevel samples for the caller.</param>
    /// <param name="destination">The packed bilevel or RGBA8 output.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The decoded dimensions.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ImageSize DecodeCore(Jbig2Sources sources, uint pageNumber, bool embedded, bool packed, Span<byte> destination, CancellationToken cancellationToken) =>
        Draw(sources, Pages.Read(sources.Page, pageNumber, embedded, cancellationToken), embedded, packed, destination, cancellationToken);

    /// <summary>Composes the selected page into the caller's chosen pixel format.</summary>
    /// <param name="sources">The page and any separately embedded globals.</param>
    /// <param name="selection">The selected page association and metadata.</param>
    /// <param name="embedded">Whether the encoded page omits a standalone file header.</param>
    /// <param name="packed">Whether the output contains packed bilevel samples.</param>
    /// <param name="destination">The caller's pixel output.</param>
    /// <param name="cancellationToken">Cancels composition.</param>
    /// <returns>The selected page dimensions.</returns>
    /// <exception cref="ArgumentException">The output overlaps an input stream.</exception>
    private static ImageSize Draw(Jbig2Sources sources, in Jbig2PageSelection selection, bool embedded, bool packed, Span<byte> destination, CancellationToken cancellationToken)
    {
        var (pageNumber, page) = selection;
        var pixels = UseDestination(sources, page.Size, packed, destination);
        Pages.Draw(sources, pageNumber, embedded, page, new(pixels, page.Size, packed), cancellationToken);
        if (packed)
        {
            PackedRegionRows.WritePdfPolarity(pixels, page.Size, cancellationToken);
        }

        return page.Size;
    }

    /// <summary>Writes a white raster for a compatible PDF stream containing no complete segment.</summary>
    /// <param name="sources">The truncated input and any globals.</param>
    /// <param name="size">The dimensions from the image dictionary.</param>
    /// <param name="destination">Receives the packed white samples with cleared padding.</param>
    /// <param name="token">Cancels row writes.</param>
    private static void WriteMissingPage(Jbig2Sources sources, ImageSize size, Span<byte> destination, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Height);
        var pixels = UseDestination(sources, size, true, destination);
        var stride = BilevelBitmap.GetStride(size.Width);
        var padBits = (-size.Width) & (PackedRegionRows.BytePixels - 1);
        var tail = (byte)(byte.MaxValue << padBits);
        for (var row = 0; row < size.Height; row++)
        {
            token.ThrowIfCancellationRequested();
            var line = pixels.Slice(row * stride, stride);
            line[..^1].Fill(byte.MaxValue);
            line[^1] = tail;
        }
    }

    /// <summary>Gets the output region after checking its capacity and separation from the encoded data.</summary>
    /// <param name="sources">The page and globals input spans.</param>
    /// <param name="size">The dimensions of the reconstructed raster.</param>
    /// <param name="packed">Whether the output contains packed bilevel or red-green-blue-alpha pixels.</param>
    /// <param name="destination">The destination supplied by the caller.</param>
    /// <returns>The part of the destination occupied by the raster.</returns>
    /// <exception cref="ArgumentException">The output overlaps an input stream.</exception>
    private static Span<byte> UseDestination(Jbig2Sources sources, ImageSize size, bool packed, Span<byte> destination)
    {
        var length = packed ? (long)BilevelBitmap.GetStride(size.Width) * size.Height : size.RedGreenBlueAlphaByteCount;
        ArgumentOutOfRangeException.ThrowIfLessThan((long)destination.Length, length, nameof(destination));
        var pixels = destination[..(int)length];
        if (sources.Page.Overlaps(pixels) || sources.Globals.Overlaps(pixels))
        {
            throw new ArgumentException("The JBIG2 output overlaps its encoded input.", nameof(destination));
        }

        return pixels;
    }
}
