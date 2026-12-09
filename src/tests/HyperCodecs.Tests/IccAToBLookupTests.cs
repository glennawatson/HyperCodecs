// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images.Icc;

namespace HyperCodecs.Tests;

/// <summary>Exercises the stage order and element bounds of ICC v4 AToB tags.</summary>
public sealed class IccAToBLookupTests
{
    /// <summary>The tolerance of the analytic profile connection space comparisons.</summary>
    private const double Tolerance = 0.000004;

    /// <summary>The unsigned fixed-point scale of the normalized XYZ output.</summary>
    private const double XyzScale = ushort.MaxValue / 32_768.0;

    /// <summary>The offset of the blue or yellow input.</summary>
    private const int Third = 2;

    /// <summary>The positive X and negative Z translation in the test matrix.</summary>
    private const double Bias = 0.125;

    /// <summary>Exercises A, asymmetric colour lookup table, M, matrix, and B stages against an analytic mapping.</summary>
    /// <param name="wide">Whether the colour lookup table uses word precision.</param>
    /// <param name="matrix">Whether the M and matrix stages are present.</param>
    /// <param name="token">Cancels profile validation or conversion.</param>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public void ToXyz_CyanMagentaYellowBlackStages_MatchReference(bool wide, bool matrix, CancellationToken token)
    {
        const int Cases = 250;
        var profile = IccAToBTestInput.Create(wide, matrix, lab: false);
        Gen.Byte.Array[IccLookupTestInput.Channels].Sample(samples => MatchesReference(profile, samples, matrix, token), iter: Cases, threads: 1);
    }

    /// <summary>Converts red-green-blue directly through B curves with or without the matrix stage pair.</summary>
    /// <param name="matrix">Whether the tag includes M curves and a matrix.</param>
    /// <param name="token">Cancels profile validation or conversion.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ToXyz_RedGreenBlueWithoutColorLookupTable_UsesOnlyPresentStages(bool matrix, CancellationToken token)
    {
        const float Red = 0.125F;
        const float Green = 0.75F;
        const float Blue = 0.0625F;
        var transform = IccLookupTransform.Read(IccProfile.Read(IccAToBTestInput.CreateRedGreenBlue(matrix), token), token);
        var x = matrix ? Red + Bias : Red;
        var expected = new IccXyz(x * x * XyzScale, (matrix ? 1 : Green) * XyzScale, (matrix ? 0 : Blue) * XyzScale);
        await Assert.That(Near(transform.ToXyz([Red, Green, Blue], token), expected)).IsTrue();
    }

    /// <summary>Decodes full-range Lab codes and keeps neutral chroma through packed conversion.</summary>
    /// <param name="wide">Whether the tag writes 16-bit Lab codes.</param>
    /// <param name="token">Cancels profile validation or conversion.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task TransformToRedGreenBlue_NeutralLab_UsesFullRange(bool wide, CancellationToken token)
    {
        const double Lightness = 100 * 56.0 / byte.MaxValue;
        const double CubicOffset = 16.0;
        const double CubicDivisor = 116.0;
        const double Root = (Lightness + CubicOffset) / CubicDivisor;
        var transform = IccLookupTransform.Read(IccProfile.Read(IccAToBTestInput.Create(wide, matrix: false, lab: true), token), token);
        var xyz = transform.ToXyz([1, 0, 0, 1], token);
        var output = new byte[IccLookupTestInput.Outputs];
        transform.TransformToRedGreenBlue([byte.MaxValue, 0, 0, byte.MaxValue], output, token);
        await Assert.That(Math.Abs(xyz.Y - (Root * Root * Root)) < Tolerance).IsTrue();
        await Assert.That(output[0] == output[1] && output[0] == output[Third]).IsTrue();
    }

    /// <summary>Keeps packed row processing consistent with individual device pixels, including grid boundaries.</summary>
    /// <param name="token">Cancels conversion.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TransformToRedGreenBlue_LongRow_AgreesWithIndividualPixels(CancellationToken token)
    {
        const int Count = 513;
        const int Seed = 813;
        const int Inputs = IccLookupTestInput.Channels;
        const int Outputs = IccLookupTestInput.Outputs;
        var interleaved = new byte[Count * Inputs];
        new SeededRandom(Seed).NextBytes(interleaved);
        var aggregate = new byte[Count * Outputs];
        var individual = new byte[aggregate.Length];
        var transform = IccLookupTransform.Read(IccProfile.Read(IccAToBTestInput.Create(wide: true, matrix: true, lab: false), token), token);
        transform.TransformToRedGreenBlue(interleaved, aggregate, token);
        for (var pixel = 0; pixel < Count; pixel++)
        {
            transform.TransformToRedGreenBlue(interleaved.AsSpan(pixel * Inputs, Inputs), individual.AsSpan(pixel * Outputs, Outputs), token);
        }

        await Assert.That(aggregate.AsSpan().SequenceEqual(individual)).IsTrue();
    }

    /// <summary>Rejects generated stage offsets that are misaligned or beyond the tag.</summary>
    /// <param name="token">Cancels profile validation.</param>
    [Test]
    public void Read_InvalidElementStart_Throws(CancellationToken token)
    {
        const int Cases = 250;
        const uint Outside = 0x80000000;
        Gen.UInt.Sample(value => RejectsFaultyOffsets(value | 1, token) && RejectsFaultyOffsets((value | Outside) & ~(sizeof(uint) - 1U), token), iter: Cases, threads: 1);
    }

    /// <summary>Accepts a shared B and M curve set instead of treating the equal offsets as overlap.</summary>
    /// <param name="token">Cancels profile validation or conversion.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ToXyz_SharedCurveOffsets_AppliesBothStages(CancellationToken token)
    {
        const float Red = 0.5F;
        const double Output = (Red * Red) + Bias;
        var profile = IccAToBTestInput.CreateRedGreenBlue(matrix: true);
        var tag = profile.AsSpan(IccLookupTestInput.TagOffset);
        tag.Slice(IccAToBTestInput.StageFields[0], sizeof(uint)).CopyTo(tag[IccAToBTestInput.StageFields[Third]..]);
        var transform = IccLookupTransform.Read(IccProfile.Read(profile, token), token);
        var xyz = transform.ToXyz([Red, 1, 0], token);
        await Assert.That(Near(xyz, new(Output * Output * XyzScale, XyzScale, 0))).IsTrue();
    }

    /// <summary>Rejects a colour lookup table that runs into the following curve element.</summary>
    /// <param name="token">Cancels profile validation.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_TruncatedGrid_Throws(CancellationToken token)
    {
        const int GridField = 3;
        var profile = IccAToBTestInput.Create(wide: true, matrix: true, lab: false);
        var tag = profile.AsSpan(IccLookupTestInput.TagOffset);
        var grid = BinaryPrimitives.ReadInt32BigEndian(tag[IccAToBTestInput.StageFields[GridField]..]);
        tag[grid] = byte.MaxValue;
        await Assert.That(() => ReadChannels(profile, token)).Throws<InvalidDataException>();
    }

    /// <summary>Returns the input layout after validating the selected lookup.</summary>
    /// <param name="profile">The profile supplying the colour lookup table.</param>
    /// <param name="token">Cancels profile validation.</param>
    /// <returns>The number of input channels.</returns>
    private static int ReadChannels(ReadOnlySpan<byte> profile, CancellationToken token) => IccLookupTransform.Read(IccProfile.Read(profile, token), token).ChannelCount;

    /// <summary>Writes an invalid start into each occupied stage field and verifies bounded parsing.</summary>
    /// <param name="value">The generated offset.</param>
    /// <param name="token">Cancels validation.</param>
    /// <returns>Whether all attempts fail as invalid data.</returns>
    private static bool RejectsFaultyOffsets(uint value, CancellationToken token)
    {
        foreach (var field in IccAToBTestInput.StageFields)
        {
            var profile = IccAToBTestInput.Create(wide: false, matrix: true, lab: false);
            BinaryPrimitives.WriteUInt32BigEndian(profile.AsSpan(IccLookupTestInput.TagOffset + field), value);
            try
            {
                _ = IccLookupTransform.Read(IccProfile.Read(profile, token), token);
                return false;
            }
            catch (InvalidDataException)
            {
                // Element offsets must identify an aligned position within the tag.
            }
        }

        return true;
    }

    /// <summary>Checks that a generated colour follows the independently computed ICC stage order.</summary>
    /// <param name="profile">The generated ICC file.</param>
    /// <param name="samples">The cyan-magenta-yellow-black samples to convert.</param>
    /// <param name="matrix">Whether the M and matrix stages are present.</param>
    /// <param name="token">Cancels validation or conversion.</param>
    /// <returns>Whether the colour matches the analytic response.</returns>
    private static bool MatchesReference(ReadOnlySpan<byte> profile, ReadOnlySpan<byte> samples, bool matrix, CancellationToken token)
    {
        const float Unit = 1F / byte.MaxValue;
        const double CyanGain = 40.0 / byte.MaxValue;
        const double BlackGain = 16.0 / byte.MaxValue;
        const double MagentaGain = 51.0 / byte.MaxValue;
        const double YellowGain = 55.0 / byte.MaxValue;
        const double MatrixCurveSlope = 2.0;
        var cyan = samples[0] * Unit;
        var magenta = samples[1] * Unit;
        var yellow = samples[Third] * Unit;
        var black = samples[^1] * Unit;
        var x = (CyanGain * cyan * cyan) + (BlackGain * black) + (matrix ? Bias : 0);
        var green = MagentaGain * magenta * (matrix ? MatrixCurveSlope : 1);
        var z = Math.Max(0, (YellowGain * yellow) - (matrix ? Bias : 0));
        var expected = new IccXyz(x * x * XyzScale, green * XyzScale, z * XyzScale);
        var transform = IccLookupTransform.Read(IccProfile.Read(profile, token), token);
        return Near(transform.ToXyz([cyan, magenta, yellow, black], token), expected);
    }

    /// <summary>Checks all profile connection space components against the independent prediction.</summary>
    /// <param name="actual">The transformed colour.</param>
    /// <param name="expected">The reference colour.</param>
    /// <returns>Whether each component agrees within rounding error.</returns>
    private static bool Near(IccXyz actual, IccXyz expected) =>
        Math.Abs(actual.X - expected.X) < Tolerance && Math.Abs(actual.Y - expected.Y) < Tolerance && Math.Abs(actual.Z - expected.Z) < Tolerance;
}
