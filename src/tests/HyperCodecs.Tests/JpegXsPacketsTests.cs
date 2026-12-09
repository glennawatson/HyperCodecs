// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.JpegXs;

namespace HyperCodecs.Tests;

/// <summary>Checks JPEG XS slice and precinct parsing against damaged streams.</summary>
public sealed class JpegXsPacketsTests
{
    /// <summary>The size of a destination buffer large enough for every small test picture.</summary>
    private const int OutputBytes = 4096;

    /// <summary>The width and height of the default picture.</summary>
    private const int DefaultWidth = 8;

    /// <summary>The raw packet flag.</summary>
    private const byte RawAllowed = 0x40;

    /// <summary>The offset from the first slice marker to its length.</summary>
    private const int SliceLengthDelta = 2;

    /// <summary>The offset from the first slice marker to its index.</summary>
    private const int SliceIndexDelta = 4;

    /// <summary>The offset from the first slice marker to the first precinct.</summary>
    private const int PrecinctDelta = 6;

    /// <summary>The number of rows sharing one slice.</summary>
    private const int TwoRows = 2;

    /// <summary>The precinct length that exceeds the allowed maximum.</summary>
    private const byte OversizedPrecinct = 0xFF;

    /// <summary>Rejects bytes after the end marker.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_BytesAfterEndMarker_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var source = JpegXsTestStream.Build(new());
        Array.Resize(ref source, source.Length + 1);
        await Assert.That(() => JpegXsImage.Decode(source, new byte[OutputBytes], cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a slice header with the wrong length or index.</summary>
    /// <param name="delta">The offset from the slice marker to the damaged byte.</param>
    /// <param name="value">The replacement byte.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(SliceLengthDelta + 1, 0x06)]
    [Arguments(SliceIndexDelta + 1, 0x01)]
    public async Task Decode_InvalidSliceHeader_ThrowsInvalidData(int delta, byte value, CancellationToken cancellationToken)
    {
        var source = JpegXsTestStream.Build(new());
        source[JpegXsHeader.Read(source, cancellationToken).SlicesOffset + delta] = value;
        await Assert.That(() => JpegXsImage.Decode(source, new byte[OutputBytes], cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a precinct that declares more than the maximum payload.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_OversizedPrecinct_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var source = JpegXsTestStream.Build(new());
        source[JpegXsHeader.Read(source, cancellationToken).SlicesOffset + PrecinctDelta] = OversizedPrecinct;
        await Assert.That(() => JpegXsImage.Decode(source, new byte[OutputBytes], cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects vertical prediction in the first precinct of a slice.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_PredictionInFirstPrecinct_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var source = JpegXsTestStream.Build(new() { PredictionPrecinct = 0 });
        await Assert.That(() => JpegXsImage.Decode(source, new byte[OutputBytes], cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Reports vertical prediction in a later precinct as unsupported.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_PredictionInLaterPrecinct_ThrowsNotSupported(CancellationToken cancellationToken)
    {
        var source = JpegXsTestStream.Build(new() { SliceHeight = TwoRows, PredictionPrecinct = 1 });
        await Assert.That(() => JpegXsImage.Decode(source, new byte[OutputBytes], cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Ignores the prediction bit when counts are coded raw.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_PredictionBitWithRawCounts_DecodesTheImage(CancellationToken cancellationToken)
    {
        var source = JpegXsTestStream.Build(new() { SliceHeight = TwoRows, PredictionPrecinct = 1, Raw = true, Flags = RawAllowed });
        var size = JpegXsImage.Decode(source, new byte[OutputBytes], cancellationToken);
        await Assert.That(size).IsEqualTo(new(DefaultWidth, DefaultWidth));
    }

    /// <summary>Rejects raw packets when the picture header does not allow them.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_RawPacketWithoutPermission_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var source = JpegXsTestStream.Build(new() { Raw = true });
        await Assert.That(() => JpegXsImage.Decode(source, new byte[OutputBytes], cancellationToken)).Throws<InvalidDataException>();
    }
}
