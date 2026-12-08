// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks COC, QCC and RGN markers when a codestream has more components than the inline tables hold.</summary>
public sealed class Jpeg2000ExtendedComponentTests
{
    /// <summary>The number of components in the generated codestreams.</summary>
    private const int ComponentCount = Jpeg2000Header.MaximumNativeComponents + 1;

    /// <summary>The COC marker code.</summary>
    private const ushort ComponentCoding = 0xFF53;

    /// <summary>The QCC marker code.</summary>
    private const ushort ComponentQuantization = 0xFF5D;

    /// <summary>The RGN marker code.</summary>
    private const ushort RegionOfInterest = 0xFF5E;

    /// <summary>The COD marker code.</summary>
    private const ushort CodingStyle = 0xFF52;

    /// <summary>The component that sits past the inline table capacity.</summary>
    private const byte LastComponent = ComponentCount - 1;

    /// <summary>A component inside the inline table capacity.</summary>
    private const byte FirstComponent = Jpeg2000Header.MaximumNativeComponents - 1;

    /// <summary>The first component after the first.</summary>
    private const byte SecondComponent = FirstComponent - 1;

    /// <summary>A region of interest shift.</summary>
    private const byte Shift = 0x03;

    /// <summary>The marker code bytes.</summary>
    private const int MarkerBytes = 2;

    /// <summary>The number of bytes before the wavelet fields in a COD payload.</summary>
    private const int CodingPrefix = 0x05;

    /// <summary>Gets the COD marker bytes.</summary>
    private static ReadOnlySpan<byte> CodingMarker => [0xFF, 0x52];

    /// <summary>Gets the QCD marker bytes.</summary>
    private static ReadOnlySpan<byte> QuantizationMarker => [0xFF, 0x5C];

    /// <summary>Decodes a stream whose last component has its own coding, quantization and region markers.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodePlanar_ComponentMarkersPastTheInlineTables_Decode(CancellationToken token)
    {
        var raw = Raw(token);
        var main = Jpeg2000HeaderInput.AddMain(raw, ComponentQuantization, Quantization(raw, LastComponent));
        main = Jpeg2000HeaderInput.AddMain(main, ComponentCoding, Coding(raw, LastComponent));
        main = Jpeg2000HeaderInput.AddMain(main, RegionOfInterest, LastComponent, 0, Shift);
        var tile = Jpeg2000HeaderInput.AddTile(main, ComponentQuantization, Quantization(raw, SecondComponent));
        tile = Jpeg2000HeaderInput.AddTile(tile, ComponentCoding, Coding(raw, SecondComponent));
        tile = Jpeg2000HeaderInput.AddTile(tile, RegionOfInterest, SecondComponent, 0, Shift);
        var decoded = new int[ComponentCount];

        var information = Jpeg2000Decoder.DecodeComponents(tile, decoded, token);

        await Assert.That(information.Components).IsEqualTo(ComponentCount);
    }

    /// <summary>Rejects a second marker for the same component beyond the inline tables.</summary>
    /// <param name="marker">The marker code.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(ComponentQuantization)]
    [Arguments(ComponentCoding)]
    [Arguments(RegionOfInterest)]
    public async Task DecodePlanar_RepeatedComponentMarker_Throws(ushort marker, CancellationToken token)
    {
        var raw = Raw(token);
        var body = Body(raw, marker);
        var stream = Jpeg2000HeaderInput.AddMain(Jpeg2000HeaderInput.AddMain(raw, marker, body), marker, body);

        await Assert.That(() => Decode(stream, token)).Throws<InvalidDataException>();
    }

    /// <summary>Encodes zero-valued signed components.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The codestream.</returns>
    private static byte[] Raw(CancellationToken token) =>
        Jpeg2000DecorrelationInput.EncodeSigned(new int[ComponentCount], new(1, 1), new(1, 1), ComponentCount, token);

    /// <summary>Decodes the planar samples of a stream.</summary>
    /// <param name="stream">The codestream.</param>
    /// <param name="token">Cancels decoding.</param>
    private static void Decode(byte[] stream, CancellationToken token)
    {
        var decoded = new int[ComponentCount];
        _ = Jpeg2000Decoder.DecodeComponents(stream, decoded, token);
    }

    /// <summary>Builds a marker body for a component past the inline tables.</summary>
    /// <param name="raw">The original codestream.</param>
    /// <param name="marker">The marker code.</param>
    /// <returns>The marker payload.</returns>
    private static byte[] Body(byte[] raw, ushort marker) => marker switch
    {
        ComponentQuantization => Quantization(raw, LastComponent),
        ComponentCoding => Coding(raw, LastComponent),
        _ => [LastComponent, 0, Shift],
    };

    /// <summary>Builds a QCC payload that repeats the default quantization.</summary>
    /// <param name="raw">The original codestream.</param>
    /// <param name="component">The component the marker selects.</param>
    /// <returns>The marker payload.</returns>
    private static byte[] Quantization(byte[] raw, byte component)
    {
        var start = raw.AsSpan().IndexOf(QuantizationMarker);
        var length = BinaryPrimitives.ReadUInt16BigEndian(raw.AsSpan(start + MarkerBytes));
        return [component, .. raw.AsSpan(start + MarkerBytes + sizeof(ushort), length - sizeof(ushort))];
    }

    /// <summary>Builds a COC payload that repeats the default coding style.</summary>
    /// <param name="raw">The original codestream.</param>
    /// <param name="component">The component the marker selects.</param>
    /// <returns>The marker payload.</returns>
    private static byte[] Coding(byte[] raw, byte component)
    {
        var start = raw.AsSpan().IndexOf(CodingMarker);
        var length = BinaryPrimitives.ReadUInt16BigEndian(raw.AsSpan(start + MarkerBytes));
        var payload = raw.AsSpan(start + MarkerBytes + sizeof(ushort), length - sizeof(ushort));
        return [component, (byte)(payload[0] & 1), .. payload[CodingPrefix..]];
    }
}
