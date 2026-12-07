// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images.Webp;
using HyperCodecs.Video.Vp8;

namespace HyperCodecs.Tests;

/// <summary>Builds raw VP8 packets without external files.</summary>
internal static class Vp8DecoderFixtures
{
    /// <summary>The reference and coefficient skip probability used in the generated interframe.</summary>
    private const int Half = 128;

    /// <summary>Creates a VP8 track with no container-specific configuration.</summary>
    /// <param name="width">The displayed width.</param>
    /// <param name="height">The displayed height.</param>
    /// <returns>The track descriptor.</returns>
    internal static MediaTrack Track(int width, int height) => new(0, MediaTrackKind.Video, MediaCodec.Vp8, 0, 0, 0, width, height, default);

    /// <summary>Encodes an irregular luma pattern with distinct chroma planes.</summary>
    /// <param name="width">The displayed width.</param>
    /// <param name="height">The displayed height.</param>
    /// <param name="cancellationToken">Cancels encoding between rows.</param>
    /// <returns>A shown keyframe.</returns>
    internal static MediaPacket Key(int width, int height, CancellationToken cancellationToken)
    {
        const int Seed = 3921;
        var frame = new VideoFrame(width, height, 0);
        var random = new SeededRandom(Seed);
        random.NextBytes(frame.Y);
        random.NextBytes(frame.U);
        random.NextBytes(frame.V);
        var bytes = new ArrayBufferWriter<byte>();
        Vp8Encoder.EncodeKeyFrame(new(frame.Y, frame.U, frame.V, width, height), bytes, cancellationToken);
        var packet = new MediaPacket();
        bytes.WrittenSpan.CopyTo(packet.Begin(0, bytes.WrittenCount, 0, 0, true));
        return packet;
    }

    /// <summary>Builds a packet that predicts every block from the last frame with zero motion and no residues.</summary>
    /// <param name="track">The dimensions of the reference.</param>
    /// <param name="time">The frame display timestamp.</param>
    /// <param name="show">Whether this frame is displayed.</param>
    /// <returns>The generated packet.</returns>
    internal static MediaPacket Repeat(MediaTrack track, double time, bool show) => Interframe(track, time, show, fractional: false);

    /// <summary>Builds a shown interframe predicting from the original golden picture with half-pixel luma motion.</summary>
    /// <param name="track">The dimensions of the golden reference.</param>
    /// <returns>The generated packet.</returns>
    internal static MediaPacket Fractional(MediaTrack track) => Interframe(track, 1, show: true, fractional: true);

    /// <summary>Writes the requested reference mode for every macroblock in raster order.</summary>
    /// <param name="track">The dimensions of the reference.</param>
    /// <param name="time">The frame display timestamp.</param>
    /// <param name="show">Whether this frame is displayed.</param>
    /// <param name="fractional">Whether to predict half-pixel samples from the golden reference.</param>
    /// <returns>The generated packet.</returns>
    private static MediaPacket Interframe(MediaTrack track, double time, bool show, bool fractional)
    {
        const int TagLength = 3;
        const int EmptyTokenPartition = 1;
        const int PartitionShift = 5;
        const int ShowFlag = 0x10;
        const int ByteBits = 8;
        var rows = ((track.Height - 1) / Vp8Decode.MacroblockEdge) + 1;
        var columns = ((track.Width - 1) / Vp8Decode.MacroblockEdge) + 1;
        var data = new ArrayBufferWriter<byte>();
        var writer = new Vp8BoolWriter(data);
        InterframeHeader(ref writer, refreshLast: !fractional);

        for (var row = 0; row < rows; row++)
        {
            for (var column = 0; column < columns; column++)
            {
                WritePrediction(ref writer, fractional, NeighborWeight(row, column));
            }
        }

        _ = writer.Finish();
        var packet = new MediaPacket();
        var output = packet.Begin(0, TagLength + data.WrittenCount + EmptyTokenPartition, time, 0, false);
        var tag = (data.WrittenCount << PartitionShift) | (show ? ShowFlag : 0) | 1;
        for (var index = 0; index < TagLength; index++)
        {
            output[index] = (byte)(tag >> (index * ByteBits));
        }

        data.WrittenSpan.CopyTo(output[TagLength..]);
        return packet;
    }

    /// <summary>Writes prediction, using one new vector and letting all subsequent blocks choose it from neighbors.</summary>
    /// <param name="writer">The open control partition.</param>
    /// <param name="fractional">Whether the packet predicts fractionally from the golden frame.</param>
    /// <param name="weight">The accumulated weight of the available neighbors.</param>
    private static void WritePrediction(ref Vp8BoolWriter writer, bool fractional, int weight)
    {
        ReadOnlySpan<byte> zeroProbabilities = [0x07, 0x0E, 0x87, 0x3C, 0x9F, 0xEA];
        ReadOnlySpan<byte> nearestProbabilities = [0x01, 0x12, 0x40, 0x38, 0x86, 0xBC];
        const int NewProbability = 143;
        writer.Write(true, Half); // Skip coefficients.
        writer.Write(true, Half); // Inter rather than intra prediction.
        writer.Write(fractional, Half); // Last reference for repeat, golden or alternate otherwise.
        if (!fractional)
        {
            writer.Write(false, zeroProbabilities[weight]); // ZEROMV.
            return;
        }

        writer.Write(false, Half); // Golden rather than alternate.
        writer.Write(true, zeroProbabilities[0]); // Every existing vector is nonzero.
        if (weight != 0)
        {
            writer.Write(false, nearestProbabilities[weight]); // NEAREST.
            return;
        }

        writer.Write(true, nearestProbabilities[0]); // Not NEAREST.
        writer.Write(true, 1); // Not NEAR.
        writer.Write(false, NewProbability); // NEWMV rather than SPLITMV.
        WriteHalfPixel(ref writer, 0xA2, 0xE1, 0x92, 0x93);
        WriteHalfPixel(ref writer, 0xA4, 0xCC, 0xAA, 0xEB);
    }

    /// <summary>Writes a positive magnitude of two coded quarter-pixel steps.</summary>
    /// <param name="writer">The open motion mode stream.</param>
    /// <param name="longMagnitude">The probability of choosing the short magnitude tree.</param>
    /// <param name="first">The root probability for the shorter branch.</param>
    /// <param name="second">The probability of choosing magnitudes two and three.</param>
    /// <param name="third">The probability of selecting two relative to three.</param>
    private static void WriteHalfPixel(ref Vp8BoolWriter writer, byte longMagnitude, byte first, byte second, byte third)
    {
        writer.Write(false, longMagnitude);
        writer.Write(false, first);
        writer.Write(true, second);
        writer.Write(false, third);
        writer.Write(false, Half); // Positive sign.
    }

    /// <summary>Writes the interframe control header from RFC 6386 sections 9 and 16.</summary>
    /// <param name="writer">The open control partition.</param>
    /// <param name="refreshLast">Whether the frame replaces the short-term reference.</param>
    private static void InterframeHeader(ref Vp8BoolWriter writer, bool refreshLast)
    {
        const int FilterBits = 6;
        const int SharpnessBits = 3;
        const int PartitionBits = 2;
        const int QuantizerBits = 7;
        const int DeltaCount = 5;
        const int CopyBits = 2;
        const int ProbabilityBits = 8;
        writer.Flag(false); // No segmentation.
        writer.Flag(false); // Use the normal filter, disabled by strength zero.
        writer.Literal(0, FilterBits);
        writer.Literal(0, SharpnessBits);
        writer.Flag(false); // No reference filter adjustments.
        writer.Literal(0, PartitionBits); // One coefficient partition.
        writer.Literal(0, QuantizerBits);
        writer.Literal(0, DeltaCount);
        writer.Flag(false); // Keep golden reference.
        writer.Flag(false); // Keep alternate reference.
        writer.Literal(0, CopyBits);
        writer.Literal(0, CopyBits);
        writer.Flag(false); // Positive golden motion sign.
        writer.Flag(false); // Positive alternate motion sign.
        writer.Flag(false); // Do not change the retained entropy.
        writer.Flag(refreshLast);
        WriteNoUpdates(ref writer, Vp8Tables.CoefficientUpdates);
        writer.Flag(true); // Explicit coefficient skip flag before each block.
        writer.Literal(Half, ProbabilityBits);
        writer.Literal(Half, ProbabilityBits); // Intra versus inter.
        writer.Literal(Half, ProbabilityBits); // Last versus golden or alternate.
        writer.Literal(Half, ProbabilityBits); // Golden versus alternate.
        writer.Flag(false); // No luma mode updates.
        writer.Flag(false); // No chroma mode updates.
        ReadOnlySpan<byte> motionUpdates =
        [
            0xED, 0xF6, 0xFD, 0xFD, 0xFE, 0xFE, 0xFE, 0xFE, 0xFE, 0xFE, 0xFE, 0xFE, 0xFE, 0xFE, 0xFA, 0xFA, 0xFC, 0xFE, 0xFE,
            0xE7, 0xF3, 0xF5, 0xFD, 0xFE, 0xFE, 0xFE, 0xFE, 0xFE, 0xFE, 0xFE, 0xFE, 0xFE, 0xFE, 0xFB, 0xFB, 0xFE, 0xFE, 0xFE,
        ];
        WriteNoUpdates(ref writer, motionUpdates);
    }

    /// <summary>Leaves all probabilities at their previous values.</summary>
    /// <param name="writer">The open control stream.</param>
    /// <param name="probabilities">Probabilities of unchanged entries.</param>
    private static void WriteNoUpdates(ref Vp8BoolWriter writer, scoped ReadOnlySpan<byte> probabilities)
    {
        foreach (var probability in probabilities)
        {
            writer.Write(false, probability);
        }
    }

    /// <summary>Counts the predicted neighbors carrying the same vector in the test picture.</summary>
    /// <param name="row">The macroblock row.</param>
    /// <param name="column">The macroblock column.</param>
    /// <returns>The weighted number of available neighbors.</returns>
    private static int NeighborWeight(int row, int column)
    {
        const int EdgeWeight = 2;
        var weight = row == 0 ? 0 : EdgeWeight;
        weight += column == 0 ? 0 : EdgeWeight;
        return weight == (EdgeWeight << 1) ? weight + 1 : weight;
    }
}
