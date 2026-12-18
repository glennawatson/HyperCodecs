// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Psd;

/// <summary>The layout of the composite planes in a Photoshop document.</summary>
/// <param name="Size">The composite dimensions.</param>
/// <param name="Channels">The stored plane count, including extra channels.</param>
/// <param name="Depth">The bits per sample.</param>
/// <param name="Color">The interpretation of the colour planes.</param>
/// <param name="Large">Whether the file uses PSB lengths.</param>
internal readonly record struct PsdHeader(ImageSize Size, int Channels, int Depth, PsdColor Color, bool Large)
{
    /// <summary>The fixed byte length of the header.</summary>
    internal const int Length = 26;

    /// <summary>Bits per byte in the one-bit and byte sample layouts.</summary>
    internal const int ByteDepth = 8;

    /// <summary>The sample depth for unsigned big-endian words.</summary>
    internal const int WordDepth = 16;

    /// <summary>The sample depth for big-endian floating-point samples.</summary>
    internal const int FloatDepth = 32;

    /// <summary>The 8BPS signature shared by PSD and PSB.</summary>
    private const uint Signature = 0x38425053;

    /// <summary>The second version uses PSB lengths.</summary>
    private const ushort LargeVersion = 2;

    /// <summary>The largest number of colour and extra channels.</summary>
    private const int MaximumChannels = 56;

    /// <summary>The maximum PSD dimension.</summary>
    private const int MaximumPsdDimension = 30_000;

    /// <summary>The maximum PSB dimension.</summary>
    private const int MaximumPsbDimension = 300_000;

    /// <summary>The offset of the reserved bytes.</summary>
    private const int ReservedOffset = 6;

    /// <summary>The offset of the channel count.</summary>
    private const int ChannelsOffset = 12;

    /// <summary>The offset of the image height.</summary>
    private const int HeightOffset = 14;

    /// <summary>The offset of the image width.</summary>
    private const int WidthOffset = 18;

    /// <summary>The offset of the sample depth.</summary>
    private const int DepthOffset = 22;

    /// <summary>The offset of the colour mode.</summary>
    private const int ColorOffset = 24;

    /// <summary>The number of red-green-blue and Lab planes.</summary>
    private const int ThreeComponents = 3;

    /// <summary>The number of cyan-magenta-yellow-black planes.</summary>
    private const int FourComponents = 4;

    /// <summary>Gets the stored scanline length in bytes.</summary>
    internal int RowBytes => ((Size.Width * Depth) + ByteDepth - 1) / ByteDepth;

    /// <summary>Gets the number of components preceding any extra channels.</summary>
    internal int ColorChannels => Color switch
    {
        PsdColor.RedGreenBlue or PsdColor.Lab => ThreeComponents,
        PsdColor.CyanMagentaYellowBlack => FourComponents,
        _ => 1,
    };

    /// <summary>Checks for the signature without interpreting the version.</summary>
    /// <param name="source">The document bytes.</param>
    /// <returns>Whether the signature matches.</returns>
    internal static bool Matches(ReadOnlySpan<byte> source) => source.Length >= sizeof(uint)
        && BinaryPrimitives.ReadUInt32BigEndian(source) == Signature;

    /// <summary>Validates the version, dimensions, and sample layout.</summary>
    /// <param name="source">The encoded document.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The composite layout.</returns>
    /// <exception cref="InvalidDataException">The Photoshop header is invalid or incomplete.</exception>
    /// <exception cref="NotSupportedException">The file uses an unsupported Photoshop version.</exception>
    internal static PsdHeader Read(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (source.Length < Length || !Matches(source))
        {
            throw new InvalidDataException("Invalid PSD or PSB header.");
        }

        var version = BinaryPrimitives.ReadUInt16BigEndian(source[sizeof(uint)..]);
        if (version is not (1 or LargeVersion))
        {
            throw new NotSupportedException("Unsupported Photoshop document version.");
        }

        if (source[ReservedOffset..ChannelsOffset].ContainsAnyExcept((byte)0))
        {
            throw new InvalidDataException("The Photoshop header has nonzero reserved bytes.");
        }

        var large = version == LargeVersion;
        var maximum = large ? MaximumPsbDimension : MaximumPsdDimension;
        var width = BinaryPrimitives.ReadUInt32BigEndian(source[WidthOffset..]);
        var height = BinaryPrimitives.ReadUInt32BigEndian(source[HeightOffset..]);
        var channels = BinaryPrimitives.ReadUInt16BigEndian(source[ChannelsOffset..]);
        var size = ReadSize(width, height, maximum);
        var depth = BinaryPrimitives.ReadUInt16BigEndian(source[DepthOffset..]);
        var color = (PsdColor)BinaryPrimitives.ReadUInt16BigEndian(source[ColorOffset..]);
        var header = new PsdHeader(size, channels, depth, color, large);
        header.ValidateSamples();
        return header;
    }

    /// <summary>Validates the PSD or PSB dimension limit before converting to signed integers.</summary>
    /// <param name="width">The stored width.</param>
    /// <param name="height">The stored height.</param>
    /// <param name="maximum">The allowed maximum on each axis.</param>
    /// <returns>The image size.</returns>
    /// <exception cref="InvalidDataException">The dimensions are zero or exceed the format limit.</exception>
    private static ImageSize ReadSize(uint width, uint height, int maximum)
    {
        if (width == 0 || width > maximum || height == 0 || height > maximum)
        {
            throw new InvalidDataException("Invalid Photoshop dimensions.");
        }

        return new((int)width, (int)height);
    }

    /// <summary>Rejects unsupported modes and invalid component layouts.</summary>
    /// <exception cref="InvalidDataException">The channel count or sample depth is invalid.</exception>
    private void ValidateSamples()
    {
        if (!Enum.IsDefined(Color))
        {
            throw new InvalidDataException("Invalid Photoshop colour mode.");
        }

        if (!HasValidDepth() || Channels < ColorChannels || Channels > MaximumChannels)
        {
            throw new InvalidDataException("Invalid Photoshop sample layout.");
        }
    }

    /// <summary>Checks that the colour mode supports the declared sample depth.</summary>
    /// <returns>Whether the colour mode supports the depth.</returns>
    private bool HasValidDepth() => Depth switch
    {
        1 => Color == PsdColor.Bitmap,
        ByteDepth => Color != PsdColor.Bitmap,
        WordDepth => Color is not (PsdColor.Bitmap or PsdColor.Indexed),
        FloatDepth => Color is PsdColor.Gray or PsdColor.RedGreenBlue,
        _ => false,
    };
}
