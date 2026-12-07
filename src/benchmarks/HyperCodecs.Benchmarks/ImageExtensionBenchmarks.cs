// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures selecting an image encoder from a UTF-8 extension.</summary>
public class ImageExtensionBenchmarks
{
    /// <summary>Looks up a common mixed-case extension with a leading dot.</summary>
    /// <returns>The supported image format.</returns>
    [Benchmark]
    public ImageFileFormat ResolveUtf8()
    {
        _ = ImageEncoders.TryGetFormat(".JpG"u8, out var format);
        return format;
    }

    /// <summary>Rejects a suffix that is longer than the supported aliases.</summary>
    /// <returns>The unknown image format.</returns>
    [Benchmark]
    public ImageFileFormat RejectLongUtf8()
    {
        _ = ImageEncoders.TryGetFormat(".not-an-image"u8, out var format);
        return format;
    }
}
