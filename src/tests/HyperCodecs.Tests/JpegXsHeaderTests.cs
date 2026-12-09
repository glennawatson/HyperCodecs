// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.JpegXs;

namespace HyperCodecs.Tests;

/// <summary>Checks the JPEG XS marker parser against damaged and unusual headers.</summary>
public sealed class JpegXsHeaderTests
{
    /// <summary>The size of the destination buffer, large enough for every test picture.</summary>
    private const int OutputBytes = 4096;

    /// <summary>The width of the default test picture.</summary>
    private const int DefaultWidth = 8;

    /// <summary>A weights table length that is not a whole number of pairs.</summary>
    private const int OddWeightBytes = 3;

    /// <summary>A weights table length of a whole number of pairs that does not match the bands.</summary>
    private const int ExtraWeightBytes = 4;

    /// <summary>The picture options shared by the damaged streams.</summary>
    private static readonly JpegXsTestOptions Plain = new();

    /// <summary>The marker of a comment segment.</summary>
    private static readonly byte[] CommentSegment = [0xFF, 0x15, 0x00, 0x04, 0x61, 0x62];

    /// <summary>A second component table.</summary>
    private static readonly byte[] DuplicateComponents = [0xFF, 0x13, 0x00, 0x04, 0x08, 0x11];

    /// <summary>A segment with a marker the format does not define here.</summary>
    private static readonly byte[] UnknownSegment = [0xFF, 0x30, 0x00, 0x02];

    /// <summary>A picture header marker where a table belongs.</summary>
    private static readonly byte[] RepeatedPicture = [0xFF, 0x12, 0x00, 0x02];

    /// <summary>A segment whose marker is below every table marker.</summary>
    private static readonly byte[] LowSegment = [0xFF, 0x00, 0x00, 0x02];

    /// <summary>A second weights table.</summary>
    private static readonly byte[] DuplicateWeights = [0xFF, 0x14, 0x00, 0x04, 0x00, 0x00];

    /// <summary>Supplies header edits that make a codestream invalid.</summary>
    /// <returns>The edits.</returns>
    public static IEnumerable<Func<JpegXsCorruption>> InvalidHeaders()
    {
        yield return static () => new("capabilities length below its own size", Plain, JpegXsTestStream.CapabilitiesLengthOffset, [0x00, 0x01]);
        yield return static () => new("capabilities length beyond the stream", Plain, JpegXsTestStream.CapabilitiesLengthOffset, [0xFF, 0xFF]);
        yield return static () => new("picture body one byte long", Plain, JpegXsTestStream.PictureLengthOffset, [0x00, 0x1B]);
        yield return static () => new("bit-plane count size changed", Plain, JpegXsTestStream.FractionalOffset, [0x05]);
        yield return static () => new("coefficient group size changed", Plain, JpegXsTestStream.CoefficientGroupOffset, [0x08]);
        yield return static () => new("significance group size changed", Plain, JpegXsTestStream.SignificanceGroupOffset, [0x04]);
        yield return static () => new("width zero", Plain, JpegXsTestStream.WidthOffset, [0x00, 0x00]);
        yield return static () => new("height zero", Plain, JpegXsTestStream.HeightOffset, [0x00, 0x00]);
        yield return static () => new("slice height zero", Plain, JpegXsTestStream.SliceHeightOffset, [0x00, 0x00]);
        yield return static () => new("no components", Plain, JpegXsTestStream.ComponentsOffset, [0x00]);
        yield return static () => new("nine components", Plain, JpegXsTestStream.ComponentsOffset, [0x09]);
        yield return static () => new("six horizontal levels", Plain, JpegXsTestStream.DecompositionOffset, [0x60]);
        yield return static () => new("three vertical levels", Plain, JpegXsTestStream.DecompositionOffset, [0x33]);
        yield return static () => new("more vertical than horizontal levels", Plain, JpegXsTestStream.DecompositionOffset, [0x01]);
        yield return static () => new("unknown component transform", Plain, JpegXsTestStream.TransformOffset, [0x02]);
        yield return static () => new("component table length mismatch", Plain, JpegXsTestStream.ComponentTableLengthOffset, [0x00, 0x06]);
        yield return static () => new("component precision below eight", Plain, JpegXsTestStream.ComponentPrecisionOffset, [0x07]);
        yield return static () => new("component precision above sixteen", Plain, JpegXsTestStream.ComponentPrecisionOffset, [0x11]);
        yield return static () => new("horizontal sampling zero", Plain, JpegXsTestStream.ComponentSamplingOffset, [0x01]);
        yield return static () => new("vertical sampling zero", Plain, JpegXsTestStream.ComponentSamplingOffset, [0x10]);
        yield return static () => new("second component table", Plain with { ExtraMarkers = DuplicateComponents }, 0, []);
        yield return static () => new("unknown picture table", Plain with { ExtraMarkers = UnknownSegment }, 0, []);
        yield return static () => new("picture marker repeated", Plain with { ExtraMarkers = RepeatedPicture }, 0, []);
        yield return static () => new("marker below the table range", Plain with { ExtraMarkers = LowSegment }, 0, []);
        yield return static () => new("second weights table", Plain with { ExtraMarkers = DuplicateWeights }, 0, []);
        yield return static () => new("empty weights table", Plain with { WeightBytes = 0 }, 0, []);
        yield return static () => new("odd weights table", Plain with { WeightBytes = OddWeightBytes }, 0, []);
        yield return static () => new("component table missing", Plain with { IncludeComponents = false }, 0, []);
        yield return static () => new("weights table missing", Plain with { IncludeWeights = false }, 0, []);
        yield return static () => new("weights table of the wrong size", Plain with { WeightBytes = ExtraWeightBytes }, 0, []);
    }

    /// <summary>Rejects headers that break the marker syntax.</summary>
    /// <param name="corruption">The damaged codestream.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [MethodDataSource(nameof(InvalidHeaders))]
    public async Task Read_InvalidHeader_ThrowsInvalidData(JpegXsCorruption corruption, CancellationToken cancellationToken)
    {
        var source = corruption.Apply();
        var output = new byte[OutputBytes];
        await Assert.That(() => JpegXsImage.Decode(source, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Accepts a comment segment before the first slice.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Read_CommentSegment_SkipsTheComment(CancellationToken cancellationToken)
    {
        var source = JpegXsTestStream.Build(new() { ExtraMarkers = CommentSegment });
        var layout = JpegXsHeader.Read(source, cancellationToken);
        await Assert.That(layout.Tables.HasOptionalCoding).IsFalse();
        await Assert.That(layout.Picture.Size.Width).IsEqualTo(DefaultWidth);
    }

    /// <summary>Flags the optional coding markers.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Read_NonlinearityMarker_FlagsOptionalCoding(CancellationToken cancellationToken)
    {
        var source = JpegXsTestStream.Build(new() { ExtraMarkers = [0xFF, 0x16, 0x00, 0x02] });
        var layout = JpegXsHeader.Read(source, cancellationToken);
        await Assert.That(layout.Tables.HasOptionalCoding).IsTrue();
    }

    /// <summary>Rejects a codestream that does not start with the JPEG XS marker.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Read_WrongStartMarker_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var source = JpegXsTestStream.Build(new());
        source[1] = 0x11;
        await Assert.That(() => JpegXsHeader.Read(source, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a codestream that ends inside a marker.</summary>
    /// <param name="length">The number of bytes kept.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(3)]
    [Arguments(5)]
    public async Task Read_TruncatedMarker_ThrowsInvalidData(int length, CancellationToken cancellationToken)
    {
        var source = JpegXsTestStream.Build(new());
        await Assert.That(() => JpegXsHeader.Read(source.AsSpan(0, length), cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Recognises only streams that start with the JPEG XS marker.</summary>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Matches_ShortOrForeignBytes_ReturnsFalse()
    {
        await Assert.That(JpegXsHeader.Matches([0xFF])).IsFalse();
        await Assert.That(JpegXsHeader.Matches([0xFF, 0xD8])).IsFalse();
        await Assert.That(JpegXsHeader.Matches([0xFF, 0x10])).IsTrue();
    }
}
