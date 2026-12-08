// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks the floating markers and terminators of a JBIG1 stream.</summary>
public sealed class JbigMarkersTests
{
    /// <summary>The length of the fixed header.</summary>
    private const int HeaderBytes = 20;

    /// <summary>The option that allows a new image height marker.</summary>
    private const byte VariableLength = 0x20;

    /// <summary>The option that turns on typical prediction.</summary>
    private const byte Typical = 0x08;

    /// <summary>The longest comment length that the tests declare.</summary>
    private const byte LongComment = 0xff;

    /// <summary>Checks that a marker that adds nothing to the stream is refused.</summary>
    /// <param name="height">The new height, as the last byte of its marker.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments((byte)0)]
    [Arguments((byte)2)]
    public async Task GetSize_NewLengthZeroOrLargerThanDeclared_ThrowsInvalidData(byte height, CancellationToken cancellationToken)
    {
        var encoded = Make(VariableLength, [0xff, 0x05, 0, 0, 0, height]);
        await Assert.That(() => JbigImages.GetSize(encoded, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that only one new height marker is allowed.</summary>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetSize_NewLengthTwice_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var encoded = Make(VariableLength, [0xff, 0x05, 0, 0, 0, 1, 0xff, 0x05, 0, 0, 0, 1]);
        await Assert.That(() => JbigImages.GetSize(encoded, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that stuffed escapes and stripe terminators inside a variable-length image keep its declared height.</summary>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetSize_StuffingAndTerminatorsWithoutNewLength_KeepsTheDeclaredHeight(CancellationToken cancellationToken)
    {
        var encoded = Make(VariableLength, [0xff, 0x00, 0xff, 0x03, 0xff, 0x02]);
        await Assert.That(JbigImages.GetSize(encoded, cancellationToken)).IsEqualTo(new(1, 1));
    }

    /// <summary>Checks that a marker code that no part of the standard assigns is refused while looking for a new height.</summary>
    /// <param name="code">The marker code.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments((byte)0x01)]
    [Arguments((byte)0x04)]
    [Arguments((byte)0x08)]
    [Arguments((byte)0xfe)]
    public async Task GetSize_UnknownMarkerCode_ThrowsInvalidData(byte code, CancellationToken cancellationToken)
    {
        var encoded = Make(VariableLength, [0xff, code]);
        await Assert.That(() => JbigImages.GetSize(encoded, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a comment before a stripe is skipped.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_CommentBeforeStripe_IsSkipped(CancellationToken cancellationToken)
    {
        var plain = JbigTestStream.Encode([1], new(1, 1), new(1, false, true, 0, 0, []), cancellationToken);
        byte[] commented = [.. plain.AsSpan(0, HeaderBytes), 0xff, 0x07, 0, 0, 0, 2, 0x41, 0x42, .. plain.AsSpan(HeaderBytes)];
        var expected = new byte[sizeof(uint)];
        var actual = new byte[sizeof(uint)];
        var decodedPlain = JbigImages.Decode(plain, expected, cancellationToken);
        var decodedCommented = JbigImages.Decode(commented, actual, cancellationToken);
        await Assert.That(decodedCommented).IsEqualTo(decodedPlain);
        await Assert.That(actual).IsEquivalentTo(expected);
    }

    /// <summary>Checks that a marker that is unknown, cut short or longer than the stream is refused.</summary>
    /// <param name="marker">The marker bytes after the header.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(new byte[] { 0xff, 0x07, 0x00 })]
    [Arguments(new byte[] { 0xff, 0x07, 0x00, 0x00, 0x00, LongComment })]
    [Arguments(new byte[] { 0xff, 0x06, 0x00, 0x00 })]
    [Arguments(new byte[] { 0xff, 0x06, 0x00, 0x00, 0x00, 0x00, 0x00 })]
    [Arguments(new byte[] { 0x00, 0xff, 0x04, 0x00, 0x00 })]
    [Arguments(new byte[] { 0x00, 0xff })]
    public async Task Decode_DamagedMarker_ThrowsInvalidData(byte[] marker, CancellationToken cancellationToken)
    {
        var encoded = Make(Typical, marker);
        var output = new byte[sizeof(uint)];
        await Assert.That(() => JbigImages.Decode(encoded, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a stripe without a terminator, or with an unrecognized one, is refused.</summary>
    /// <param name="body">The bytes after the header.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(new byte[] { 0x00, 0x00 })]
    [Arguments(new byte[] { 0x00, 0xff, 0x01 })]
    [Arguments(new byte[] { 0xff, 0x02, 0x00 })]
    public async Task Decode_BadTerminatorOrTail_ThrowsInvalidData(byte[] body, CancellationToken cancellationToken)
    {
        var encoded = Make(Typical, body);
        var output = new byte[sizeof(uint)];
        await Assert.That(() => JbigImages.Decode(encoded, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a new height marker inside a terminator must be followed by the terminator.</summary>
    /// <param name="tail">The bytes after the marker.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(new byte[0])]
    [Arguments(new byte[] { 0x12, 0x34 })]
    public async Task Decode_NewLengthWithoutTerminator_ThrowsInvalidData(byte[] tail, CancellationToken cancellationToken)
    {
        byte[] body = [0x00, 0xff, 0x05, 0, 0, 0, 1, .. tail];
        var encoded = Make(VariableLength | Typical, body);
        var output = new byte[sizeof(uint)];
        await Assert.That(() => JbigImages.Decode(encoded, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Makes a one-pixel stream with the given options.</summary>
    /// <param name="options">The option byte.</param>
    /// <param name="body">The bytes after the header.</param>
    /// <returns>The stream.</returns>
    private static byte[] Make(int options, byte[] body) => [0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0, (byte)options, .. body];
}
