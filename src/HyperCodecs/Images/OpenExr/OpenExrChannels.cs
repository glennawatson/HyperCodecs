// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.OpenExr;

/// <summary>The planes used for RGBA output, including the optional luminance plane.</summary>
/// <param name="BytesPerPixel">The sum of sample widths across all stored planes.</param>
/// <param name="Red">The red plane.</param>
/// <param name="Green">The green plane.</param>
/// <param name="Blue">The blue plane.</param>
/// <param name="Alpha">The alpha plane.</param>
/// <param name="Luminance">The alternate monochrome plane.</param>
/// <param name="HasChroma">Whether a luminance-chroma image has colour difference planes.</param>
internal readonly record struct OpenExrChannels(
    int BytesPerPixel,
    OpenExrSample Red,
    OpenExrSample Green,
    OpenExrSample Blue,
    OpenExrSample Alpha,
    OpenExrSample Luminance,
    bool HasChroma)
{
    /// <summary>Reads the ordered list of channel names and sample formats.</summary>
    /// <param name="source">The channel-list payload.</param>
    /// <param name="nameLength">The name limit from the file's version flags.</param>
    /// <param name="cancellationToken">Cancels channel parsing.</param>
    /// <returns>The packed layout of the channel planes.</returns>
    /// <exception cref="InvalidDataException">The channel list is malformed.</exception>
    /// <exception cref="NotSupportedException">The channel list uses subsampling.</exception>
    internal static OpenExrChannels Read(ReadOnlySpan<byte> source, int nameLength, CancellationToken cancellationToken)
    {
        var reader = new OpenExrReader(source);
        var channels = default(OpenExrChannels);
        ReadOnlySpan<byte> previous = [];
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var name = reader.ReadName(nameLength);
            if (name.IsEmpty)
            {
                break;
            }

            if (name.SequenceCompareTo(previous) <= 0)
            {
                throw new InvalidDataException("OpenEXR channels must be unique and sorted by name.");
            }

            previous = name;
            var sample = ReadSample(ref reader, channels.BytesPerPixel);
            channels = WithSample(channels, name, sample) with { BytesPerPixel = channels.BytesPerPixel + sample.SampleSize };
        }

        if (channels.BytesPerPixel == 0 || !reader.Remaining.IsEmpty)
        {
            throw new InvalidDataException("Invalid OpenEXR channel list terminator.");
        }

        return channels;
    }

    /// <summary>Maps a monochrome plane to the colour channels when no RGB planes exist.</summary>
    /// <returns>The RGBA channel mapping.</returns>
    /// <exception cref="NotSupportedException">No supported channels exist, or a luminance-chroma conversion is required.</exception>
    internal OpenExrChannels GetOutputChannels()
    {
        var hasRedGreenBlue = Red.SampleSize != 0 || Green.SampleSize != 0 || Blue.SampleSize != 0;
        if (!hasRedGreenBlue && (HasChroma || (Luminance.SampleSize == 0 && Alpha.SampleSize == 0)))
        {
            throw new NotSupportedException("OpenEXR output requires unlayered R, G, B, A or monochrome Y channels.");
        }

        return hasRedGreenBlue ? this : this with { Red = Luminance, Green = Luminance, Blue = Luminance };
    }

    /// <summary>Reads the sample size and checks that the channel has a sample at every pixel.</summary>
    /// <param name="reader">The channel-list reader following the channel name.</param>
    /// <param name="offsetFactor">The total sample size of preceding planes.</param>
    /// <returns>The selected plane layout.</returns>
    /// <exception cref="InvalidDataException">A channel field is invalid.</exception>
    /// <exception cref="NotSupportedException">The channel uses subsampling.</exception>
    private static OpenExrSample ReadSample(ref OpenExrReader reader, int offsetFactor)
    {
        var type = (OpenExrSampleType)reader.ReadInt32();
        var flags = reader.ReadInt32();
        var horizontalSampling = reader.ReadInt32();
        var verticalSampling = reader.ReadInt32();
        if (flags is < 0 or > 1 || horizontalSampling <= 0 || verticalSampling <= 0)
        {
            throw new InvalidDataException("Invalid OpenEXR channel flags or sampling.");
        }

        if (horizontalSampling != 1 || verticalSampling != 1)
        {
            throw new NotSupportedException("Subsampled OpenEXR channels are unsupported.");
        }

        var sampleSize = type switch
        {
            OpenExrSampleType.Half => sizeof(ushort),
            OpenExrSampleType.Float or OpenExrSampleType.UInt => sizeof(uint),
            _ => throw new InvalidDataException("Invalid OpenEXR sample type."),
        };
        return new(offsetFactor, type, sampleSize);
    }

    /// <summary>Identifies standard channels while allowing auxiliary planes.</summary>
    /// <param name="channels">The layout parsed so far.</param>
    /// <param name="name">The encoded channel name.</param>
    /// <param name="sample">The new plane.</param>
    /// <returns>The updated output channel layout.</returns>
    private static OpenExrChannels WithSample(in OpenExrChannels channels, ReadOnlySpan<byte> name, OpenExrSample sample)
    {
        if (name.Length != 1)
        {
            return channels with { HasChroma = channels.HasChroma || name.SequenceEqual("RY"u8) || name.SequenceEqual("BY"u8) };
        }

        var letter = name[0];
        if (letter == (byte)'R')
        {
            return channels with { Red = sample };
        }

        if (letter == (byte)'G')
        {
            return channels with { Green = sample };
        }

        if (letter == (byte)'B')
        {
            return channels with { Blue = sample };
        }

        if (letter == (byte)'A')
        {
            return channels with { Alpha = sample };
        }

        return letter == (byte)'Y' ? channels with { Luminance = sample } : channels;
    }
}
