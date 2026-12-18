// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

#if WINDOWS
using HyperCodecs.Platform.Video;
using HyperCodecs.Platform.Video.MediaFoundation;

namespace HyperCodecs.Tests;

/// <summary>Checks how a Media Foundation video transform is set up and read, against a transform made in test code that answers however each test says.</summary>
public sealed class VideoTransformTests
{
    /// <summary>The version of Media Foundation the code under test was written for.</summary>
    private const uint Version = 0x0002_0070;

    /// <summary>The width of the test pictures.</summary>
    private const int Width = 64;

    /// <summary>The height of the test pictures.</summary>
    private const int Height = 48;

    /// <summary>The distance between rows of the test pictures, a little more than the width.</summary>
    private const int Stride = 80;

    /// <summary>The memory the fake transform says a picture needs.</summary>
    private const uint PictureSize = 5000;

    /// <summary>An HRESULT the fake transform gives for a refusal.</summary>
    private const int Refused = unchecked((int)0xC00D6D60);

    /// <summary>The message that says pictures are about to be sent.</summary>
    private const int BeginStreaming = 0x1000_0000;

    /// <summary>The message that says the first picture is about to be sent.</summary>
    private const int StartOfStream = 0x1000_0003;

    /// <summary>The step the tests expect when a transform offers no NV12 output.</summary>
    private const string NoNv12 = "The decoder offers no NV12 output";

    /// <summary>A transform that takes the coding, offers NV12 and reports a size, a stride and a picture memory size is read in full and told streaming starts.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Wrap_TransformThatGivesNv12_ReadsTheGeometryAndStartsStreaming()
    {
        using var media = new MediaFoundationScope();
        using var fake = Accepting();

        using var transform = Wrap(fake, out _);

        await Assert.That(transform).IsNotNull();
        await Assert.That(Required.Value(transform).OutputWidth).IsEqualTo(Width);
        await Assert.That(transform.OutputHeight).IsEqualTo(Height);
        await Assert.That(transform.OutputStride).IsEqualTo(Stride);
        await Assert.That(transform.OutputSize).IsEqualTo((int)PictureSize);
        await Assert.That(fake.Messages).IsEquivalentTo([BeginStreaming, StartOfStream]);
    }

    /// <summary>An output type that does not say what it holds is passed over for one that does.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Wrap_OutputTypeWithoutASubtype_IsPassedOver()
    {
        using var media = new MediaFoundationScope();
        using var fake = Accepting();
        fake.OutputSubtypes.Insert(0, Guid.Empty);

        using var transform = Wrap(fake, out _);

        await Assert.That(transform).IsNotNull();
    }

    /// <summary>A transform that does not take the input type is refused with the reason.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Wrap_InputTypeRefused_GivesTheReason()
    {
        using var media = new MediaFoundationScope();
        using var fake = Accepting();
        fake.InputTypeResult = Refused;

        var transform = Wrap(fake, out var failure);

        await Assert.That(transform).IsNull();
        await Assert.That(failure).IsEqualTo(new("The decoder did not accept the picture type", Refused));
        await Assert.That(fake.ReleaseCount).IsEqualTo(1);
    }

    /// <summary>A transform that offers no NV12 output, in any of the ways it can fail to, is refused.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Wrap_NoNv12Output_GivesTheReason()
    {
        using var media = new MediaFoundationScope();
        using var none = Accepting();
        none.OutputSubtypes.Clear();
        using var other = Accepting();
        other.OutputSubtypes.Clear();
        other.OutputSubtypes.Add(MediaFoundationIdentifiers.HevcSubtype);
        using var refused = Accepting();
        refused.SetOutputTypeResult = Refused;

        await Assert.That(Wrap(none, out var noneFailure)).IsNull();
        await Assert.That(Wrap(other, out var otherFailure)).IsNull();
        await Assert.That(Wrap(refused, out var refusedFailure)).IsNull();

        await Assert.That(noneFailure.Step).IsEqualTo(NoNv12);
        await Assert.That(otherFailure.Step).IsEqualTo(NoNv12);
        await Assert.That(refusedFailure.Step).IsEqualTo(NoNv12);
    }

    /// <summary>An output type that cannot be read back, or that holds no usable size, makes the output unusable.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Wrap_UnreadableOutputType_GivesTheReason()
    {
        using var media = new MediaFoundationScope();
        using var unreadable = Accepting();
        unreadable.CurrentTypeResult = Refused;
        using var noSize = Accepting();
        noSize.CurrentHasSize = false;
        using var zeroWidth = Accepting();
        zeroWidth.CurrentWidth = 0;
        using var zeroHeight = Accepting();
        zeroHeight.CurrentHeight = 0;
        using var noInfo = Accepting();
        noInfo.StreamInfoResult = Refused;

        await Assert.That(Wrap(unreadable, out _)).IsNull();
        await Assert.That(Wrap(noSize, out _)).IsNull();
        await Assert.That(Wrap(zeroWidth, out _)).IsNull();
        await Assert.That(Wrap(zeroHeight, out _)).IsNull();
        await Assert.That(Wrap(noInfo, out _)).IsNull();
    }

    /// <summary>A stride that is missing or not positive is replaced by the width.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Wrap_MissingOrNegativeStride_UsesTheWidth()
    {
        using var media = new MediaFoundationScope();
        using var missing = Accepting();
        missing.CurrentStride = 0;
        using var negative = Accepting();
        negative.CurrentStride = -Stride;

        using var first = Wrap(missing, out _);
        using var second = Wrap(negative, out _);

        await Assert.That(Required.Value(first).OutputStride).IsEqualTo(Width);
        await Assert.That(Required.Value(second).OutputStride).IsEqualTo(Width);
    }

    /// <summary>Disposing a transform twice lets go of Media Foundation once.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Dispose_CalledTwice_ReleasesTheTransformOnce()
    {
        using var media = new MediaFoundationScope();
        using var fake = Accepting();
        var transform = Required.Value(Wrap(fake, out _));

        transform.Dispose();
        transform.Dispose();

        await Assert.That(fake.ReleaseCount).IsEqualTo(1);
    }

    /// <summary>A coding no decoder is listed for gives the reason and no transform.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Open_CodingWithoutADecoder_GivesTheReason()
    {
        var transform = VideoTransform.Open(Guid.NewGuid(), Width, Height, out var failure);

        await Assert.That(transform).IsNull();
        await Assert.That(failure.Step).IsEqualTo("Windows lists no software decoder for the coding");
    }

    /// <summary>
    /// A start of Media Foundation with a version it does not know is refused with the reason. Windows only checks the version when it
    /// starts Media Foundation, so no other test may have it started.
    /// </summary>
    /// <returns>A task.</returns>
    [Test]
    [NotInParallel]
    public async Task Open_UnknownMediaFoundationVersion_GivesTheReason()
    {
        var transform = VideoTransform.Open(MediaFoundationIdentifiers.H264Subtype, Width, Height, uint.MaxValue, out var failure);
        if (transform is not null)
        {
            transform.Dispose();
            Skip.Test("Windows checks the Media Foundation version only for the first start in a process, and an earlier test started it.");
        }

        await Assert.That(failure.Step).IsEqualTo("Media Foundation did not start");
    }

    /// <summary>The first activation object that makes a transform wins, the rest are let go, and when none can the last reason is given.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task ActivateFirst_ObjectsThatSucceedOrFail_MakesTheFirstThatCan()
    {
        using var media = new MediaFoundationScope();
        using var transform = Accepting();
        using var broken = new FakeActivate(Refused, null);
        using var working = new FakeActivate(0, transform);
        using var spare = new FakeActivate(0, transform);

        var first = Activate(broken, working, spare);
        var none = Activate(broken, broken);

        await Assert.That(first.Made).IsTrue();
        await Assert.That(first.Result).IsEqualTo(0);
        await Assert.That(none.Made).IsFalse();
        await Assert.That(none.Result).IsEqualTo(Refused);
    }

    /// <summary>Makes a fake transform that takes the coding, offers NV12 and reports the test geometry.</summary>
    /// <returns>The fake transform.</returns>
    private static FakeMediaTransform Accepting() => new()
    {
        CurrentWidth = Width,
        CurrentHeight = Height,
        CurrentStride = Stride,
        StreamInfoSize = PictureSize,
        OutputSubtypes = { MediaFoundationIdentifiers.Nv12Subtype },
    };

    /// <summary>Runs the activation objects, as the list of decoders Windows gives is run.</summary>
    /// <param name="activates">The activation objects.</param>
    /// <returns>Whether a transform was made, and the last HRESULT.</returns>
    private static (bool Made, int Result) Activate(params FakeActivate[] activates)
    {
        unsafe
        {
            var pointers = new nint[activates.Length];
            for (var index = 0; index < activates.Length; index++)
            {
                pointers[index] = (nint)activates[index].Pointer;
            }

            fixed (nint* list = pointers)
            {
                using var transform = VideoTransform.ActivateFirst((void**)list, (uint)pointers.Length, out var made);
                return (transform is not null, made);
            }
        }
    }

    /// <summary>Wraps a fake transform, with the Media Foundation start the transform will balance when it is disposed.</summary>
    /// <param name="fake">The fake transform.</param>
    /// <param name="failure">Receives why the transform was refused.</param>
    /// <returns>The transform, or <see langword="null"/>.</returns>
    private static VideoTransform? Wrap(FakeMediaTransform fake, out DecoderFailure failure)
    {
        _ = NativeMethods.MediaFoundationStartup(Version, 0);
        unsafe
        {
            return VideoTransform.Wrap(new(fake.Pointer), MediaFoundationIdentifiers.H264Subtype, Width, Height, out failure);
        }
    }
}
#endif
