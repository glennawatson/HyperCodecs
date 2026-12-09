// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.Webp;

namespace HyperCodecs.Tests;

/// <summary>Checks that playback reports the canvas of animated files and the size of still files.</summary>
public sealed class WebpPlaybackSizeTests
{
    /// <summary>Reports the same dimensions as the general size reader for stills and animations.</summary>
    /// <param name="fixture">The fixture file name.</param>
    /// <param name="token">Cancels reading.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments("image-webp-lossless.webp")]
    [Arguments("image-webp-animated.webp")]
    public async Task GetSize_StillAndAnimatedFiles_MatchTheGeneralReader(string fixture, CancellationToken token)
    {
        var data = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture), token);
        await Assert.That(WebpAnimationPlayback.GetSize(data, token)).IsEqualTo(ImageDecoders.GetSize(data, token));
    }
}
