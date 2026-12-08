// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;
using HyperCodecs.Images.Dng;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Tests;

/// <summary>Decodes rendered Digital Negative previews in every supported storage layout and rejects damaged ones.</summary>
public sealed class DngPreviewStorageTests
{
    /// <summary>The preview width.</summary>
    private const int PreviewWidth = 10;

    /// <summary>The preview height.</summary>
    private const int PreviewHeight = 6;

    /// <summary>The tile edge that pads the preview.</summary>
    private const int TileEdge = 16;

    /// <summary>The number of bytes in a pixel.</summary>
    private const int Pixel = 4;

    /// <summary>The number of colour samples.</summary>
    private const int ColourSamples = 3;

    /// <summary>The photometric code for grayscale.</summary>
    private const ushort Grayscale = 1;

    /// <summary>The photometric code for red, green and blue.</summary>
    private const ushort RedGreenBlue = 2;

    /// <summary>The photometric code for luma and chroma.</summary>
    private const ushort LumaChroma = 6;

    /// <summary>The JPEG compression code.</summary>
    private const ushort JpegCompression = 7;

    /// <summary>The JPEG start of scan marker.</summary>
    private const byte StartOfScan = 0xDA;

    /// <summary>The JPEG quantization table marker.</summary>
    private const byte QuantizationTable = 0xDB;

    /// <summary>The first JPEG application segment marker.</summary>
    private const byte FirstApplication = 0xE0;

    /// <summary>The number of bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The marker prefix byte.</summary>
    private const byte MarkerPrefix = 0xFF;

    /// <summary>The length of a JPEG start or end marker.</summary>
    private const int MarkerLength = 2;

    /// <summary>The preview edits that must be rejected as unsupported.</summary>
    private static readonly Dictionary<string, Action<DngComposer>> UnsupportedEdits = new(StringComparer.Ordinal)
    {
        ["bits"] = static composer => Replace(composer, DngComposer.BitsPerSample, 0x10, 0x10, 0x10),
        ["format"] = static composer => composer.Short(0, DngComposer.SampleFormat, 0x02),
        ["compression"] = static composer => Replace(composer, DngComposer.Compression, 0x05),
        ["photometric"] = static composer => Replace(composer, DngComposer.Photometric, 0x03),
        ["channels"] = static composer =>
        {
            Replace(composer, DngComposer.SamplesPerPixel, 1);
            Replace(composer, DngComposer.BitsPerSample, 0x08);
        },
        ["jpeg-red-green-blue"] = static composer => Replace(composer, DngComposer.Compression, JpegCompression),
        ["raw-luma-chroma"] = static composer => Replace(composer, DngComposer.Photometric, LumaChroma),
        ["planar"] = static composer =>
        {
            composer.Short(0, DngComposer.PlanarConfiguration, 0x02);
            composer.Remove(0, DngComposer.StripOffsets);
            composer.Remove(0, DngComposer.StripByteCounts);
            var plane = new byte[PreviewWidth * PreviewHeight];
            composer.Segments(0, DngComposer.StripOffsets, DngComposer.StripByteCounts, composer.AddBlob(plane), composer.AddBlob(plane), composer.AddBlob(plane));
        },
    };

    /// <summary>The ways a JPEG preview can be damaged.</summary>
    public enum JpegDamage
    {
        /// <summary>The tables stream is too short.</summary>
        ShortTables = 0,

        /// <summary>The tables stream is not a JPEG.</summary>
        TablesNotJpeg = 1,

        /// <summary>The image stream is not a JPEG.</summary>
        ImageNotJpeg = 2,

        /// <summary>The tables stream lacks its end marker.</summary>
        TablesUnterminated = 3,

        /// <summary>The self-contained stream is not a JPEG.</summary>
        SelfContainedNotJpeg = 4,

        /// <summary>The JPEG dimensions differ from the segment.</summary>
        WrongSize = 5,
    }

    /// <summary>Gets the names of the unsupported cases.</summary>
    /// <returns>The names.</returns>
    public static IEnumerable<string> UnsupportedNames() => UnsupportedEdits.Keys;

    /// <summary>Expands a grayscale preview stored in strips.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodePreview_GrayscaleStrips_ReplicatesIntoColour(CancellationToken cancellationToken)
    {
        var samples = Random(0x11, PreviewWidth * PreviewHeight);
        var composer = Preview(Grayscale, 1, 1);
        var strips = new[]
        {
            composer.AddBlob(samples[..(PreviewWidth * 0x04)]),
            composer.AddBlob(samples[(PreviewWidth * 0x04)..]),
        };
        composer.Long(0, DngComposer.RowsPerStrip, 0x04);
        composer.Segments(0, DngComposer.StripOffsets, DngComposer.StripByteCounts, strips);
        var expected = new byte[samples.Length * Pixel];
        for (var index = 0; index < samples.Length; index++)
        {
            expected[index * Pixel] = samples[index];
            expected[(index * Pixel) + 1] = samples[index];
            expected[(index * Pixel) + 0x02] = samples[index];
            expected[(index * Pixel) + 0x03] = byte.MaxValue;
        }

        var decoded = Decode(composer.Build(), cancellationToken);
        await Assert.That(decoded.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Expands a red-green-blue preview stored in padded tiles.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodePreview_PaddedTiles_CropsToTheImage(CancellationToken cancellationToken)
    {
        var samples = Random(0x22, PreviewWidth * PreviewHeight * ColourSamples);
        var tile = new byte[TileEdge * TileEdge * ColourSamples];
        var expected = new byte[PreviewWidth * PreviewHeight * Pixel];
        for (var row = 0; row < PreviewHeight; row++)
        {
            for (var column = 0; column < PreviewWidth; column++)
            {
                var source = ((row * PreviewWidth) + column) * ColourSamples;
                samples.AsSpan(source, ColourSamples).CopyTo(tile.AsSpan(((row * TileEdge) + column) * ColourSamples));
                samples.AsSpan(source, ColourSamples).CopyTo(expected.AsSpan(((row * PreviewWidth) + column) * Pixel));
                expected[(((row * PreviewWidth) + column) * Pixel) + ColourSamples] = byte.MaxValue;
            }
        }

        var composer = Preview(RedGreenBlue, ColourSamples, 1);
        composer.Long(0, DngComposer.TileWidth, TileEdge);
        composer.Long(0, DngComposer.TileHeight, TileEdge);
        composer.Segments(0, DngComposer.TileOffsets, DngComposer.TileByteCounts, composer.AddBlob(tile));
        var decoded = Decode(composer.Build(), cancellationToken);
        await Assert.That(decoded.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Decodes JPEG previews with and without separate tables and with padded tiles.</summary>
    /// <param name="photometric">The colour interpretation.</param>
    /// <param name="separateTables">Whether the quantization tables are stored in JpegTables.</param>
    /// <param name="tiled">Whether the JPEG is stored in a padded tile.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(LumaChroma, false, false)]
    [Arguments(LumaChroma, true, false)]
    [Arguments(LumaChroma, true, true)]
    [Arguments(LumaChroma, false, true)]
    [Arguments(Grayscale, false, false)]
    [Arguments(Grayscale, true, true)]
    public async Task DecodePreview_Jpeg_MatchesTheJpegDecoder(ushort photometric, bool separateTables, bool tiled, CancellationToken cancellationToken)
    {
        var edgeWidth = tiled ? TileEdge : PreviewWidth;
        var edgeHeight = tiled ? TileEdge : PreviewHeight;
        var jpeg = EncodeJpeg(edgeWidth, edgeHeight, photometric == Grayscale);
        var decodedJpeg = new byte[edgeWidth * edgeHeight * Pixel];
        _ = JpegImage.Decode(jpeg, decodedJpeg, cancellationToken);
        var channels = photometric == Grayscale ? (ushort)1 : (ushort)ColourSamples;
        var composer = Preview(photometric, channels, JpegCompression);
        var image = jpeg;
        if (separateTables)
        {
            var (tables, abbreviated) = SplitTables(jpeg);
            composer.Bytes(0, DngComposer.JpegTables, tables);
            image = abbreviated;
        }

        AddSegment(composer, image, tiled);
        var expected = new byte[PreviewWidth * PreviewHeight * Pixel];
        for (var row = 0; row < PreviewHeight; row++)
        {
            decodedJpeg.AsSpan(row * edgeWidth * Pixel, PreviewWidth * Pixel).CopyTo(expected.AsSpan(row * PreviewWidth * Pixel));
        }

        var decoded = Decode(composer.Build(), cancellationToken);
        await Assert.That(decoded.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Rejects previews whose sample layout or compression cannot be decoded.</summary>
    /// <param name="name">The case name.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodDataSource(nameof(UnsupportedNames))]
    public async Task DecodePreview_UnsupportedLayout_Throws(string name, CancellationToken cancellationToken)
    {
        var composer = Preview(RedGreenBlue, ColourSamples, 1);
        composer.Segments(0, DngComposer.StripOffsets, DngComposer.StripByteCounts, composer.AddBlob(new byte[PreviewWidth * PreviewHeight * ColourSamples]));
        UnsupportedEdits[name](composer);
        var file = composer.Build();
        var destination = new byte[PreviewWidth * PreviewHeight * Pixel];
        await Assert.That(() => DngImages.DecodePreview(file, destination, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects uncompressed preview strips of the wrong length.</summary>
    /// <param name="length">The strip length.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(PreviewWidth)]
    [Arguments(PreviewWidth * PreviewHeight * ColourSamples * 0x02)]
    public async Task DecodePreview_WrongStripLength_Throws(int length, CancellationToken cancellationToken)
    {
        var composer = Preview(RedGreenBlue, ColourSamples, 1);
        composer.Segments(0, DngComposer.StripOffsets, DngComposer.StripByteCounts, composer.AddBlob(new byte[length]));
        var file = composer.Build();
        var destination = new byte[PreviewWidth * PreviewHeight * Pixel];
        await Assert.That(() => DngImages.DecodePreview(file, destination, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects damaged JPEG preview streams.</summary>
    /// <param name="damage">The kind of damage.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(JpegDamage.ShortTables)]
    [Arguments(JpegDamage.TablesNotJpeg)]
    [Arguments(JpegDamage.ImageNotJpeg)]
    [Arguments(JpegDamage.TablesUnterminated)]
    [Arguments(JpegDamage.SelfContainedNotJpeg)]
    [Arguments(JpegDamage.WrongSize)]
    public async Task DecodePreview_DamagedJpeg_Throws(JpegDamage damage, CancellationToken cancellationToken)
    {
        var jpeg = EncodeJpeg(PreviewWidth, PreviewHeight, false);
        var (tables, abbreviated) = SplitTables(jpeg);
        var composer = Preview(LumaChroma, ColourSamples, JpegCompression);
        var image = damage switch
        {
            JpegDamage.ImageNotJpeg => new byte[abbreviated.Length],
            JpegDamage.SelfContainedNotJpeg => new byte[jpeg.Length],
            JpegDamage.WrongSize => EncodeJpeg(PreviewWidth + 1, PreviewHeight, false),
            _ => abbreviated,
        };
        if (damage is not (JpegDamage.SelfContainedNotJpeg or JpegDamage.WrongSize))
        {
            composer.Bytes(0, DngComposer.JpegTables, DamageTables(tables, damage));
        }

        AddSegment(composer, image, false);
        var file = composer.Build();
        var destination = new byte[PreviewWidth * PreviewHeight * Pixel];
        await Assert.That(() => DngImages.DecodePreview(file, destination, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Detects table and image streams that cannot be joined within one buffer.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task JoinedLengthOverflows_NearTheLimit_IsDetected()
    {
        await Assert.That(DngPreview.JoinedLengthOverflows(int.MaxValue, 1)).IsTrue();
        await Assert.That(DngPreview.JoinedLengthOverflows(int.MaxValue - 1, 1)).IsFalse();
    }

    /// <summary>Replaces a short field in the preview directory.</summary>
    /// <param name="composer">The file composer.</param>
    /// <param name="tag">The tag.</param>
    /// <param name="values">The new values.</param>
    private static void Replace(DngComposer composer, ushort tag, params ushort[] values)
    {
        composer.Remove(0, tag);
        composer.Short(0, tag, values);
    }

    /// <summary>Gets deterministic bytes.</summary>
    /// <param name="seed">The seed.</param>
    /// <param name="length">The number of bytes.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Random(int seed, int length)
    {
        var data = new byte[length];
        new SeededRandom(seed).NextBytes(data);
        return data;
    }

    /// <summary>Decodes a preview and returns its pixels.</summary>
    /// <param name="file">The file.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The packed red-green-blue-alpha pixels.</returns>
    private static byte[] Decode(byte[] file, CancellationToken cancellationToken)
    {
        var destination = new byte[PreviewWidth * PreviewHeight * Pixel];
        _ = DngImages.DecodePreview(file, destination, cancellationToken);
        return destination;
    }

    /// <summary>Creates a composer whose only directory is a preview.</summary>
    /// <param name="photometric">The colour interpretation.</param>
    /// <param name="channels">The samples per pixel.</param>
    /// <param name="compression">The compression code.</param>
    /// <returns>The composer with the shared preview fields.</returns>
    private static DngComposer Preview(ushort photometric, ushort channels, ushort compression)
    {
        var composer = new DngComposer();
        var root = composer.AddDirectory();
        composer.Bytes(root, DngComposer.Version, 1, 0x04, 0, 0);
        composer.Long(root, DngComposer.NewSubfileType, 1);
        composer.Long(root, DngComposer.Width, PreviewWidth);
        composer.Long(root, DngComposer.Height, PreviewHeight);
        composer.Short(root, DngComposer.BitsPerSample, [.. Enumerable.Repeat((ushort)ByteBits, channels)]);
        composer.Short(root, DngComposer.Compression, compression);
        composer.Short(root, DngComposer.Photometric, photometric);
        composer.Short(root, DngComposer.SamplesPerPixel, channels);
        return composer;
    }

    /// <summary>Adds one JPEG strip or tile.</summary>
    /// <param name="composer">The file composer.</param>
    /// <param name="image">The JPEG bytes.</param>
    /// <param name="tiled">Whether to store it as a tile.</param>
    private static void AddSegment(DngComposer composer, byte[] image, bool tiled)
    {
        var blob = composer.AddBlob(image);
        if (tiled)
        {
            composer.Long(0, DngComposer.TileWidth, TileEdge);
            composer.Long(0, DngComposer.TileHeight, TileEdge);
            composer.Segments(0, DngComposer.TileOffsets, DngComposer.TileByteCounts, blob);
        }
        else
        {
            composer.Segments(0, DngComposer.StripOffsets, DngComposer.StripByteCounts, blob);
        }
    }

    /// <summary>Breaks the tables stream in the requested way.</summary>
    /// <param name="tables">The valid tables.</param>
    /// <param name="damage">The kind of damage.</param>
    /// <returns>The damaged tables.</returns>
    private static byte[] DamageTables(byte[] tables, JpegDamage damage)
    {
        switch (damage)
        {
            case JpegDamage.ShortTables:
            {
                return [MarkerPrefix, 0xD8, MarkerPrefix];
            }

            case JpegDamage.TablesNotJpeg:
            {
                return new byte[tables.Length];
            }

            case JpegDamage.TablesUnterminated:
            {
                var changed = tables.ToArray();
                changed[^1] = 0;
                return changed;
            }

            default:
            {
                return tables;
            }
        }
    }

    /// <summary>Encodes a gradient as a baseline JPEG.</summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="gray">Whether to write a one-component image.</param>
    /// <returns>The JPEG bytes.</returns>
    private static byte[] EncodeJpeg(int width, int height, bool gray)
    {
        var writer = new ArrayBufferWriter<byte>();
        if (gray)
        {
            var pixels = new byte[width * height];
            for (var index = 0; index < pixels.Length; index++)
            {
                pixels[index] = (byte)(index * 0x07);
            }

            JpegEncoder.EncodeGray(pixels, new(width, height), 0x5F, writer, CancellationToken.None);
        }
        else
        {
            var pixels = new byte[width * height * Pixel];
            for (var index = 0; index < pixels.Length; index++)
            {
                pixels[index] = (uint)index % Pixel == ColourSamples ? byte.MaxValue : (byte)(index * 0x0B);
            }

            JpegEncoder.Encode(pixels, new(width, height), writer, CancellationToken.None);
        }

        return writer.WrittenSpan.ToArray();
    }

    /// <summary>Moves the quantization tables and application segments of a JPEG into a separate tables stream.</summary>
    /// <param name="jpeg">The complete JPEG.</param>
    /// <returns>The tables stream and the abbreviated image stream.</returns>
    private static (byte[] Tables, byte[] Image) SplitTables(byte[] jpeg)
    {
        List<byte> tables = [MarkerPrefix, 0xD8];
        List<byte> image = [MarkerPrefix, 0xD8];
        var offset = MarkerLength;
        while (jpeg[offset + 1] != StartOfScan)
        {
            var length = (jpeg[offset + MarkerLength] << ByteBits) | jpeg[offset + MarkerLength + 1];
            var segment = jpeg.AsSpan(offset, length + MarkerLength).ToArray();
            (jpeg[offset + 1] is QuantizationTable or >= FirstApplication and < FirstApplication + 0x10 ? tables : image).AddRange(segment);
            offset += length + MarkerLength;
        }

        image.AddRange(jpeg.AsSpan(offset).ToArray());
        tables.AddRange([MarkerPrefix, 0xD9]);
        return ([.. tables], [.. image]);
    }
}
