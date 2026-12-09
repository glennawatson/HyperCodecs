// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks Annex K marker validation and point conversion against crafted payloads.</summary>
public sealed class Jpeg2000NonlinearityMarkerTests
{
    /// <summary>An unsigned eight-bit all-component transform with no parameters.</summary>
    private const string NoParameters = "FFFF0700";

    /// <summary>A signed eight-bit all-component gamma transform with exponent two.</summary>
    private const string SquareGamma = "FFFF8701020000010000000000010000000000";

    /// <summary>The number of samples converted by the direct conversion tests.</summary>
    private const int SampleCount = 0x03;

    /// <summary>Rejects marker payloads that are truncated, reserved or mismatched.</summary>
    /// <param name="payload">The hexadecimal marker payload without the length field.</param>
    /// <param name="token">Cancels validation.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("FFFF07")]
    [Arguments("FFFF7F00")]
    [Arguments("FFFF070000")]
    [Arguments("FFFF070300")]
    [Arguments("FFFF070400")]
    [Arguments("FFFF07010000000000000000000000000000")]
    [Arguments("FFFF0701000000010000000000010000000000")]
    [Arguments("FFFF0701020000000000000000010000000000")]
    [Arguments("FFFF0701020000010000000000000000000000")]
    [Arguments("FFFF070200000000000000000000")]
    [Arguments("FFFF0702000000000000FFFFFFFF080000")]
    [Arguments("FFFF0702200000000000FFFFFFFF0800")]
    [Arguments("FFFF0702000100000000FFFFFFFF000000")]
    [Arguments("FFFF0702000100000000FFFFFFFF210000")]
    [Arguments("FFFF0702000100000000FFFFFFFF0800")]
    [Arguments("FFFF070200010000001000000010080000")]
    [Arguments("FFFF0702000100000000FFFFFFFF041000")]
    public async Task Read_InvalidPayload_Throws(string payload, CancellationToken token)
    {
        var bytes = Convert.FromHexString(payload);

        await Assert.That(() => Read(bytes, token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a transform that does not fit the coded component's range.</summary>
    /// <param name="payload">The hexadecimal marker payload.</param>
    /// <param name="bits">The coded precision in bits.</param>
    /// <param name="signed">Whether the coded component is signed.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("FFFF0703", 0x08, true)]
    [Arguments("FFFF0702000200000000FFFFFFFF08000000", 0x01, false)]
    public async Task GetOutputPrecision_Mismatch_Throws(string payload, int bits, bool signed)
    {
        var bytes = Convert.FromHexString(payload);

        await Assert.That(() => GetOutputPrecision(bytes, new(bits, signed))).Throws<InvalidDataException>();
    }

    /// <summary>Leaves samples untouched when there is no transform and the source already matches the coded range.</summary>
    /// <param name="token">Cancels conversion.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ApplyForward_NoTransformSamePrecision_LeavesSamples(CancellationToken token)
    {
        var samples = new[] { 1, 0x02, SampleCount };

        ApplyForward(Convert.FromHexString(NoParameters), samples, new(0x08, false), new(0x08, false), token);

        await Assert.That(samples).IsEquivalentTo([1, 0x02, SampleCount]);
    }

    /// <summary>Does not reinterpret unsigned samples as sign-magnitude.</summary>
    /// <param name="token">Cancels conversion.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Apply_SignMagnitudeUnsigned_LeavesSamples(CancellationToken token)
    {
        var samples = new[] { 1, 0x02, SampleCount };

        Apply(Convert.FromHexString("FFFF0703"), samples, new(0x08, false), token);

        await Assert.That(samples).IsEquivalentTo([1, 0x02, SampleCount]);
    }

    /// <summary>Applies the forward gamma curve to a negative sample and keeps its sign.</summary>
    /// <param name="token">Cancels conversion.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ApplyForward_GammaNegativeSample_KeepsTheSign(CancellationToken token)
    {
        var samples = new[] { -0x40, 0x40, 0 };

        ApplyForward(Convert.FromHexString(SquareGamma), samples, new(0x08, true), new(0x08, true), token);

        await Assert.That(samples[0]).IsEqualTo(-samples[1]);
    }

    /// <summary>Reads and validates one marker.</summary>
    /// <param name="payload">The marker payload.</param>
    /// <param name="token">Cancels validation.</param>
    private static void Read(byte[] payload, CancellationToken token) => _ = Jpeg2000NonlinearityMarker.Read(payload, token);

    /// <summary>Reads a marker and resolves its output precision.</summary>
    /// <param name="payload">The marker payload.</param>
    /// <param name="input">The coded precision.</param>
    private static void GetOutputPrecision(byte[] payload, Jpeg2000SamplePrecision input) =>
        _ = Jpeg2000NonlinearityMarker.Read(payload, CancellationToken.None).GetOutputPrecision(input);

    /// <summary>Applies the inverse transform of a marker to samples.</summary>
    /// <param name="payload">The marker payload.</param>
    /// <param name="samples">The samples to convert.</param>
    /// <param name="input">The coded precision.</param>
    /// <param name="token">Cancels conversion.</param>
    private static void Apply(byte[] payload, int[] samples, Jpeg2000SamplePrecision input, CancellationToken token) =>
        Jpeg2000NonlinearityMarker.Read(payload, token).Apply(samples, input, token);

    /// <summary>Applies the forward transform of a marker to samples.</summary>
    /// <param name="payload">The marker payload.</param>
    /// <param name="samples">The samples to convert.</param>
    /// <param name="source">The source precision.</param>
    /// <param name="coded">The coded precision.</param>
    /// <param name="token">Cancels conversion.</param>
    private static void ApplyForward(byte[] payload, int[] samples, Jpeg2000SamplePrecision source, Jpeg2000SamplePrecision coded, CancellationToken token) =>
        Jpeg2000NonlinearityMarker.Read(payload, token).ApplyForward(samples, source, coded, token);
}
