#if UNITY_EDITOR_OSX
using System.Runtime.InteropServices;
using NUnit.Framework;
using VF.Hooks.VrcsdkFixes;

namespace VF.Tests {
    internal class FixOculusSpatializerHookTest {
        private const string Bundle = "Packages/com.vrchat.base/Integrations/OculusSpatializer/AudioPluginOculusSpatializer.bundle";

        [TestCase(Architecture.X64)]
        [TestCase(Architecture.X86)]
        public void IgnoresIntelEditorEvenUnderRosetta(Architecture process) {
            Assert.IsFalse(FixOculusSpatializerHook.ShouldCheck(process, true, new[] { Bundle }));
            Assert.IsFalse(FixOculusSpatializerHook.ShouldCheck(process, false, new[] { Bundle }));
        }

        [Test]
        public void Arm64ChecksOnlyOnDomainReloadOrSpatializerImport() {
            var unrelated = new[] { "Assets/AudioPluginOculusSpatializer.bundle" };
            Assert.IsTrue(FixOculusSpatializerHook.ShouldCheck(Architecture.Arm64, true, unrelated));
            Assert.IsTrue(FixOculusSpatializerHook.ShouldCheck(Architecture.Arm64, false, new[] { Bundle }));
            Assert.IsFalse(FixOculusSpatializerHook.ShouldCheck(Architecture.Arm64, false, unrelated));
        }
    }
}
#endif
