// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

#if IOS || TVOS || MACCATALYST
using Foundation;
using UIKit;

namespace HyperCodecs.Tests;

/// <summary>The UIKit app delegate. <see cref="AppleTestSceneDelegate"/> runs the tests once the scene has connected.</summary>
[Register(nameof(AppleTestAppDelegate))]
internal sealed class AppleTestAppDelegate : UIApplicationDelegate;
#endif
