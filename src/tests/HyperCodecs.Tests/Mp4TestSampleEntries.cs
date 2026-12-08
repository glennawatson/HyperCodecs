// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Writes the sample entries and descriptors that tell an MP4 file what a track holds.</summary>
internal static class Mp4TestSampleEntries
{
    /// <summary>The bytes of the reserved fields and the data reference index that start every sample entry.</summary>
    private const int EntryLead = 8;

    /// <summary>The bytes of the version 1 audio fields.</summary>
    private const int VersionOneExtra = 16;

    /// <summary>The bits of each sample in an audio entry.</summary>
    private const int SampleBits = 16;

    /// <summary>The bytes of a visual sample entry before the width and height that this reader does not read.</summary>
    private const int VisualLead = 16;

    /// <summary>The bytes of a visual sample entry after the width and height.</summary>
    private const int VideoTail = 50;

    /// <summary>The bytes of the decoder configuration descriptor before its specific information.</summary>
    private const int DecoderFixed = 12;

    /// <summary>The tag of an elementary stream descriptor.</summary>
    private const byte StreamTag = 0x03;

    /// <summary>The tag of a decoder configuration descriptor.</summary>
    private const byte ConfigurationTag = 0x04;

    /// <summary>The tag of a decoder specific information descriptor.</summary>
    private const byte SpecificTag = 0x05;

    /// <summary>The bit of a sample rate in a sample entry that makes it a 16.16 number.</summary>
    private const int RateShift = 16;

    /// <summary>Writes an audio sample entry.</summary>
    /// <param name="type">The four character type.</param>
    /// <param name="channels">The channel count.</param>
    /// <param name="rate">The sample rate.</param>
    /// <param name="version">The sound description version.</param>
    /// <param name="boxes">The boxes after the audio fields.</param>
    /// <returns>The entry.</returns>
    internal static byte[] Audio(string type, int channels, int rate, int version, params byte[][] boxes) =>
        Mp4TestBoxes.Box(
            type,
            Mp4TestBoxes.Zeros(EntryLead - sizeof(ushort)),
            Mp4TestBoxes.Short(1, version, 0),
            Mp4TestBoxes.Number(0),
            Mp4TestBoxes.Short(channels, SampleBits, 0, 0),
            Mp4TestBoxes.Number((uint)rate << RateShift),
            version == 1 ? Mp4TestBoxes.Zeros(VersionOneExtra) : [],
            Mp4TestBoxes.Join(boxes));

    /// <summary>Writes a visual sample entry.</summary>
    /// <param name="type">The four character type.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="boxes">The boxes after the visual fields.</param>
    /// <returns>The entry.</returns>
    internal static byte[] Video(string type, int width, int height, params byte[][] boxes) =>
        Mp4TestBoxes.Box(
            type,
            Mp4TestBoxes.Zeros(EntryLead - sizeof(ushort)),
            Mp4TestBoxes.Short(1),
            Mp4TestBoxes.Zeros(VisualLead),
            Mp4TestBoxes.Short(width, height),
            Mp4TestBoxes.Zeros(VideoTail),
            Mp4TestBoxes.Join(boxes));

    /// <summary>Writes an elementary stream descriptor box with the parts of a decoder configuration.</summary>
    /// <param name="objectType">The object type indication.</param>
    /// <param name="specific">The decoder specific information, or null to leave the descriptor out.</param>
    /// <param name="flags">The flags of the elementary stream descriptor.</param>
    /// <param name="flagBytes">The bytes the flags say follow.</param>
    /// <returns>The box.</returns>
    internal static byte[] ElementaryStream(int objectType, byte[]? specific, int flags, byte[] flagBytes)
    {
        var information = specific is null ? [] : Mp4TestBoxes.Join([SpecificTag, (byte)specific.Length], specific);
        var configuration = Mp4TestBoxes.Join([(byte)objectType], Mp4TestBoxes.Zeros(DecoderFixed), information);
        var stream = Mp4TestBoxes.Join(Mp4TestBoxes.Short(0), [(byte)flags], flagBytes, [ConfigurationTag, (byte)configuration.Length], configuration);
        return Mp4TestBoxes.FullBox("esds", 0, 0, [StreamTag, (byte)stream.Length], stream);
    }

    /// <summary>Writes an elementary stream descriptor box without flags.</summary>
    /// <param name="objectType">The object type indication.</param>
    /// <param name="specific">The decoder specific information, or null to leave the descriptor out.</param>
    /// <returns>The box.</returns>
    internal static byte[] ElementaryStream(int objectType, byte[]? specific) => ElementaryStream(objectType, specific, 0, []);
}
