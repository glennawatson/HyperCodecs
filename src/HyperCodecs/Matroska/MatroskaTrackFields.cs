// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Matroska;

/// <summary>What a track entry says, collected while its elements are read and turned into a track afterwards.</summary>
[DebuggerDisplay("MatroskaTrackFields: track {Number}, type {Type}")]
internal sealed class MatroskaTrackFields
{
    /// <summary>Gets or sets the track's number.</summary>
    internal int Number { get; set; }

    /// <summary>Gets or sets the track's kind: 1 for pictures, 2 for sound, 17 for subtitles.</summary>
    internal int Type { get; set; }

    /// <summary>Gets or sets the encoded codec identifier's location in the track data.</summary>
    internal EbmlElement CodecIdentifier { get; set; }

    /// <summary>Gets or sets the bytes the track's decoder is set up with.</summary>
    internal ReadOnlyMemory<byte> Private { get; set; }

    /// <summary>Gets or sets the default length of a frame in nanoseconds.</summary>
    internal long DefaultDuration { get; set; }

    /// <summary>Gets or sets the time the codec needs before the first sound, in nanoseconds.</summary>
    internal long CodecDelay { get; set; }

    /// <summary>Gets or sets the width of the pictures.</summary>
    internal int Width { get; set; }

    /// <summary>Gets or sets the height of the pictures.</summary>
    internal int Height { get; set; }

    /// <summary>Gets or sets the samples a second.</summary>
    internal double Rate { get; set; }

    /// <summary>Gets or sets the number of channels.</summary>
    internal int Channels { get; set; }

    /// <summary>Gets or sets the bits in a sample.</summary>
    internal int BitDepth { get; set; }

    /// <summary>Reads the elements of a track entry.</summary>
    /// <param name="data">The bytes.</param>
    /// <param name="entry">The track entry element.</param>
    /// <returns>The fields.</returns>
    internal static MatroskaTrackFields Read(ReadOnlySpan<byte> data, EbmlElement entry)
    {
        var fields = new MatroskaTrackFields();
        var position = entry.Start;
        while (Ebml.Next(data, ref position, entry.End, out var element))
        {
            fields.Apply(data, element);
        }

        return fields;
    }

    /// <summary>Reads one element of a track entry.</summary>
    /// <param name="data">The bytes.</param>
    /// <param name="element">The element.</param>
    private void Apply(ReadOnlySpan<byte> data, EbmlElement element)
    {
        var content = data[element.Start..element.End];
        switch (element.Identifier)
        {
            case MatroskaIdentifiers.TrackNumber:
            {
                Number = (int)Ebml.ReadUnsigned(content);
                break;
            }

            case MatroskaIdentifiers.TrackType:
            {
                Type = (int)Ebml.ReadUnsigned(content);
                break;
            }

            case MatroskaIdentifiers.CodecIdentifier:
            {
                CodecIdentifier = element;
                break;
            }

            case MatroskaIdentifiers.CodecPrivate:
            {
                Private = content.ToArray();
                break;
            }

            case MatroskaIdentifiers.DefaultDuration:
            {
                DefaultDuration = (long)Ebml.ReadUnsigned(content);
                break;
            }

            case MatroskaIdentifiers.CodecDelay:
            {
                CodecDelay = (long)Ebml.ReadUnsigned(content);
                break;
            }

            case MatroskaIdentifiers.Video:
            {
                ReadVideo(data, element);
                break;
            }

            case MatroskaIdentifiers.Audio:
            {
                ReadAudio(data, element);
                break;
            }
        }
    }

    /// <summary>Reads the picture settings.</summary>
    /// <param name="data">The bytes.</param>
    /// <param name="video">The picture settings element.</param>
    private void ReadVideo(ReadOnlySpan<byte> data, EbmlElement video)
    {
        var position = video.Start;
        while (Ebml.Next(data, ref position, video.End, out var element))
        {
            var content = data[element.Start..element.End];
            Width = element.Identifier == MatroskaIdentifiers.PixelWidth ? (int)Ebml.ReadUnsigned(content) : Width;
            Height = element.Identifier == MatroskaIdentifiers.PixelHeight ? (int)Ebml.ReadUnsigned(content) : Height;
        }
    }

    /// <summary>Reads the sound settings.</summary>
    /// <param name="data">The bytes.</param>
    /// <param name="audio">The sound settings element.</param>
    private void ReadAudio(ReadOnlySpan<byte> data, EbmlElement audio)
    {
        var position = audio.Start;
        while (Ebml.Next(data, ref position, audio.End, out var element))
        {
            var content = data[element.Start..element.End];
            Rate = element.Identifier == MatroskaIdentifiers.SamplingFrequency ? Ebml.ReadFloat(content) : Rate;
            Channels = element.Identifier == MatroskaIdentifiers.Channels ? (int)Ebml.ReadUnsigned(content) : Channels;
            BitDepth = element.Identifier == MatroskaIdentifiers.BitDepth ? (int)Ebml.ReadUnsigned(content) : BitDepth;
        }
    }
}
