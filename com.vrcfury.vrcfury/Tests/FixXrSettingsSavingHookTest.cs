#if VRCSDK_HAS_FIXED_XR_SETTINGS_VISIBILITY
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using VF.Utils;
using VRC.SDKBase.Editor;

namespace VF.Tests {
    public class FixXrSettingsSavingHookTest {
        [TestCase("XRGeneralSettings.asset")]
        [TestCase("Loaders/OculusLoader.asset")]
        [TestCase("Settings/OculusSettings.asset")]
        public void AllowsXrSettingsAndPreservesExistingPackageRules(string file) {
            if (HarmonyTest.PatchingError != null) Assert.Ignore(HarmonyTest.PatchingError);
            // ProtectVPMPackages splits paths on the platform's directory separator.
            var path = "Packages/com.vrchat.base/Editor/XR/" + file;
            var xr = path.Replace('/', Path.DirectorySeparatorChar);
            var other = ("Packages/com.vrchat.base/Editor/XRBackup/" + file).Replace('/', Path.DirectorySeparatorChar);
            var udon = "Packages/com.vrchat.worlds/UdonProgramSources/Test.asset".Replace('/', Path.DirectorySeparatorChar);
            var settings = VRCPackageSettings.Instance;
            var previous = settings.allowVRCPackageChanges;
            try {
                settings.allowVRCPackageChanges = false;
                LogAssert.Expect(
                    LogType.Warning,
                    new Regex("Something tried to change " + Regex.Escape(other) + ",")
                );
                var saved = ProtectVPMPackages.OnWillSaveAssets(new[] {
                    udon,
                    xr,
                    other,
                    "Assets/Test.asset"
                });
                CollectionAssert.AreEqual(new[] { udon, xr, "Assets/Test.asset" }, saved);
                CollectionAssert.AreEqual(
                    new[] { path },
                    ProtectVPMPackages.OnWillSaveAssets(new[] { path })
                );
                LogAssert.NoUnexpectedReceived();
            } finally {
                settings.allowVRCPackageChanges = previous;
            }
        }
    }
}
#endif
