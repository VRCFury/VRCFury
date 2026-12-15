using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using VF.Hooks;
using VF.Utils;
using Object = UnityEngine.Object;

namespace VF.Tests {
    public class IsActuallyUploadingHookTest {
        /** Exercise the SDK's builder lookup without starting account restoration or changing login state. */
        private sealed class TestPanel : VRCSdkControlPanel {
            private void OnEnable() { }
            private void OnDisable() { }
            private void OnDestroy() { }
        }

        [TestCase("Idle", false)]
        [TestCase("Building", true)]
        [TestCase("Success", false)]
        [TestCase("Failure", false)]
        public void DetectsBuilderStateWithoutActiveBuildType(string state, bool expected) {
            var sdkBuilder = ReflectionUtils.GetTypeFromAnyAssembly("VRC.SDKBase.Editor.VRC_SdkBuilder");
            var activeBuildType = sdkBuilder?.GetProperty("ActiveBuildType");
            if (activeBuildType == null) Assert.Ignore("SDK uses legacy build detection.");
            var builderType = ReflectionUtils.GetTypeFromAnyAssembly("VRC.SDK3A.Editor.VRCSdkControlPanelAvatarBuilder");
            if (builderType == null) Assert.Ignore("Requires the avatar SDK builder.");
            var builders = typeof(VRCSdkControlPanel).GetField("_sdkBuilders", BindingFlags.NonPublic | BindingFlags.Instance);
            var buildState = builderType.GetField("_buildState", BindingFlags.NonPublic | BindingFlags.Instance);
            var previousWindow = VRCSdkControlPanel.window;
            var previousBuildType = activeBuildType.GetValue(null);
            var multiPlatform = ReflectionUtils.GetTypeFromAnyAssembly("VRC.SDKBase.VRCMultiPlatformBuild")?.GetProperty("MPB");
            var previousMultiPlatform = multiPlatform?.GetValue(null);
            TestPanel panel = null;
            try {
                multiPlatform?.SetValue(null, false);
                activeBuildType.SetValue(null, Enum.Parse(activeBuildType.PropertyType, "None"));
                VRCSdkControlPanel.window = null;
                Assert.That(IsActuallyUploadingHook.Get(), Is.False, "No SDK window or build.");
                Assert.That(IsActuallyUploadingHook.IsPublishing(), Is.False);
                activeBuildType.SetValue(null, Enum.Parse(activeBuildType.PropertyType, "Publish"));
                Assert.That(IsActuallyUploadingHook.Get(), Is.True, "External builds need no SDK window.");
                Assert.That(IsActuallyUploadingHook.IsPublishing(), Is.True);
                activeBuildType.SetValue(null, Enum.Parse(activeBuildType.PropertyType, "Test"));
                Assert.That(IsActuallyUploadingHook.IsPublishing(), Is.False, "Build & Test is local.");
                activeBuildType.SetValue(null, Enum.Parse(activeBuildType.PropertyType, "None"));

                panel = ScriptableObject.CreateInstance<TestPanel>();
                var builder = Activator.CreateInstance(builderType);
                buildState.SetValue(builder, Enum.Parse(buildState.FieldType, state));
                var array = Array.CreateInstance(builders.FieldType.GetElementType(), 1);
                array.SetValue(builder, 0);
                builders.SetValue(panel, array);
                VRCSdkControlPanel.window = panel;
                Assert.That(IsActuallyUploadingHook.Get(), Is.EqualTo(expected));
                Assert.That(IsActuallyUploadingHook.IsPublishing(), Is.False, "Building a bundle alone is local.");
                if (multiPlatform != null) {
                    multiPlatform.SetValue(null, true);
                    Assert.That(IsActuallyUploadingHook.IsPublishing(), Is.EqualTo(expected), "Resumed multi-platform upload.");
                }
            } finally {
                if (panel != null) Object.DestroyImmediate(panel);
                VRCSdkControlPanel.window = previousWindow;
                activeBuildType.SetValue(null, previousBuildType);
                multiPlatform?.SetValue(null, previousMultiPlatform);
            }
        }
    }
}
