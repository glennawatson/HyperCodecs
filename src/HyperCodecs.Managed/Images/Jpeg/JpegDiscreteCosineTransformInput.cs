// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>Holds the encoded frame and its container-supplied JPEG tables and scan, if present.</summary>
/// <param name="source">The original encoded bytes containing the component descriptors.</param>
/// <param name="initialTables">The optional JPEG tables-only stream.</param>
/// <param name="allowTableOverrides">Whether local tables may replace container defaults.</param>
/// <param name="scan">The separated scan, or default for a stream with JPEG markers.</param>
internal readonly ref struct JpegDiscreteCosineTransformInput(ReadOnlySpan<byte> source, ReadOnlySpan<byte> initialTables, bool allowTableOverrides, JpegMarkerlessScan scan)
{
    /// <summary>Gets the original encoded bytes.</summary>
    internal ReadOnlySpan<byte> Source { get; } = source;

    /// <summary>Gets the container's table definitions.</summary>
    internal ReadOnlySpan<byte> InitialTables { get; } = initialTables;

    /// <summary>Gets whether image-local definitions can replace container defaults.</summary>
    internal bool AllowTableOverrides { get; } = allowTableOverrides;

    /// <summary>Gets the separated scan when there are no JPEG markers.</summary>
    internal JpegMarkerlessScan Scan { get; } = scan;
}
