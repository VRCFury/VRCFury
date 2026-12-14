using static VF.Localization.VFLocale;
using System.IO;
using System.Threading;
using UnityEditor;
using UnityEngine;
using VF.Hooks.UdonCleaner;
using VF.Utils;

namespace VF.Menu {
    internal static class UdonCleanerMenuItem {
        private static readonly object initLock = new object();
        private static int loaded;
        private static bool enabled;

        private static void EnsureLoaded() {
            if (Volatile.Read(ref loaded) == 1) return;
            lock (initLock) {
                if (loaded == 1) return;
                enabled = File.Exists(GetFlagPath());
                Volatile.Write(ref loaded, 1);
            }
        }

#if UNITY_2021_2_OR_NEWER
        public class PostProcessor : AssetPostprocessor {
            private static void OnPostprocessAllAssets(string[] importedAssets, string[] deletedAssets, string[] movedAssets, string[] movedFromAssetPaths, bool didDomainReload) {
                if (!didDomainReload) return;
                if (!File.Exists(GetUninstallFlagPath())) return;
                File.Delete(GetUninstallFlagPath());
                UdonCleanerUninstaller.Uninstall();
                EditorUtility.RequestScriptReload();
            }
        }
#endif

        private static string GetFlagPath() {
            var projectRoot = Directory.GetParent(Application.dataPath)?.FullName ?? "";
            return Path.Combine(projectRoot, "ProjectSettings", "VRCFury.SimplifyUdonSerialization.flag");
        }

        private static string GetUninstallFlagPath() {
            var projectRoot = Directory.GetParent(Application.dataPath)?.FullName ?? "";
            return Path.Combine(projectRoot, "ProjectSettings", "VRCFury.UninstallUdonCleaner.flag");
        }

        public static bool Get() {
            EnsureLoaded();
            return enabled;
        }

        [MenuItem(MenuItems.udonCleaner, priority = MenuItems.udonCleanerPriority)]
        private static void Click() {
            var next = !Get();
            if (next) {
                var ok = DialogUtils.DisplayDialog(
                    Tr("udonCleanerMenuItem.warning"),
                    Tr("udonCleanerMenuItem.warningThisVrcfuryFeature"),
                    Tr("udonCleanerMenuItem.yesEnableIt"),
                    Tr("common.cancel")
                );
                if (!ok) return;
                var flagPath = GetFlagPath();
                File.WriteAllText(flagPath, "enabled");
                lock (initLock) {
                    enabled = true;
                    Volatile.Write(ref loaded, 1);
                }
                EditorUtility.RequestScriptReload();
            } else {
                var ok = DialogUtils.DisplayDialog(
                    Tr("udonCleanerMenuItem.warning"),
                    Tr("udonCleanerMenuItem.toUninstallUdonCleaner"),
                    Tr("udonCleanerMenuItem.yesRemoveUdonCleaner"),
                    Tr("common.cancel")
                );
                if (!ok) return;
                var flagPath = GetFlagPath();
                if (File.Exists(flagPath)) {
                    File.Delete(flagPath);
                }
                lock (initLock) {
                    enabled = false;
                    Volatile.Write(ref loaded, 1);
                }
                File.WriteAllText(GetUninstallFlagPath(), "flag");
                EditorUtility.RequestScriptReload();
            }
        }

        [MenuItem(MenuItems.udonCleanerUninstallAgain, priority = MenuItems.udonCleanerUninstallAgainPriority)]
        private static void ClickUninstallAgain() {
            if (Get()) {
                DialogUtils.DisplayDialog(
                    Tr("udonCleanerMenuItem.warning"),
                    Tr("udonCleanerMenuItem.youCanTRun"),
                    Tr("common.ok")
                );
                return;
            }
            var ok = DialogUtils.DisplayDialog(
                Tr("udonCleanerMenuItem.warning"),
                Tr("udonCleanerMenuItem.onlyRunThisIf"),
                Tr("udonCleanerMenuItem.yesIMSure"),
                Tr("common.cancel")
            );
            if (!ok) return;
            UdonCleanerUninstaller.Uninstall();
            EditorUtility.RequestScriptReload();
        }

        [MenuItem(MenuItems.udonCleaner, true)]
        private static bool Validate() {
            UnityEditor.Menu.SetChecked(MenuItems.udonCleaner, Get());
            return true;
        }
    }
}
