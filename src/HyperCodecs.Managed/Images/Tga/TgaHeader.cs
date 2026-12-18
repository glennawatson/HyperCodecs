// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Tga;

/// <summary>The file layout of a Truevision image.</summary>
/// <param name="Size">The raster dimensions.</param>
/// <param name="Kind">The image type without the run-length flag.</param>
/// <param name="PixelDepth">The bits stored per image sample.</param>
/// <param name="Descriptor">The alpha and scan order flags.</param>
/// <param name="Compressed">Whether the samples use run-length packets.</param>
/// <param name="Palette">The optional colour map.</param>
internal readonly record struct TgaHeader(
    ImageSize Size,
    int Kind,
    int PixelDepth,
    byte Descriptor,
    bool Compressed,
    TgaPalette Palette)
{
    /// <summary>The indexed image type.</summary>
    internal const int Indexed = 1;

    /// <summary>The direct colour image type.</summary>
    internal const int TrueColor = 2;

    /// <summary>The grayscale image type.</summary>
    internal const int Gray = 3;

    /// <summary>The width of an eight-bit sample in bits.</summary>
    internal const int ByteBits = 8;

    /// <summary>The depth of packed RGB555 with one unused bit.</summary>
    internal const int RedGreenBlue555Depth = 15;

    /// <summary>The depth of a two-byte sample.</summary>
    internal const int WordBits = 16;

    /// <summary>The depth of BGR888 in bits.</summary>
    internal const int BlueGreenRedDepth = 24;

    /// <summary>The depth of BGRA8888 in bits.</summary>
    internal const int BlueGreenRedAlphaDepth = 32;

    /// <summary>The fixed file header length.</summary>
    private const int HeaderLength = 18;

    /// <summary>The offset of the image type field.</summary>
    private const int ImageTypeOffset = 2;

    /// <summary>The offset of the first colour map index.</summary>
    private const int PaletteStartOffset = 3;

    /// <summary>The offset of the colour map length.</summary>
    private const int PaletteCountOffset = 5;

    /// <summary>The offset of the colour map entry depth.</summary>
    private const int PaletteDepthOffset = 7;

    /// <summary>The offset of the raster width.</summary>
    private const int WidthOffset = 12;

    /// <summary>The offset of the raster height.</summary>
    private const int HeightOffset = 14;

    /// <summary>The offset of the image sample depth.</summary>
    private const int DepthOffset = 16;

    /// <summary>The offset of the attribute and scan order descriptor.</summary>
    private const int DescriptorOffset = 17;

    /// <summary>The image type bit marking a run-length stream.</summary>
    private const int RunLengthFlag = 0x08;

    /// <summary>The descriptor bits identifying attribute count.</summary>
    private const int AttributeMask = 0x0F;

    /// <summary>The descriptor bit selecting a right-side origin.</summary>
    private const int RightOrigin = 0x10;

    /// <summary>The descriptor bit selecting an upper origin.</summary>
    private const int TopOrigin = 0x20;

    /// <summary>The bit offset of the legacy row interleave code.</summary>
    private const int InterleaveShift = 6;

    /// <summary>The reserved interleave code.</summary>
    private const int ReservedInterleave = 3;

    /// <summary>Gets the number of bytes per stored image sample.</summary>
    internal int PixelBytes => BytesForDepth(PixelDepth);

    /// <summary>Gets the offset of the encoded raster.</summary>
    internal int PixelOffset => Palette.Offset + Palette.ByteCount;

    /// <summary>Gets the declared attribute bit count.</summary>
    internal int AttributeBits => Descriptor & AttributeMask;

    /// <summary>Gets whether the image starts at the top edge.</summary>
    internal bool TopDown => (Descriptor & TopOrigin) != 0;

    /// <summary>Gets whether samples within rows run right to left.</summary>
    internal bool RightToLeft => (Descriptor & RightOrigin) != 0;

    /// <summary>Gets the row step within each interleave pass.</summary>
    internal int RowStep => 1 << (Descriptor >> InterleaveShift);

    /// <summary>Reads the header and verifies that the colour map lies within the file.</summary>
    /// <param name="source">The encoded image.</param>
    /// <param name="header">The parsed layout on success.</param>
    /// <returns>Whether a supported image layout was found.</returns>
    internal static bool TryRead(ReadOnlySpan<byte> source, out TgaHeader header)
    {
        header = default;
        if (source.Length < HeaderLength || source[1] > 1)
        {
            return false;
        }

        var type = source[ImageTypeOffset];
        var kind = type & ~RunLengthFlag;
        var depth = source[DepthOffset];
        var descriptor = source[DescriptorOffset];
        var size = new ImageSize(ReadWord(source, WidthOffset), ReadWord(source, HeightOffset));
        var palette = ReadPalette(source);
        header = new(size, kind, depth, descriptor, (type & RunLengthFlag) != 0, palette);
        return header.IsSupported(source.Length);
    }

    /// <summary>Returns the number of bytes a sample occupies, including any padding.</summary>
    /// <param name="depth">The number of significant bits in the sample.</param>
    /// <returns>The number of bytes on disk.</returns>
    internal static int BytesForDepth(int depth) => (depth + ByteBits - 1) / ByteBits;

    /// <summary>Checks the colour map and true-colour depths this reader supports.</summary>
    /// <param name="depth">The number of bits per sample.</param>
    /// <returns>Whether the sample layout is supported.</returns>
    internal static bool IsColorDepth(int depth) => depth is RedGreenBlue555Depth or WordBits or BlueGreenRedDepth or BlueGreenRedAlphaDepth;

    /// <summary>Reads the colour map fields when the file header says a map is present.</summary>
    /// <param name="source">The encoded image.</param>
    /// <returns>The map's bounds and sample layout.</returns>
    private static TgaPalette ReadPalette(ReadOnlySpan<byte> source)
    {
        var offset = HeaderLength + source[0];
        return source[1] == 0
            ? new(offset, 0, 0, 0)
            : new(offset, ReadWord(source, PaletteStartOffset), ReadWord(source, PaletteCountOffset), source[PaletteDepthOffset]);
    }

    /// <summary>Reads a little-endian header word.</summary>
    /// <param name="source">The encoded image.</param>
    /// <param name="offset">The word's offset.</param>
    /// <returns>The unsigned word value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int ReadWord(ReadOnlySpan<byte> source, int offset) =>
        BinaryPrimitives.ReadUInt16LittleEndian(source[offset..]);

    /// <summary>Checks the raster's sample layout.</summary>
    /// <param name="length">The number of bytes in the file.</param>
    /// <returns>Whether the header describes an image this reader supports.</returns>
    private bool IsSupported(int length)
    {
        if (Size.Width == 0 || Size.Height == 0 || PixelOffset > length
            || (Descriptor >> InterleaveShift) == ReservedInterleave || !Palette.IsSupported)
        {
            return false;
        }

        return Kind switch
        {
            Indexed => Palette.Count > 0 && PixelDepth is ByteBits or WordBits,
            TrueColor => IsColorDepth(PixelDepth),
            Gray => PixelDepth is ByteBits or WordBits,
            _ => false,
        };
    }
}
