using static VF.Localization.VFLocale;
using System.Linq;
using VF.Builder;
using VF.Feature;
using VF.Feature.Base;
using VF.Injector;
using VF.Utils;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace VF.Service {
    [VFService]
    internal class FinalizeMenuService {
        [VFAutowired] private readonly MenuService menuService;
        private MenuManager menu => menuService.GetMenu();
        [VFAutowired] private readonly GlobalsService globals;
        
        [FeatureBuilderAction(FeatureOrder.FinalizeMenu)]
        public void Apply() {
            var menu = this.menu;
            var settingsBuilder = globals.allBuildersInRun.OfType<OverrideMenuSettingsBuilder>().FirstOrDefault();
            menu.SortMenu();

            foreach (var builder in globals.allBuildersInRun.OfType<ReorderMenuItemBuilder>()) {
                BuildScope.Run(
                    globals.DescribeFeature(builder),
                    () => menu.Reorder(builder.model.path, builder.model.position)
                );
            }
            
            BuildScope.Run(
                settingsBuilder != null ? globals.DescribeFeature(settingsBuilder) : Tr("finalizeMenuService.menuPagination"),
                () => MenuSplitter.SplitMenus(menu, settingsBuilder?.model)
            );

            menu.GetRaw().ForEachMenu(ForEachItem: (control, path) => {
                var itemPath = MenuManager.FormatPath(path);
                // Menu items with invalid types say "Button" in the editor, but do nothing in gesture manager
                // and in game, and cause av3emu to throw an exception
                if (!VRCFEnumUtils.IsValid(control.type)) {
                    var invalidType = (int)control.type;
                    control.type = VRCExpressionsMenu.Control.ControlType.Button;
                    menu.LogChange(Tr("finalizeMenuService.changedToButtonBecause", itemPath, invalidType));
                }

                // VRChat doesn't care, but SDK3ToCCKConverter crashes if there are any null parameters
                // on a submenu. GestureManager crashes if there's any null parameters on ANYTHING.
                if (control.parameter == null) {
                    control.parameter = new VRCExpressionsMenu.Control.Parameter() {
                        name = ""
                    };
                    menu.LogChange(Tr("finalizeMenuService.initializedTheMissingParameter", itemPath));
                }

                // Av3emulator crashes if subParameters is null
                if (control.subParameters == null) {
                    control.subParameters = new VRCExpressionsMenu.Control.Parameter[] { };
                    menu.LogChange(Tr("finalizeMenuService.initializedTheMissingSub", itemPath));
                }
                
                // The build will include assets and things from the linked submenu, even if the control
                // has been changed to something that isn't a submenu
                if (control.type != VRCExpressionsMenu.Control.ControlType.SubMenu) {
                    if (control.subMenu != null) {
                        menu.LogChange(Tr(
                            "finalizeMenuService.removedTheUnusedSubmenu",
                            itemPath,
                            control.type.GetControlTypeLabel()
                        ));
                    }
                    control.subMenu = null;
                }
                return VRCExpressionsMenuExtensions.ForEachMenuItemResult.Continue;
            });
        }
    }
}
