// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.Intrinsics;
using HyperCodecs.Images.Icc;

namespace HyperCodecs.Tests;

/// <summary>Interpolates a linear table along every supported number of axes and edge fractions.</summary>
public sealed class IccLookupBlendTests
{
    /// <summary>The number of grid axes in the test table.</summary>
    private const int Axes = 5;

    /// <summary>The bytes of one node holding three outputs.</summary>
    private const int NodeBytes = 3;

    /// <summary>The code weight of the first axis.</summary>
    private const int BaseWeight = 8;

    /// <summary>The comparison tolerance.</summary>
    private const float Tolerance = 0.0001F;

    /// <summary>The edge and interior fractions applied to every axis.</summary>
    private static readonly float[][] FractionSets =
    [
        [0, 0, 0, 0, 0],
        [1, 1, 1, 1, 1],
        [0.5F, 0.5F, 0.5F, 0.5F, 0.5F],
        [0.25F, 1, 0, 0.5F, 0.75F],
        [0, 1, 0.5F, 1, 0],
    ];

    /// <summary>Gets each axis count with each fraction set.</summary>
    /// <returns>The case parameters.</returns>
    public static IEnumerable<(int Count, int Set)> Cases()
    {
        for (var count = 0; count <= Axes; count++)
        {
            for (var set = 0; set < FractionSets.Length; set++)
            {
                yield return (count, set);
            }
        }
    }

    /// <summary>Checks that interpolation reproduces the linear table value.</summary>
    /// <param name="count">The number of active axes.</param>
    /// <param name="set">The index of the fraction set.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [MethodDataSource(nameof(Cases))]
    public async Task Blend_LinearTable_ReproducesTheLinearFunction(int count, int set)
    {
        var fractions = FractionSets[set];
        var expected = 0F;
        for (var axis = 0; axis < count; axis++)
        {
            expected += (BaseWeight << axis) * fractions[axis];
        }

        await Assert.That(Math.Abs(BlendFirstOutput(count, fractions) - (expected / byte.MaxValue)) < Tolerance).IsTrue();
    }

    /// <summary>Interpolates the first output of a table that is linear in every axis.</summary>
    /// <param name="count">The number of active axes.</param>
    /// <param name="fractions">The fraction on each axis.</param>
    /// <returns>The normalized first output.</returns>
    private static float BlendFirstOutput(int count, float[] fractions)
    {
        const int Nodes = 1 << Axes;
        var values = new byte[Nodes * NodeBytes];
        for (var node = 0; node < Nodes; node++)
        {
            var code = 0;
            for (var axis = 0; axis < Axes; axis++)
            {
                code += ((node >> (Axes - 1 - axis)) & 1) * (BaseWeight << axis);
            }

            values[node * NodeBytes] = (byte)code;
        }

        var axes = new IccLookupAxis[count];
        for (var axis = 0; axis < count; axis++)
        {
            axes[axis] = new(NodeBytes << (Axes - 1 - axis), fractions[axis]);
        }

        var grid = new IccLookupGrid(values, 1, 0x02, []);
        return Vector128.GetElement(IccLookupColorLookupTable.Blend(grid, axes, 0), 0);
    }
}
