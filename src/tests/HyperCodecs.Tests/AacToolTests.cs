// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Aac;
using static HyperCodecs.Tests.AacDecoding;
using static HyperCodecs.Tests.AacFrames;

namespace HyperCodecs.Tests;

/// <summary>Checks the AAC tools that encoders seldom use: pulses, temporal noise shaping, noise, short windows and the two stereo tools.</summary>
public sealed class AacToolTests
{
    /// <summary>The channel configuration of one channel.</summary>
    private const int Mono = 1;

    /// <summary>The channel configuration of two channels.</summary>
    private const int Stereo = 2;

    /// <summary>The window sequence of eight short windows.</summary>
    private const int EightShort = 2;

    /// <summary>The bands of a long window the tests code, which is enough to reach the TNS range.</summary>
    private const int ManyBands = 40;

    /// <summary>The bands of a short window.</summary>
    private const int ShortBands = 14;

    /// <summary>The bands a few of the tests code.</summary>
    private const int FewBands = 4;

    /// <summary>The noise energy that makes a band sound.</summary>
    private const int LoudNoise = 400;

    /// <summary>The bits of a count of TNS filters in a long window.</summary>
    private const int LongFilterBits = 2;

    /// <summary>The bits of a TNS filter length in a long window.</summary>
    private const int LongLengthBits = 6;

    /// <summary>The bits of a TNS filter order in a long window.</summary>
    private const int LongOrderBits = 5;

    /// <summary>The bits of a TNS filter length in a short window.</summary>
    private const int ShortLengthBits = 4;

    /// <summary>The bits of a TNS filter order in a short window.</summary>
    private const int ShortOrderBits = 3;

    /// <summary>The filter order the tests use in a long window.</summary>
    private const int LongOrder = 8;

    /// <summary>The filter order the tests use in a short window.</summary>
    private const int ShortOrder = 3;

    /// <summary>The bits of a coefficient before compression at fine resolution.</summary>
    private const int FineBits = 4;

    /// <summary>The bits of a coefficient before compression at coarse resolution.</summary>
    private const int CoarseBits = 3;

    /// <summary>The number of short windows.</summary>
    private const int ShortWindows = 8;

    /// <summary>The bits of the count of pulses.</summary>
    private const int PulseCountBits = 2;

    /// <summary>The bits of the band a pulse offset counts from.</summary>
    private const int PulseBandBits = 6;

    /// <summary>The bits of a pulse offset.</summary>
    private const int PulseOffsetBits = 5;

    /// <summary>The bits of a pulse amplitude.</summary>
    private const int PulseAmplitudeBits = 4;

    /// <summary>The most pulses.</summary>
    private const int FourPulses = 4;

    /// <summary>The first band, which is the one a pulse starts from in the plain test.</summary>
    private const int PulseBand = 2;

    /// <summary>A band no window has.</summary>
    private const int NoSuchBand = 63;

    /// <summary>The last band of a long window at 44.1 kHz.</summary>
    private const int LastLongBand = 48;

    /// <summary>The largest offset a pulse states.</summary>
    private const int LargestOffset = 31;

    /// <summary>The codebook of the first spectral book, which needs spectral data.</summary>
    private const int FirstBook = 1;

    /// <summary>The first codebook that no stream may use.</summary>
    private const int ReservedBook = 12;

    /// <summary>The bits of a one step scalefactor change up.</summary>
    private const int UpBits = 4;

    /// <summary>The code of a one step scalefactor change up.</summary>
    private const int UpCode = 0xA;

    /// <summary>The bits of a one step scalefactor change down.</summary>
    private const int DownBits = 3;

    /// <summary>The code of a one step scalefactor change down.</summary>
    private const int DownCode = 0x4;

    /// <summary>The symbol of book one for the values 1, 0, 0, 0.</summary>
    private const int OneInFirstPlace = 67;

    /// <summary>The amplitude of the pulse.</summary>
    private const int PulseSize = 3;

    /// <summary>The bits of an element id.</summary>
    private const int ElementBits = 3;

    /// <summary>The bits of the count of a fill element.</summary>
    private const int FillCountBits = 4;

    /// <summary>The bytes a fill element says it has.</summary>
    private const int FillBytes = 10;

    /// <summary>The mid/side mode that applies to every band.</summary>
    private const int AllBands = 2;

    /// <summary>The largest global gain.</summary>
    private const int LargestGain = 255;

    /// <summary>Checks that TNS data in a long window is read and applied.</summary>
    /// <param name="filters">The filters: each after the first covers no bands.</param>
    /// <param name="fine">Whether the coefficients are of fine resolution.</param>
    /// <param name="order">The order of each filter.</param>
    /// <param name="downward">Whether the first filter runs from the top.</param>
    /// <param name="compressed">Whether the coefficients lose a bit.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1, true, LongOrder, false, false)]
    [Arguments(1, true, LongOrder, true, true)]
    [Arguments(1, false, LongOrder, false, true)]
    [Arguments(1, true, 0, false, false)]
    [Arguments(0, true, 0, false, false)]
    [Arguments(2, true, LongOrder, false, false)]
    public async Task Decode_LongTemporalNoiseShaping_IsApplied(int filters, bool fine, int order, bool downward, bool compressed)
    {
        var list = new TnsFilter[filters];
        for (var index = 0; index < list.Length; index++)
        {
            list[index] = new(fine, index == 0 ? ManyBands : 0, order, downward, compressed);
        }

        var channel = Loud(ManyBands) with { TemporalNoiseShaping = writer => LongFilters(writer, list) };
        var sound = Decode(Mono, Mono, Frame(writer => Single(writer, SingleElement, channel)));
        await Assert.That(HasSound(sound)).IsTrue();
    }

    /// <summary>Checks that TNS data in eight short windows is read and applied, with and without a filter.</summary>
    /// <param name="filtered">Whether each window has a filter.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Decode_ShortTemporalNoiseShaping_IsApplied(bool filtered)
    {
        var channel = ShortLoud(0) with { TemporalNoiseShaping = writer => ShortFilters(writer, filtered) };
        var sound = Decode(Mono, Mono, Frame(writer => Single(writer, SingleElement, channel)));
        await Assert.That(HasSound(sound)).IsTrue();
    }

    /// <summary>Checks that short windows with every kind of grouping are decoded.</summary>
    /// <param name="grouping">The grouping bits.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(0x7F)]
    [Arguments(0x55)]
    public async Task Decode_ShortWindowGroupings_AreDecoded(int grouping)
    {
        var channel = ShortLoud(grouping);
        var sound = Decode(Mono, Mono, Frame(writer => Single(writer, SingleElement, channel)));
        await Assert.That(HasSound(sound)).IsTrue();
    }

    /// <summary>Checks that the start and stop windows are decoded.</summary>
    /// <param name="sequence">The window sequence.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(3)]
    public async Task Decode_StartAndStopWindows_AreDecoded(int sequence)
    {
        var channel = Loud(FewBands) with { Sequence = sequence };
        var sound = Decode(Mono, Mono, Frame(writer => Single(writer, SingleElement, channel)));
        await Assert.That(HasSound(sound)).IsTrue();
    }

    /// <summary>Checks that pulses are read, and that they stop at the end of the spectrum, with a band that does not exist, or in a short window.</summary>
    /// <param name="start">The band the offsets count from.</param>
    /// <param name="count">The pulses.</param>
    /// <param name="offset">The offset of each pulse.</param>
    /// <param name="shortWindows">Whether the window is eight short windows.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(PulseBand, 2, 1, false)]
    [Arguments(NoSuchBand, 2, 1, false)]
    [Arguments(LastLongBand, FourPulses, LargestOffset, false)]
    [Arguments(PulseBand, 2, 1, true)]
    public async Task Decode_Pulses_AreRead(int start, int count, int offset, bool shortWindows)
    {
        var channel = (shortWindows ? ShortLoud(0) : Loud(FewBands)) with
        {
            Pulse = writer =>
            {
                writer.Write((ulong)(count - 1), PulseCountBits);
                writer.Write((ulong)start, PulseBandBits);
                for (var pulse = 0; pulse < count; pulse++)
                {
                    writer.Write((ulong)offset, PulseOffsetBits);
                    writer.Write((ulong)pulse + 1, PulseAmplitudeBits);
                }
            },
        };

        var sound = Decode(Mono, Mono, Frame(writer => Single(writer, SingleElement, channel)));
        await Assert.That(sound.Count).IsEqualTo(FrameSamples);
    }

    /// <summary>Checks that noise at the lowest energy, below the table of gains, still decodes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_NoiseBelowTheGainTable_Decodes()
    {
        var channel = Loud(FewBands) with { GlobalGain = 0, NoiseStart = 0 };
        var sound = Decode(Mono, Mono, Frame(writer => Single(writer, SingleElement, channel)));
        await Assert.That(sound.Count).IsEqualTo(FrameSamples);
    }

    /// <summary>Checks the mid/side and intensity tools of a pair of long windows.</summary>
    /// <param name="leftBook">The codebook of every band of the first channel.</param>
    /// <param name="rightBook">The codebook of every band of the second channel.</param>
    /// <param name="mode">The mid/side mode.</param>
    /// <param name="common">Whether the pair shares its window info.</param>
    /// <param name="mask">The value of each bit of the mid/side mask.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Noise, Noise, 0, true, true)]
    [Arguments(0, 0, 1, true, true)]
    [Arguments(0, 0, 1, true, false)]
    [Arguments(Noise, 0, 2, true, true)]
    [Arguments(Noise, Noise, 2, true, true)]
    [Arguments(Noise, IntensityInPhase, 0, false, true)]
    [Arguments(Noise, IntensityOutOfPhase, 0, false, true)]
    [Arguments(Noise, IntensityInPhase, 2, true, true)]
    [Arguments(Noise, IntensityOutOfPhase, 2, true, true)]
    [Arguments(Noise, 0, 3, true, true)]
    [Arguments(0, Noise, 1, true, true)]
    public async Task Decode_StereoTools_AreApplied(int leftBook, int rightBook, int mode, bool common, bool mask)
    {
        var left = Coded(leftBook);
        var right = Coded(rightBook);
        var bits = common && mode == 1 ? Enumerable.Repeat(mask, FewBands).ToArray() : [];
        var frame = Frame(writer => Pair(writer, left, right, common, mode, bits));

        var sound = Decode(Stereo, Stereo, frame);
        await Assert.That(sound.Count).IsEqualTo(FrameSamples * Stereo);
    }

    /// <summary>Checks mid/side stereo with eight short windows.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_ShortWindowStereo_IsApplied()
    {
        var left = ShortLoud(0);
        var right = ShortLoud(0);
        var frame = Frame(writer => Pair(writer, left, right, true, 1, new bool[ShortBands * ShortWindows]));

        var sound = Decode(Stereo, Stereo, frame);
        await Assert.That(sound.Count).IsEqualTo(FrameSamples * Stereo);
    }

    /// <summary>Checks that a section that is empty, too long or of a codebook that does not exist is refused.</summary>
    /// <param name="book">The codebook.</param>
    /// <param name="length">The bands of the section.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, 0)]
    [Arguments(0, FewBands + 1)]
    [Arguments(ReservedBook, FewBands)]
    public async Task Decode_WrongSection_IsRefused(int book, int length)
    {
        var channel = new AacChannelStream { Sections = [[new(book, length)]] };
        await Assert.That(() => Decode(Mono, Mono, Frame(writer => Single(writer, SingleElement, channel)))).Throws<InvalidDataException>();
    }

    /// <summary>Checks that more bands than the sample rate has are refused, in long and short windows.</summary>
    /// <param name="sequence">The window sequence.</param>
    /// <param name="bands">The bands.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, NoSuchBand)]
    [Arguments(EightShort, ShortBands + 1)]
    public async Task Decode_TooManyBands_IsRefused(int sequence, int bands)
    {
        var channel = new AacChannelStream { Sequence = sequence, MaximumBands = bands };
        await Assert.That(() => Decode(Mono, Mono, Frame(writer => Single(writer, SingleElement, channel)))).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a scalefactor that is out of range is refused.</summary>
    /// <param name="gain">The global gain.</param>
    /// <param name="code">The code of the change.</param>
    /// <param name="bits">The bits of the code.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(LargestGain, UpCode, UpBits)]
    [Arguments(0, DownCode, DownBits)]
    public async Task Decode_ScaleFactorOutOfRange_IsRefused(int gain, int code, int bits)
    {
        var channel = Scaled(gain, code, bits);
        await Assert.That(() => Decode(Mono, Mono, Frame(writer => Single(writer, SingleElement, channel)))).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a pulse is added to a value that is already positive.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_PulseOnAPositiveValue_Decodes()
    {
        var channel = new AacChannelStream
        {
            MaximumBands = 1,
            Sections = [[new(FirstBook, 1)]],
            Spectrum = static writer => writer.Write(AacCodebookData.Book1Codes[OneInFirstPlace], AacCodebookData.Book1Lengths[OneInFirstPlace]),
            Pulse = static writer =>
            {
                writer.Write(0, PulseCountBits);
                writer.Write(0, PulseBandBits);
                writer.Write(0, PulseOffsetBits);
                writer.Write(PulseSize, PulseAmplitudeBits);
            },
        };

        var sound = Decode(Mono, Mono, Frame(writer => Single(writer, SingleElement, channel)));
        await Assert.That(HasSound(sound)).IsTrue();
    }

    /// <summary>Checks that a fill element that runs past the end of the frame is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_FillPastTheEnd_IsRefused()
    {
        var writer = new FlacBitWriter();
        Single(writer, SingleElement, new());
        writer.Write(FillElement, ElementBits);
        writer.Write(FillBytes, FillCountBits);
        writer.Align();
        var frame = writer.ToArray();

        await Assert.That(() => Decode(Mono, Mono, frame)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a frame cut short at any byte is either decoded or refused as invalid data, and never fails any other way.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_FrameCutAtEveryByte_FailsOnlyAsInvalidData()
    {
        var pair = Coded(Noise) with { Pulse = static writer => writer.Write(0, PulseCountBits + PulseBandBits + PulseOffsetBits + PulseAmplitudeBits) };
        var frame = Frame(writer =>
        {
            Fill(writer, FillBytes);
            Pair(writer, pair, Coded(Noise), true, AllBands, []);
        });

        for (var length = 0; length < frame.Length; length++)
        {
            var cut = frame[..length];
            try
            {
                _ = Decode(Stereo, Stereo, cut);
            }
            catch (InvalidDataException)
            {
                // A frame that ends early is allowed to be refused.
            }
        }

        await Assert.That(frame.Length).IsGreaterThan(0);
    }

    /// <summary>Makes a channel whose every band uses one codebook that needs no spectral data.</summary>
    /// <param name="book">The codebook: 0 for none, or noise or an intensity book.</param>
    /// <returns>The channel.</returns>
    private static AacChannelStream Coded(int book) => book == 0 ? new() { MaximumBands = FewBands } : new() { MaximumBands = FewBands, Sections = [[new(book, FewBands)]], NoiseStart = LoudNoise };

    /// <summary>Writes the TNS data of eight short windows.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="filtered">Whether each window has a filter.</param>
    private static void ShortFilters(FlacBitWriter writer, bool filtered)
    {
        for (var window = 0; window < ShortWindows; window++)
        {
            writer.WriteBit(filtered);
            if (!filtered)
            {
                continue;
            }

            writer.WriteBit(true);
            writer.Write(ShortBands, ShortLengthBits);
            writer.Write(ShortOrder, ShortOrderBits);
            writer.WriteBit((window & 1) == 0);
            writer.WriteBit(false);
            for (var tap = 0; tap < ShortOrder; tap++)
            {
                writer.WriteSigned(tap - 1, FineBits);
            }
        }
    }

    /// <summary>Makes a channel of noise in every band it codes.</summary>
    /// <param name="bands">The bands.</param>
    /// <returns>The channel.</returns>
    private static AacChannelStream Loud(int bands) => new() { MaximumBands = bands, Sections = [[new(Noise, bands)]], NoiseStart = LoudNoise };

    /// <summary>Makes a channel of eight short windows of noise.</summary>
    /// <param name="grouping">The grouping bits.</param>
    /// <returns>The channel.</returns>
    private static AacChannelStream ShortLoud(int grouping)
    {
        var shape = new AacChannelStream { Sequence = EightShort, MaximumBands = ShortBands, Grouping = grouping };
        var sections = new AacSection[shape.GroupCount][];
        for (var group = 0; group < sections.Length; group++)
        {
            sections[group] = [new(Noise, ShortBands)];
        }

        return shape with { Sections = sections, NoiseStart = LoudNoise };
    }

    /// <summary>Makes a channel whose one scalefactor goes out of range.</summary>
    /// <param name="gain">The global gain.</param>
    /// <param name="code">The code of the change.</param>
    /// <param name="bits">The bits of the code.</param>
    /// <returns>The channel.</returns>
    private static AacChannelStream Scaled(int gain, int code, int bits) => new()
    {
        GlobalGain = gain,
        MaximumBands = 1,
        Sections = [[new(FirstBook, 1)]],
        ScaleFactors = writer => writer.Write((ulong)code, bits),
    };

    /// <summary>Writes the TNS data of a long window.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="filters">The filters.</param>
    private static void LongFilters(FlacBitWriter writer, TnsFilter[] filters)
    {
        writer.Write((ulong)filters.Length, LongFilterBits);
        if (filters.Length == 0)
        {
            return;
        }

        var fine = filters[0].Fine;
        writer.WriteBit(fine);
        foreach (var filter in filters)
        {
            writer.Write((ulong)filter.Length, LongLengthBits);
            writer.Write((ulong)filter.Order, LongOrderBits);
            if (filter.Order == 0)
            {
                continue;
            }

            writer.WriteBit(filter.Downward);
            writer.WriteBit(filter.Compressed);
            var bits = (fine ? FineBits : CoarseBits) - (filter.Compressed ? 1 : 0);
            for (var tap = 0; tap < filter.Order; tap++)
            {
                writer.WriteSigned((tap % PulseBand) - 1, bits);
            }
        }
    }

    /// <summary>One TNS filter a test writes.</summary>
    /// <param name="Fine">Whether the coefficients are of fine resolution.</param>
    /// <param name="Length">The bands the filter covers.</param>
    /// <param name="Order">The order.</param>
    /// <param name="Downward">Whether it runs from the top.</param>
    /// <param name="Compressed">Whether the coefficients lose a bit.</param>
    private sealed record TnsFilter(bool Fine, int Length, int Order, bool Downward, bool Compressed);
}
