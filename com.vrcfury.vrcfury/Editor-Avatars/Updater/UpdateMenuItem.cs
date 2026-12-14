using static VF.Localization.VFLocale;
using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using VF.Exceptions;
using VF.Utils;

namespace VF.Updater {
    internal static class UpdateMenuItem {
        
        private static readonly HttpClient HttpClient = new HttpClient();

        private static readonly Lazy<bool> shouldShow = new Lazy<bool>(() => {
            var vpmManifest = "Packages/vpm-manifest.json";
            if (File.Exists(vpmManifest) && File.ReadLines(vpmManifest).Any(line => line.Contains("vrcfury"))) {
                // Managed through VPM
                return false;
            }
            var unityManifest = "Packages/manifest.json";
            if (File.Exists(unityManifest) && File.ReadLines(unityManifest).Any(line => line.Contains("vrcfury"))) {
                // Installed from disk for dev
                return false;
            }
            return true;
        });
        public static bool ShouldShow() {
            return shouldShow.Value;
        }

        public static void Upgrade() {
            Task.Run(() => VRCFExceptionUtils.ErrorDialogBoundaryAsync(UpgradeUnsafe));
        }

        private static async Task UpgradeUnsafe() {
            if (!ShouldShow()) {
                throw new Exception(
                    Tr("updateMenuItem.toUpdateVrcfuryOpen", AlcomUtils.GetName())
                );
            }
            
            Log(Tr("updateMenuItem.downloadingInstaller"));

            var url = "https://vrcfury.com/installer";
            var tempFile = await AsyncUtils.InMainThread(FileUtil.GetUniqueTempPathInProject) + ".unitypackage";
            try {
                using (var response = await HttpClient.GetAsync(url)) {
                    response.EnsureSuccessStatusCode();
                    using (var fs = new FileStream(tempFile, FileMode.CreateNew)) {
                        await response.Content.CopyToAsync(fs);
                    }
                }
            } catch (Exception e) {
                throw new Exception(Tr("updateMenuItem.failedToDownload", url, e.Message), e);
            }

            await AsyncUtils.InMainThread(() => {
                Log(Tr("updateMenuItem.importingInstaller"));
#if UNITY_6000_6_OR_NEWER
                UnityEditor.AssetPackage.Package.Import(tempFile, false);
#else
                AssetDatabase.ImportPackage(tempFile, false);
#endif
            });
        }

        private static void Log(string message) {
            Debug.Log(Tr("updateMenuItem.vrcfuryUpdater", message));
        }
    }
}
