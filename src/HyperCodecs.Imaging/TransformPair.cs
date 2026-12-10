// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Imaging;

/// <summary>Two neighbouring pixels read in one load.</summary>
/// <param name="Lower">The left pixel's channels.</param>
/// <param name="Upper">The right pixel's channels.</param>
[DebuggerDisplay("TransformPair Lower {Lower}, Upper {Upper}")]
internal readonly record struct TransformPair(Vector128<float> Lower, Vector128<float> Upper);
