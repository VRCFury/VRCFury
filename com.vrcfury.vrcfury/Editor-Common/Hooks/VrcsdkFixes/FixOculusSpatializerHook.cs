#if UNITY_EDITOR_OSX
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using UnityEditor;

namespace VF.Hooks.VrcsdkFixes {
    /** Unity tries to preload the SDK's Intel-only spatializer on every plugin refresh. */
    internal class FixOculusSpatializerHook : AssetPostprocessor {
        private const string Bundle = "Packages/com.vrchat.base/Integrations/OculusSpatializer/AudioPluginOculusSpatializer.bundle";

        private static void OnPostprocessAllAssets(
            string[] imported, string[] deleted, string[] moved, string[] movedFrom, bool didDomainReload
        ) {
            if (!ShouldCheck(RuntimeInformation.ProcessArchitecture, didDomainReload, imported)) return;
            if (!(AssetImporter.GetAtPath(Bundle) is PluginImporter importer)) return;
            if (!importer.GetCompatibleWithEditor()) return;
            var cpu = importer.GetEditorData("CPU");
            if (!string.IsNullOrEmpty(cpu) && cpu != "AnyCPU") return;
            if (!AssetDatabase.IsOpenForEdit(Bundle + ".meta")) return;
            var binary = Path.Combine(FileUtil.GetPhysicalPath(Bundle), "Contents/MacOS/AudioPluginOculusSpatializer");
            if (!IsIntelSpatializer(binary)) return;

            importer.SetEditorData("CPU", "x86_64");
            importer.SaveAndReimport();
        }

        internal static bool ShouldCheck(Architecture process, bool didDomainReload, string[] imported) {
            return process == Architecture.Arm64 && (didDomainReload || Array.IndexOf(imported, Bundle) >= 0);
        }

        /** Match the Intel binary shipped in SDK 3.10.4 and 3.11.0-beta.3. Leave replacements alone. */
        private static bool IsIntelSpatializer(string path) {
            try {
                using var stream = File.OpenRead(path);
                using var sha = SHA256.Create();
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "") ==
                    "A0C6E87A5A355C62DEBF180A1456ADB3975D723BAF19F89425409458D44ACB7F";
            } catch (IOException) {
                return false;
            } catch (UnauthorizedAccessException) {
                return false;
            }
        }
    }
}
#endif
