// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Djvu;

/// <summary>Decodes the Group 4 mask carried in a DjVu Smmr chunk.</summary>
internal static class DjvuCcittGroupFour
{
    /// <summary>The number of mask pixels in one packed byte.</summary>
    internal const int PixelsPerByte = 8;

    /// <summary>The length of the CCITT group 4 magic.</summary>
    private const int MagicLength = 3;

    /// <summary>The width field offset.</summary>
    private const int WidthOffset = MagicLength + 1;

    /// <summary>The height field offset.</summary>
    private const int HeightOffset = WidthOffset + sizeof(ushort);

    /// <summary>The length of the common CCITT group 4 header.</summary>
    private const int HeaderLength = HeightOffset + sizeof(ushort);

    /// <summary>The flag selecting the opposite black and white interpretation.</summary>
    private const byte Inverted = 0x01;

    /// <summary>The flag identifying a striped mask.</summary>
    private const byte Striped = 0x02;

    /// <summary>Returns the byte count of each packed row.</summary>
    /// <param name="width">The image width.</param>
    /// <returns>The padded row length.</returns>
    internal static int GetStride(int width) => (width + PixelsPerByte - 1) / PixelsPerByte;

    /// <summary>Decodes the mask into packed rows, with selected pixels set after inversion.</summary>
    /// <param name="source">The complete Smmr payload.</param>
    /// <param name="destination">The exact number of packed bytes for the page.</param>
    /// <param name="size">The page dimensions required by the INFO chunk.</param>
    /// <param name="cancellationToken">Cancels decompression.</param>
    internal static void Decode(ReadOnlySpan<byte> source, Span<byte> destination, ImageSize size, CancellationToken cancellationToken)
    {
        var flags = ReadFlags(source, size);
        var data = source[HeaderLength..];
        if ((flags & Striped) == 0)
        {
            DecodeStripe(data, destination, size, cancellationToken);
        }
        else
        {
            DecodeStripes(data, destination, size, cancellationToken);
        }

        if ((flags & Inverted) != 0)
        {
            Invert(destination, size, cancellationToken);
        }
    }

    /// <summary>Validates the header and its declared page dimensions.</summary>
    /// <param name="source">The complete Smmr payload.</param>
    /// <param name="size">The dimensions in INFO.</param>
    /// <returns>The CCITT group 4 flags.</returns>
    /// <exception cref="InvalidDataException">The header is missing, truncated, or disagrees with INFO.</exception>
    /// <exception cref="NotSupportedException">The header contains unknown flags.</exception>
    private static byte ReadFlags(ReadOnlySpan<byte> source, ImageSize size)
    {
        if (source.Length < HeaderLength || !source.StartsWith("MMR"u8))
        {
            throw new InvalidDataException("The DjVu MMR header is missing or truncated.");
        }

        var width = BinaryPrimitives.ReadUInt16BigEndian(source[WidthOffset..]);
        var height = BinaryPrimitives.ReadUInt16BigEndian(source[HeightOffset..]);
        if (width != size.Width || height != size.Height)
        {
            throw new InvalidDataException("The DjVu MMR dimensions differ from the page dimensions.");
        }

        var flags = source[MagicLength];
        return (flags & ~(Inverted | Striped)) == 0
            ? flags
            : throw new NotSupportedException("The DjVu MMR header uses unknown flags.");
    }

    /// <summary>Decodes separately framed stripes, each with an all-white reference row.</summary>
    /// <param name="source">The striped data after the common header.</param>
    /// <param name="destination">The complete packed mask.</param>
    /// <param name="size">The mask dimensions.</param>
    /// <param name="cancellationToken">Cancels decompression.</param>
    /// <exception cref="InvalidDataException">Extra stripe data follows the mask.</exception>
    private static void DecodeStripes(ReadOnlySpan<byte> source, Span<byte> destination, ImageSize size, CancellationToken cancellationToken)
    {
        var stripeHeight = ReadStripeHeight(source);
        source = source[sizeof(ushort)..];
        var stride = GetStride(size.Width);
        for (var row = 0; row < size.Height; row += stripeHeight)
        {
            var count = Math.Min(stripeHeight, size.Height - row);
            var stripe = ReadStripe(ref source);
            DecodeStripe(stripe, destination.Slice(row * stride, count * stride), new(size.Width, count), cancellationToken);
        }

        if (!source.IsEmpty)
        {
            throw new InvalidDataException("The DjVu MMR mask has extra stripe data.");
        }
    }

    /// <summary>Reads the nonzero number of rows in a complete stripe.</summary>
    /// <param name="source">The striped data after the common header.</param>
    /// <returns>The rows per stripe.</returns>
    /// <exception cref="InvalidDataException">The stripe height is truncated or zero.</exception>
    private static int ReadStripeHeight(ReadOnlySpan<byte> source)
    {
        if (source.Length < sizeof(ushort))
        {
            throw new InvalidDataException("The DjVu MMR stripe height is missing.");
        }

        var height = BinaryPrimitives.ReadUInt16BigEndian(source);
        return height != 0 ? height : throw new InvalidDataException("The DjVu MMR stripe height is zero.");
    }

    /// <summary>Extracts a stripe within its declared byte count.</summary>
    /// <param name="source">The unread stripe headers and payloads.</param>
    /// <returns>The next Group 4 payload.</returns>
    /// <exception cref="InvalidDataException">The declared stripe cannot be read within the mask.</exception>
    private static ReadOnlySpan<byte> ReadStripe(ref ReadOnlySpan<byte> source)
    {
        if (source.Length < sizeof(uint))
        {
            throw new InvalidDataException("The DjVu MMR stripe length is missing.");
        }

        var length = BinaryPrimitives.ReadUInt32BigEndian(source);
        source = source[sizeof(uint)..];
        if (length > source.Length)
        {
            throw new InvalidDataException("A DjVu MMR stripe extends outside the mask.");
        }

        var stripe = source[..(int)length];
        source = source[(int)length..];
        return stripe;
    }

    /// <summary>Decodes an independent Group 4 raster segment.</summary>
    /// <param name="source">The compressed segment.</param>
    /// <param name="destination">The exact number of bytes for the packed segment.</param>
    /// <param name="size">The width and row count of the segment.</param>
    /// <param name="cancellationToken">Cancels decompression.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void DecodeStripe(ReadOnlySpan<byte> source, Span<byte> destination, ImageSize size, CancellationToken cancellationToken) =>
        CcittFax.Decode(source, destination, new(size, CcittFaxCompression.Group4, LeastSignificantBitFirst: false), cancellationToken);

    /// <summary>Switches the selected and unselected pixels of each mask row.</summary>
    /// <param name="destination">The packed mask rows.</param>
    /// <param name="size">The mask dimensions.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    private static void Invert(Span<byte> destination, ImageSize size, CancellationToken cancellationToken)
    {
        var stride = GetStride(size.Width);
        for (var row = 0; row < size.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var packed = destination.Slice(row * stride, stride);
            for (var index = 0; index < packed.Length; index++)
            {
                packed[index] = (byte)~packed[index];
            }
        }
    }
}
