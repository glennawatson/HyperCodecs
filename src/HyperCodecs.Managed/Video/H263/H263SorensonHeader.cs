// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;
using HyperCodecs.Images;

namespace HyperCodecs.Video.H263;

/// <summary>Reads the Sorenson Spark picture header in the SWF File Format Specification, version 19, "Sorenson H.263 Bitstream Format".</summary>
internal static class H263SorensonHeader
{
    /// <summary>The largest width or height a 16-bit custom size field can hold.</summary>
    internal const int MaximumDimension = ushort.MaxValue;

    /// <summary>The width of the picture start code, which is 16 zero bits and a one.</summary>
    private const int StartCodeBits = 17;

    /// <summary>The width of the format version field.</summary>
    private const int VersionBits = 5;

    /// <summary>The width of the temporal reference and of each supplemental byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The width of the picture size and picture type codes.</summary>
    private const int SizeCodeBits = 3;

    /// <summary>The width of the picture type field.</summary>
    private const int PictureTypeBits = 2;

    /// <summary>The picture size code for a custom size held in two bytes.</summary>
    private const int ByteSizeCode = 0;

    /// <summary>The picture size code for a custom size held in two 16-bit fields.</summary>
    private const int WordSizeCode = 1;

    /// <summary>The picture type of an intra picture.</summary>
    private const int IntraType = 0;

    /// <summary>The picture type of a disposable inter picture.</summary>
    private const int DisposableType = 2;

    /// <summary>The highest defined picture type.</summary>
    private const int HighestType = DisposableType;

    /// <summary>The size code of a 352 by 288 CIF picture.</summary>
    private const int CifCode = 2;

    /// <summary>The size code of a 176 by 144 QCIF picture.</summary>
    private const int QcifCode = 3;

    /// <summary>The size code of a 128 by 96 sub-QCIF picture.</summary>
    private const int SubQcifCode = 4;

    /// <summary>The size code of a 320 by 240 picture.</summary>
    private const int QuarterVgaCode = 5;

    /// <summary>The size code of a 160 by 120 picture.</summary>
    private const int EighthVgaCode = 6;

    /// <summary>The width of a QCIF picture.</summary>
    private const int QcifWidth = 176;

    /// <summary>The height of a QCIF picture.</summary>
    private const int QcifHeight = 144;

    /// <summary>The width of a sub-QCIF picture.</summary>
    private const int SubQcifWidth = 128;

    /// <summary>The height of a sub-QCIF picture.</summary>
    private const int SubQcifHeight = 96;

    /// <summary>The width of a quarter VGA picture.</summary>
    private const int QuarterVgaWidth = 320;

    /// <summary>The height of a quarter VGA picture.</summary>
    private const int QuarterVgaHeight = 240;

    /// <summary>Reads a picture header through its extra information bytes.</summary>
    /// <param name="bits">The reader at the start of the packet.</param>
    /// <param name="cancellationToken">Cancels skipping extra information.</param>
    /// <returns>The picture header, carrying the Sorenson version and baseline motion with references outside the picture.</returns>
    /// <exception cref="InvalidDataException">The header is truncated or uses a reserved value.</exception>
    /// <exception cref="NotSupportedException">The version is not 0 or 1.</exception>
    internal static H263PictureHeader Read(scoped ref MostSignificantBitReader bits, CancellationToken cancellationToken)
    {
        if (bits.Read(StartCodeBits) != 1)
        {
            throw new InvalidDataException("Missing Sorenson Spark picture start code.");
        }

        var version = ReadVersion(ref bits);
        var temporalReference = (int)bits.Read(ByteBits);
        var format = ReadSize(ref bits);
        var pictureType = (int)bits.Read(PictureTypeBits);
        if (pictureType > HighestType)
        {
            throw new InvalidDataException("The Sorenson Spark picture type is reserved.");
        }

        // The deblocking flag only suggests a post-filter, which the specification lets a player ignore.
        bits.Skip(1);
        var quantizer = H263GroupHeader.ReadQuantizer(ref bits);
        while (bits.ReadBit())
        {
            cancellationToken.ThrowIfCancellationRequested();
            bits.Skip(ByteBits);
        }

        if (bits.IsOverrun)
        {
            throw new InvalidDataException("Truncated Sorenson Spark picture header.");
        }

        var predictive = pictureType != IntraType;
        var source = new H263SourceFormat(0, format, new(1, 1));
        return new(
            new(source, H263MotionMode.Bounded, 0) { SorensonVersion = version },
            temporalReference,
            predictive,
            quantizer,
            new(H263MotionMode.Bounded, false) { UsesSorensonVectors = true }) { IsDisposable = pictureType == DisposableType };
    }

    /// <summary>Checks a size against what the header can express and what one decoded plane can hold.</summary>
    /// <param name="width">The visible width.</param>
    /// <param name="height">The visible height.</param>
    /// <returns>Whether a picture of that size can be decoded.</returns>
    internal static bool IsValidSize(int width, int height) =>
        width is > 0 and <= MaximumDimension && height is > 0 and <= MaximumDimension
        && (long)Align(width) * Align(height) <= Array.MaxLength;

    /// <summary>Reads the version and maps it to the escape layout.</summary>
    /// <param name="bits">The reader after the start code.</param>
    /// <returns>The Sorenson version.</returns>
    /// <exception cref="NotSupportedException">The version is not one Flash Player defines.</exception>
    private static H263SorensonVersion ReadVersion(scoped ref MostSignificantBitReader bits) => bits.Read(VersionBits) switch
    {
        0 => H263SorensonVersion.Version0,
        1 => H263SorensonVersion.Version1,
        _ => throw new NotSupportedException("Only Sorenson Spark versions 0 and 1 are defined."),
    };

    /// <summary>Reads the picture size code and any custom size.</summary>
    /// <param name="bits">The reader at the size code.</param>
    /// <returns>The geometry, with no group layer.</returns>
    /// <exception cref="InvalidDataException">The size is reserved, zero or too large to decode.</exception>
    private static H263Format ReadSize(scoped ref MostSignificantBitReader bits)
    {
        var code = (int)bits.Read(SizeCodeBits);
        var size = code switch
        {
            ByteSizeCode => ReadCustomSize(ref bits, ByteBits),
            WordSizeCode => ReadCustomSize(ref bits, ByteBits + ByteBits),
            CifCode => new ImageSize(QcifWidth + QcifWidth, QcifHeight + QcifHeight),
            QcifCode => new ImageSize(QcifWidth, QcifHeight),
            SubQcifCode => new ImageSize(SubQcifWidth, SubQcifHeight),
            QuarterVgaCode => new ImageSize(QuarterVgaWidth, QuarterVgaHeight),
            EighthVgaCode => new ImageSize(QuarterVgaWidth >> 1, QuarterVgaHeight >> 1),
            _ => throw new InvalidDataException("The Sorenson Spark picture size is reserved."),
        };

        // Sorenson Spark has no group of blocks layer, so no row ever expects a group header.
        return IsValidSize(size.Width, size.Height)
            ? new(size.Width, size.Height, int.MaxValue)
            : throw new InvalidDataException("The Sorenson Spark picture size is not valid.");
    }

    /// <summary>Reads a custom width and height of the same field width.</summary>
    /// <param name="bits">The reader after the size code.</param>
    /// <param name="fieldBits">The width of each field: 8 or 16 bits.</param>
    /// <returns>The width and height.</returns>
    private static ImageSize ReadCustomSize(scoped ref MostSignificantBitReader bits, int fieldBits)
    {
        var width = (int)bits.Read(fieldBits);
        return new(width, (int)bits.Read(fieldBits));
    }

    /// <summary>Rounds a dimension up to whole macroblocks.</summary>
    /// <param name="dimension">The visible width or height.</param>
    /// <returns>The coded dimension.</returns>
    private static int Align(int dimension) => (dimension + H263Format.MacroblockSide - 1) & -H263Format.MacroblockSide;
}
