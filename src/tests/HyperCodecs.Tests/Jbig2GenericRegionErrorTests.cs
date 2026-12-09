// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.Jbig2;

namespace HyperCodecs.Tests;

/// <summary>Checks generic region header validation and doubly modified read errors.</summary>
public sealed class Jbig2GenericRegionErrorTests
{
    /// <summary>The width and height of the test page.</summary>
    private const int Side = 8;

    /// <summary>The generic flag byte that selects doubly modified read.</summary>
    private const byte ModifiedModifiedRead = 0x01;

    /// <summary>The generic flag byte that selects doubly modified read with a template.</summary>
    private const byte ModifiedModifiedReadTemplate = 0x03;

    /// <summary>The generic flag byte with a reserved bit.</summary>
    private const byte ReservedFlag = 0x20;

    /// <summary>The combination operator beyond the replace operator.</summary>
    private const byte BeyondReplace = 5;

    /// <summary>The combination operator that the test page does not allow.</summary>
    private const byte NotAllowed = 1;

    /// <summary>The bytes of a header that stops inside the region information.</summary>
    private const int ShortHeader = 10;

    /// <summary>Gets payload bytes that contain no termination marker.</summary>
    private static ReadOnlySpan<byte> NoMarkerBytes => [0x55, 0x55, 0x55, 0x55, 0x55, 0x55, 0x55, 0x55];

    /// <summary>Rejects region payloads that are cut, empty or use an operator the page forbids.</summary>
    /// <param name="scenario">The invalid payload.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the stream is rejected.</returns>
    [Test]
    [Arguments(Jbig2GenericScenario.ShortHeader)]
    [Arguments(Jbig2GenericScenario.ZeroWidth)]
    [Arguments(Jbig2GenericScenario.ZeroHeight)]
    [Arguments(Jbig2GenericScenario.OperatorBeyondReplace)]
    [Arguments(Jbig2GenericScenario.OperatorNotAllowed)]
    [Arguments(Jbig2GenericScenario.ModifiedModifiedReadTemplate)]
    [Arguments(Jbig2GenericScenario.UnknownLengthWithoutTrailer)]
    public async Task Decode_InvalidRegion_ThrowsInvalidData(Jbig2GenericScenario scenario, CancellationToken cancellationToken)
    {
        var source = Build(scenario);
        var destination = new byte[Side * Side * ImageSize.PixelBytes];
        await Assert.That(() => Jbig2Images.DecodeEmbedded(source, Jbig2TestStream.FirstPage, destination, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a region with reserved flag bits.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after the stream is rejected.</returns>
    [Test]
    public async Task Decode_ReservedFlags_ThrowsNotSupported(CancellationToken cancellationToken)
    {
        var source = Build(Jbig2GenericScenario.ReservedFlags);
        var destination = new byte[Side * Side * ImageSize.PixelBytes];
        await Assert.That(() => Jbig2Images.DecodeEmbedded(source, Jbig2TestStream.FirstPage, destination, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Builds the stream of one scenario.</summary>
    /// <param name="scenario">The layout.</param>
    /// <returns>The stream.</returns>
    private static byte[] Build(Jbig2GenericScenario scenario)
    {
        var page = Jbig2TestStream.Segment(
            Jbig2TestStream.FirstSegment,
            SegmentPayloads.PageInformation,
            Jbig2TestStream.FirstPage,
            Jbig2TestStream.PageInformation(Side, Side, 0, 0));
        var data = scenario switch
        {
            Jbig2GenericScenario.ShortHeader => new byte[ShortHeader],
            Jbig2GenericScenario.ZeroWidth => Jbig2TestStream.GenericRegion(0, Side, 0, 0, 0),
            Jbig2GenericScenario.ZeroHeight => Jbig2TestStream.GenericRegion(Side, 0, 0, 0, 0),
            Jbig2GenericScenario.OperatorBeyondReplace => Jbig2TestStream.GenericRegion(Side, Side, 0, 0, BeyondReplace),
            Jbig2GenericScenario.OperatorNotAllowed => Jbig2TestStream.GenericRegion(Side, Side, 0, 0, NotAllowed),
            Jbig2GenericScenario.ModifiedModifiedReadTemplate => WithFlags(ModifiedModifiedReadTemplate),
            Jbig2GenericScenario.ReservedFlags => WithFlags(ReservedFlag),
            _ => [.. Jbig2TestStream.Region(Side, Side, 0, 0, 0), ModifiedModifiedRead, .. NoMarkerBytes],
        };
        var length = scenario == Jbig2GenericScenario.UnknownLengthWithoutTrailer ? SegmentPayloads.UnknownLength : (uint)data.Length;
        var region = Jbig2TestStream.Segment(Jbig2TestStream.SecondSegment, SegmentPayloads.ImmediateGeneric, Jbig2TestStream.FirstPage, data);
        if (scenario == Jbig2GenericScenario.UnknownLengthWithoutTrailer)
        {
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(region.AsSpan(region.Length - data.Length - sizeof(uint)), length);
        }

        return Jbig2TestStream.Join(page, region);
    }

    /// <summary>Builds a generic region payload with the given encoding flags.</summary>
    /// <param name="flags">The flag byte.</param>
    /// <returns>The payload.</returns>
    private static byte[] WithFlags(byte flags)
    {
        var data = Jbig2TestStream.GenericRegion(Side, Side, 0, 0, 0);
        data[SegmentPayloads.GenericFlagsOffset] = flags;
        return data;
    }
}
