// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images.Icc;

/// <summary>The settings applied to a table value after interpolation when a prepared grid is built.</summary>
/// <param name="Lab">Whether the profile connection space holds Lab codes.</param>
/// <param name="Wide">Whether a legacy table stores 16-bit codes.</param>
/// <param name="Adjustment">The final XYZ mapping for the rendering intent.</param>
[DebuggerDisplay("IccPreparedLookupChain Lab = {Lab}, Wide = {Wide}")]
internal readonly record struct IccPreparedLookupChain(bool Lab, bool Wide, IccProfileConnectionSpaceAdjustment Adjustment);
