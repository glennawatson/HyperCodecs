// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Containers.Avi;

/// <summary>The four-character codes of the RIFF chunks and lists in an AVI file, stored least significant byte first.</summary>
internal static class AviChunkIdentifiers
{
    /// <summary>"RIFF", the start of each file segment.</summary>
    internal const uint Riff = 0x46464952;

    /// <summary>"AVI ", the form of the first segment.</summary>
    internal const uint Avi = 0x20495641;

    /// <summary>"AVIX", the form of the OpenDML segments that follow the first.</summary>
    internal const uint AviExtension = 0x58495641;

    /// <summary>"LIST", a chunk that holds other chunks.</summary>
    internal const uint List = 0x5453494C;

    /// <summary>"hdrl", the list of headers.</summary>
    internal const uint HeaderList = 0x6C726468;

    /// <summary>"strl", the list of one stream's headers.</summary>
    internal const uint StreamList = 0x6C727473;

    /// <summary>"strh", a stream header.</summary>
    internal const uint StreamHeader = 0x68727473;

    /// <summary>"strf", a stream format.</summary>
    internal const uint StreamFormat = 0x66727473;

    /// <summary>"movi", the list of stream data.</summary>
    internal const uint Movie = 0x69766F6D;

    /// <summary>"idx1", the original index.</summary>
    internal const uint LegacyIndex = 0x31786469;

    /// <summary>"vids", a video stream.</summary>
    internal const uint Video = 0x73646976;

    /// <summary>"auds", a sound stream.</summary>
    internal const uint Audio = 0x73647561;

    /// <summary>The bytes of a chunk header: the code and the length.</summary>
    internal const int ChunkHeaderLength = sizeof(uint) + sizeof(uint);

    /// <summary>The bytes of a list header: the chunk header and the list type.</summary>
    internal const int ListHeaderLength = ChunkHeaderLength + sizeof(uint);

    /// <summary>"ix", the start of an OpenDML standard index chunk's code.</summary>
    private const int StandardIndexPrefix = 0x7869;

    /// <summary>"dc", compressed video.</summary>
    private const int CompressedVideo = 0x6364;

    /// <summary>"db", uncompressed video.</summary>
    private const int UncompressedVideo = 0x6264;

    /// <summary>"wb", sound.</summary>
    private const int Sound = 0x6277;

    /// <summary>The bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The bits in two bytes.</summary>
    private const int HalfBits = 16;

    /// <summary>The number base of stream numbers.</summary>
    private const int Decimal = 10;

    /// <summary>Gets the stream a data chunk's code names, when the code is a stream number and a data type.</summary>
    /// <param name="identifier">The chunk code, such as "01wb".</param>
    /// <returns>The stream number, or -1 when the chunk holds no stream data.</returns>
    internal static int DataStreamOf(uint identifier) => (int)(identifier >> HalfBits) is CompressedVideo or UncompressedVideo or Sound ? NumberOf(identifier) : -1;

    /// <summary>Gets the stream an OpenDML standard index chunk's code names.</summary>
    /// <param name="identifier">The chunk code, such as "ix00".</param>
    /// <returns>The stream number, or -1 when the chunk is not a standard index.</returns>
    internal static int IndexStreamOf(uint identifier) => (identifier & ushort.MaxValue) == StandardIndexPrefix ? NumberOf(identifier >> HalfBits) : -1;

    /// <summary>Reads a two-digit stream number from the low two bytes of a code.</summary>
    /// <param name="digits">The code, with the tens digit in its lowest byte.</param>
    /// <returns>The number, or -1 when either byte is not a digit.</returns>
    private static int NumberOf(uint digits)
    {
        var tens = (int)(digits & byte.MaxValue) - '0';
        var units = (int)((digits >> ByteBits) & byte.MaxValue) - '0';
        return (uint)tens < Decimal && (uint)units < Decimal ? (tens * Decimal) + units : -1;
    }
}
