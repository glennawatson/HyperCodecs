// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.TestImages;

namespace HyperCodecs.Tests;

/// <summary>Checks the nested boxes of a JPEG XT specification box.</summary>
public sealed class JpegXtSubBoxesTests
{
    /// <summary>The payload of an identity output conversion.</summary>
    private static readonly byte[] Identity = [0, 0, 0];

    /// <summary>Supplies specifications with an invalid nested box.</summary>
    /// <returns>The cases.</returns>
    public static IEnumerable<Func<JpegXtSpecificationCase>> InvalidSpecifications()
    {
        yield return static () => new("truncated header", [0, 0, 0]);
        yield return static () => new("length below the header", [0, 0, 0, 0x04, (byte)'O', (byte)'C', (byte)'O', (byte)'N']);
        yield return static () => new("length beyond the specification", [0, 0, 0, 0x20, (byte)'O', (byte)'C', (byte)'O', (byte)'N']);
        yield return static () => new("truncated extended length", [0, 0, 0, 1, (byte)'O', (byte)'C', (byte)'O', (byte)'N']);
        yield return static () => new("extended length below the header", [0, 0, 0, 1, (byte)'O', (byte)'C', (byte)'O', (byte)'N', 0, 0, 0, 0, 0, 0, 0, 0]);
    }

    /// <summary>Rejects nested boxes with an invalid length.</summary>
    /// <param name="specification">The case.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [MethodDataSource(nameof(InvalidSpecifications))]
    public async Task Decode_InvalidNestedBox_ThrowsInvalidData(JpegXtSpecificationCase specification, CancellationToken cancellationToken)
    {
        var source = Codestream(specification.Specification, cancellationToken);
        var output = new byte[JpegXtTestImages.SampleCount];
        await Assert.That(() => JpegXtImages.Decode(source, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Reads a nested box that uses the extended length field.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_ExtendedLengthNestedBox_ReadsTheBox(CancellationToken cancellationToken)
    {
        var source = Codestream(JpegXtTestImages.ExtendedBox("OCON"u8, Identity), cancellationToken);
        var output = new byte[JpegXtTestImages.SampleCount];
        var size = JpegXtImages.Decode(source, output, cancellationToken);
        await Assert.That(size.Width).IsEqualTo(JpegXtTestImages.Side);
    }

    /// <summary>Builds a grayscale image with a specification box.</summary>
    /// <param name="specification">The specification payload.</param>
    /// <param name="cancellationToken">Cancels construction.</param>
    /// <returns>The codestream.</returns>
    private static byte[] Codestream(byte[] specification, CancellationToken cancellationToken) =>
        JpegXtTestImages.Insert(JpegXtTestImages.GrayJpeg(JpegXtTestImages.Side, dark: false, cancellationToken), [JpegXtTestImages.Packet("SPEC"u8, specification)]);
}
