// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>The reconstructed component count and precision descriptors in CBD.</summary>
internal readonly ref struct Jpeg2000DecorrelationDepths
{
    /// <summary>One shared descriptor, or one descriptor per component.</summary>
    private readonly ReadOnlySpan<byte> _descriptors;

    /// <summary>Initializes a new instance of the <see cref="Jpeg2000DecorrelationDepths"/> struct.</summary>
    /// <param name="count">The number of reconstructed components.</param>
    /// <param name="descriptors">One shared descriptor, or one descriptor per component.</param>
    internal Jpeg2000DecorrelationDepths(int count, ReadOnlySpan<byte> descriptors)
    {
        Count = count;
        _descriptors = descriptors;
    }

    /// <summary>Gets the number of reconstructed components.</summary>
    internal int Count { get; }

    /// <summary>Gets the precision of one component before any reverse point transform.</summary>
    /// <param name="component">The reconstructed component index.</param>
    /// <returns>The CBD precision for that component.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Jpeg2000SamplePrecision GetPrecision(int component) => Jpeg2000SamplePrecision.Read(_descriptors[_descriptors.Length == 1 ? 0 : component]);
}
