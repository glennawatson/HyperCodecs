// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images;

/// <summary>Describes the result of decoding a fax row in compatibility mode.</summary>
internal enum CcittPdfCompatibleRow
{
    /// <summary>The row was decoded or replaced and decoding can continue.</summary>
    Complete = 0,

    /// <summary>The last row contains a prefix recovered before damage.</summary>
    Partial = 1,

    /// <summary>No additional row is available.</summary>
    End = 2,
}
