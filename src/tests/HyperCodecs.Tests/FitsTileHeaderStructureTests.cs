// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Globalization;
using HyperCodecs.Images;
using static HyperCodecs.Tests.FitsCardEditor;

namespace HyperCodecs.Tests;

/// <summary>Checks FITS tiled image header validation by editing the cards of a real tiled file.</summary>
public sealed class FitsTileHeaderStructureTests
{
    /// <summary>The width of the sample image.</summary>
    private const int Width = 16;

    /// <summary>The height of the sample image.</summary>
    private const int Height = 16;

    /// <summary>The number of planes of the sample cube.</summary>
    private const int Planes = 2;

    /// <summary>The bytes that two extra columns add to a row.</summary>
    private const int ExtraColumnBytes = 4;

    /// <summary>The keyword of the heap offset card.</summary>
    private const string Theap = "THEAP";

    /// <summary>The keyword of the first column format.</summary>
    private const string FirstForm = "TFORM1";

    /// <summary>The keyword of the second column format.</summary>
    private const string SecondForm = "TFORM2";

    /// <summary>The keyword of the table row count.</summary>
    private const string RowCount = "NAXIS2";

    /// <summary>The keyword of the compression type.</summary>
    private const string CompressionType = "ZCMPTYPE";

    /// <summary>The keyword of the column count.</summary>
    private const string FieldCount = "TFIELDS";

    /// <summary>The keyword of the extension name.</summary>
    private const string ExtensionName = "EXTNAME";

    /// <summary>The keyword of the first tile size.</summary>
    private const string FirstTile = "ZTILE1";

    /// <summary>The second column number.</summary>
    private const int SecondColumn = 2;

    /// <summary>The third column number.</summary>
    private const int ThirdColumn = 3;

    /// <summary>The fifth column number.</summary>
    private const int FifthColumn = 5;

    /// <summary>The sixth column number.</summary>
    private const int SixthColumn = 6;

    /// <summary>The keyword of the row width.</summary>
    private const string RowWidth = "NAXIS1";

    /// <summary>The keyword of the blank marker.</summary>
    private const string BlankKey = "ZBLANK";

    /// <summary>An extent that makes the image too large for a span.</summary>
    private const string LargeExtent = "65536";

    /// <summary>The number of quantized samples.</summary>
    private const int QuantizedSamples = 8;

    /// <summary>The quantization step, which is exact in binary.</summary>
    private const double QuantizedStep = 0.5;

    /// <summary>The bytes of a heap descriptor.</summary>
    private const int DescriptorBytes = 8;

    /// <summary>The bytes of one quantized row with double scale and zero columns.</summary>
    private const int DoubleRowBytes = 32;

    /// <summary>The bytes of the descriptors at the start of a quantized row.</summary>
    private const int DescriptorsBytes = 16;

    /// <summary>The bytes of one quantized row with single scale and zero columns.</summary>
    private const int SingleRowBytes = 24;

    /// <summary>The keyword of the third column format.</summary>
    private const string ThirdForm = "TFORM3";

    /// <summary>The keyword of the fourth column format.</summary>
    private const string FourthForm = "TFORM4";

    /// <summary>The keyword of the uncompressed fallback column name.</summary>
    private const string RawColumn = "UNCOMPRESSED_DATA";

    /// <summary>The value that disables quantization.</summary>
    private const string NoneMethod = "'NONE'";

    /// <summary>The keyword of the quantization method.</summary>
    private const string Quantization = "ZQUANTIZ";

    /// <summary>The keyword of the logical sample type.</summary>
    private const string LogicalType = "ZBITPIX";

    /// <summary>The cases that must be rejected as damaged, keyed by name.</summary>
    private static readonly Dictionary<string, Action<List<string>>> InvalidEdits = BuildInvalid();

    /// <summary>The cases that must be rejected as unsupported, keyed by name.</summary>
    private static readonly Dictionary<string, Action<List<string>>> UnsupportedEdits = new(StringComparer.Ordinal)
    {
        ["unknown-compression"] = static cards => Set(cards, CompressionType, "'FOO_1'"),
        ["unknown-quantization"] = static cards => Set(cards, Quantization, "'FOO'"),
        ["no-compression"] = static cards => Remove(cards, CompressionType),
        ["rice-int64"] = static cards => Set(cards, LogicalType, "64"),
        ["plio-float"] = static cards =>
        {
            Set(cards, CompressionType, "'PLIO_1'");
            Set(cards, LogicalType, "-32");
        },
        ["float-lossless"] = static cards =>
        {
            Set(cards, LogicalType, "-32");
            Set(cards, Quantization, NoneMethod);
        },
    };

    /// <summary>The gzip cases that must be rejected as damaged, keyed by name.</summary>
    private static readonly Dictionary<string, Action<List<string>>> GzipInvalidEdits = new(StringComparer.Ordinal)
    {
        ["raw-column-wrong-type"] = static cards => AddColumn(cards, SecondColumn, RawColumn, "1PJ", DescriptorBytes),
        ["quantization-without-columns"] = static cards =>
        {
            Set(cards, LogicalType, "-32");
            Set(cards, Quantization, "'SUBTRACTIVE_DITHER_1'");
        },
        ["both-fallbacks"] = static cards =>
        {
            AddColumn(cards, SecondColumn, "GZIP_COMPRESSED_DATA", "1PB", DescriptorBytes);
            AddColumn(cards, ThirdColumn, RawColumn, "1PI", DescriptorBytes);
        },
    };

    /// <summary>The gzip cases that must read, keyed by name.</summary>
    private static readonly Dictionary<string, Action<List<string>>> GzipValidEdits = BuildGzipValid();

    /// <summary>The quantized cases that must be rejected as damaged, keyed by name.</summary>
    private static readonly Dictionary<string, Action<List<string>>> QuantizedInvalidEdits = new(StringComparer.Ordinal)
    {
        ["zscale-integer"] = static cards =>
        {
            Set(cards, ThirdForm, "'1J'");
            Set(cards, RowWidth, (Integer(cards, RowWidth) - sizeof(int)).ToString(CultureInfo.InvariantCulture));
        },
        ["zscale-variable"] = static cards => Set(cards, ThirdForm, "'1PD'"),
        ["zzero-integer"] = static cards =>
        {
            Set(cards, FourthForm, "'1J'");
            Set(cards, RowWidth, (Integer(cards, RowWidth) - sizeof(int)).ToString(CultureInfo.InvariantCulture));
        },
        ["zscale-duplicate"] = static cards => Set(cards, "TTYPE4", "'ZSCALE'"),
        ["integer-with-grid-columns"] = static cards => Set(cards, LogicalType, "16"),
        ["zblank-out-of-range"] = static cards => Set(cards, BlankKey, "4000000000"),
        ["zblank-column-double"] = static cards => AddColumn(cards, FifthColumn, BlankKey, "1D", DescriptorBytes),
        ["zblank-column-duplicate"] = static cards =>
        {
            AddColumn(cards, FifthColumn, BlankKey, "1J", sizeof(int));
            AddColumn(cards, SixthColumn, BlankKey, "1J", sizeof(int));
        },
    };

    /// <summary>The quantized cases that must read, keyed by name.</summary>
    private static readonly Dictionary<string, Action<List<string>>> QuantizedValidEdits = new(StringComparer.Ordinal)
    {
        ["zblank-int"] = static cards => AddColumn(cards, FifthColumn, BlankKey, "1J", sizeof(int)),
        ["zblank-short"] = static cards => AddColumn(cards, FifthColumn, BlankKey, "1I", sizeof(short)),
        ["zblank-long"] = static cards => AddColumn(cards, FifthColumn, BlankKey, "1K", DescriptorBytes),
        ["zblank-byte"] = static cards => AddColumn(cards, FifthColumn, BlankKey, "1B", sizeof(byte)),
    };

    /// <summary>The cases that must still read, keyed by name.</summary>
    private static readonly Dictionary<string, Action<List<string>>> ValidEdits = new(StringComparer.Ordinal)
    {
        ["extra-columns"] = static cards =>
        {
            Set(cards, FieldCount, "3");
            Set(cards, SecondForm, "'8X'");
            Set(cards, ThirdForm, "'3B'");
            Set(cards, RowWidth, (Integer(cards, RowWidth) + ExtraColumnBytes).ToString(CultureInfo.InvariantCulture));
        },
        ["ignored-cards"] = static cards =>
        {
            Set(cards, ExtensionName, "'OTHER'");
            Set(cards, "BSCALE", "2D+0");
            Set(cards, "BZERO", "1.5");
            Set(cards, "BLANK", "5");
            Set(cards, "ZDITHER0", "7");
            Set(cards, BlankKey, "5");
            Set(cards, Quantization, NoneMethod);
            Set(cards, FirstTile, "16");
        },
        ["named-compression"] = static cards => Set(cards, CompressionType, "'RICE_ONE'"),
        ["gzip-1"] = static cards => Set(cards, CompressionType, "'GZIP_1'"),
        ["gzip-2"] = static cards => Set(cards, CompressionType, "'GZIP_2'"),
        ["compatible-extension"] = static cards => Set(cards, ExtensionName, "'COMPRESSED_IMAGE'"),
    };

    /// <summary>Gets the names of the damaged gzip cases.</summary>
    /// <returns>The names.</returns>
    public static IEnumerable<string> GzipInvalidNames() => GzipInvalidEdits.Keys;

    /// <summary>Gets the names of the valid gzip cases.</summary>
    /// <returns>The names.</returns>
    public static IEnumerable<string> GzipValidNames() => GzipValidEdits.Keys;

    /// <summary>Gets the names of the damaged quantized cases.</summary>
    /// <returns>The names.</returns>
    public static IEnumerable<string> QuantizedInvalidNames() => QuantizedInvalidEdits.Keys;

    /// <summary>Gets the names of the valid quantized cases.</summary>
    /// <returns>The names.</returns>
    public static IEnumerable<string> QuantizedValidNames() => QuantizedValidEdits.Keys;

    /// <summary>Gets the names of the damaged cases.</summary>
    /// <returns>The names.</returns>
    public static IEnumerable<string> InvalidNames() => InvalidEdits.Keys;

    /// <summary>Gets the names of the unsupported cases.</summary>
    /// <returns>The names.</returns>
    public static IEnumerable<string> UnsupportedNames() => UnsupportedEdits.Keys;

    /// <summary>Gets the names of the valid cases.</summary>
    /// <returns>The names.</returns>
    public static IEnumerable<string> ValidNames() => ValidEdits.Keys;

    /// <summary>Rejects tiled headers that break a rule.</summary>
    /// <param name="name">The case name.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodDataSource(nameof(InvalidNames))]
    public async Task GetSize_InvalidTiledHeader_Throws(string name, CancellationToken cancellationToken)
    {
        var compression = name.StartsWith("hcompress", StringComparison.Ordinal) ? FitsTileCompression.HCompress : FitsTileCompression.Rice;
        var file = Edit(Cube(compression, cancellationToken), InvalidEdits[name]);
        await Assert.That(() => FitsImages.GetSize(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Reports tiled headers that use unknown compression as unsupported.</summary>
    /// <param name="name">The case name.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodDataSource(nameof(UnsupportedNames))]
    public async Task GetSize_UnsupportedCompression_Throws(string name, CancellationToken cancellationToken)
    {
        var file = Edit(Cube(FitsTileCompression.Rice, cancellationToken), UnsupportedEdits[name]);
        await Assert.That(() => FitsImages.GetSize(file, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Reads tiled headers with extra columns and unrelated cards.</summary>
    /// <param name="name">The case name.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodDataSource(nameof(ValidNames))]
    public async Task GetSize_UnusualTiledHeader_Reads(string name, CancellationToken cancellationToken)
    {
        var file = Edit(Cube(FitsTileCompression.Rice, cancellationToken), ValidEdits[name]);
        await Assert.That(FitsImages.GetSize(file, cancellationToken)).IsEqualTo(new(Width, Height));
    }

    /// <summary>Rejects damaged gzip tile tables.</summary>
    /// <param name="name">The case name.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodDataSource(nameof(GzipInvalidNames))]
    public async Task GetSize_InvalidGzipTable_Throws(string name, CancellationToken cancellationToken)
    {
        var file = Edit(GzipCube(cancellationToken), GzipInvalidEdits[name]);
        await Assert.That(() => FitsImages.GetSize(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Reads gzip tile tables with a fallback column of each type.</summary>
    /// <param name="name">The case name.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodDataSource(nameof(GzipValidNames))]
    public async Task GetSize_GzipTableWithFallback_Reads(string name, CancellationToken cancellationToken)
    {
        var file = Edit(GzipCube(cancellationToken), GzipValidEdits[name]);
        await Assert.That(FitsImages.GetSize(file, cancellationToken)).IsEqualTo(new(Width, Height));
    }

    /// <summary>Rejects damaged quantized tile tables.</summary>
    /// <param name="name">The case name.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodDataSource(nameof(QuantizedInvalidNames))]
    public async Task GetSize_InvalidQuantizedTable_Throws(string name, CancellationToken cancellationToken)
    {
        var file = Edit(QuantizedRow(cancellationToken), QuantizedInvalidEdits[name]);
        await Assert.That(() => FitsImages.GetSize(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Reads quantized tile tables with a blank column of each width.</summary>
    /// <param name="name">The case name.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodDataSource(nameof(QuantizedValidNames))]
    public async Task GetSize_QuantizedTableWithBlankColumn_Reads(string name, CancellationToken cancellationToken)
    {
        var file = Edit(QuantizedRow(cancellationToken), QuantizedValidEdits[name]);
        await Assert.That(FitsImages.GetSize(file, cancellationToken)).IsEqualTo(new(QuantizedSamples, 1));
    }

    /// <summary>Restores single-precision scale and zero columns like the double-precision ones.</summary>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadRaw_SinglePrecisionScaleColumns_MatchesDoublePrecision(CancellationToken cancellationToken)
    {
        var original = QuantizedRow(cancellationToken);
        var rows = 0;
        var converted = Edit(
            original,
            cards =>
            {
                rows = (int)Integer(cards, RowCount);
                Set(cards, ThirdForm, "'1E'");
                Set(cards, FourthForm, "'1E'");
                Set(cards, RowWidth, SingleRowBytes.ToString(CultureInfo.InvariantCulture));
            },
            data =>
            {
                var rewritten = new List<byte>();
                for (var row = 0; row < rows; row++)
                {
                    var start = row * DoubleRowBytes;
                    rewritten.AddRange(data.AsSpan(start, DescriptorsBytes).ToArray());
                    var floats = new byte[sizeof(float) * sizeof(ushort)];
                    BinaryPrimitives.WriteSingleBigEndian(floats, (float)BinaryPrimitives.ReadDoubleBigEndian(data.AsSpan(start + DescriptorsBytes)));
                    BinaryPrimitives.WriteSingleBigEndian(floats.AsSpan(sizeof(float)), (float)BinaryPrimitives.ReadDoubleBigEndian(data.AsSpan(start + DescriptorsBytes + DescriptorBytes)));
                    rewritten.AddRange(floats);
                }

                rewritten.AddRange(data.AsSpan(rows * DoubleRowBytes).ToArray());
                return Padded([.. rewritten]);
            });
        var expected = new float[QuantizedSamples];
        var actual = new float[QuantizedSamples];
        _ = FitsImages.ReadRaw(original, expected, cancellationToken);
        _ = FitsImages.ReadRaw(converted, actual, cancellationToken);
        await Assert.That(actual.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Rejects a tile whose descriptors point to no data.</summary>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadRaw_TileWithoutPayload_Throws(CancellationToken cancellationToken)
    {
        var file = Edit(Cube(FitsTileCompression.Rice, cancellationToken), static _ => { }, static data =>
        {
            data.AsSpan(0, DescriptorBytes).Clear();
            return data;
        });
        var samples = new short[Width * Height];
        await Assert.That(() => FitsImages.ReadRaw(file, samples, CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>Builds the valid gzip edits.</summary>
    /// <returns>The edits by name.</returns>
    private static Dictionary<string, Action<List<string>>> BuildGzipValid()
    {
        var cases = new Dictionary<string, Action<List<string>>>(StringComparer.Ordinal);
        (string Name, string Bitpix, string Letter)[] types =
        [
            ("byte", "8", "B"),
            ("short", "16", "I"),
            ("int", "32", "J"),
            ("long", "64", "K"),
            ("float", "-32", "E"),
            ("double", "-64", "D"),
        ];
        foreach (var (name, bitpix, letter) in types)
        {
            cases[$"raw-{name}"] = cards =>
            {
                Set(cards, LogicalType, bitpix);
                AddColumn(cards, SecondColumn, RawColumn, $"1P{letter}", DescriptorBytes);
            };
        }

        return cases;
    }

    /// <summary>Builds the invalid edits.</summary>
    /// <returns>The edits by name.</returns>
    private static Dictionary<string, Action<List<string>>> BuildInvalid() => new(StringComparer.Ordinal)
    {
        ["no-zbitpix"] = static cards => Remove(cards, LogicalType),
        ["no-znaxis"] = static cards => Remove(cards, "ZNAXIS"),
        ["no-tfields"] = static cards => Remove(cards, FieldCount),
        ["znaxis-huge"] = static cards => Set(cards, "ZNAXIS", "99"),
        ["tfields-huge"] = static cards => Set(cards, FieldCount, "5000"),
        ["theap-negative"] = static cards => Set(cards, Theap, "-5"),
        ["theap-outside"] = static cards => Set(cards, Theap, "99999999"),
        ["theap-inside-rows"] = static cards => Set(cards, Theap, "0"),
        ["dither-huge"] = static cards => Set(cards, "ZDITHER0", "99999"),
        ["zbitpix-unknown"] = static cards => Set(cards, LogicalType, "7"),
        ["ztile-zero"] = static cards => Set(cards, FirstTile, "0"),
        ["ztile-negative"] = static cards => Set(cards, FirstTile, "-1"),
        ["znaxis1-zero"] = static cards => Set(cards, "ZNAXIS1", "0"),
        ["blank-outside-type"] = static cards => Set(cards, "BLANK", "99999"),
        ["zblank-garbage"] = static cards => Set(cards, BlankKey, "abc"),
        ["zcmptype-unquoted"] = static cards => Set(cards, CompressionType, "RICE_1"),
        ["extname-unquoted"] = static cards => Set(cards, ExtensionName, "x"),
        ["bscale-garbage"] = static cards => Set(cards, "BSCALE", "abc"),
        ["bzero-garbage"] = static cards => Set(cards, "BZERO", "abc"),
        ["tform-missing"] = static cards => Remove(cards, FirstForm),
        ["tform-integer"] = static cards => Set(cards, FirstForm, "'1J'"),
        ["tform-blank"] = static cards => Set(cards, FirstForm, "' '"),
        ["tform-unknown-type"] = static cards => Set(cards, FirstForm, "'1Z'"),
        ["tform-too-wide"] = static cards => Set(cards, FirstForm, "'99999PB'"),
        ["tform-repeat-overflow"] = static cards => Set(cards, FirstForm, "'99999999999B'"),
        ["tform-no-element"] = static cards => Set(cards, FirstForm, "'1P'"),
        ["ttype-missing"] = static cards => Set(cards, "TTYPE1", "'OTHER'"),
        ["ttype-duplicate"] = static cards =>
        {
            Set(cards, FieldCount, "2");
            Set(cards, "TTYPE2", "'COMPRESSED_DATA'");
            Set(cards, SecondForm, "'1PB'");
        },
        ["row-bytes-mismatch"] = static cards => Set(cards, FieldCount, "2"),
        ["zscale-wrong-type"] = static cards =>
        {
            Set(cards, FieldCount, "2");
            Set(cards, "TTYPE2", "'ZSCALE'");
            Set(cards, SecondForm, "'1PB'");
        },
        ["tile-rows-mismatch"] = static cards => Set(cards, RowCount, "1"),
        ["hcompress-spans-planes"] = static cards =>
        {
            Set(cards, "ZTILE3", "2");
            Set(cards, RowCount, (Integer(cards, RowCount) / Planes).ToString(CultureInfo.InvariantCulture));
        },
        ["tile-rows-extra"] = static cards => Set(cards, RowCount, "3"),
        ["extent-overflow"] = static cards =>
        {
            Set(cards, "ZNAXIS1", LargeExtent);
            Set(cards, "ZNAXIS2", LargeExtent);
            Set(cards, "ZTILE2", LargeExtent);
        },
        ["rice-block-size"] = static cards => Set(cards, "ZVAL1", "7"),
        ["rice-byte-width"] = static cards => Set(cards, "ZVAL2", "3"),
        ["table-no-pcount"] = static cards => Set(cards, "PCOUNT", "-1"),
    };

    /// <summary>Encodes a tiled cube.</summary>
    /// <param name="compression">The tile codec.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>The file.</returns>
    private static byte[] Cube(FitsTileCompression compression, CancellationToken cancellationToken)
    {
        var samples = new short[Width * Height * Planes];
        for (var index = 0; index < samples.Length; index++)
        {
            samples[index] = (short)(index * 0x35);
        }

        var writer = new ArrayBufferWriter<byte>();
        FitsImages.EncodeTiledSamples(samples, [Width, Height, Planes], FitsScaling.Identity, compression, writer, cancellationToken);
        return writer.WrittenSpan.ToArray();
    }

    /// <summary>Encodes a tiled cube of 16-bit samples with the gzip codec.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>The file.</returns>
    private static byte[] GzipCube(CancellationToken cancellationToken) => Cube(FitsTileCompression.Gzip, cancellationToken);

    /// <summary>Encodes quantized floating-point samples that are exact on the grid.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>The file.</returns>
    private static byte[] QuantizedRow(CancellationToken cancellationToken)
    {
        var samples = new float[QuantizedSamples];
        for (var index = 0; index < samples.Length; index++)
        {
            samples[index] = index;
        }

        var writer = new ArrayBufferWriter<byte>();
        FitsImages.EncodeQuantizedSamples(samples, [QuantizedSamples], FitsScaling.Identity, FitsTileCompression.Rice, new(QuantizedStep, 0, false), writer, cancellationToken);
        return writer.WrittenSpan.ToArray();
    }

    /// <summary>Pads table data to whole FITS blocks.</summary>
    /// <param name="data">The data.</param>
    /// <returns>The padded data.</returns>
    private static byte[] Padded(byte[] data)
    {
        var padded = new byte[((data.Length + FitsTestFiles.Block - 1) / FitsTestFiles.Block) * FitsTestFiles.Block];
        data.CopyTo(padded, 0);
        return padded;
    }
}
