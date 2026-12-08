// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Writes AAC configs and frames bit by bit, so that tests can reach tools that encoders seldom use.</summary>
internal static class AacFrames
{
    /// <summary>The element id of a single channel element.</summary>
    internal const int SingleElement = 0;

    /// <summary>The element id of a channel pair element.</summary>
    internal const int PairElement = 1;

    /// <summary>The element id of a coupling channel element, which the decoder refuses.</summary>
    internal const int CouplingElement = 2;

    /// <summary>The element id of a low frequency element.</summary>
    internal const int LowFrequencyElement = 3;

    /// <summary>The element id of a data stream element.</summary>
    internal const int DataElement = 4;

    /// <summary>The element id of a program config element.</summary>
    internal const int ProgramElement = 5;

    /// <summary>The element id of a fill element.</summary>
    internal const int FillElement = 6;

    /// <summary>The element id that ends a frame.</summary>
    internal const int EndElement = 7;

    /// <summary>The codebook of noise.</summary>
    internal const int Noise = 13;

    /// <summary>The out of phase intensity codebook.</summary>
    internal const int IntensityOutOfPhase = 14;

    /// <summary>The in phase intensity codebook.</summary>
    internal const int IntensityInPhase = 15;

    /// <summary>The bits of an element id.</summary>
    private const int ElementBits = 3;

    /// <summary>The bits of an element tag.</summary>
    private const int TagBits = 4;

    /// <summary>The bits of the global gain.</summary>
    private const int GainBits = 8;

    /// <summary>The bits of a window sequence.</summary>
    private const int SequenceBits = 2;

    /// <summary>The bits of the number of bands of a long window.</summary>
    private const int LongBandBits = 6;

    /// <summary>The bits of the number of bands of a short window.</summary>
    private const int ShortBandBits = 4;

    /// <summary>The bits of the grouping of short windows.</summary>
    private const int GroupingBits = 7;

    /// <summary>The bits of a codebook number.</summary>
    private const int BookBits = 4;

    /// <summary>The bits of a section length step in a long window.</summary>
    private const int LongStepBits = 5;

    /// <summary>The bits of a section length step in a short window.</summary>
    private const int ShortStepBits = 3;

    /// <summary>The bits of the first noise energy.</summary>
    private const int NoiseStartBits = 9;

    /// <summary>The bits of the type of an audio config.</summary>
    private const int TypeBits = 5;

    /// <summary>The bits of a sample rate index.</summary>
    private const int RateBits = 4;

    /// <summary>The bits of a mask mode.</summary>
    private const int ModeBits = 2;

    /// <summary>The bits of the count of a data stream or fill element.</summary>
    private const int CountBits = 8;

    /// <summary>The bits of the count of a fill element.</summary>
    private const int FillBits = 4;

    /// <summary>The count that says more follows.</summary>
    private const int DataEscape = 255;

    /// <summary>The fill count that says more follows.</summary>
    private const int FillEscape = 15;

    /// <summary>The window sequence of eight short windows.</summary>
    private const int EightShort = 2;

    /// <summary>The audio object type of low complexity.</summary>
    private const int LowComplexity = 2;

    /// <summary>Makes the configuration bytes of a track: no samples to skip, then an audio config of low complexity.</summary>
    /// <param name="rateIndex">The sample rate index.</param>
    /// <param name="channelConfiguration">The channel configuration.</param>
    /// <param name="skip">The samples to drop from the start.</param>
    /// <returns>The bytes.</returns>
    internal static byte[] Configuration(int rateIndex, int channelConfiguration, int skip)
    {
        var writer = new FlacBitWriter();
        writer.WriteBytes(BitConverter.GetBytes(skip));
        writer.Write(LowComplexity, TypeBits);
        writer.Write((ulong)rateIndex, RateBits);
        writer.Write((ulong)channelConfiguration, RateBits);
        writer.Write(0, ElementBits);
        writer.Align();
        return writer.ToArray();
    }

    /// <summary>Writes a frame: the elements and then the end.</summary>
    /// <param name="elements">Writes the elements.</param>
    /// <returns>The frame's bytes.</returns>
    internal static byte[] Frame(Action<FlacBitWriter> elements)
    {
        var writer = new FlacBitWriter();
        elements(writer);
        writer.Write(EndElement, ElementBits);
        writer.Align();
        return writer.ToArray();
    }

    /// <summary>Writes an element that holds one channel.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="element">The element id.</param>
    /// <param name="channel">The channel.</param>
    internal static void Single(FlacBitWriter writer, int element, AacChannelStream channel)
    {
        writer.Write((ulong)element, ElementBits);
        writer.Write(0, TagBits);
        Channel(writer, channel, false);
    }

    /// <summary>Writes a channel pair element.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="left">The first channel.</param>
    /// <param name="right">The second channel.</param>
    /// <param name="common">Whether the pair shares its window info.</param>
    /// <param name="mode">The mid/side mode, when the window info is shared.</param>
    /// <param name="mask">The mid/side mask bits, when the mode follows the mask.</param>
    internal static void Pair(FlacBitWriter writer, AacChannelStream left, AacChannelStream right, bool common, int mode, bool[] mask)
    {
        writer.Write(PairElement, ElementBits);
        writer.Write(0, TagBits);
        writer.WriteBit(common);
        if (common)
        {
            WindowInformation(writer, left);
            writer.Write((ulong)mode, ModeBits);
            foreach (var bit in mask)
            {
                writer.WriteBit(bit);
            }
        }

        Channel(writer, left, common);
        Channel(writer, right, common);
    }

    /// <summary>Writes a data stream element.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="align">Whether the data starts on a byte.</param>
    /// <param name="count">The bytes of data.</param>
    internal static void DataStream(FlacBitWriter writer, bool align, int count)
    {
        writer.Write(DataElement, ElementBits);
        writer.Write(0, TagBits);
        writer.WriteBit(align);
        writer.Write((ulong)Math.Min(count, DataEscape), CountBits);
        if (count >= DataEscape)
        {
            writer.Write((ulong)(count - DataEscape), CountBits);
        }

        if (align)
        {
            writer.Align();
        }

        writer.WriteBytes(new byte[count]);
    }

    /// <summary>Writes a fill element.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="count">The bytes of fill.</param>
    internal static void Fill(FlacBitWriter writer, int count)
    {
        writer.Write(FillElement, ElementBits);
        if (count < FillEscape)
        {
            writer.Write((ulong)count, FillBits);
        }
        else
        {
            writer.Write(FillEscape, FillBits);
            writer.Write((ulong)(count - FillEscape + 1), CountBits);
        }

        writer.WriteBytes(new byte[count]);
    }

    /// <summary>Writes a program config element.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="config">What it holds.</param>
    internal static void ProgramConfiguration(FlacBitWriter writer, AacProgramConfig config)
    {
        const int LeadBits = 10;
        const int FlaggedBits = 5;
        const int TaggedBits = 4;
        writer.Write(ProgramElement, ElementBits);
        writer.Write(0, LeadBits);
        writer.Write((ulong)config.Front, TagBits);
        writer.Write(0, TagBits);
        writer.Write(0, TagBits);
        writer.Write((ulong)config.LowFrequency, ModeBits);
        writer.Write((ulong)config.Data, ElementBits);
        writer.Write((ulong)config.Coupling, TagBits);
        var widths = new[] { TagBits, TagBits, ElementBits };
        for (var field = 0; field < widths.Length; field++)
        {
            writer.WriteBit(config.Mixdowns[field]);
            if (config.Mixdowns[field])
            {
                writer.Write(0, widths[field]);
            }
        }

        writer.Write(0, (config.Front * FlaggedBits) + (config.LowFrequency * TaggedBits) + (config.Data * TaggedBits) + (config.Coupling * FlaggedBits));
        writer.Align();
        writer.Write((ulong)config.Comment, CountBits);
        writer.WriteBytes(new byte[config.Comment]);
    }

    /// <summary>Writes the window info of a channel.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="channel">The channel.</param>
    internal static void WindowInformation(FlacBitWriter writer, AacChannelStream channel)
    {
        writer.WriteBit(false);
        writer.Write((ulong)channel.Sequence, SequenceBits);
        writer.WriteBit(false);
        if (channel.Sequence == EightShort)
        {
            writer.Write((ulong)channel.MaximumBands, ShortBandBits);
            writer.Write((ulong)channel.Grouping, GroupingBits);
            return;
        }

        writer.Write((ulong)channel.MaximumBands, LongBandBits);
        writer.WriteBit(channel.Prediction);
    }

    /// <summary>Writes the stream of a channel: gain, window info if it is not shared, sections, scalefactors and tools.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="channel">The channel.</param>
    /// <param name="shared">Whether the window info was written for the pair.</param>
    internal static void Channel(FlacBitWriter writer, AacChannelStream channel, bool shared)
    {
        writer.Write((ulong)channel.GlobalGain, GainBits);
        if (!shared)
        {
            WindowInformation(writer, channel);
        }

        var sections = channel.Sections ?? DefaultSections(channel);
        WriteSections(writer, channel, sections);
        WriteScaleFactors(writer, channel, sections);
        WriteTool(writer, channel.Pulse);
        WriteTool(writer, channel.TemporalNoiseShaping);
        writer.WriteBit(channel.GainControl);
        channel.Spectrum?.Invoke(writer);
    }

    /// <summary>Makes the sections of a channel that has one section of zero bands in each group.</summary>
    /// <param name="channel">The channel.</param>
    /// <returns>The sections.</returns>
    private static AacSection[][] DefaultSections(AacChannelStream channel)
    {
        var groups = new AacSection[channel.GroupCount][];
        for (var group = 0; group < groups.Length; group++)
        {
            groups[group] = [new(0, channel.MaximumBands)];
        }

        return groups;
    }

    /// <summary>Writes the section data.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="channel">The channel.</param>
    /// <param name="sections">The sections of each group.</param>
    private static void WriteSections(FlacBitWriter writer, AacChannelStream channel, AacSection[][] sections)
    {
        var stepBits = channel.Sequence == EightShort ? ShortStepBits : LongStepBits;
        var escape = (1 << stepBits) - 1;
        foreach (var group in sections)
        {
            foreach (var section in group)
            {
                writer.Write((ulong)section.Book, BookBits);
                var length = section.Length;
                while (length >= escape)
                {
                    writer.Write((ulong)escape, stepBits);
                    length -= escape;
                }

                writer.Write((ulong)length, stepBits);
            }
        }
    }

    /// <summary>Writes the scalefactors: a first noise energy and no change from band to band, unless the channel says what to write.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="channel">The channel.</param>
    /// <param name="sections">The sections of each group.</param>
    private static void WriteScaleFactors(FlacBitWriter writer, AacChannelStream channel, AacSection[][] sections)
    {
        if (channel.ScaleFactors is { } custom)
        {
            custom(writer);
            return;
        }

        var firstNoise = true;
        var books = sections.SelectMany(static group => group).SelectMany(static section => Enumerable.Repeat(section.Book, section.Length));
        foreach (var book in books)
        {
            if (book == 0)
            {
                continue;
            }

            if (book == Noise && firstNoise)
            {
                writer.Write((ulong)channel.NoiseStart, NoiseStartBits);
                firstNoise = false;
                continue;
            }

            writer.WriteBit(false);
        }
    }

    /// <summary>Writes a tool's flag and its data.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="data">Writes the data, or <see langword="null"/> when the channel does not use the tool.</param>
    private static void WriteTool(FlacBitWriter writer, Action<FlacBitWriter>? data)
    {
        writer.WriteBit(data is not null);
        data?.Invoke(writer);
    }
}
