// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.Vp6;

namespace HyperCodecs.Tests;

/// <summary>
/// Writes VP6 test pictures. To learn the probabilities the decoder will use, it decodes every earlier picture and the new
/// picture's header with the library's own readers, then mirrors the per-macroblock contexts while writing.
/// </summary>
internal sealed class Vp6TestPictureWriter
{
    /// <summary>The bit of the first byte that marks an inter picture.</summary>
    private const int InterFlag = 0x80;

    /// <summary>The shift of the version in a key picture's second byte.</summary>
    private const int VersionShift = 3;

    /// <summary>The position of a key picture's partition offset.</summary>
    private const int KeyOffsetPosition = 2;

    /// <summary>The partition offset that means no second partition.</summary>
    private const int NoPartition = 2;

    /// <summary>The bits of the scaling mode.</summary>
    private const int ScalingBits = 2;

    /// <summary>The bits of the coded variance threshold.</summary>
    private const int VarianceBits = 5;

    /// <summary>The bits of the coded vector length limit.</summary>
    private const int VectorLengthBits = 3;

    /// <summary>The bits of the bicubic filter set.</summary>
    private const int FilterSetBits = 4;

    /// <summary>The bits of the field macroblock probability.</summary>
    private const int FieldProbabilityBits = 8;

    /// <summary>The filter mode chosen per block.</summary>
    private const int AutomaticFilter = 2;

    /// <summary>The probability scale.</summary>
    private const int ProbabilityScale = 256;

    /// <summary>The bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The pictures written so far.</summary>
    private readonly List<byte[]> _written = [];

    /// <summary>Whether the pictures are an alpha stream.</summary>
    private readonly bool _isAlpha;

    /// <summary>Whether the last key picture had filter fields.</summary>
    private bool _hasFilterHeader;

    /// <summary>The version of the last key picture.</summary>
    private int _version;

    /// <summary>Initializes a new instance of the <see cref="Vp6TestPictureWriter"/> class for a colour stream.</summary>
    internal Vp6TestPictureWriter()
        : this(false)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="Vp6TestPictureWriter"/> class.</summary>
    /// <param name="isAlpha">Whether the pictures are an alpha stream.</param>
    internal Vp6TestPictureWriter(bool isAlpha) => _isAlpha = isAlpha;

    /// <summary>Writes a picture with one macroblock per entry, in raster order.</summary>
    /// <param name="options">The header fields and model updates.</param>
    /// <param name="macroblocks">The macroblocks.</param>
    /// <returns>The picture.</returns>
    internal byte[] Write(Vp6TestPictureOptions options, params IReadOnlyList<Vp6TestMacroblock> macroblocks)
    {
        if (options.IsKey)
        {
            _hasFilterHeader = options.Profile != 0;
            _version = options.Version;
        }

        var modes = new Vp6TestBoolStream();
        WriteHeader(modes, options);
        WriteModels(modes, options);
        var probe = Probe(options, modes.ToArray());
        if (probe.IsInterlaced)
        {
            modes.Literal(options.FieldProbability, FieldProbabilityBits);
        }

        var coefficients = options.IsSeparate ? new Vp6TestBoolStream() : modes;
        var huffman = options.IsSeparate && options.UsesHuffman ? new Vp6TestHuffmanBits() : null;
        WriteMacroblocks(modes, coefficients, huffman, probe, options, macroblocks);
        var picture = Assemble(options, modes.ToArray(), CoefficientBytes(options, coefficients, huffman), options.IsSeparate);
        _written.Add(picture);
        return picture;
    }

    /// <summary>Gives the bytes of the coefficient partition.</summary>
    /// <param name="options">The options.</param>
    /// <param name="coefficients">The range coefficient stream.</param>
    /// <param name="huffman">The Huffman partition, or null.</param>
    /// <returns>The bytes, empty when the coefficients share the mode partition.</returns>
    private static byte[] CoefficientBytes(Vp6TestPictureOptions options, Vp6TestBoolStream coefficients, Vp6TestHuffmanBits? huffman) =>
        options.IsSeparate ? huffman?.ToArray() ?? coefficients.ToArray() : [];

    /// <summary>Writes the macroblocks.</summary>
    /// <param name="modes">The mode stream.</param>
    /// <param name="coefficients">The range coefficient stream, which may be the mode stream.</param>
    /// <param name="huffman">The Huffman coefficient partition, or null.</param>
    /// <param name="probe">The decoder state the writer mirrors.</param>
    /// <param name="options">The header fields.</param>
    /// <param name="macroblocks">The macroblocks.</param>
    private static void WriteMacroblocks(
        Vp6TestBoolStream modes,
        Vp6TestBoolStream coefficients,
        Vp6TestHuffmanBits? huffman,
        Vp6Stream probe,
        Vp6TestPictureOptions options,
        IReadOnlyList<Vp6TestMacroblock> macroblocks)
    {
        var isField = false;
        for (var index = 0; index < macroblocks.Count; index++)
        {
            var position = new Vp6TestPosition(index / probe.Columns, index % probe.Columns);
            if (position.Column == 0)
            {
                Vp6AveragePrediction.StartRow(probe);
            }

            var macroblock = macroblocks[index];
            if (probe.IsInterlaced)
            {
                modes.Bool(macroblock.IsField, FieldProbability(options.FieldProbability, position.Column, isField));
                isField = macroblock.IsField;
            }

            if (!options.IsKey)
            {
                Vp6TestVectorWriter.Write(modes, probe, macroblock, position);
            }

            if (huffman is not null)
            {
                Vp6TestCoefficientWriter.WriteHuffman(huffman, probe, macroblock);
            }
            else
            {
                Vp6TestCoefficientWriter.WriteRange(coefficients, probe, macroblock);
            }

            Vp6AveragePrediction.NextMacroblock(probe);
        }
    }

    /// <summary>Mirrors the decoder's field macroblock probability.</summary>
    /// <param name="probability">The picture's probability.</param>
    /// <param name="column">The macroblock column.</param>
    /// <param name="previousIsField">Whether the previous macroblock was coded as fields.</param>
    /// <returns>The probability.</returns>
    private static int FieldProbability(int probability, int column, bool previousIsField)
    {
        if (column == 0)
        {
            return probability;
        }

        return previousIsField ? probability - (probability >> 1) : probability + ((ProbabilityScale - probability) >> 1);
    }

    /// <summary>Writes the model update sections.</summary>
    /// <param name="modes">The mode stream.</param>
    /// <param name="options">The options.</param>
    private static void WriteModels(Vp6TestBoolStream modes, Vp6TestPictureOptions options)
    {
        if (!options.IsKey)
        {
            (options.ModeUpdates ?? Vp6TestModelUpdates.NoModes)(modes);
            (options.VectorUpdates ?? Vp6TestModelUpdates.NoVectors)(modes);
        }

        (options.CoefficientUpdates ?? Vp6TestModelUpdates.NoCoefficients)(modes);
    }

    /// <summary>Writes the range coded header fields.</summary>
    /// <param name="modes">The mode stream.</param>
    /// <param name="options">The options.</param>
    private void WriteHeader(Vp6TestBoolStream modes, Vp6TestPictureOptions options)
    {
        if (options.IsKey)
        {
            modes.Literal(0, ScalingBits);
            if (_hasFilterHeader)
            {
                WriteFilterInformation(modes, options);
            }
        }
        else
        {
            modes.Flag(options.RefreshesGolden);
            if (_hasFilterHeader)
            {
                WriteInterFilterFields(modes, options);
            }
        }

        modes.Flag(options.UsesHuffman);
    }

    /// <summary>Writes the loop filter and filter update fields of an inter picture.</summary>
    /// <param name="modes">The mode stream.</param>
    /// <param name="options">The options.</param>
    private void WriteInterFilterFields(Vp6TestBoolStream modes, Vp6TestPictureOptions options)
    {
        modes.Flag(options.UsesLoopFilter);
        if (options.UsesLoopFilter)
        {
            modes.Flag(false);
        }

        if (_version < Vp6TestPictureOptions.NewestVersion)
        {
            return;
        }

        modes.Flag(options.UpdatesFilter);
        if (options.UpdatesFilter)
        {
            WriteFilterInformation(modes, options);
        }
    }

    /// <summary>Writes the interpolation filter fields.</summary>
    /// <param name="modes">The mode stream.</param>
    /// <param name="options">The options.</param>
    private void WriteFilterInformation(Vp6TestBoolStream modes, Vp6TestPictureOptions options)
    {
        modes.Flag(options.FilterMode == AutomaticFilter);
        if (options.FilterMode == AutomaticFilter)
        {
            modes.Literal(options.Variance, VarianceBits);
            modes.Literal(options.VectorLength, VectorLengthBits);
        }
        else
        {
            modes.Flag(options.FilterMode != 0);
        }

        if (_version >= Vp6TestPictureOptions.NewestVersion)
        {
            modes.Literal(options.FilterSet, FilterSetBits);
        }
    }

    /// <summary>Decodes the earlier pictures and this picture's header and models, as the decoder will.</summary>
    /// <param name="options">The options.</param>
    /// <param name="modeBytes">The header and model decisions encoded so far.</param>
    /// <returns>The decoder state at the first macroblock.</returns>
    private Vp6Stream Probe(Vp6TestPictureOptions options, byte[] modeBytes)
    {
        var probe = new Vp6Stream(_isAlpha);
        foreach (var picture in _written)
        {
            _ = Vp6PictureDecoder.Decode(picture, probe, CancellationToken.None);
        }

        var header = Vp6HeaderReader.Read(Assemble(options, modeBytes, [], false), probe, out var decoder);
        if (header.IsKey && (header.Columns != probe.Columns || header.Rows != probe.Rows))
        {
            probe.Resize(header.Columns, header.Rows);
        }

        if (header.IsKey)
        {
            Vp6ModelReader.Reset(probe);
            probe.Modes.AsSpan().Fill((byte)Vp6Mode.Intra);
        }
        else
        {
            Vp6ModelReader.ReadModes(ref decoder, probe.Model);
            Vp6ModelReader.ReadVectors(ref decoder, probe.Model);
            probe.LastMode = Vp6Mode.InterNoVector;
        }

        Vp6ModelReader.ReadCoefficients(ref decoder, probe, header.IsKey, header.UsesHuffmanModels);
        Vp6AveragePrediction.StartPicture(probe);
        return probe;
    }

    /// <summary>Puts the plain header, the mode partition and the coefficient partition together.</summary>
    /// <param name="options">The options.</param>
    /// <param name="modes">The mode partition.</param>
    /// <param name="coefficients">The coefficient partition.</param>
    /// <param name="separate">Whether to point the partition offset at the coefficient partition.</param>
    /// <returns>The picture.</returns>
    private byte[] Assemble(Vp6TestPictureOptions options, byte[] modes, byte[] coefficients, bool separate)
    {
        var plain = PlainHeader(options);
        if (options.IsSeparate || !_hasFilterHeader)
        {
            var offset = separate ? plain.Count + modes.Length : NoPartition;
            var at = options.IsKey ? KeyOffsetPosition : 1;
            plain[at] = (byte)(offset >> ByteBits);
            plain[at + 1] = (byte)offset;
        }

        return [.. plain, .. modes, .. coefficients];
    }

    /// <summary>Writes the bytes before the range coded header, with a zero partition offset when one is present.</summary>
    /// <param name="options">The options.</param>
    /// <returns>The bytes.</returns>
    private List<byte> PlainHeader(Vp6TestPictureOptions options)
    {
        var plain = new List<byte> { (byte)((options.IsKey ? 0 : InterFlag) | (options.Quantizer << 1) | (options.IsSeparate ? 1 : 0)) };
        if (options.IsKey)
        {
            plain.Add((byte)((options.Version << VersionShift) | options.Profile | (options.IsInterlaced ? 1 : 0)));
        }

        if (options.IsSeparate || !_hasFilterHeader)
        {
            plain.Add(0);
            plain.Add(0);
        }

        if (options.IsKey)
        {
            plain.AddRange([(byte)options.Rows, (byte)options.Columns, (byte)options.Rows, (byte)options.Columns]);
        }

        return plain;
    }
}
