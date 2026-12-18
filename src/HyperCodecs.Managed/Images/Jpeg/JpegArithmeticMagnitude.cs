// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>The result of the magnitude-category decision in T.81 F.2.4.3.1.2.</summary>
/// <param name="LeadingBit">The leading set bit in the absolute value minus one, or zero.</param>
/// <param name="Bin">The last probability bin used by the category decisions.</param>
internal readonly record struct JpegArithmeticMagnitude(int LeadingBit, int Bin);
