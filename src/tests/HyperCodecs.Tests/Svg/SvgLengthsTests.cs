// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Svg;

namespace HyperCodecs.Tests.Svg;

/// <summary>Checks length units and fallbacks.</summary>
public sealed class SvgLengthsTests
{
    /// <summary>The value returned for a bad length.</summary>
    private const float Fallback = -7;

    /// <summary>The allowed rounding error in pixels.</summary>
    private const float Tolerance = 0.01F;

    /// <summary>The extent that a percentage refers to.</summary>
    private const float Extent = 200;

    /// <summary>Converts each CSS unit to pixels.</summary>
    /// <param name="text">The length text.</param>
    /// <param name="expected">The expected pixels.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("3", 3F)]
    [Arguments("3px", 3F)]
    [Arguments(" 50% ", 100F)]
    [Arguments("1in", 96F)]
    [Arguments("2.54cm", 96F)]
    [Arguments("25.4mm", 96F)]
    [Arguments("101.6q", 96F)]
    [Arguments("101.6Q", 96F)]
    [Arguments("72pt", 96F)]
    [Arguments("6pc", 96F)]
    [Arguments("1e1", 10F)]
    [Arguments("-1.5", -1.5F)]
    public async Task Read_Unit_ConvertsToPixels(string text, float expected) =>
        await Assert.That(SvgLengths.Read(text, Extent, Fallback)).IsEqualTo(expected).Within(Tolerance);

    /// <summary>Refuses units that are one character away from a supported unit.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_NearMissUnits_ReturnTheFallback()
    {
        string[] units = ["px", "%", "in", "cm", "mm", "Q", "q", "pt", "pc"];
        var accepted = 0;
        foreach (var unit in units)
        {
            for (var position = 0; position < unit.Length; position++)
            {
                var miss = string.Concat(unit.AsSpan(0, position), "x", unit.AsSpan(position + 1));
                accepted += miss == "px" || float.IsNaN(SvgLengths.Read($"1{miss}", Extent, float.NaN)) ? 0 : 1;
            }

            accepted += float.IsNaN(SvgLengths.Read($"1{unit}x", Extent, float.NaN)) ? 0 : 1;
        }

        await Assert.That(accepted).IsEqualTo(0);
    }

    /// <summary>Returns the fallback for text that is not a finite length.</summary>
    /// <param name="text">The length text.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("")]
    [Arguments("em")]
    [Arguments("3em")]
    [Arguments("1x")]
    [Arguments("1p")]
    [Arguments("1pk")]
    [Arguments("1cx")]
    [Arguments("1mx")]
    [Arguments("1ix")]
    [Arguments("1QQ")]
    [Arguments("1rem")]
    [Arguments("1pz")]
    [Arguments("1pq")]
    [Arguments("1qq")]
    [Arguments("1iz")]
    [Arguments("1cz")]
    [Arguments("1mz")]
    [Arguments("1PX")]
    [Arguments("1IN")]
    [Arguments("1CM")]
    [Arguments("1MM")]
    [Arguments("1PT")]
    [Arguments("1PC")]
    [Arguments("1vw")]
    [Arguments("3 px")]
    [Arguments("1e39")]
    [Arguments("1e39px")]
    public async Task Read_BadLength_ReturnsTheFallback(string text) =>
        await Assert.That(SvgLengths.Read(text, Extent, Fallback)).IsEqualTo(Fallback);
}
