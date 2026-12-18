// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Numerics;
using HyperCodecs.Bits;

namespace HyperCodecs.Flac;

/// <summary>Decodes FLAC frames to samples. Each packet is one frame; the decoder keeps no sound from frame to frame, so any frame can be decoded on its own.</summary>
[DebuggerDisplay("FlacDecoder: {SampleRate} Hz, {Channels} channels, {_info.BitsPerSample} bits")]
public sealed class FlacDecoder : AudioDecoder
{
    /// <summary>The widest directly represented channel.</summary>
    private const int MostBits = 32;

    /// <summary>The most coefficients a linear predictor has.</summary>
    private const int MostCoefficients = 32;

    /// <summary>The most channels a stream has.</summary>
    private const int MostChannels = 8;

    /// <summary>The bytes of the check at the end of a frame.</summary>
    private const int FooterBytes = 2;

    /// <summary>The stream information.</summary>
    private readonly FlacStreamInformation _information;

    /// <summary>The decoded samples of each channel, with <see cref="FlacPredictors.Padding"/> zero values in front.</summary>
    private readonly int[][] _planes = new int[MostChannels][];

    /// <summary>The weights of a linear predictor.</summary>
    private readonly int[] _coefficients = new int[MostCoefficients];

    /// <summary>Storage for a 33-bit side subframe, grown only when one is encountered.</summary>
    private long[] _wideSide = [];

    /// <summary>The samples each plane holds.</summary>
    private int _capacity;

    /// <summary>Initializes a new instance of the <see cref="FlacDecoder"/> class.</summary>
    /// <param name="information">The stream information.</param>
    private FlacDecoder(FlacStreamInformation information)
        : base(information.SampleRate, information.Channels) => _information = information;

    /// <summary>Makes a decoder for a track.</summary>
    /// <param name="track">The FLAC track, whose configuration is the 34 bytes of the stream information block.</param>
    /// <returns>The decoder, or <see langword="null"/> when the track's information is missing.</returns>
    public static FlacDecoder? Create(MediaTrack track)
    {
        ArgumentNullException.ThrowIfNull(track);
        var information = FlacStreamInformation.Parse(track.Configuration.Span);
        return information is null ? null : new(information);
    }

    /// <inheritdoc/>
    public override void Reset()
    {
        // A frame is decoded on its own; nothing carries over.
    }

    /// <inheritdoc/>
    public override void Decode(MediaPacket packet, PcmBuffer output)
    {
        ArgumentNullException.ThrowIfNull(packet);
        ArgumentNullException.ThrowIfNull(output);
        var data = packet.Data;
        if (!FlacFrameHeader.TryParse(data, _information, out var header) || data.Length < header.Length + FooterBytes || header.Channels != Channels)
        {
            throw new InvalidDataException("The FLAC frame header is not valid.");
        }

        Ensure(header.BlockSize);
        var reader = new MostSignificantBitReader(data[header.Length..^FooterBytes]);
        for (var channel = 0; channel < header.Channels; channel++)
        {
            var bits = header.BitsPerSample + (IsSide(header.Assignment, channel) ? 1 : 0);
            if (!ReadChannel(ref reader, channel, header.BlockSize, bits))
            {
                throw new InvalidDataException("A FLAC subframe is not valid.");
            }
        }

        Decorrelate(header);
        FlacPcmOutput.Append(_planes, header, output);
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        // Nothing is held that needs to be freed.
    }

    /// <summary>Tells whether a channel carries the difference of the two sides, which needs one more bit.</summary>
    /// <param name="assignment">The channel assignment of the frame.</param>
    /// <param name="channel">The channel's index.</param>
    /// <returns>Whether the channel is the side channel.</returns>
    private static bool IsSide(int assignment, int channel) =>
        assignment switch
        {
            FlacWideStereo.LeftSide or FlacWideStereo.MidSide => channel == 1,
            FlacWideStereo.SideRight => channel == 0,
            _ => false,
        };

    /// <summary>Decodes into a 32-bit plane or the reusable extended side plane.</summary>
    /// <param name="reader">The bits.</param>
    /// <param name="channel">The plane number.</param>
    /// <param name="blockSize">The samples in the block.</param>
    /// <param name="bits">The bits of the samples in this channel.</param>
    /// <returns><see langword="false"/> when the subframe is not valid.</returns>
    private bool ReadChannel(ref MostSignificantBitReader reader, int channel, int blockSize, int bits)
    {
        var length = FlacPredictors.Padding + blockSize;
        if (bits <= MostBits)
        {
            return FlacSubframes.Read(ref reader, _planes[channel].AsSpan(0, length), bits, _coefficients);
        }

        if (_wideSide.Length < length)
        {
            _wideSide = new long[FlacPredictors.Padding + _capacity];
        }

        return FlacSubframes.Read(ref reader, _wideSide.AsSpan(0, length), bits, _coefficients);
    }

    /// <summary>Undoes the stereo coding, so each plane holds one channel's samples.</summary>
    /// <param name="header">The frame header.</param>
    private void Decorrelate(in FlacFrameHeader header)
    {
        if (header.Assignment is not (FlacWideStereo.LeftSide or FlacWideStereo.SideRight or FlacWideStereo.MidSide))
        {
            return;
        }

        var first = _planes[0].AsSpan(FlacPredictors.Padding, header.BlockSize);
        var second = _planes[1].AsSpan(FlacPredictors.Padding, header.BlockSize);
        if (header.BitsPerSample == MostBits)
        {
            FlacWideStereo.Restore(_wideSide.AsSpan(FlacPredictors.Padding, header.BlockSize), first, second, header.Assignment);
            return;
        }

        switch (header.Assignment)
        {
            case FlacWideStereo.LeftSide:
            {
                for (var index = 0; index < first.Length; index++)
                {
                    second[index] = first[index] - second[index];
                }

                break;
            }

            case FlacWideStereo.SideRight:
            {
                for (var index = 0; index < first.Length; index++)
                {
                    first[index] += second[index];
                }

                break;
            }

            default:
            {
                for (var index = 0; index < first.Length; index++)
                {
                    // The mid channel dropped the lowest bit of the sum; it is the lowest bit of the side channel.
                    var mid = (first[index] << 1) | (second[index] & 1);
                    var side = second[index];
                    first[index] = (mid + side) >> 1;
                    second[index] = (mid - side) >> 1;
                }

                break;
            }
        }
    }

    /// <summary>Makes sure every plane can hold a block.</summary>
    /// <param name="blockSize">The samples in the block.</param>
    private void Ensure(int blockSize)
    {
        if (_capacity >= blockSize)
        {
            return;
        }

        var size = BitOperations.RoundUpToPowerOf2((uint)blockSize);
        for (var channel = 0; channel < _planes.Length; channel++)
        {
            _planes[channel] = new int[FlacPredictors.Padding + (int)size];
        }

        _capacity = (int)size;
    }
}
