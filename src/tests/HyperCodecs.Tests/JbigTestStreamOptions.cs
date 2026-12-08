// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Jbig;

namespace HyperCodecs.Tests;

/// <summary>Chooses how <see cref="JbigTestStream"/> codes a bilevel image.</summary>
/// <param name="StripeRows">The number of rows in each stripe.</param>
/// <param name="TwoLine">Whether to use the two-line template instead of the three-line template.</param>
/// <param name="Typical">Whether to use typical prediction.</param>
/// <param name="MaximumX">The horizontal adaptive pixel limit written to the header.</param>
/// <param name="MaximumY">The vertical adaptive pixel limit written to the header.</param>
/// <param name="Moves">The adaptive template changes written before the first stripe, with rows relative to it.</param>
internal sealed record JbigTestStreamOptions(int StripeRows, bool TwoLine, bool Typical, byte MaximumX, byte MaximumY, IReadOnlyList<JbigTemplateMove> Moves);
