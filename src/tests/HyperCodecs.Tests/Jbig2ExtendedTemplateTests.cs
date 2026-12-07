// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jbig2;

namespace HyperCodecs.Tests;

/// <summary>Exercises the twelve adaptive pixels of T.88 Figure 3(b).</summary>
public sealed class Jbig2ExtendedTemplateTests
{
    /// <summary>Checks the standalone flag and the embedded raster with bounded and streaming regions.</summary>
    /// <param name="streaming">Whether the region ends with a marker and a row count.</param>
    /// <param name="prediction">Whether identical rows use typical prediction.</param>
    /// <param name="token">Cancels fixture generation and decoding.</param>
    /// <returns>The dimension and raster assertions.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task Decode_ExtendedTemplate_MatchesThePackedReference(bool streaming, bool prediction, CancellationToken token)
    {
        const int Width = 59;
        const int Height = 103;
        var size = new ImageSize(Width, Height);
        var input = Jbig2ExtendedTemplateInput.Build(size, prediction, streaming, token);
        await Assert.That(Jbig2Images.GetSize(input.Source, 1, token)).IsEqualTo(size);
        await Assert.That(DecodeMatches(input, size, token)).IsTrue();
    }

    /// <summary>Rejects future pixels in the additional adaptive coordinates before decoding any pixel.</summary>
    /// <param name="token">Cancels fixture generation and decoding.</param>
    /// <returns>The invalid-coordinate assertion.</returns>
    [Test]
    public async Task Decode_ExtendedAdaptivePositionInFuture_RejectsTheRegion(CancellationToken token)
    {
        const int Width = 13;
        const int Height = 7;
        const int TwelfthY = 23;
        var size = new ImageSize(Width, Height);
        var input = Jbig2ExtendedTemplateInput.Build(size, false, false, token);
        input.Source[Jbig2ExtendedTemplateInput.GenericFlagsOffset + 1 + TwelfthY] = 1;
        await Assert.That(() => DecodeMatches(input, size, token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects an embedded generic region truncated inside its twelfth adaptive coordinate.</summary>
    /// <param name="token">Cancels fixture generation and decoding.</param>
    /// <returns>The truncated-coordinate assertion.</returns>
    [Test]
    public async Task Decode_ExtendedAdaptiveHeaderIsShort_RejectsTheRegion(CancellationToken token)
    {
        const int Header = Jbig2ExtendedTemplateInput.FileHeader;
        const int FirstAdaptive = Jbig2ExtendedTemplateInput.GenericFlagsOffset + 1;
        const int ShortLength = 23;
        const int RegionLength = SegmentPayloads.GenericHeaderLength + ShortLength;
        const int End = FirstAdaptive + ShortLength;
        var size = new ImageSize(1, 1);
        var input = Jbig2ExtendedTemplateInput.Build(size, false, false, token);
        BinaryPrimitives.WriteUInt32BigEndian(input.Source.AsSpan(FirstAdaptive - SegmentPayloads.GenericHeaderLength - sizeof(uint)), RegionLength);
        var destination = new byte[input.Expected.Length];
        await Assert.That(() => Jbig2Images.DecodeEmbeddedBilevel(input.Source.AsSpan(Header, End - Header), [], size, destination, token)).Throws<InvalidDataException>();
    }

    /// <summary>Checks small rasters across byte boundaries with varying framing and row prediction.</summary>
    /// <param name="token">Cancels fixture generation and decoding.</param>
    [Test]
    public void Decode_GeneratedExtendedTemplateRasters_MatchThePackedReference(CancellationToken token)
    {
        const int MaximumWidth = 53;
        const int MaximumHeight = 22;
        const int Cases = 70;
        var sizes = Gen.Select(Gen.Int[1, MaximumWidth], Gen.Int[1, MaximumHeight], static (width, height) => new ImageSize(width, height));
        Gen.Select(sizes, Gen.Bool, Gen.Bool, static (size, predict, streaming) => new Sample(size, predict, streaming))
            .Sample(sample => DecodeMatches(Jbig2ExtendedTemplateInput.Build(sample.Size, sample.Predict, sample.Streaming, token), sample.Size, token), iter: Cases, threads: 1);
    }

    /// <summary>Decodes the media framing used by PDF and compares all reconstructed samples.</summary>
    /// <param name="input">The synthetic file and scalar reference.</param>
    /// <param name="size">The requested packed dimensions.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>Whether all visible pixels and padding bits match.</returns>
    private static bool DecodeMatches(Jbig2ExtendedTemplateFixture input, ImageSize size, CancellationToken token)
    {
        var destination = new byte[input.Expected.Length];
        var embedded = input.Source.AsSpan(Jbig2ExtendedTemplateInput.FileHeader);
        Jbig2Images.DecodeEmbeddedBilevel(embedded, [], size, destination, token);
        return destination.AsSpan().SequenceEqual(input.Expected);
    }

    /// <summary>The parameters of a small extended generic test image.</summary>
    /// <param name="Size">The visible dimensions.</param>
    /// <param name="Predict">Whether designated rows are predicted from their predecessors.</param>
    /// <param name="Streaming">Whether the region is terminated by a marker and a row count.</param>
    private readonly record struct Sample(ImageSize Size, bool Predict, bool Streaming);
}
