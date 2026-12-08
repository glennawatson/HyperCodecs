// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.JpegXl;

namespace HyperCodecs.Tests;

/// <summary>Describes one single-group Modular JPEG XL image with an RGB and alpha layout, for building test codestreams.</summary>
/// <param name="Size">The image dimensions.</param>
/// <param name="Tree">The prediction tree nodes in stream order.</param>
/// <param name="Channels">The residual tokens of each channel in raster order.</param>
internal sealed record JpegXlTestGroup(ImageSize Size, JpegXlTestNode[] Tree, uint[][] Channels)
{
    /// <summary>The default width of the residual prefix codes.</summary>
    private const int DefaultResidualLog = 10;

    /// <summary>The number of contexts a prediction tree is described with.</summary>
    private const int TreeContexts = 6;

    /// <summary>The default width of the prediction tree prefix codes.</summary>
    private const int DefaultTreeLog = 6;

    /// <summary>The size of the split exponent field.</summary>
    private const int SplitBits = 4;

    /// <summary>The split exponent that makes every token a literal.</summary>
    private const uint LiteralSplit = 15;

    /// <summary>The size of the alphabet exponent field.</summary>
    private const int AlphabetBits = 4;

    /// <summary>The bit width of a four-way selector.</summary>
    private const int Selector = 2;

    /// <summary>The length of the code lengths the intermediate prefix code uses for each symbol.</summary>
    private const uint SingleLengthSelector = 1;

    /// <summary>Gets or initializes the bits of the transform list that follow the prediction parameters.</summary>
    internal Action<JpegXlTestBits> Transforms { get; init; } = static bits => bits.Write(0, Selector);

    /// <summary>Gets or initializes the bits of the weighted predictor parameters.</summary>
    internal Action<JpegXlTestBits> WeightParameters { get; init; } = static bits => bits.Write(1, 1);

    /// <summary>Gets or initializes the number of channels written, which defaults to every channel of the image.</summary>
    internal int ChannelCount { get; init; } = ImageSize.PixelBytes;

    /// <summary>Gets or initializes the width of every prediction tree prefix code.</summary>
    internal int TreeLog { get; init; } = DefaultTreeLog;

    /// <summary>Gets or initializes the width of every residual prefix code, so tokens up to two to this power are available.</summary>
    internal int ResidualLog { get; init; } = DefaultResidualLog;

    /// <summary>Gets or initializes the split exponent of the residual hybrid integer configuration.</summary>
    internal uint ResidualSplit { get; init; } = LiteralSplit;

    /// <summary>Gets or initializes the replacement for the entropy description of the residuals, or null for the standard one.</summary>
    internal Action<JpegXlTestBits>? ResidualEntropy { get; init; }

    /// <summary>Gets or initializes whether the first default-global-data flag is set.</summary>
    internal bool DefaultGlobalFirst { get; init; } = true;

    /// <summary>Gets or initializes whether the second default-global-data flag is set.</summary>
    internal bool DefaultGlobalSecond { get; init; } = true;

    /// <summary>Gets or initializes the replacement for the entropy description of the prediction tree, or null for the standard one.</summary>
    internal Action<JpegXlTestBits>? TreeEntropy { get; init; }

    /// <summary>Writes the entropy description of a fixed-width prefix code that covers every token of the alphabet.</summary>
    /// <param name="bits">The writer.</param>
    /// <param name="contexts">The number of contexts that share the code.</param>
    /// <param name="log">The width of every code.</param>
    internal static void WriteEntropy(JpegXlTestBits bits, int contexts, int log) => WriteEntropy(bits, contexts, log, LiteralSplit);

    /// <summary>Writes the entropy description of a fixed-width prefix code with a chosen hybrid split exponent.</summary>
    /// <param name="bits">The writer.</param>
    /// <param name="contexts">The number of contexts that share the code.</param>
    /// <param name="log">The width of every code.</param>
    /// <param name="split">The split exponent of the hybrid integer configuration.</param>
    internal static void WriteEntropy(JpegXlTestBits bits, int contexts, int log, uint split)
    {
        bits.Write(0, 1);
        if (contexts > 1)
        {
            bits.Write(1, 1);
            bits.Write(0, Selector);
        }

        bits.Write(1, 1);
        bits.Write(split, SplitBits);
        WriteFixedCode(bits, log);
    }

    /// <summary>Writes the alphabet size and the complex prefix code of a fixed-width code that covers every token.</summary>
    /// <param name="bits">The writer.</param>
    /// <param name="log">The width of every code.</param>
    internal static void WriteFixedCode(JpegXlTestBits bits, int log)
    {
        bits.Write(1, 1);
        bits.Write((uint)(log - 1), AlphabetBits);
        bits.Write((1U << (log - 1)) - 1, log - 1);
        bits.Write(0, Selector);
        ReadOnlySpan<byte> lengthOrder = [0x01, 0x02, 0x03, 0x04, 0x00, 0x05, 0x11, 0x06, 0x10, 0x07, 0x08, 0x09, 0x0A, 0x0B, 0x0C, 0x0D, 0x0E, 0x0F];
        foreach (var symbol in lengthOrder)
        {
            bits.Write(symbol == log ? SingleLengthSelector : 0, Selector);
        }
    }

    /// <summary>Builds the codestream, using the library's own header writer for everything before the group.</summary>
    /// <returns>The codestream.</returns>
    internal byte[] Build()
    {
        var body = WriteBody();
        Span<byte> header = stackalloc byte[JpegXlEncodeHeaders.HeaderCapacity];
        var bits = new JpegXlBitWriter(header);
        JpegXlEncodeHeaders.Write(ref bits, Size, body.Length);
        return [.. header[..bits.Written], .. body];
    }

    /// <summary>Counts the leaves of a prediction tree.</summary>
    /// <returns>The number of leaves.</returns>
    private int LeafCount() => Tree.Count(static node => node.Property == 0);

    /// <summary>Writes the Modular group.</summary>
    /// <returns>The aligned group bytes.</returns>
    private byte[] WriteBody()
    {
        var bits = new JpegXlTestBits();
        bits.Write(DefaultGlobalFirst ? 1U : 0, 1);
        bits.Write(DefaultGlobalSecond ? 1U : 0, 1);
        (TreeEntropy ?? (tree => WriteEntropy(tree, TreeContexts, TreeLog)))(bits);
        foreach (var node in Tree)
        {
            WriteNode(bits, node);
        }

        (ResidualEntropy ?? (tree => WriteEntropy(tree, LeafCount(), ResidualLog, ResidualSplit)))(bits);
        bits.Write(1, 1);
        WeightParameters(bits);
        Transforms(bits);
        for (var channel = 0; channel < ChannelCount; channel++)
        {
            foreach (var token in Channels[channel])
            {
                bits.WriteCode(token, ResidualLog);
            }
        }

        bits.Align();
        return bits.ToArray();
    }

    /// <summary>Writes the tokens of one tree node.</summary>
    /// <param name="bits">The writer.</param>
    /// <param name="node">The node.</param>
    private void WriteNode(JpegXlTestBits bits, JpegXlTestNode node)
    {
        bits.WriteCode(node.Property, TreeLog);
        if (node.Property != 0)
        {
            bits.WriteCode(node.Threshold, TreeLog);
            return;
        }

        bits.WriteCode(node.Predictor, TreeLog);
        bits.WriteCode(node.Threshold, TreeLog);
        bits.WriteCode(node.MultiplierLog, TreeLog);
        bits.WriteCode(node.MultiplierBits, TreeLog);
    }
}
