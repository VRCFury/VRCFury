using static VF.Localization.VFLocale;
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEditor.SceneManagement;
using UnityEngine;
using VF.Hooks;

namespace VF.Menu {
    internal static class MenuItems {
        private const string prefix = "Tools/VRCFury/";
        
        public const string update = prefix + "Update VRCFury";
        public const int updatePriority = 1000;

        public const string testCopy = prefix + "Build an Editor Test Copy";
        public const int testCopyPriority = 1221;

        public const string sps = prefix + "SPS/";
        public const int spsPriority = 1310;
        public const string createSocket = sps + "Create Socket";
        public const int createSocketPriority = spsPriority;
        public const string createPlug = sps + "Create Plug";
        public const int createPlugPriority = spsPriority + 1;
        public const string upgradeLegacyHaptics = sps + "Upgrade DPS to SPS";
        public const int upgradeLegacyHapticsPriority = spsPriority + 2;

        public const string utilities = prefix + "Utilities/";
        public const int utilitiesPriority = 1311;
        public const string nukeZawoo = utilities + "Nuke Zawoo";
        public const int nukeZawooPriority = utilitiesPriority;
        public const string detectDuplicatePhysbones = utilities + "Detect Duplicate Physbones";
        public const int detectDuplicatePhysbonesPriority = utilitiesPriority + 3;
        public const string reserialize = utilities + "Reserialize All VRCFury Assets";
        public const int reserializePriority = utilitiesPriority + 4;
        public const string debugCopy = utilities + "Make debug copy during build";
        public const int debugCopyPriority = utilitiesPriority + 6;
        public const string recompileAll = utilities + "Recompile all scripts";
        public const int recompileAllPriority = utilitiesPriority + 7;
        public const string blockScriptImports = utilities + "Block Script Imports";
        public const int blockScriptImportsPriority = utilitiesPriority + 8;
        public const string disableDbtMerging = utilities + "Disable DBT Merging";
        public const int disableDbtMergingPriority = utilitiesPriority + 9;
        public const string spsDevMode = utilities + "Enable SPS Internal Dev Mode";
        public const int spsDevModePriority = utilitiesPriority + 10;
        public const string udonCleanerUninstallAgain = utilities + "Re-run Udon Cleaner Uninstall";
        public const int udonCleanerUninstallAgainPriority = utilitiesPriority + 11;
        public const string applySuperSampledUiMaterialOverrides = utilities + "Apply VRCSuperSampledUIMaterial Overrides";
        public const int applySuperSampledUiMaterialOverridesPriority = utilitiesPriority + 13;
        public const string sceneDirtyLogger = utilities + "Log why Scene is dirtied";
        public const int sceneDirtyLoggerPriority = utilitiesPriority + 14;
        public const string logVfInitTimings = utilities + "Log Timings";
        public const int logVfInitTimingsPriority = utilitiesPriority + 16;
        public const string logAvatarPreprocessors = utilities + "Log Avatar Preprocessors";
        public const int logAvatarPreprocessorsPriority = utilitiesPriority + 17;

        public const string settings = prefix + "Settings/";
        public const int settingsPriority = 1312;
        public const string playMode = settings + "Enable VRCFury in play mode";
        public const int playModePriority = settingsPriority;
        public const string uploadMode = settings + "Enable VRCFury for uploads";
        public const int uploadModePriority = settingsPriority + 1;
        public const string constrainedProportions = settings + "Automatically enable Constrained Proportions";

        public const int constrainedProportionsPriority = settingsPriority + 100;
        public const string hapticToggle = settings + "Enable SPS Haptics";
        public const int hapticTogglePriority = settingsPriority + 101;
        public const string dpsAutoUpgrade = settings + "Automatically upgrade DPS and TPS to SPS";
        public const int dpsAutoUpgradePriority = settingsPriority + 102;
        public const string boundingBoxFix = settings + "Automatically fix bounding boxes";
        public const int boundingBoxFixPriority = settingsPriority + 103;
        public const string autoUpgradeConstraints = settings + "Automatically upgrade to VRC Constraints";
        public const int autoUpgradeConstraintsPriority = settingsPriority + 104;
        public const string unpackWarning = settings + "Warn when unpacking prefabs";
        public const int unpackWarningPriority = settingsPriority + 105;
        public const string alignMobile = settings + "Align Mobile Parameters to match Desktop";
        public const int alignMobilePriority = settingsPriority + 106;
        public const string udonCleaner = settings + "Enable Udon Cleaner (Alpha)";
        public const int udonCleanerPriority = settingsPriority + 108;
        
        public const string compressHeader = settings + "When avatar is over parameter limit:";
        public const int compressHeaderPriority = settingsPriority + 200;
        public const string compressCompress = settings + "Compress parameters to fit";
        public const int compressCompressPriority = settingsPriority + 201;
        public const string compressAsk = settings + "Ask";
        public const int compressAskPriority = settingsPriority + 202;
        public const string compressFail = settings + "Fail the build (Vanilla Behaviour)";
        public const int compressFailPriority = settingsPriority + 203;

        private static readonly Dictionary<string, string> toolsLabelKeys = new(StringComparer.Ordinal) {
            [update] = "menuItems.update",
            [testCopy] = "menuItems.testCopy",
            [createSocket] = "menuItems.createSocket",
            [createPlug] = "menuItems.createPlug",
            [upgradeLegacyHaptics] = "menuItems.upgradeLegacyHaptics",
            [detectDuplicatePhysbones] = "menuItems.detectDuplicatePhysbones",
            [reserialize] = "menuItems.reserialize",
            [debugCopy] = "menuItems.debugCopy",
            [recompileAll] = "menuItems.recompileAll",
            [blockScriptImports] = "menuItems.blockScriptImports",
            [disableDbtMerging] = "menuItems.disableDbtMerging",
            [spsDevMode] = "menuItems.spsDevMode",
            [udonCleanerUninstallAgain] = "menuItems.udonCleanerUninstallAgain",
            [applySuperSampledUiMaterialOverrides] = "menuItems.applySuperSampledUiMaterialOverrides",
            [sceneDirtyLogger] = "menuItems.sceneDirtyLogger",
            [logVfInitTimings] = "menuItems.logVfInitTimings",
            [logAvatarPreprocessors] = "menuItems.logAvatarPreprocessors",
            [playMode] = "menuItems.playMode",
            [uploadMode] = "menuItems.uploadMode",
            [constrainedProportions] = "menuItems.constrainedProportions",
            [hapticToggle] = "menuItems.hapticToggle",
            [dpsAutoUpgrade] = "menuItems.dpsAutoUpgrade",
            [boundingBoxFix] = "menuItems.boundingBoxFix",
            [autoUpgradeConstraints] = "menuItems.autoUpgradeConstraints",
            [unpackWarning] = "menuItems.unpackWarning",
            [alignMobile] = "menuItems.alignMobile",
            [udonCleaner] = "menuItems.udonCleaner",
            [compressHeader] = "menuItems.compressHeader",
            [compressCompress] = "menuItems.compressCompress",
            [compressAsk] = "menuItems.compressAsk",
            [compressFail] = "menuItems.compressFail",
        };
        private static readonly Lazy<Dictionary<string, (int priority, Action execute, Func<bool> validate)>> toolsCommands =
            new(FindToolsCommands);
        private static readonly Dictionary<string, string> activeToolsPaths = new(StringComparer.Ordinal);

        private static Dictionary<string, (int priority, Action execute, Func<bool> validate)> FindToolsCommands() {
            var commands = new Dictionary<string, (int priority, Action execute, Func<bool> validate)>(StringComparer.Ordinal);
            foreach (var method in TypeCache.GetMethodsWithAttribute<MenuItem>()) {
                foreach (var item in method.GetCustomAttributes<MenuItem>(false)) {
                    if (!toolsLabelKeys.ContainsKey(item.menuItem)) continue;
                    commands.TryGetValue(item.menuItem, out var command);
                    if (item.validate) {
                        command.validate = (Func<bool>)method.CreateDelegate(typeof(Func<bool>));
                    } else {
                        command.priority = item.priority;
                        command.execute = (Action)method.CreateDelegate(typeof(Action));
                    }
                    commands[item.menuItem] = command;
                }
            }
            return commands;
        }

        internal static void RegisterToolsCommand(string path, int priority, Action execute) =>
            toolsCommands.Value.Add(path, (priority, execute, null));

        internal static void RefreshToolsMenu() {
            if (!AddComponentHook.CanEditMenus) return;
            var menuPaths = new HashSet<string>(AddComponentHook.List("Tools/VRCFury"), StringComparer.Ordinal);
            foreach (var (path, command) in toolsCommands.Value) {
                var previousPath = GetToolsPath(path);
                var localizedPath = LocalizeToolsPath(path);
                activeToolsPaths[path] = localizedPath;
                if (!menuPaths.Contains(localizedPath)) {
                    AddComponentHook.Add(localizedPath, command.priority, command.execute, command.validate);
                }
                if (localizedPath != path && menuPaths.Remove(path)) AddComponentHook.Remove(path);
                if (localizedPath != previousPath && menuPaths.Remove(previousPath)) AddComponentHook.Remove(previousPath);
            }
        }

        private static string LocalizeToolsPath(string path) {
            if (Current == English) return path;
            var group = path.StartsWith(sps, StringComparison.Ordinal) ? Tr("menuItems.sps") + "/"
                : path.StartsWith(utilities, StringComparison.Ordinal) ? Tr("menuItems.utilities") + "/"
                : path.StartsWith(settings, StringComparison.Ordinal) ? Tr("menuItems.settings") + "/"
                : "";
            return prefix + group + Tr(toolsLabelKeys[path]);
        }

        internal static string GetToolsPath(string path) =>
            activeToolsPaths.TryGetValue(path, out var activePath) ? activePath : path;

        internal static void SetChecked(string path, bool value) => UnityEditor.Menu.SetChecked(GetToolsPath(path), value);
        
#if UNITY_2021_1_OR_NEWER
        [MenuItem(recompileAll, priority = recompileAllPriority)]
        private static void RecompileAll() {
            CompilationPipeline.RequestScriptCompilation(RequestScriptCompilationOptions.CleanBuildCache);
        }
#endif

        public static void AddHierarchyCommand(
            string labelKey,
            Func<GameObject, bool> show,
            Action<GameObject> run
        ) {
            SceneHierarchyHooks.addItemsToGameObjectContextMenu += (menu, obj) => {
                if (obj == null || !show(obj)) return;
                var label = Tr(labelKey);
                menu.AddItem(new GUIContent(Tr("menuItems.vrcfury", label)), false, () => {
                    if (obj != null) run(obj);
                });
            };
        }

    }
}
