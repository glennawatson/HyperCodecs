// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Jbig;

/// <summary>The configuration of one T.82 bi-level image entity.</summary>
/// <param name="Size">The effective image dimensions.</param>
/// <param name="StripeRows">The number of rows in each full base-layer stripe.</param>
/// <param name="MaximumX">The permitted horizontal adaptive pixel displacement.</param>
/// <param name="MaximumY">The permitted vertical adaptive pixel displacement.</param>
/// <param name="Options">The coding options from the header.</param>
internal readonly record struct JbigHeader(ImageSize Size, int StripeRows, int MaximumX, int MaximumY, byte Options)
{
    /// <summary>The length of the fixed image header.</summary>
    internal const int ByteCount = 20;

    /// <summary>The option for the two-line base context model.</summary>
    internal const byte TwoLine = 0x40;

    /// <summary>The option permitting a new image height marker.</summary>
    internal const byte VariableLength = 0x20;

    /// <summary>The option for base-layer typical prediction.</summary>
    internal const byte Typical = 0x08;

    /// <summary>The offset to the number of bit planes.</summary>
    private const int PlaneOffset = 2;

    /// <summary>The offset to the reserved header byte.</summary>
    private const int ReservedOffset = 3;

    /// <summary>The offset to the width field.</summary>
    private const int WidthOffset = 4;

    /// <summary>The offset to the height field.</summary>
    private const int HeightOffset = 8;

    /// <summary>The offset to the number of rows in a base stripe.</summary>
    private const int StripeRowsOffset = 12;

    /// <summary>The offset to the maximum horizontal adaptive pixel displacement.</summary>
    private const int MaximumXOffset = 16;

    /// <summary>The offset to the maximum vertical adaptive pixel displacement.</summary>
    private const int MaximumYOffset = 17;

    /// <summary>The offset to the stripe ordering flags.</summary>
    private const int OrderOffset = 18;

    /// <summary>The offset to the coding options.</summary>
    private const int OptionsOffset = 19;

    /// <summary>The reserved high bits of the order byte.</summary>
    private const int OrderReservedMask = 0xf0;

    /// <summary>The stripe order bits without the resolution direction.</summary>
    private const int OrderMask = 0x07;

    /// <summary>The first of the two invalid stripe order combinations.</summary>
    private const int FirstInvalidOrder = 0x01;

    /// <summary>The second of the two invalid stripe order combinations.</summary>
    private const int SecondInvalidOrder = 0x07;

    /// <summary>The reserved high bit of the options byte.</summary>
    private const int OptionsReservedMask = 0x80;

    /// <summary>The bits indicating DP with a table carried in the image header.</summary>
    private const int PrivateTableMask = 0x07;

    /// <summary>The option combination that includes a private DP table.</summary>
    private const int PrivateTablePresent = 0x06;

    /// <summary>The length of an inline private DP table.</summary>
    private const int PrivateTableBytes = 1728;

    /// <summary>Writes a single-plane BIH for a fixed-height image with typical prediction.</summary>
    /// <param name="header">The fixed-size destination for the BIH.</param>
    /// <param name="size">The encoded raster dimensions.</param>
    /// <param name="stripeRows">The number of lines in a full stripe.</param>
    internal static void WriteSequential(Span<byte> header, ImageSize size, int stripeRows)
    {
        // T.82 §6.2.2 and T.85 Table 1: one plane, layer zero, no adaptive displacement and all unused options zero.
        header.Clear();
        header[PlaneOffset] = 1;
        BinaryPrimitives.WriteUInt32BigEndian(header[WidthOffset..], (uint)size.Width);
        BinaryPrimitives.WriteUInt32BigEndian(header[HeightOffset..], (uint)size.Height);
        BinaryPrimitives.WriteUInt32BigEndian(header[StripeRowsOffset..], (uint)stripeRows);
        header[OptionsOffset] = Typical;
    }

    /// <summary>Reads and validates a standalone monochrome image header.</summary>
    /// <param name="source">The encoded JBIG1 image.</param>
    /// <param name="dataOffset">The start of the encoded stripes.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The configuration of the image.</returns>
    /// <exception cref="InvalidDataException">The image dimensions or extended header are invalid.</exception>
    internal static JbigHeader Read(ReadOnlySpan<byte> source, out int dataOffset, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateFields(source);
        ValidateProfile(source);
        var width = BinaryPrimitives.ReadUInt32BigEndian(source[WidthOffset..]);
        var height = BinaryPrimitives.ReadUInt32BigEndian(source[HeightOffset..]);
        var stripeRows = BinaryPrimitives.ReadUInt32BigEndian(source[StripeRowsOffset..]);
        var options = source[OptionsOffset];
        dataOffset = (options & PrivateTableMask) == PrivateTablePresent ? ByteCount + PrivateTableBytes : ByteCount;
        if (source.Length < dataOffset || width == 0 || height == 0 || stripeRows == 0)
        {
            throw new InvalidDataException("The JBIG dimensions or extended header are invalid.");
        }

        if ((options & VariableLength) != 0)
        {
            height = JbigMarkers.ReadHeight(source[dataOffset..], height, cancellationToken);
        }

        var size = CreateSize(width, height);
        return new(size, (int)Math.Min(stripeRows, height), source[MaximumXOffset], source[MaximumYOffset], options);
    }

    /// <summary>Checks fixed syntax before interpreting coding options.</summary>
    /// <param name="source">The encoded image.</param>
    /// <exception cref="InvalidDataException">The header is truncated or contains an invalid field.</exception>
    private static void ValidateFields(ReadOnlySpan<byte> source)
    {
        if (source.Length < ByteCount || source[0] > source[1] || source[PlaneOffset] == 0 || source[ReservedOffset] != 0)
        {
            throw new InvalidDataException("The JBIG image header is invalid or truncated.");
        }

        var order = source[OrderOffset];
        if ((order & OrderMask) is FirstInvalidOrder or SecondInvalidOrder || (order & OrderReservedMask) != 0
            || (source[OptionsOffset] & OptionsReservedMask) != 0 || source[MaximumXOffset] > sbyte.MaxValue)
        {
            throw new InvalidDataException("The JBIG image header contains invalid flags or template limits.");
        }
    }

    /// <summary>Rejects features that do not map to a standalone monochrome result.</summary>
    /// <param name="source">The validated fixed header.</param>
    /// <exception cref="NotSupportedException">The image requires other layers or multiple planes.</exception>
    private static void ValidateProfile(ReadOnlySpan<byte> source)
    {
        if (source[0] != 0 || source[1] != 0 || source[PlaneOffset] != 1)
        {
            throw new NotSupportedException("Only a standalone, single-layer, single-plane JBIG image is supported.");
        }
    }

    /// <summary>Checks that the dimensions can address a single output span.</summary>
    /// <param name="width">The encoded width.</param>
    /// <param name="height">The effective height.</param>
    /// <returns>The supported dimensions.</returns>
    /// <exception cref="InvalidDataException">The dimensions cannot address a single output span.</exception>
    private static ImageSize CreateSize(uint width, uint height)
    {
        if (width > int.MaxValue || height > int.MaxValue)
        {
            throw new InvalidDataException("The JBIG image dimensions exceed the supported range.");
        }

        var size = new ImageSize((int)width, (int)height);
        _ = size.RedGreenBlueAlphaByteCount;
        return size;
    }
}
