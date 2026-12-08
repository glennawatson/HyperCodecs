// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Webp;
using HyperCodecs.Video.Vp8;

namespace HyperCodecs.Tests;

/// <summary>Checks the VP8 keyframe header fields of RFC 6386 section 9 using hand-written bit strings.</summary>
public sealed class WebpVp8HeaderTests
{
    /// <summary>The colour space, clamping and segmentation flags, all clear.</summary>
    private const string Profile = "000";

    /// <summary>A simple-filter flag, level, sharpness and a clear delta-enable flag.</summary>
    private const string Filter = "0" + "000000" + "000" + "0";

    /// <summary>A single coefficient partition.</summary>
    private const string OnePartition = "00";

    /// <summary>A zero quantizer index and five absent deltas.</summary>
    private const string Quantizer = "0000000" + "00000";

    /// <summary>The entropy refresh flag.</summary>
    private const string Refresh = "0";

    /// <summary>A complete header up to the probability updates.</summary>
    private const string Head = Profile + Filter + OnePartition + Quantizer + Refresh;

    /// <summary>The length of a frame prefix that holds the frame tag and start code.</summary>
    private const int FramePrefix = 10;

    /// <summary>The tag bit position of the partition length.</summary>
    private const int PartitionShift = 5;

    /// <summary>The tag bit position of the version.</summary>
    private const int VersionShift = 1;

    /// <summary>The bytes after the prefix that the frame fixture carries.</summary>
    private const int Lookahead = 2;

    /// <summary>The intra delta written by the delta test.</summary>
    private const int IntraDelta = 5;

    /// <summary>The subblock delta written by the delta test.</summary>
    private const int SubblockDelta = -3;

    /// <summary>The luma edge of the one-macroblock fixture.</summary>
    private const int Edge = 16;

    /// <summary>The character of a clear bit.</summary>
    private const char Zero = (char)0x30;

    /// <summary>The number of clear bits that follow a header so that the decoder never runs dry.</summary>
    private const int Padding = 64;

    /// <summary>The scratch size for a generated control partition.</summary>
    private const int Scratch = 4096;

    /// <summary>The skip probability written by the tests.</summary>
    private const int SkipProbability = 0x80;

    /// <summary>Rejects reserved versions and control partitions that exceed their frame.</summary>
    /// <param name="tag">The 24-bit frame tag.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(4 << VersionShift)]
    [Arguments(0x40 << PartitionShift)]
    public async Task PartitionLength_InvalidTag_Throws(int tag)
    {
        var frame = new byte[FramePrefix + Lookahead];
        frame[0] = (byte)tag;
        frame[1] = (byte)(tag >> 8);
        frame[2] = (byte)(tag >> 16);
        await Assert.That(() => Vp8KeyHeader.PartitionLength(frame)).Throws<Exception>();
    }

    /// <summary>Rejects a partition that is shorter than the decoder's two-byte lookahead.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Boolean_TruncatedPartition_Throws() =>
        await Assert.That(static () => OpenBoolean(new byte[1])).Throws<InvalidDataException>();

    /// <summary>Rejects unsupported control-partition features.</summary>
    /// <param name="bits">The header bits.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments("1")]
    [Arguments("001")]
    [Arguments($"{Profile}{Filter}01")]
    public async Task Read_UnsupportedFeature_Throws(string bits)
    {
        var control = Control(bits, tail: null);
        await Assert.That(() => ReadHeader(control)).Throws<NotSupportedException>();
    }

    /// <summary>Reads a header with and without a skip probability.</summary>
    /// <param name="tail">The bits after the probability updates.</param>
    /// <param name="expected">The expected skip probability.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments("0", -1)]
    [Arguments("110000000", SkipProbability)]
    public async Task Read_SkipProbability_IsOptional(string tail, int expected) =>
        await Assert.That(ReadHeader(Control(Head, tail)).SkipProbability).IsEqualTo(expected);

    /// <summary>Reads intra and subblock deltas, including a negative one.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task ReadLoopFilter_Deltas_AreSigned()
    {
        const string Bits = "0" + "000001" + "001" + "1" + "1" + "1" + "000101" + "0" + "000" + "1" + "000011" + "1" + "000";
        var settings = ReadSettings(Control(Bits, tail: null));
        await Assert.That(settings).IsEqualTo(new(Simple: false, 1, 1, IntraDelta, SubblockDelta));
    }

    /// <summary>Gives the highest keyframe variance threshold at the strongest filter levels.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Limits_HighLevel_UsesTheHighestVariance()
    {
        const int Level = 40;
        const int Interior = Level;
        const int Outer = (Level << 1) + Interior;
        const int MacroBias = 4;
        const int Variance = 2;
        var limits = Vp8LoopFilterLimits.Create(new(Simple: false, Level, 0, 0, 0), subblockMode: false);
        await Assert.That(limits).IsEqualTo(new(Outer + MacroBias, Outer, Interior, Variance));
    }

    /// <summary>Skips macroblocks whose subblock delta disables filtering.</summary>
    /// <param name="token">Cancels filtering.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Apply_DisabledSubblockLimits_LeavesPixelsUnchanged(CancellationToken token)
    {
        const int Level = 10;
        var pixels = new byte[(Edge * Edge) + (Edge * Edge / 0x02)];
        pixels.AsSpan(0, Edge * Edge).Fill(0x64);
        for (var row = 0; row < Edge; row++)
        {
            pixels.AsSpan((row * Edge) + (Edge >> 1), Edge >> 1).Fill(0x74);
        }

        var expected = pixels.ToArray();
        var settings = new Vp8LoopFilterSettings(Simple: false, Level, 0, 0, -Level);
        Vp8LoopFilter.Apply(new(pixels, Edge, Edge), [new(SubblockMode: true, FilterInner: true)], settings, token);
        await Assert.That(pixels.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Writes bits as equiprobable flags, optionally followed by no-update probabilities and a tail.</summary>
    /// <param name="head">The leading bits.</param>
    /// <param name="tail">The bits after the probability updates, or null to omit the updates.</param>
    /// <returns>The control partition.</returns>
    private static byte[] Control(string head, string? tail)
    {
        var buffer = new byte[Scratch];
        var writer = new Vp8BoolWriter(buffer);
        WriteBits(ref writer, head);
        if (tail is not null)
        {
            foreach (var probability in Vp8Tables.CoefficientUpdates)
            {
                writer.Write(one: false, probability);
            }

            WriteBits(ref writer, tail);
        }

        WriteBits(ref writer, new(Zero, Padding));
        return buffer[..writer.Finish()];
    }

    /// <summary>Writes each bit character as an equiprobable flag.</summary>
    /// <param name="writer">The boolean writer.</param>
    /// <param name="bits">The bit characters.</param>
    private static void WriteBits(ref Vp8BoolWriter writer, string bits)
    {
        foreach (var bit in bits)
        {
            writer.Flag(bit == '1');
        }
    }

    /// <summary>Opens a boolean decoder over a partition.</summary>
    /// <param name="partition">The partition bytes.</param>
    /// <returns>The first flag, so that the decoder is used.</returns>
    private static bool OpenBoolean(byte[] partition)
    {
        var bits = new Vp8Boolean(partition);
        return bits.Flag();
    }

    /// <summary>Reads a keyframe header from a control partition.</summary>
    /// <param name="control">The control partition.</param>
    /// <returns>The header.</returns>
    private static Vp8KeyHeader ReadHeader(byte[] control)
    {
        var bits = new Vp8Boolean(control);
        Span<byte> probabilities = stackalloc byte[Vp8KeyHeader.CoefficientProbabilities];
        return Vp8KeyHeader.Read(ref bits, probabilities);
    }

    /// <summary>Reads loop filter settings from a control partition.</summary>
    /// <param name="control">The control partition.</param>
    /// <returns>The settings.</returns>
    private static Vp8LoopFilterSettings ReadSettings(byte[] control)
    {
        var bits = new Vp8Boolean(control);
        return Vp8LoopFilterSettings.Read(ref bits);
    }
}
