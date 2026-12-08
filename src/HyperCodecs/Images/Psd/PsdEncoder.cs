// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Psd;

/// <summary>Writes Photoshop documents containing a saved red-green-blue composite without individual layers.</summary>
internal static class PsdEncoder
{
    /// <summary>The PSD dimension limit from Adobe's File Header Section.</summary>
    private const int MaximumPsdDimension = 30_000;

    /// <summary>The PSB dimension limit from Adobe's File Header Section.</summary>
    private const int MaximumPsbDimension = 300_000;

    /// <summary>The PSB version number.</summary>
    private const ushort LargeVersion = 2;

    /// <summary>The number of colour channels in red-green-blue mode.</summary>
    private const ushort RedGreenBlueChannels = 3;

    /// <summary>The number of channels in a transparent red-green-blue composite.</summary>
    private const ushort RedGreenBlueAlphaChannels = 4;

    /// <summary>The header's identifier for the red-green-blue colour mode.</summary>
    private const ushort RedGreenBlueMode = 3;

    /// <summary>Adobe's File Header Section describes a 26-byte header.</summary>
    private const int FileHeaderLength = 26;

    /// <summary>The channel count field offset.</summary>
    private const int ChannelsOffset = 12;

    /// <summary>The image height field offset.</summary>
    private const int HeightOffset = 14;

    /// <summary>The image width field offset.</summary>
    private const int WidthOffset = 18;

    /// <summary>The sample depth field offset.</summary>
    private const int DepthOffset = 22;

    /// <summary>The colour mode field offset.</summary>
    private const int ColorOffset = 24;

    /// <summary>The depth used for opaque red-green-blue samples.</summary>
    private const ushort ByteDepth = 8;

    /// <summary>The depth used when unmatting an eight-bit input needs more precision.</summary>
    private const ushort WordDepth = 16;

    /// <summary>The offset after the zero-length colour mode and image resource sections.</summary>
    private const int MaskSectionOffset = FileHeaderLength + sizeof(uint) + sizeof(uint);

    /// <summary>The largest number of samples written in one request to the destination.</summary>
    private const int SamplesPerWrite = 8192;

    /// <summary>Appends a PSD composite to the destination.</summary>
    /// <param name="pixels">Validated packed straight-alpha RGBA8 pixels, top row first.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="destination">The buffer writer receiving the Photoshop document.</param>
    /// <param name="cancellationToken">Cancels writing.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void EncodePsd(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        Encode(pixels, size, destination, large: false, PsdCompression.Raw, cancellationToken);

    /// <summary>Appends a PSB composite to the destination.</summary>
    /// <param name="pixels">Validated packed straight-alpha RGBA8 pixels, top row first.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="destination">The buffer writer receiving the Photoshop document.</param>
    /// <param name="cancellationToken">Cancels writing.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void EncodePsb(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        Encode(pixels, size, destination, large: true, PsdCompression.Raw, cancellationToken);

    /// <summary>Appends a PSD composite compressed with PackBits.</summary>
    /// <param name="pixels">Validated packed straight-alpha RGBA8 pixels, top row first.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="destination">The buffer writer receiving the Photoshop document.</param>
    /// <param name="cancellationToken">Cancels writing.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void EncodePsdPackBits(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        Encode(pixels, size, destination, large: false, PsdCompression.PackBits, cancellationToken);

    /// <summary>Appends a PSB composite compressed with PackBits.</summary>
    /// <param name="pixels">Validated packed straight-alpha RGBA8 pixels, top row first.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="destination">The buffer writer receiving the Photoshop document.</param>
    /// <param name="cancellationToken">Cancels writing.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void EncodePsbPackBits(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        Encode(pixels, size, destination, large: true, PsdCompression.PackBits, cancellationToken);

    /// <summary>Writes the header followed by a raw or PackBits composite.</summary>
    /// <param name="pixels">The packed source pixels.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="destination">The output buffer writer.</param>
    /// <param name="large">Whether the output uses PSB lengths.</param>
    /// <param name="compression">The raw or PackBits compression marker.</param>
    /// <param name="cancellationToken">Cancels writing.</param>
    private static void Encode(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, bool large, PsdCompression compression, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var maximum = large ? MaximumPsbDimension : MaximumPsdDimension;
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size.Width, maximum);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size.Height, maximum);
        pixels = pixels[..size.RedGreenBlueAlphaByteCount];
        var alpha = PsdPlanarSamples.HasTransparency(pixels, cancellationToken);
        var channels = alpha ? RedGreenBlueAlphaChannels : RedGreenBlueChannels;
        WriteHeader(size, destination, large, channels, compression);
        if (compression == PsdCompression.PackBits)
        {
            PsdPackBitsComposite.Write(pixels, size.Width, destination, large, channels, cancellationToken);
            return;
        }

        // Adobe's Image Data Section stores each complete plane in scanline order, without row padding.
        for (var channel = 0; channel < channels; channel++)
        {
            WritePlane(pixels, destination, channel, alpha, cancellationToken);
        }
    }

    /// <summary>Writes the file header, section lengths, optional transparency tag and compression marker.</summary>
    /// <param name="size">The image dimensions.</param>
    /// <param name="destination">The output buffer writer.</param>
    /// <param name="large">Whether the output uses PSB lengths.</param>
    /// <param name="channels">The number of composite planes.</param>
    /// <param name="compression">The composite compression marker.</param>
    private static void WriteHeader(ImageSize size, IBufferWriter<byte> destination, bool large, ushort channels, PsdCompression compression)
    {
        var alpha = channels == RedGreenBlueAlphaChannels;
        var lengthWidth = large ? sizeof(ulong) : sizeof(uint);
        var maskLength = alpha ? lengthWidth + sizeof(uint) + sizeof(ulong) + lengthWidth : 0;
        var headerLength = MaskSectionOffset + lengthWidth + maskLength + sizeof(ushort);
        var header = destination.GetSpan(headerLength)[..headerLength];
        header.Clear();

        // Adobe's File Header Section and Color Mode Data Section specify a red-green-blue header with no colour table.
        "8BPS"u8.CopyTo(header);
        BinaryPrimitives.WriteUInt16BigEndian(header[sizeof(uint)..], large ? LargeVersion : (ushort)1);
        BinaryPrimitives.WriteUInt16BigEndian(header[ChannelsOffset..], channels);
        BinaryPrimitives.WriteUInt32BigEndian(header[HeightOffset..], (uint)size.Height);
        BinaryPrimitives.WriteUInt32BigEndian(header[WidthOffset..], (uint)size.Width);
        BinaryPrimitives.WriteUInt16BigEndian(header[DepthOffset..], alpha ? WordDepth : ByteDepth);
        BinaryPrimitives.WriteUInt16BigEndian(header[ColorOffset..], RedGreenBlueMode);
        if (alpha)
        {
            WriteTransparencyTag(header[MaskSectionOffset..], lengthWidth, maskLength);
        }

        BinaryPrimitives.WriteUInt16BigEndian(header[^sizeof(ushort)..], (ushort)compression);
        destination.Advance(headerLength);
    }

    /// <summary>Marks the first extra channel as merged transparency in a document with no layers.</summary>
    /// <param name="section">The layer and mask section, including its length.</param>
    /// <param name="lengthWidth">The byte width of the PSD or PSB length fields.</param>
    /// <param name="maskLength">The length of the section body.</param>
    private static void WriteTransparencyTag(Span<byte> section, int lengthWidth, int maskLength)
    {
        // Adobe's Layer and Mask Information Section uses a zero-length Layer info and Global layer mask info.
        // Additional Layer Information, Saving Merged Transparency, defines an empty Mt16 tag.
        if (lengthWidth == sizeof(ulong))
        {
            BinaryPrimitives.WriteUInt64BigEndian(section, (ulong)maskLength);
        }
        else
        {
            BinaryPrimitives.WriteUInt32BigEndian(section, (uint)maskLength);
        }

        "8BIMMt16"u8.CopyTo(section[(lengthWidth + lengthWidth + sizeof(uint))..]);
    }

    /// <summary>Copies a complete plane using bounded spans from the destination.</summary>
    /// <param name="pixels">The packed source pixels.</param>
    /// <param name="destination">The output buffer writer.</param>
    /// <param name="channel">The red-green-blue-alpha byte offset within a pixel.</param>
    /// <param name="wide">Whether to write 16-bit samples.</param>
    /// <param name="cancellationToken">Cancels between writes.</param>
    private static void WritePlane(ReadOnlySpan<byte> pixels, IBufferWriter<byte> destination, int channel, bool wide, CancellationToken cancellationToken)
    {
        var sampleBytes = wide ? sizeof(ushort) : 1;
        while (!pixels.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = Math.Min(pixels.Length / ImageSize.PixelBytes, SamplesPerWrite);
            var sourceBytes = count * ImageSize.PixelBytes;
            var targetBytes = count * sampleBytes;
            var output = destination.GetSpan(targetBytes)[..targetBytes];
            if (wide)
            {
                PsdPlanarSamples.WriteWords(pixels[..sourceBytes], output, channel);
            }
            else
            {
                PsdPlanarSamples.WriteBytes(pixels[..sourceBytes], output, channel);
            }

            destination.Advance(targetBytes);
            pixels = pixels[sourceBytes..];
        }
    }
}
