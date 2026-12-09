// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Webp;
using HyperCodecs.Video.Vp8;

namespace HyperCodecs.Tests;

/// <summary>Checks how VP8 segment features combine with the frame quantizer and filter level.</summary>
public sealed class Vp8SegmentationTests
{
    /// <summary>The size of the buffer for the coded flags.</summary>
    private const int Capacity = 64;

    /// <summary>The segment that carries a feature value.</summary>
    private const int FeatureSegment = 1;

    /// <summary>The frame level the segment feature is combined with.</summary>
    private const int FrameLevel = 40;

    /// <summary>The feature value of the segment.</summary>
    private const int Feature = 5;

    /// <summary>The width of a quantizer feature.</summary>
    private const int QuantizerBits = 7;

    /// <summary>The width of a filter feature.</summary>
    private const int FilterBits = 6;

    /// <summary>Checks that an absolute feature replaces the frame level and a delta feature is added to it.</summary>
    /// <param name="absolute">Whether the feature is absolute.</param>
    /// <param name="expected">The expected resolved level.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true, Feature)]
    [Arguments(false, FrameLevel + Feature)]
    public async Task Quantizer_EnabledSegment_AppliesTheFeature(bool absolute, int expected) => await Assert.That(ResolveQuantizer(absolute, enabled: true)).IsEqualTo(expected);

    /// <summary>Checks that segmentation that is off leaves the frame level alone.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Quantizer_DisabledSegmentation_KeepsTheFrameLevel() => await Assert.That(ResolveQuantizer(absolute: false, enabled: false)).IsEqualTo(FrameLevel);

    /// <summary>Writes the segment header, reads it back and resolves the quantizer of the feature segment.</summary>
    /// <param name="absolute">Whether the feature is absolute.</param>
    /// <param name="enabled">Whether segmentation is enabled.</param>
    /// <returns>The resolved quantizer.</returns>
    private static int ResolveQuantizer(bool absolute, bool enabled)
    {
        var buffer = new byte[Capacity];
        var writer = new Vp8BoolWriter(buffer);
        writer.Flag(enabled);
        if (enabled)
        {
            writer.Flag(false);
            writer.Flag(true);
            writer.Flag(absolute);
            WriteFeatures(ref writer, QuantizerBits);
            WriteFeatures(ref writer, FilterBits);
        }

        _ = writer.Finish();
        var reader = new Vp8Boolean(buffer);
        var segmentation = new Vp8Segmentation(1);
        segmentation.Read(ref reader);
        return segmentation.Quantizer(FeatureSegment, FrameLevel);
    }

    /// <summary>Writes four optional signed features where only the feature segment has a value.</summary>
    /// <param name="writer">The boolean writer.</param>
    /// <param name="bits">The width of each magnitude.</param>
    private static void WriteFeatures(scoped ref Vp8BoolWriter writer, int bits)
    {
        for (var segment = 0; segment < Vp8Segmentation.Count; segment++)
        {
            var present = segment == FeatureSegment;
            writer.Flag(present);
            if (!present)
            {
                continue;
            }

            writer.Literal(Feature, bits);
            writer.Flag(false);
        }
    }
}
