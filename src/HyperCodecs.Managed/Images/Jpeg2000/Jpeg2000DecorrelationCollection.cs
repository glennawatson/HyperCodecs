// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>One irreversible array decorrelation collection and its associated arrays.</summary>
/// <param name="inputs">The matrix columns in the order declared by MCC.</param>
/// <param name="outputs">The matrix rows in the order declared by MCC.</param>
/// <param name="matrix">The matrix array identifier, or zero for the rectangular identity.</param>
/// <param name="offset">The offset array identifier, or zero for no offsets.</param>
internal readonly ref struct Jpeg2000DecorrelationCollection(Jpeg2000DecorrelationIndices inputs, Jpeg2000DecorrelationIndices outputs, byte matrix, byte offset)
{
    /// <summary>Gets the input component order.</summary>
    internal Jpeg2000DecorrelationIndices Inputs { get; } = inputs;

    /// <summary>Gets the output component order.</summary>
    internal Jpeg2000DecorrelationIndices Outputs { get; } = outputs;

    /// <summary>Gets the identifier of the matrix array.</summary>
    internal byte Matrix { get; } = matrix;

    /// <summary>Gets the identifier of the output offset array.</summary>
    internal byte Offset { get; } = offset;
}
