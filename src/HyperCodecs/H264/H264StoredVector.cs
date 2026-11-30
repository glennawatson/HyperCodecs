// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>A motion vector with the difference that was read to make it.</summary>
/// <param name="Vector">The motion vector.</param>
/// <param name="Difference">The motion vector difference.</param>
internal readonly record struct H264StoredVector(MotionVector Vector, MotionVector Difference);
