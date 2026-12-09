// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The size of a test frame's body.</summary>
/// <param name="Total">The bits in the body.</param>
/// <param name="Protected">The bits at the start of the body that the frame's check covers.</param>
internal readonly record struct Mp2TestWrittenBits(long Total, long Protected);
