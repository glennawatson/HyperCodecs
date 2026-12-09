// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks that required main header defaults and quantization payloads are enforced.</summary>
public sealed class Jpeg2000MainHeaderDefaultsTests
{
    /// <summary>The coding style default marker.</summary>
    private const ushort CodingDefault = 0xFF52;

    /// <summary>The quantization default marker.</summary>
    private const ushort QuantizationDefault = 0xFF5C;

    /// <summary>The comment marker, which decoders ignore.</summary>
    private const ushort Comment = 0xFF64;

    /// <summary>The number of header bytes before the marker payload.</summary>
    private const int MarkerBytes = 2;

    /// <summary>A threshold that no magnitude reaches.</summary>
    private const int NoThreshold = int.MaxValue;

    /// <summary>The magnitude used for the midpoint checks.</summary>
    private const int Magnitude = 8;

    /// <summary>Rejects a codestream whose coding or quantization default was turned into a comment.</summary>
    /// <param name="marker">The default marker to hide.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(CodingDefault)]
    [Arguments(QuantizationDefault)]
    public async Task DecodePlanar_MissingDefault_Throws(ushort marker, CancellationToken token)
    {
        var codestream = Jpeg2000HeaderInput.Baseline(token);
        var position = codestream.AsSpan().IndexOf([(byte)(marker >> 8), unchecked((byte)marker)]);
        codestream[position] = (byte)(Comment >> 8);
        codestream[position + 1] = unchecked((byte)Comment);
        var samples = new int[3];

        await Assert.That(() => Jpeg2000Decoder.DecodePlanar(codestream, samples, token)).Throws<InvalidDataException>().WithMessageContaining("Missing JPEG 2000 coding or quantization");
        await Assert.That(position).IsGreaterThan(MarkerBytes);
    }

    /// <summary>Rejects an empty quantization payload.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Validate_EmptyPayload_Throws()
    {
        await Assert.That(static () => Jpeg2000Quantization.Validate([], default)).Throws<InvalidDataException>();
        await Assert.That(static () => Jpeg2000Quantization.ValidateSyntax([])).Throws<InvalidDataException>();
    }

    /// <summary>Uses the unrefined threshold only for magnitudes that reach it.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReconstructSample_AboveAndBelowTheThreshold_UsesTheMatchingInterval()
    {
        const int Midpoint = 1;
        const int Threshold = Magnitude;
        var step = new Jpeg2000QuantizationReconstruction(1F, Midpoint, Threshold);
        var open = new Jpeg2000QuantizationReconstruction(1F, Midpoint, NoThreshold);

        await Assert.That(Jpeg2000Quantization.ReconstructSample(Magnitude, step)).IsNotEqualTo(Jpeg2000Quantization.ReconstructSample(Magnitude, open));
    }
}
