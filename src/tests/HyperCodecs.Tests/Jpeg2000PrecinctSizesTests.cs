// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.Intrinsics;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks which precinct tables count as the default.</summary>
public sealed class Jpeg2000PrecinctSizesTests
{
    /// <summary>Treats only a table of default exponents with a default finest entry as the default.</summary>
    /// <param name="exponents">The exponent table.</param>
    /// <param name="finest">The finest exponent.</param>
    /// <param name="expected">Whether the table is the default.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true, byte.MaxValue, true)]
    [Arguments(true, 0x55, false)]
    [Arguments(false, byte.MaxValue, false)]
    public async Task IsDefault_TableAndFinestEntry_MustBothBeDefault(bool exponents, byte finest, bool expected)
    {
        var sizes = new Jpeg2000PrecinctSizes(exponents ? Vector256<byte>.AllBitsSet : default, finest);

        await Assert.That(sizes.IsDefault).IsEqualTo(expected);
    }
}
