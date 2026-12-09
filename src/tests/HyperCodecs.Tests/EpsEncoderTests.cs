// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Globalization;
using System.Text;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Eps;

namespace HyperCodecs.Tests;

/// <summary>Checks EPS document structure and RGB sample order without running PostScript.</summary>
public sealed class EpsEncoderTests
{
    /// <summary>The width and height of the exact-byte case.</summary>
    private const int ExactSide = 2;

    /// <summary>The maximum DSC line length, excluding its terminator.</summary>
    private const int MaximumDocumentStructuringConventionsLineLength = 255;

    /// <summary>The largest generated dimension, long enough to require multiple hex lines.</summary>
    private const int MaximumFuzzDimension = 67;

    /// <summary>The number of shrinkable generated images.</summary>
    private const int FuzzCases = 128;

    /// <summary>The largest span that the header may ask for.</summary>
    private const int HeaderCapacity = 512;

    /// <summary>The required prefix before the data line count.</summary>
    private const string DataPrefix = "%%BeginData: ";

    /// <summary>The required unit and data representation after the line count.</summary>
    private const string DataSuffix = " Hex Lines";

    /// <summary>Gets a complete Level 2 reference document for a two-by-two RGB raster.</summary>
    private static ReadOnlySpan<byte> GoldenEps =>
        """
        %!PS-Adobe-3.0 EPSF-3.0
        %%BoundingBox: 0 0 2 2
        %%Pages: 1
        %%LanguageLevel: 2
        %%DocumentData: Clean7Bit
        %%EndComments
        %%Page: 1 1
        gsave
        /DeviceRGB setcolorspace
        <<
          /ImageType 1
          /Width 2
          /Height 2
          /BitsPerComponent 8
          /Decode [0 1 0 1 0 1]
          /ImageMatrix [1 0 0 -1 0 2]
          /DataSource currentfile /ASCIIHexDecode filter
        >>
        dup /DataSource get exch
        %%BeginData: 3 Hex Lines
        { image flushfile } exec
        112233AABBCC0102038899AA
        >
        %%EndData
        grestore
        showpage
        %%Trailer
        %%EOF

        """u8;

    /// <summary>Verifies the complete file with non-symmetric rows and mixed alpha.</summary>
    /// <param name="cancellationToken">Cancels EPS encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_MixedAlphaAndTwoRows_WritesExactEps(CancellationToken cancellationToken)
    {
        var pixels = Convert.FromHexString("11223300AABBCC01010203808899AAFF");
        var destination = new ArrayBufferWriter<byte>();

        EpsEncoder.Encode(pixels, new(ExactSide, ExactSide), destination, cancellationToken);

        await Assert.That(destination.WrittenSpan.SequenceEqual(GoldenEps)).IsTrue();
    }

    /// <summary>Verifies that a cancelled operation does not start writing a document.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_PreCancelled_LeavesWriterUnchanged()
    {
        var pixels = new byte[ImageSize.PixelBytes];
        var destination = new ArrayBufferWriter<byte>();
        var token = new CancellationToken(canceled: true);

        await Assert.That(() => EpsEncoder.Encode(pixels, new(1, 1), destination, token)).Throws<OperationCanceledException>();
        await Assert.That(destination.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Refuses a writer that cannot hold the header, wherever the text runs out.</summary>
    /// <param name="cancellationToken">Cancels EPS encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_HeaderDoesNotFit_ThrowsInvalidOperation(CancellationToken cancellationToken)
    {
        var pixels = new byte[ImageSize.PixelBytes];
        var refused = 0;
        for (var capacity = 0; capacity <= HeaderCapacity; capacity++)
        {
            var destination = new LimitedWriter(capacity, HeaderCapacity);
            try
            {
                EpsEncoder.Encode(pixels, new(1, 1), destination, cancellationToken);
            }
            catch (InvalidOperationException)
            {
                refused++;
            }
        }

        await Assert.That(refused).IsGreaterThan(HeaderCapacity / ExactSide);
        await Assert.That(refused).IsLessThan(HeaderCapacity);
    }

    /// <summary>Refuses a writer that cannot hold a line of sample digits.</summary>
    /// <param name="cancellationToken">Cancels EPS encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_LineDoesNotFit_ThrowsInvalidOperation(CancellationToken cancellationToken)
    {
        var pixels = new byte[ImageSize.PixelBytes];
        var destination = new LimitedWriter(HeaderCapacity, 0);

        await Assert.That(() => EpsEncoder.Encode(pixels, new(1, 1), destination, cancellationToken)).Throws<InvalidOperationException>();
    }

    /// <summary>Checks DSC counts, line lengths, dimensions and preserved RGB samples for generated images.</summary>
    /// <param name="cancellationToken">Cancels the sample encoding and metadata validation.</param>
    [Test]
    public void Encode_GeneratedPixels_PreservesRedGreenBlueAndCountsAsciiHex(CancellationToken cancellationToken)
    {
        var sizes = Gen.Select(Gen.Int[1, MaximumFuzzDimension], Gen.Int[1, MaximumFuzzDimension], static (width, height) => new ImageSize(width, height));
        var images = Gen.SelectMany(sizes, static size => Gen.Byte.Array[size.RedGreenBlueAlphaByteCount], static (size, pixels) => new SampleImage(size, pixels));

        images.Sample(image => WritesCompleteImage(image, cancellationToken), iter: FuzzCases, threads: 1);
    }

    /// <summary>Checks the generated data section with an independent line count and hexadecimal reader.</summary>
    /// <param name="image">The input size and pixel bytes.</param>
    /// <param name="cancellationToken">Cancels encoding and bounding-box parsing.</param>
    /// <returns>Whether the complete document preserves the required image data.</returns>
    private static bool WritesCompleteImage(SampleImage image, CancellationToken cancellationToken)
    {
        var destination = new ArrayBufferWriter<byte>();
        EpsEncoder.Encode(image.Pixels, image.Size, destination, cancellationToken);
        var bounds = EpsImages.GetBoundingBox(destination.WrittenSpan, cancellationToken);
        var expected = new EpsBounds(0, 0, image.Size.Width, image.Size.Height);
        return bounds == expected && HasExactSampleData(destination.WrittenSpan, image.Pixels);
    }

    /// <summary>Extracts only the counted hexadecimal data lines and compares their decoded colour samples.</summary>
    /// <param name="document">The encoded EPS bytes.</param>
    /// <param name="source">The original RGBA8 pixel bytes.</param>
    /// <returns>Whether the count, delimiters and all RGB samples agree.</returns>
    private static bool HasExactSampleData(ReadOnlySpan<byte> document, ReadOnlySpan<byte> source)
    {
        const int FixedLines = 2;
        var lines = Encoding.ASCII.GetString(document).Split('\n');
        var begin = Array.FindIndex(lines, static line => line.StartsWith(DataPrefix, StringComparison.Ordinal));
        var end = Array.IndexOf(lines, "%%EndData");
        var count = end - begin - 1;
        if (begin < 0 || count <= FixedLines || !HasLineCount(lines[begin], count) || lines[end - 1] != ">")
        {
            return false;
        }

        foreach (var line in lines)
        {
            if (line.Length > MaximumDocumentStructuringConventionsLineLength)
            {
                return false;
            }
        }

        var sampleLines = lines.AsSpan(begin + FixedLines, count - FixedLines);
        var redGreenBlue = Convert.FromHexString(string.Concat(sampleLines));
        return MatchesRedGreenBlue(source, redGreenBlue);
    }

    /// <summary>Checks the DSC header number independently of the encoder's wrapping formula.</summary>
    /// <param name="header">The BeginData comment including its count and unit.</param>
    /// <param name="expectedCount">The number of lines between the two marker comments.</param>
    /// <returns>Whether the file declares the actual line count and representation.</returns>
    private static bool HasLineCount(string header, int expectedCount)
    {
        var value = header.AsSpan(DataPrefix.Length);
        return value.EndsWith(DataSuffix, StringComparison.Ordinal)
            && int.TryParse(value[..^DataSuffix.Length], NumberStyles.None, CultureInfo.InvariantCulture, out var count)
            && count == expectedCount;
    }

    /// <summary>Checks sample order and ignores the source alpha byte.</summary>
    /// <param name="redGreenBlueAlpha">The unmodified source bytes.</param>
    /// <param name="redGreenBlue">The bytes recovered from the EPS hexadecimal data.</param>
    /// <returns>Whether the primary channels have the same values and order.</returns>
    private static bool MatchesRedGreenBlue(ReadOnlySpan<byte> redGreenBlueAlpha, ReadOnlySpan<byte> redGreenBlue)
    {
        const int Channels = ImageSize.PixelBytes - 1;
        if (redGreenBlue.Length != (redGreenBlueAlpha.Length / ImageSize.PixelBytes) * Channels)
        {
            return false;
        }

        for (var index = 0; index < redGreenBlue.Length; index += Channels)
        {
            var sourceOffset = (index / Channels) * ImageSize.PixelBytes;
            if (!redGreenBlueAlpha.Slice(sourceOffset, Channels).SequenceEqual(redGreenBlue.Slice(index, Channels)))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>A writer whose spans are shorter than the size that the caller asks for.</summary>
    /// <param name="headerCapacity">The length of the first span.</param>
    /// <param name="lineCapacity">The length of every later span.</param>
    private sealed class LimitedWriter(int headerCapacity, int lineCapacity) : IBufferWriter<byte>
    {
        /// <summary>The backing bytes.</summary>
        private readonly byte[] _buffer = new byte[Math.Max(headerCapacity, HeaderCapacity)];

        /// <summary>Whether the first span was handed out, as zero or one.</summary>
        private int _headerGiven;

        /// <inheritdoc/>
        public void Advance(int count)
        {
        }

        /// <inheritdoc/>
        public Memory<byte> GetMemory(int sizeHint = 0) => _buffer.AsMemory(0, NextCapacity());

        /// <inheritdoc/>
        public Span<byte> GetSpan(int sizeHint = 0) => _buffer.AsSpan(0, NextCapacity());

        /// <summary>Chooses the length of the next span.</summary>
        /// <returns>The span length.</returns>
        private int NextCapacity() => Interlocked.Exchange(ref _headerGiven, 1) == 0 ? headerCapacity : lineCapacity;
    }

    /// <summary>A shrinkable raster input for the EPS writer.</summary>
    /// <param name="Size">The generated raster dimensions.</param>
    /// <param name="Pixels">The generated packed RGBA8 pixels.</param>
    private sealed record SampleImage(ImageSize Size, byte[] Pixels);
}
