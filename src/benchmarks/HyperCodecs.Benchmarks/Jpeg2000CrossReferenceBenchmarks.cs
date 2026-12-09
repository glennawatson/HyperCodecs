// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;
using HyperCodecs.Tests;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures a native metadata read and packed rendering for a referenced JPX colour group.</summary>
public class Jpeg2000CrossReferenceBenchmarks
{
    /// <summary>The encoded JPX file with one referenced colour group.</summary>
    private byte[] _file = [];

    /// <summary>The caller-owned native presentation scratch.</summary>
    private byte[] _presentation = [];

    /// <summary>The destination for packed RGBA.</summary>
    private byte[] _pixels = [];

    /// <summary>Gets or sets whether the reference spans separate media boxes.</summary>
    [Params(false, true)]
    public bool Scattered { get; set; }

    /// <summary>Wraps the independent grayscale codestream without changing its coded samples.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var token = CancellationToken.None;
        var raw = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "image-jpeg2000.j2k"));
        _file = JpxReferenceInput.Wrap(raw, Scattered, mappedOpacity: false);
        _presentation = new byte[Jpeg2000Decoder.GetPresentationScratchByteCount(_file, token)];
        _pixels = new byte[ImageDecoders.GetSize(_file, token).RedGreenBlueAlphaByteCount];
    }

    /// <summary>Resolves and enumerates the declared colour group.</summary>
    /// <returns>Whether the colour declaration could be read.</returns>
    [Benchmark]
    public bool ReadMetadata()
    {
        var token = CancellationToken.None;
        var metadata = Jpeg2000Decoder.GetFileMetadata(_file, [], _presentation, token);
        return metadata.GetColorSpecifications(token).MoveNext();
    }

    /// <summary>Decodes the JPX file into the reusable packed RGBA destination.</summary>
    /// <returns>The image dimensions.</returns>
    [Benchmark]
    public ImageSize DecodeRaster() => ImageDecoders.Decode(_file, _pixels, CancellationToken.None);
}
