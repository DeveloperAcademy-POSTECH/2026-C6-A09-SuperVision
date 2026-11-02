using System;
using System.Collections.Generic;
using UnityEngine.XR.ARSubsystems;
namespace UnityEngine.XR.VisionOS {
    // Compile beside the pinned visionOS package via asmref; do not edit PackageCache.
    // Only borrow Unity-owned providers. No provider or ARKitSession is created here.
    public static class ReachVisionOSNativeAccess {
        public static IntPtr HandProvider {
            get {
#if INCLUDE_UNITY_XR_HANDS
                foreach(var pair in VisionOSProviderRegistration.EnumerateProviders())
                    if(pair.Value is VisionOSHandProvider && pair.Value.ShouldBeActive) return pair.Value.CurrentProvider;
#endif
                return IntPtr.Zero;
            }
        }
        public static IntPtr PlaneProvider {
            get {
                foreach(var pair in VisionOSProviderRegistration.EnumerateProviders())
                    if(pair.Key == Feature.PlaneTracking && pair.Value.ShouldBeActive) return pair.Value.CurrentProvider;
                return IntPtr.Zero;
            }
        }
        public static IntPtr[] ActiveProviders() {
            var pointers=new List<IntPtr>();
            foreach(var pair in VisionOSProviderRegistration.EnumerateProviders())
                if(pair.Value.ShouldBeActive && pair.Value.CurrentProvider!=IntPtr.Zero) pointers.Add(pair.Value.CurrentProvider);
            return pointers.ToArray();
        }
    }
}
