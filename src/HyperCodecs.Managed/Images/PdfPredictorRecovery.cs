// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images;

/// <summary>Controls how a PDF reader recovers predicted sample bytes.</summary>
[Flags]
public enum PdfPredictorRecovery
{
    /// <summary>Rejects unknown PNG tags and preserves unused TIFF padding bits.</summary>
    None = 0,

    /// <summary>Copies rows with unknown PNG tags as unfiltered bytes and discards their tags.</summary>
    TreatUnknownPngFiltersAsNone = 1 << 0,

    /// <summary>Decodes unused packed TIFF padding bits as additional components.</summary>
    IncludePackedTiffPadding = 1 << 1,
}
