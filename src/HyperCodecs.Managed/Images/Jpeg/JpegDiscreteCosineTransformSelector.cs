// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>The component and entropy tables selected for a discrete cosine transform scan.</summary>
/// <param name="Component">The index of the component in the frame.</param>
/// <param name="ConstantCoefficientTable">The Huffman table index for constant coefficient differences.</param>
/// <param name="RemainingCoefficientsTable">The Huffman table index for the other coefficients, including its table class.</param>
internal readonly record struct JpegDiscreteCosineTransformSelector(int Component, int ConstantCoefficientTable, int RemainingCoefficientsTable);
