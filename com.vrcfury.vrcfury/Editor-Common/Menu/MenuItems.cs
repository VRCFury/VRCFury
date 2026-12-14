using static VF.Hooks.EditorMenuHook;
using static VF.Localization.VFLocale;
using System;
using UnityEditor.Compilation;

namespace VF.Menu {
    internal static class MenuItems {
        private const string ToolsRoot = "Tools/VRCFury/";
        internal const string Sps = "menuItems.sps";
        internal const string Utilities = "menuItems.utilities";
        internal const string Settings = "menuItems.settings";

        internal static void AddCommonCommands() {
            var tools = new MenuBuilder(ToolsRoot, 1310);
            if (tools.AddProjectItems()) tools.AddSeparator();

            void AddToolsSubmenu(string groupKey, Action<MenuBuilder> addSharedTools) {
                var submenu = tools.AddSubmenu(groupKey);
                addSharedTools(submenu);
                submenu.AddProjectItems();
            }

            AddToolsSubmenu(Sps, menu => {
                menu.Add("menuItems.createSocket", SpsMenuItem.RunSocket);
                menu.Add("menuItems.createPlug", SpsMenuItem.RunPlug);
            });

            AddToolsSubmenu(Settings, menu => {
                menu.AddToggle("menuItems.playMode", PlayModeMenuItem.Click, PlayModeMenuItem.Get);
                menu.AddToggle("menuItems.uploadMode", UseInUploadMenuItem.Click, UseInUploadMenuItem.Get);
            });

            AddToolsSubmenu(Utilities, menu => {
                menu.Add("menuItems.reserialize", ReserializeAllMenuItem.Reserialize);
                menu.Add("menuItems.recompileAll", RecompileAll);
                menu.AddToggle("menuItems.blockScriptImports", BlockScriptImportsMenuItem.Click, BlockScriptImportsMenuItem.Get);
                menu.AddToggle("menuItems.spsDevMode", SpsDevModeMenuItem.Click, SpsDevModeMenuItem.Get);
                menu.AddToggle("menuItems.sceneDirtyLogger", SceneDirtyLoggerMenuItem.Click, SceneDirtyLoggerMenuItem.Get);
                menu.AddToggle("menuItems.logVfInitTimings", VfInitTimingLoggerMenuItem.Click, VfInitTimingLoggerMenuItem.Get);
            });

            var gameObject = new MenuBuilder("GameObject/VRCFury/", 40);
            gameObject.Add("spsMenuItem.createSpsSocket", SpsMenuItem.RunSocket);
            gameObject.Add("spsMenuItem.createSpsPlug", SpsMenuItem.RunPlug);

            var assets = new MenuBuilder("Assets/VRCFury/", 1000);
            assets.Add(
                LogSelectionReferencesMenuItem.TitleKey,
                LogSelectionReferencesMenuItem.RunProject,
                LogSelectionReferencesMenuItem.ValidateProject
            );
        }

        internal static string GetToolsPath(string groupKey, string labelKey) =>
            ToolsRoot + (groupKey == null ? "" : Tr(groupKey) + "/") + Tr(labelKey);

        private static void RecompileAll() {
            CompilationPipeline.RequestScriptCompilation(RequestScriptCompilationOptions.CleanBuildCache);
        }
    }
}
