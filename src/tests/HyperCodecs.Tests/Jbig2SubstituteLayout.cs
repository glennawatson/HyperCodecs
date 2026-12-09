// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The hand-built layouts checked by <see cref="Jbig2SelectedBilevelPixelsTests"/>.</summary>
public enum Jbig2SubstituteLayout
{
    /// <summary>The substitute adds ink that another glyph already covers.</summary>
    Covered = 0,

    /// <summary>The substitute adds ink that nothing covers.</summary>
    Extra = 1,
}
