// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Pcx;

/// <summary>The dimensions and scanline layout stored in a PCX header.</summary>
/// <param name="Size">The image dimensions without padding.</param>
/// <param name="Version">The ZSoft format version.</param>
/// <param name="BitsPerPlane">The number of bits per sample in each plane.</param>
/// <param name="PlaneCount">The number of planes in each row.</param>
/// <param name="BytesPerPlane">The padded byte count of each plane in a row.</param>
/// <param name="IsRunLength">Whether the rows use run-length encoding.</param>
/// <param name="IsGrayscale">Whether 8-bit indices without a palette are grayscale.</param>
internal readonly record struct PcxHeader(
    ImageSize Size,
    int Version,
    int BitsPerPlane,
    int PlaneCount,
    int BytesPerPlane,
    bool IsRunLength,
    bool IsGrayscale)
{
    /// <summary>The encoded length of the fixed header.</summary>
    internal const int Length = 128;

    /// <summary>The format version used for VGA and RGB files.</summary>
    internal const int VgaVersion = 5;

    /// <summary>The number of bits in each byte-sized sample.</summary>
    internal const int ByteDepth = 8;

    /// <summary>The maximum number of one-bit or byte-sized planes.</summary>
    internal const int MaximumPlanes = 4;

    /// <summary>The plane count of a truecolor image without alpha.</summary>
    internal const int RedGreenBluePlanes = 3;

    /// <summary>The ZSoft manufacturer signature.</summary>
    private const byte Manufacturer = 0x0A;

    /// <summary>The PC Paintbrush 2.8 version with a palette.</summary>
    private const int CustomEgaVersion = 2;

    /// <summary>The PC Paintbrush 2.8 version without a palette.</summary>
    private const int FixedEgaVersion = 3;

    /// <summary>The PC Paintbrush for Windows format version.</summary>
    private const int WindowsVersion = 4;

    /// <summary>The offset of the encoding method.</summary>
    private const int EncodingOffset = 2;

    /// <summary>The encoding value for byte run-length coding.</summary>
    private const byte RunLengthEncoding = 1;

    /// <summary>The offset of the bit depth per sample plane.</summary>
    private const int DepthOffset = 3;

    /// <summary>The horizontal lower boundary offset.</summary>
    private const int LeftOffset = 4;

    /// <summary>The vertical lower boundary offset.</summary>
    private const int TopOffset = 6;

    /// <summary>The horizontal inclusive upper boundary offset.</summary>
    private const int RightOffset = 8;

    /// <summary>The vertical inclusive upper boundary offset.</summary>
    private const int BottomOffset = 10;

    /// <summary>The offset of the horizontal resolution in dots per inch.</summary>
    private const int HorizontalDotsPerInchOffset = 12;

    /// <summary>The offset of the vertical resolution in dots per inch.</summary>
    private const int VerticalDotsPerInchOffset = 14;

    /// <summary>The square-pixel resolution used when no density is supplied.</summary>
    private const ushort DefaultDotsPerInch = 72;

    /// <summary>The offset of the plane count.</summary>
    private const int PlanesOffset = 65;

    /// <summary>The offset of the padded byte count per plane.</summary>
    private const int StrideOffset = 66;

    /// <summary>The offset of the palette interpretation field.</summary>
    private const int PaletteInformationOffset = 68;

    /// <summary>The palette interpretation for colour images.</summary>
    private const ushort ColorPalette = 1;

    /// <summary>The palette interpretation for grayscale data.</summary>
    private const int GrayscalePalette = 2;

    /// <summary>The bit depth of a four-colour packed plane.</summary>
    private const int CgaDepth = 2;

    /// <summary>The bit depth of a 16-colour packed plane.</summary>
    private const int EgaDepth = 4;

    /// <summary>Gets the uncompressed byte count of a full row, including padding.</summary>
    internal int RowBytes => PlaneCount * BytesPerPlane;

    /// <summary>Gets a value indicating whether the image has separate byte-sized color planes.</summary>
    internal bool IsTrueColor => BitsPerPlane == ByteDepth && PlaneCount >= RedGreenBluePlanes;

    /// <summary>Gets a value indicating whether the header can store a custom palette.</summary>
    internal bool HasCustomPalette => Version is CustomEgaVersion or VgaVersion;

    /// <summary>Checks the manufacturer, format version and encoding.</summary>
    /// <param name="source">The encoded file.</param>
    /// <returns>Whether the PCX identification bytes match.</returns>
    internal static bool Matches(ReadOnlySpan<byte> source) =>
        source.Length > EncodingOffset
        && source[0] == Manufacturer
        && source[1] is 0 or CustomEgaVersion or FixedEgaVersion or WindowsVersion or VgaVersion
        && source[EncodingOffset] is 0 or RunLengthEncoding;

    /// <summary>Writes the version 5 header for a planar 24-bit RGB image.</summary>
    /// <param name="destination">Exactly the bytes of the PCX header.</param>
    /// <param name="size">The validated dimensions of the source raster.</param>
    /// <param name="stride">The even, padded byte count of one colour plane per row.</param>
    internal static void WriteRedGreenBlue(Span<byte> destination, ImageSize size, ushort stride)
    {
        // ZSoft PCX Technical Reference Manual, revision 5: File Header Format and 24-Bit .PCX Files.
        destination.Clear();
        destination[0] = Manufacturer;
        destination[1] = VgaVersion;
        destination[EncodingOffset] = RunLengthEncoding;
        destination[DepthOffset] = ByteDepth;
        BinaryPrimitives.WriteUInt16LittleEndian(destination[RightOffset..], (ushort)(size.Width - 1));
        BinaryPrimitives.WriteUInt16LittleEndian(destination[BottomOffset..], (ushort)(size.Height - 1));
        BinaryPrimitives.WriteUInt16LittleEndian(destination[HorizontalDotsPerInchOffset..], DefaultDotsPerInch);
        BinaryPrimitives.WriteUInt16LittleEndian(destination[VerticalDotsPerInchOffset..], DefaultDotsPerInch);
        destination[PlanesOffset] = RedGreenBluePlanes;
        BinaryPrimitives.WriteUInt16LittleEndian(destination[StrideOffset..], stride);
        BinaryPrimitives.WriteUInt16LittleEndian(destination[PaletteInformationOffset..], ColorPalette);
    }

    /// <summary>Reads a complete header and validates the stored plane layout.</summary>
    /// <param name="source">The encoded PCX.</param>
    /// <param name="cancellationToken">Cancels header parsing.</param>
    /// <returns>The parsed image layout.</returns>
    /// <exception cref="InvalidDataException">The header is incomplete or describes an invalid scanline layout.</exception>
    internal static PcxHeader Read(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (source.Length < Length || !Matches(source))
        {
            throw new InvalidDataException("Invalid or truncated PCX header.");
        }

        var size = new ImageSize(
            ReadWord(source, RightOffset) - ReadWord(source, LeftOffset) + 1,
            ReadWord(source, BottomOffset) - ReadWord(source, TopOffset) + 1);
        var bits = source[DepthOffset];
        var planes = source[PlanesOffset];
        var version = source[1];
        var stride = ReadWord(source, StrideOffset);

        // Some encoders omit the required even-byte padding. The stored stride still gives the plane boundaries.
        if (!SupportsLayout(bits, planes, version)
            || size.Width < 1
            || size.Height < 1
            || stride * ByteDepth < size.Width * bits)
        {
            throw new InvalidDataException("Invalid or unsupported PCX scanline layout.");
        }

        return new(size, version, bits, planes, stride, source[EncodingOffset] == RunLengthEncoding, ReadWord(source, PaletteInformationOffset) == GrayscalePalette);
    }

    /// <summary>Checks whether the depth and planes form a known PCX pixel layout.</summary>
    /// <param name="bits">The sample bit depth.</param>
    /// <param name="planes">The scanline plane count.</param>
    /// <param name="version">The ZSoft format version.</param>
    /// <returns>Whether pixels can be unpacked from the layout.</returns>
    private static bool SupportsLayout(int bits, int planes, int version) =>
        bits switch
        {
            1 => planes is >= 1 and <= MaximumPlanes,
            CgaDepth or EgaDepth => planes == 1,
            ByteDepth => planes == 1 || (version == VgaVersion && planes is RedGreenBluePlanes or MaximumPlanes),
            _ => false,
        };

    /// <summary>Reads a PCX header word in little-endian byte order.</summary>
    /// <param name="source">The complete fixed header.</param>
    /// <param name="offset">The byte offset of the word.</param>
    /// <returns>The unsigned header word.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int ReadWord(ReadOnlySpan<byte> source, int offset) => BinaryPrimitives.ReadUInt16LittleEndian(source[offset..]);
}
