// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperCodecs;

/// <summary>The numbers of pictures in the two reference lists of a slice.</summary>
/// <param name="L0">The pictures in list 0.</param>
/// <param name="L1">The pictures in list 1.</param>
internal readonly record struct ReferenceListCounts(int L0, int L1);
