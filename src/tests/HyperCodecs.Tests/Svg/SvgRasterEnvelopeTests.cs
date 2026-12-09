// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Text;
using HyperCodecs.Images;
using HyperCodecs.Images.Svg;

namespace HyperCodecs.Tests.Svg;

/// <summary>Checks the standalone image envelope.</summary>
public sealed class SvgRasterEnvelopeTests
{
    /// <summary>The size used for the envelope tests.</summary>
    private static readonly ImageSize Size = new(2, 3);

    /// <summary>Finds the payload only in the exact envelope for the size.</summary>
    /// <param name="kind">Which damage to apply to the envelope.</param>
    /// <param name="expectedLength">The expected payload length.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("none", 4)]
    [Arguments("prefix", 0)]
    [Arguments("suffix", 0)]
    [Arguments("size", 0)]
    [Arguments("short", 0)]
    public async Task Payload_Envelope_ReturnsThePayloadOnlyWhenExact(string kind, int expectedLength) =>
        await Assert.That(PayloadLength(kind)).IsEqualTo(expectedLength);

    /// <summary>Refuses a dimension that does not fit the text buffer.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WriteHeader_NegativeDimension_ThrowsInvalidOperation() =>
        await Assert.That(static () => SvgRasterEnvelope.WriteHeader(new byte[SvgRasterEnvelope.MaximumHeaderBytes], new(int.MinValue, 1))).Throws<InvalidOperationException>();

    /// <summary>Builds an envelope, damages it as asked and measures the payload.</summary>
    /// <param name="kind">The damage to apply.</param>
    /// <returns>The payload length.</returns>
    private static int PayloadLength(string kind)
    {
        var header = new byte[SvgRasterEnvelope.MaximumHeaderBytes];
        var length = SvgRasterEnvelope.WriteHeader(header, kind == "size" ? new(0x09, 0x09) : Size);
        var payload = kind == "short" ? string.Empty : "QUJD";
        var close = kind == "suffix" ? "x" : "\"/></svg>";
        var margin = kind == "prefix" ? " " : string.Empty;
        var text = $"{margin}{Encoding.ASCII.GetString(header, 0, length)}{payload}{close}";

        return SvgRasterEnvelope.Payload(Encoding.ASCII.GetBytes(text), Size).Length;
    }
}
