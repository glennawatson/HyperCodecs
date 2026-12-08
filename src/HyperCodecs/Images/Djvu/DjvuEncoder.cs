// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;

namespace HyperCodecs.Images.Djvu;

/// <summary>Writes a single-page DjVu with a Group 4 bilevel mask.</summary>
internal static class DjvuEncoder
{
    /// <summary>The first byte counted by the outer FORM length.</summary>
    private const int FormStart = sizeof(uint) + DjvuChunk.HeaderLength;

    /// <summary>The position of the INFO chunk within the outer form.</summary>
    private const int InformationChunkStart = FormStart + sizeof(uint);

    /// <summary>The start of the INFO payload.</summary>
    private const int InformationStart = InformationChunkStart + DjvuChunk.HeaderLength;

    /// <summary>The fixed size of the INFO payload.</summary>
    private const int InformationLength = 10;

    /// <summary>The minor version field within INFO.</summary>
    private const int MinorVersionOffset = 4;

    /// <summary>The resolution field within INFO.</summary>
    private const int ResolutionOffset = 6;

    /// <summary>The gamma field within INFO.</summary>
    private const int GammaOffset = ResolutionOffset + sizeof(ushort);

    /// <summary>The upright orientation field within INFO.</summary>
    private const int OrientationOffset = GammaOffset + 1;

    /// <summary>The minor version described by the DjVu v3 reference.</summary>
    private const byte MinorVersion = 26;

    /// <summary>The document resolution, in dots per inch.</summary>
    private const ushort Resolution = 300;

    /// <summary>The display gamma, measured in tenths.</summary>
    private const byte Gamma = 22;

    /// <summary>The INFO value for unrotated storage.</summary>
    private const byte Upright = 1;

    /// <summary>The location of the Smmr identifier and length.</summary>
    private const int MaskChunkStart = InformationStart + InformationLength;

    /// <summary>The start of the Smmr payload.</summary>
    private const int MaskStart = MaskChunkStart + DjvuChunk.HeaderLength;

    /// <summary>The offset of the Smmr dimensions after the CCITT group 4 signature and flags.</summary>
    private const int MaskDimensionOffset = 4;

    /// <summary>The length of the Smmr prefix before the Group 4 block.</summary>
    private const int MaskPrefixLength = MaskDimensionOffset + sizeof(ushort) + sizeof(ushort);

    /// <summary>The total byte count before the Group 4 block.</summary>
    private const int HeaderLength = MaskStart + MaskPrefixLength;

    /// <summary>The maximum bytes copied between cancellation checks.</summary>
    private const int CopyBlockLength = 65_536;

    /// <summary>Appends an unrotated DjVu page with one unstriped Group 4 mask.</summary>
    /// <param name="pixels">Packed top-down RGBA8 containing only opaque black and white pixels.</param>
    /// <param name="size">The page dimensions, at most 65,535 pixels per side.</param>
    /// <param name="destination">The writer receiving the complete document.</param>
    /// <param name="cancellationToken">Cancels packing, compression or writing.</param>
    /// <exception cref="ArgumentNullException">The writer is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The dimensions exceed the field width, or the input length does not match the page.</exception>
    /// <exception cref="ArgumentException">The input contains a pixel other than opaque black or white.</exception>
    internal static void Encode(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size.Width, ushort.MaxValue);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size.Height, ushort.MaxValue);
        ArgumentOutOfRangeException.ThrowIfNotEqual(pixels.Length, size.RedGreenBlueAlphaByteCount, nameof(pixels));
        cancellationToken.ThrowIfCancellationRequested();
        using var buffer = new FaxPayloadBuffer();
        CompressMask(pixels, size, buffer, cancellationToken);
        var block = buffer.WrittenSpan;
        var padding = block.Length & 1;
        cancellationToken.ThrowIfCancellationRequested();
        WriteHeader(size, block.Length, padding, destination);
        ImageBufferWrites.Write(block, destination, CopyBlockLength, cancellationToken);
        if (padding == 0)
        {
            return;
        }

        cancellationToken.ThrowIfCancellationRequested();
        destination.GetSpan(1)[0] = 0;
        destination.Advance(1);
    }

    /// <summary>Packs black pixels and buffers the coded mask so both IFF lengths are known before writing.</summary>
    /// <param name="pixels">The exact RGBA8 raster.</param>
    /// <param name="size">The dimensions of the mask.</param>
    /// <param name="destination">Receives the compressed mask without IFF alignment.</param>
    /// <param name="cancellationToken">Cancels packing and Group 4 coding.</param>
    private static void CompressMask(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        var length = DjvuCcittGroupFour.GetStride(size.Width) * size.Height;
        var pool = ArrayPool<byte>.Shared;
        var storage = pool.Rent(length);
        try
        {
            var packed = storage.AsSpan(0, length);
            DjvuBilevelPixels.Pack(pixels, packed, size, cancellationToken);
            CcittFax.EncodeGroup4(packed, size, destination, cancellationToken);
        }
        finally
        {
            pool.Return(storage);
        }
    }

    /// <summary>Writes the DjVu v3 wrapper and INFO and Smmr fields before the fax codewords.</summary>
    /// <param name="size">The dimensions stored in both chunk headers.</param>
    /// <param name="compressedLength">The length of the fax block without IFF padding.</param>
    /// <param name="padding">The alignment byte count following the final chunk.</param>
    /// <param name="destination">The writer at the document start.</param>
    private static void WriteHeader(ImageSize size, int compressedLength, int padding, IBufferWriter<byte> destination)
    {
        var header = destination.GetSpan(HeaderLength)[..HeaderLength];
        header.Clear();
        "AT&TFORM"u8.CopyTo(header);
        "DJVU"u8.CopyTo(header[FormStart..]);
        var formLength = (uint)(HeaderLength - FormStart) + (uint)compressedLength + (uint)padding;
        BinaryPrimitives.WriteUInt32BigEndian(header[(FormStart - sizeof(uint))..], formLength);
        WriteInformation(header[InformationChunkStart..], size);
        "Smmr"u8.CopyTo(header[MaskChunkStart..]);
        BinaryPrimitives.WriteUInt32BigEndian(header[(MaskStart - sizeof(uint))..], (uint)compressedLength + MaskPrefixLength);
        "MMR"u8.CopyTo(header[MaskStart..]);
        WriteDimensions(header[(MaskStart + MaskDimensionOffset)..], size);
        destination.Advance(HeaderLength);
    }

    /// <summary>Writes INFO with upright orientation and the reference's 300 dpi and gamma 2.2 values.</summary>
    /// <param name="chunk">The header and payload span at the INFO identifier.</param>
    /// <param name="size">The number of stored columns and rows.</param>
    private static void WriteInformation(Span<byte> chunk, ImageSize size)
    {
        "INFO"u8.CopyTo(chunk);
        BinaryPrimitives.WriteUInt32BigEndian(chunk[sizeof(uint)..], InformationLength);
        var fields = chunk[DjvuChunk.HeaderLength..];
        WriteDimensions(fields, size);
        fields[MinorVersionOffset] = MinorVersion;
        BinaryPrimitives.WriteUInt16LittleEndian(fields[ResolutionOffset..], Resolution);
        fields[GammaOffset] = Gamma;
        fields[OrientationOffset] = Upright;
    }

    /// <summary>Writes the unsigned, big-endian size fields common to INFO and Smmr.</summary>
    /// <param name="fields">The destination positioned at the width field.</param>
    /// <param name="size">The dimensions validated against the 16-bit field limit.</param>
    private static void WriteDimensions(Span<byte> fields, ImageSize size)
    {
        BinaryPrimitives.WriteUInt16BigEndian(fields, (ushort)size.Width);
        BinaryPrimitives.WriteUInt16BigEndian(fields[sizeof(ushort)..], (ushort)size.Height);
    }
}
