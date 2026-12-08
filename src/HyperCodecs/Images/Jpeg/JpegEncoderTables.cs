// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>Provides the writer's quantisation and canonical Huffman tables.</summary>
internal static class JpegEncoderTables
{
    /// <summary>The number of quantisation and Huffman table pairs.</summary>
    internal const int TablePairs = 2;

    /// <summary>The number of low bits reserved for the Huffman code length.</summary>
    internal const int LengthBits = 5;

    /// <summary>The upper bound of the quality scale.</summary>
    internal const int MaximumQuality = 100;

    /// <summary>The quality used by the format registry.</summary>
    internal const int DefaultQuality = 90;

    /// <summary>The number of steps across both quantisation tables.</summary>
    internal const int QuantisationLength = TablePairs * JpegDiscreteCosineTransformOrder.Coefficients;

    /// <summary>The size of a average or detail symbol alphabet.</summary>
    internal const int Alphabet = 256;

    /// <summary>The number of entries across all average and detail tables.</summary>
    internal const int HuffmanEntries = (TablePairs + TablePairs) * Alphabet;

    /// <summary>Annex K quantisation steps scaled to 20% and clamped to at least one.</summary>
    private static readonly byte[] Quantisation = ScaleQuantisation();

    /// <summary>The factors that convert transformed coefficients to quantised levels.</summary>
    private static readonly float[] Reciprocals = MakeReciprocals(Quantisation);

    /// <summary>The canonical codes indexed by Huffman table and symbol.</summary>
    private static readonly uint[] Codes = MakeCodes();

    /// <summary>Gets the default quantisation steps in coefficient order.</summary>
    internal static ReadOnlySpan<byte> QuantisationSteps => Quantisation;

    /// <summary>Gets the default reciprocal quantisation steps in coefficient order.</summary>
    internal static ReadOnlySpan<float> QuantisationFactors => Reciprocals;

    /// <summary>Gets the fixed baseline Huffman codes in average, then detail table order.</summary>
    internal static ReadOnlySpan<uint> HuffmanCodes => Codes;

    /// <summary>Gets the luma and chroma sample tables in row-major order (T.81 Annex K.1).</summary>
    private static ReadOnlySpan<byte> BaseQuantisation =>
    [
        0x10, 0x0B, 0x0A, 0x10, 0x18, 0x28, 0x33, 0x3D,
        0x0C, 0x0C, 0x0E, 0x13, 0x1A, 0x3A, 0x3C, 0x37,
        0x0E, 0x0D, 0x10, 0x18, 0x28, 0x39, 0x45, 0x38,
        0x0E, 0x11, 0x16, 0x1D, 0x33, 0x57, 0x50, 0x3E,
        0x12, 0x16, 0x25, 0x38, 0x44, 0x6D, 0x67, 0x4D,
        0x18, 0x23, 0x37, 0x40, 0x51, 0x68, 0x71, 0x5C,
        0x31, 0x40, 0x4E, 0x57, 0x67, 0x79, 0x78, 0x65,
        0x48, 0x5C, 0x5F, 0x62, 0x70, 0x64, 0x67, 0x63,
        0x11, 0x12, 0x18, 0x2F, 0x63, 0x63, 0x63, 0x63,
        0x12, 0x15, 0x1A, 0x42, 0x63, 0x63, 0x63, 0x63,
        0x18, 0x1A, 0x38, 0x63, 0x63, 0x63, 0x63, 0x63,
        0x2F, 0x42, 0x63, 0x63, 0x63, 0x63, 0x63, 0x63,
        0x63, 0x63, 0x63, 0x63, 0x63, 0x63, 0x63, 0x63,
        0x63, 0x63, 0x63, 0x63, 0x63, 0x63, 0x63, 0x63,
        0x63, 0x63, 0x63, 0x63, 0x63, 0x63, 0x63, 0x63,
        0x63, 0x63, 0x63, 0x63, 0x63, 0x63, 0x63, 0x63,
    ];

    /// <summary>Gets the luminance average definition, including its DHT selector (T.81 K.3.3.1).</summary>
    private static ReadOnlySpan<byte> LumaAverage =>
    [
        0x00,
        0x00, 0x01, 0x05, 0x01, 0x01, 0x01, 0x01, 0x01, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
        0x00, 0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B,
    ];

    /// <summary>Gets the chrominance average definition (T.81 K.3.3.1).</summary>
    private static ReadOnlySpan<byte> ChromaAverage =>
    [
        0x01,
        0x00, 0x03, 0x01, 0x01, 0x01, 0x01, 0x01, 0x01, 0x01, 0x01, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00,
        0x00, 0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B,
    ];

    /// <summary>Gets the luminance detail definition (T.81 K.3.3.2).</summary>
    private static ReadOnlySpan<byte> LumaDetail =>
    [
        0x10,
        0x00, 0x02, 0x01, 0x03, 0x03, 0x02, 0x04, 0x03, 0x05, 0x05, 0x04, 0x04, 0x00, 0x00, 0x01, 0x7D,
        0x01, 0x02, 0x03, 0x00, 0x04, 0x11, 0x05, 0x12, 0x21, 0x31, 0x41, 0x06, 0x13, 0x51, 0x61, 0x07,
        0x22, 0x71, 0x14, 0x32, 0x81, 0x91, 0xA1, 0x08, 0x23, 0x42, 0xB1, 0xC1, 0x15, 0x52, 0xD1, 0xF0,
        0x24, 0x33, 0x62, 0x72, 0x82, 0x09, 0x0A, 0x16, 0x17, 0x18, 0x19, 0x1A, 0x25, 0x26, 0x27, 0x28,
        0x29, 0x2A, 0x34, 0x35, 0x36, 0x37, 0x38, 0x39, 0x3A, 0x43, 0x44, 0x45, 0x46, 0x47, 0x48, 0x49,
        0x4A, 0x53, 0x54, 0x55, 0x56, 0x57, 0x58, 0x59, 0x5A, 0x63, 0x64, 0x65, 0x66, 0x67, 0x68, 0x69,
        0x6A, 0x73, 0x74, 0x75, 0x76, 0x77, 0x78, 0x79, 0x7A, 0x83, 0x84, 0x85, 0x86, 0x87, 0x88, 0x89,
        0x8A, 0x92, 0x93, 0x94, 0x95, 0x96, 0x97, 0x98, 0x99, 0x9A, 0xA2, 0xA3, 0xA4, 0xA5, 0xA6, 0xA7,
        0xA8, 0xA9, 0xAA, 0xB2, 0xB3, 0xB4, 0xB5, 0xB6, 0xB7, 0xB8, 0xB9, 0xBA, 0xC2, 0xC3, 0xC4, 0xC5,
        0xC6, 0xC7, 0xC8, 0xC9, 0xCA, 0xD2, 0xD3, 0xD4, 0xD5, 0xD6, 0xD7, 0xD8, 0xD9, 0xDA, 0xE1, 0xE2,
        0xE3, 0xE4, 0xE5, 0xE6, 0xE7, 0xE8, 0xE9, 0xEA, 0xF1, 0xF2, 0xF3, 0xF4, 0xF5, 0xF6, 0xF7, 0xF8,
        0xF9, 0xFA,
    ];

    /// <summary>Gets the chrominance detail definition (T.81 K.3.3.2).</summary>
    private static ReadOnlySpan<byte> ChromaDetail =>
    [
        0x11,
        0x00, 0x02, 0x01, 0x02, 0x04, 0x04, 0x03, 0x04, 0x07, 0x05, 0x04, 0x04, 0x00, 0x01, 0x02, 0x77,
        0x00, 0x01, 0x02, 0x03, 0x11, 0x04, 0x05, 0x21, 0x31, 0x06, 0x12, 0x41, 0x51, 0x07, 0x61, 0x71,
        0x13, 0x22, 0x32, 0x81, 0x08, 0x14, 0x42, 0x91, 0xA1, 0xB1, 0xC1, 0x09, 0x23, 0x33, 0x52, 0xF0,
        0x15, 0x62, 0x72, 0xD1, 0x0A, 0x16, 0x24, 0x34, 0xE1, 0x25, 0xF1, 0x17, 0x18, 0x19, 0x1A, 0x26,
        0x27, 0x28, 0x29, 0x2A, 0x35, 0x36, 0x37, 0x38, 0x39, 0x3A, 0x43, 0x44, 0x45, 0x46, 0x47, 0x48,
        0x49, 0x4A, 0x53, 0x54, 0x55, 0x56, 0x57, 0x58, 0x59, 0x5A, 0x63, 0x64, 0x65, 0x66, 0x67, 0x68,
        0x69, 0x6A, 0x73, 0x74, 0x75, 0x76, 0x77, 0x78, 0x79, 0x7A, 0x82, 0x83, 0x84, 0x85, 0x86, 0x87,
        0x88, 0x89, 0x8A, 0x92, 0x93, 0x94, 0x95, 0x96, 0x97, 0x98, 0x99, 0x9A, 0xA2, 0xA3, 0xA4, 0xA5,
        0xA6, 0xA7, 0xA8, 0xA9, 0xAA, 0xB2, 0xB3, 0xB4, 0xB5, 0xB6, 0xB7, 0xB8, 0xB9, 0xBA, 0xC2, 0xC3,
        0xC4, 0xC5, 0xC6, 0xC7, 0xC8, 0xC9, 0xCA, 0xD2, 0xD3, 0xD4, 0xD5, 0xD6, 0xD7, 0xD8, 0xD9, 0xDA,
        0xE2, 0xE3, 0xE4, 0xE5, 0xE6, 0xE7, 0xE8, 0xE9, 0xEA, 0xF2, 0xF3, 0xF4, 0xF5, 0xF6, 0xF7, 0xF8,
        0xF9, 0xFA,
    ];

    /// <summary>Gets the total payload length of the selected DHT definitions.</summary>
    /// <param name="grayscale">Whether to omit the chrominance tables.</param>
    /// <returns>The size of the payload in bytes.</returns>
    internal static int HuffmanPayloadLength(bool grayscale) => LumaAverage.Length + LumaDetail.Length
        + (grayscale ? 0 : ChromaAverage.Length + ChromaDetail.Length);

    /// <summary>Scales the Annex K.1 examples and builds their reciprocals once per image.</summary>
    /// <param name="quality">Quality on a scale from 1 to 100.</param>
    /// <param name="steps">The tables to write in coefficient order.</param>
    /// <param name="factors">The reciprocal of each quantisation step.</param>
    internal static void CreateQuantisation(int quality, Span<byte> steps, Span<float> factors)
    {
        ScaleQuantisation(quality, steps);
        FillReciprocals(steps, factors);
    }

    /// <summary>Gets the average or detail definition for writing to a DHT marker segment.</summary>
    /// <param name="table">The zero-based table index, with average tables before detail tables.</param>
    /// <returns>The DHT selector, counts and symbols.</returns>
    internal static ReadOnlySpan<byte> HuffmanDefinition(int table)
    {
        const int LumaDetailIndex = TablePairs;
        return table switch
        {
            0 => LumaAverage,
            1 => ChromaAverage,
            LumaDetailIndex => LumaDetail,
            _ => ChromaDetail,
        };
    }

    /// <summary>Assigns canonical codes in increasing code length and symbol-list order (T.81 Annex C).</summary>
    /// <param name="definition">The DHT selector, counts and symbols.</param>
    /// <param name="table">The direct lookup indexed by symbol value.</param>
    internal static void AssignCodes(ReadOnlySpan<byte> definition, Span<uint> table)
    {
        var nextSymbol = 1 + JpegHuffman.CodeLengths;
        var code = 0U;
        for (var length = 1; length <= JpegHuffman.CodeLengths; length++)
        {
            for (var index = 0; index < definition[length]; index++)
            {
                table[definition[nextSymbol]] = (code << LengthBits) | (uint)length;
                nextSymbol++;
                code++;
            }

            code <<= 1;
        }
    }

    /// <summary>Scales the Annex K steps and rounds them to the nearest valid integer.</summary>
    /// <returns>The fixed 90-quality table pair in coefficient order.</returns>
    private static byte[] ScaleQuantisation()
    {
        var values = new byte[QuantisationLength];
        ScaleQuantisation(DefaultQuality, values);
        return values;
    }

    /// <summary>Maps lower qualities to larger steps without exceeding baseline's eight-bit table range.</summary>
    /// <param name="quality">The requested quality.</param>
    /// <param name="values">The destination for the luminance table and any chrominance table.</param>
    private static void ScaleQuantisation(int quality, Span<byte> values)
    {
        const int HalfQuality = MaximumQuality / 2;
        const int LowQualityNumerator = MaximumQuality * HalfQuality;
        const int FullQualityScale = MaximumQuality + MaximumQuality;
        var scale = quality < HalfQuality ? LowQualityNumerator / quality : FullQualityScale - (quality + quality);
        var source = BaseQuantisation[..values.Length];
        for (var index = 0; index < source.Length; index++)
        {
            values[index] = (byte)Math.Clamp(((source[index] * scale) + HalfQuality) / MaximumQuality, 1, byte.MaxValue);
        }
    }

    /// <summary>Builds a reciprocal for each quantisation step.</summary>
    /// <param name="steps">The positive steps in coefficient order.</param>
    /// <returns>The corresponding scaling factors.</returns>
    private static float[] MakeReciprocals(ReadOnlySpan<byte> steps)
    {
        var result = new float[steps.Length];
        FillReciprocals(steps, result);
        return result;
    }

    /// <summary>Fills the quantisation factors in coefficient order.</summary>
    /// <param name="steps">The positive table entries.</param>
    /// <param name="result">The reciprocal of every table entry.</param>
    private static void FillReciprocals(ReadOnlySpan<byte> steps, Span<float> result)
    {
        for (var index = 0; index < steps.Length; index++)
        {
            result[index] = 1F / steps[index];
        }
    }

    /// <summary>Builds direct symbol lookup tables from the definitions written to DHT.</summary>
    /// <returns>The four canonical symbol tables.</returns>
    private static uint[] MakeCodes()
    {
        const int Tables = TablePairs + TablePairs;
        var result = new uint[Tables * Alphabet];
        for (var table = 0; table < Tables; table++)
        {
            AssignCodes(HuffmanDefinition(table), result.AsSpan(table * Alphabet, Alphabet));
        }

        return result;
    }
}
