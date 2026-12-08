// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks T.4 and T.6 framing, coding tags and polarity for embedded PDF fax streams.</summary>
public sealed class CcittPdfFaxEncoderTests
{
    /// <summary>The T.4 end-of-line code.</summary>
    private const string EndOfLine = "000000000001";

    /// <summary>The T.4 Huffman code for eight white samples.</summary>
    private const string EightWhite = "10011";

    /// <summary>The positive K used for alternating one- and two-dimensional rows.</summary>
    private const int Mixed = 2;

    /// <summary>The number of visible pixels in a complete byte.</summary>
    private const int BytePixels = 8;

    /// <summary>Checks the presence or absence of row alignment without EOL or RTC.</summary>
    /// <param name="aligned">Whether each encoded row begins on a byte boundary.</param>
    /// <param name="expected">The exact T.4 bytes, including final zero fill.</param>
    /// <param name="cancellationToken">Cancels coding.</param>
    /// <returns>The output assertion.</returns>
    [Test]
    [Arguments(false, "9CC0")]
    [Arguments(true, "9898")]
    public async Task EncodePdf_UnmarkedGroup3Rows_UsesOnlyRequestedFill(bool aligned, string expected, CancellationToken cancellationToken)
    {
        const int Height = 2;
        var options = new CcittPdfFaxOptions(new(BytePixels, Height), 0, false, aligned, false, false);
        var encoded = new ArrayBufferWriter<byte>();
        CcittFax.EncodePdf([byte.MaxValue, byte.MaxValue], options, encoded, cancellationToken);
        await Assert.That(Convert.ToHexString(encoded.WrittenSpan)).IsEqualTo(expected);
    }

    /// <summary>Checks that a missing destination is refused.</summary>
    /// <param name="cancellationToken">Cancels coding.</param>
    /// <returns>The argument assertion.</returns>
    [Test]
    public async Task EncodePdf_NullDestination_Throws(CancellationToken cancellationToken)
    {
        var options = new CcittPdfFaxOptions(new(BytePixels, 1), 0, false, false, false, false);
        await Assert.That(() => CcittFax.EncodePdf([byte.MaxValue], options, TestArguments.Null<IBufferWriter<byte>>(), cancellationToken)).Throws<ArgumentNullException>();
    }

    /// <summary>Checks that a stack-backed writer retains its committed bytes even if a later reservation fails.</summary>
    /// <param name="capacity">The number of output bytes the writer can accept.</param>
    /// <param name="expected">The fully or partially written output.</param>
    /// <param name="cancellationToken">Cancels coding.</param>
    /// <returns>The output assertion.</returns>
    [Test]
    [Arguments(1, "9C")]
    [Arguments(2, "9CC0")]
    public async Task EncodePdf_StackWriter_PreservesCommittedOutput(int capacity, string expected, CancellationToken cancellationToken)
    {
        const int Height = 2;
        var options = new CcittPdfFaxOptions(new(BytePixels, Height), 0, false, false, false, false);
        Span<byte> bytes = stackalloc byte[Height];
        var writer = new StackWriter(bytes[..capacity]);
        var rejected = false;
        try
        {
            CcittFax.EncodePdf([byte.MaxValue, byte.MaxValue], options, ref writer, cancellationToken);
        }
        catch (InvalidOperationException)
        {
            rejected = true;
        }

        var hex = Convert.ToHexString(bytes[..writer.Written]);
        await Assert.That(rejected).IsEqualTo(capacity == 1);
        await Assert.That(hex).IsEqualTo(expected);
    }

    /// <summary>Checks mixed mode tags, the zero vertical reference code, and all six tagged RTC markers.</summary>
    /// <param name="cancellationToken">Cancels coding.</param>
    /// <returns>The exact bit sequence assertion.</returns>
    [Test]
    public async Task EncodePdf_MixedGroup3_EmitsTagsAndReturnToControl(CancellationToken cancellationToken)
    {
        const int Height = 3;
        const int ReturnToControl = 6;
        const string OneDimensional = $"{EndOfLine}1{EightWhite}";
        const string TwoDimensional = $"{EndOfLine}01";
        const string Termination = $"{EndOfLine}1";
        var options = new CcittPdfFaxOptions(new(BytePixels, Height), Mixed, true, false, true, true);
        var encoded = new ArrayBufferWriter<byte>();
        CcittFax.EncodePdf([0, 0, 0], options, encoded, cancellationToken);
        var bits = $"{OneDimensional}{TwoDimensional}{OneDimensional}{string.Concat(Enumerable.Repeat(Termination, ReturnToControl))}";
        await Assert.That(encoded.WrittenSpan.SequenceEqual(Pack(bits))).IsTrue();
    }

    /// <summary>Checks fill before EOL to place the following row code at the next byte boundary.</summary>
    /// <param name="cancellationToken">Cancels coding.</param>
    /// <returns>The exact marker and fill assertion.</returns>
    [Test]
    public async Task EncodePdf_AlignedEndOfLine_PlacesTheRowCodeOnAByteBoundary(CancellationToken cancellationToken)
    {
        const int Height = 2;
        var options = new CcittPdfFaxOptions(new(BytePixels, Height), 0, true, true, false, true);
        var encoded = new ArrayBufferWriter<byte>();
        CcittFax.EncodePdf([0, 0], options, encoded, cancellationToken);
        var expected = Pack($"0000{EndOfLine}{EightWhite}0000000{EndOfLine}{EightWhite}");
        await Assert.That(encoded.WrittenSpan.SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Compares equivalent input polarities, both TIFF-style and PDF-style, on generated odd-width images.</summary>
    /// <param name="cancellationToken">Cancels generated cases and round trips.</param>
    [Test]
    public void EncodePdf_GeneratedRasters_MatchesBothPolaritiesAndStrictDecode(CancellationToken cancellationToken)
    {
        const int MaximumWidth = 257;
        const int MaximumRows = 21;
        const int MaximumEncodingScheme = 5;
        const int Cases = 160;
        Gen.Select(
                Gen.Int[1, MaximumWidth],
                Gen.Int[1, MaximumRows],
                Gen.Int[-1, MaximumEncodingScheme],
                Gen.Int,
                static (width, height, encodingScheme, seed) => new Sample(new(width, height), encodingScheme, seed))
            .Sample(sample => CheckSample(sample, cancellationToken), iter: Cases, threads: 1);
    }

    /// <summary>Compares two encodes and decodes their normalized black-one pixels.</summary>
    /// <param name="sample">The dimensions, K and sample seed.</param>
    /// <param name="cancellationToken">Cancels coding and reconstruction.</param>
    /// <returns>Whether both polarities and every visible pixel match.</returns>
    private static bool CheckSample(Sample sample, CancellationToken cancellationToken)
    {
        var (size, encodingScheme, seed) = sample;
        var options = new CcittPdfFaxOptions(size, encodingScheme, encodingScheme >= 0, false, true, true);
        var blackOne = new byte[options.PackedByteCount];
        new SeededRandom(seed).NextBytes(blackOne);
        var whiteOne = new byte[blackOne.Length];
        var stride = options.Layout.RowBytes;
        var tailMask = (byte)(byte.MaxValue << ((-size.Width) & (BytePixels - 1)));
        for (var index = 0; index < blackOne.Length; index++)
        {
            whiteOne[index] = (byte)~blackOne[index];
            if ((index + 1) % stride == 0)
            {
                blackOne[index] &= tailMask;
            }
        }

        var encoded = new ArrayBufferWriter<byte>();
        var inverted = new ArrayBufferWriter<byte>();
        CcittFax.EncodePdf(blackOne, options, encoded, cancellationToken);
        CcittFax.EncodePdf(whiteOne, options with { BlackIsOne = false }, inverted, cancellationToken);
        var decoded = new byte[blackOne.Length];
        var compression = encodingScheme switch
        {
            < 0 => CcittFaxCompression.Group4,
            0 => CcittFaxCompression.Group3OneDimensional,
            _ => CcittFaxCompression.Group3Mixed,
        };
        CcittFax.Decode(encoded.WrittenSpan, decoded, new(size, compression, false), cancellationToken);
        return encoded.WrittenSpan.SequenceEqual(inverted.WrittenSpan) && decoded.AsSpan().SequenceEqual(blackOne);
    }

    /// <summary>Packs the expected codewords and appends zeroes to the last byte.</summary>
    /// <param name="bits">The expected transmission order.</param>
    /// <returns>The complete expected bytes.</returns>
    private static byte[] Pack(string bits)
    {
        var bytes = new byte[((bits.Length - 1) / BytePixels) + 1];
        for (var index = 0; index < bits.Length; index++)
        {
            if (bits[index] == '1')
            {
                bytes[index / BytePixels] |= (byte)(1 << (BytePixels - 1 - (index % BytePixels)));
            }
        }

        return bytes;
    }

    /// <summary>A generated raster and coding scheme.</summary>
    /// <param name="Size">The visible dimensions.</param>
    /// <param name="EncodingScheme">The PDF coding scheme.</param>
    /// <param name="Seed">The deterministic sample seed.</param>
    private readonly record struct Sample(ImageSize Size, int EncodingScheme, int Seed);

    /// <summary>A writer that stores both its buffer and its cursor on the stack.</summary>
    /// <param name="buffer">The writable output window.</param>
    private ref struct StackWriter(Span<byte> buffer) : IBufferWriter<byte>
    {
        /// <summary>The available stack storage.</summary>
        private readonly Span<byte> _buffer = buffer;

        /// <summary>Gets the number of committed bytes.</summary>
        internal int Written { get; private set; }

        /// <inheritdoc/>
        void IBufferWriter<byte>.Advance(int count) => Written += count;

        /// <inheritdoc/>
        readonly Memory<byte> IBufferWriter<byte>.GetMemory(int sizeHint) => throw new NotSupportedException("The test buffer is on the stack.");

        /// <inheritdoc/>
        readonly Span<byte> IBufferWriter<byte>.GetSpan(int sizeHint) =>
            sizeHint <= _buffer.Length - Written ? _buffer[Written..] : throw new InvalidOperationException("The test buffer is full.");
    }
}
