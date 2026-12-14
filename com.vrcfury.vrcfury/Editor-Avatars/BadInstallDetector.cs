using static VF.Localization.VFLocale;
using System.IO;
using System.Linq;
using UnityEditor;
using VF.Utils;

namespace VF {
    internal static class BadInstallDetector {
        [VFInit]
        private static void Init() {
            var isLocalPackage = Directory.Exists("Packages/com.vrcfury.vrcfury") &&
                                 Path.GetFullPath("Packages/com.vrcfury.vrcfury").StartsWith(Path.GetFullPath("Packages"));
            var manifestPath = "Packages/manifest.json";
            var manifestContainsVrcfury = File.Exists(manifestPath) && File.ReadLines(manifestPath)
                .Any(line => line.Contains("com.vrcfury.vrcfury"));

            if (isLocalPackage && manifestContainsVrcfury) {
                DialogUtils.DisplayDialog(
                    Tr("common.vrcfury"),
                    Tr("badInstallDetector.theVrcfuryInstallIs", AlcomUtils.GetName()),
                    Tr("common.ok")
                );
            }
        }
    }
}
