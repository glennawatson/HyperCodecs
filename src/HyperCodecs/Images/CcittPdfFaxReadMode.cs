// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images;

/// <summary>Controls how the PDF fax reader handles missing markers and damaged rows.</summary>
public enum CcittPdfFaxReadMode
{
    /// <summary>Validates declared markers and applies only the configured damaged-row allowance.</summary>
    Strict = 0,

    /// <summary>Accepts omitted markers, reconstructs damaged Group 3 rows where possible and fills missing samples with white.</summary>
    Compatible = 1,
}
