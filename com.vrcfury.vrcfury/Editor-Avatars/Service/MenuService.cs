using static VF.Localization.VFLocale;
using JetBrains.Annotations;
using System.Collections.Generic;
using System.Linq;
using VF.Builder;
using VF.Injector;
using VF.Utils;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace VF.Service {
    [VFService]
    internal class MenuService {
        [VFAutowired] private readonly GlobalsService globals;
        [VFAutowired] private readonly VRCAvatarDescriptor avatar;
        [VFAutowired] private readonly WorkLogService workLog;
        
        private MenuManager _menu;
        public MenuManager GetMenu() {
            if (_menu == null) {
                var origMenu = VRCAvatarUtils.GetAvatarMenu(avatar);
                if (globals.useOriginalAssets && origMenu != null) {
                    _menu = new MenuManager(origMenu, () => globals.currentMenuSortPosition);
                    return _menu;
                }
                var menu = VrcfObjectFactory.Create<VRCExpressionsMenu>();
                var initializing = true;
                var changes = new List<string>();
                workLog.AddSection(Tr("menuService.menuChanges"), () => changes.Select(change => "* " + change).Join('\n'));
                _menu = new MenuManager(
                    menu,
                    () => initializing ? 0 : globals.currentMenuSortPosition,
                    changes.Add
                );

                var source = Tr("menuService.avatarDescriptorOn", Tr("common.avatarDescriptor"), avatar.owner().GetDebugPath());
                BuildScope.Run(source, () => {
                    _menu.LogChange(Tr("menuService.createdTheAvatarS"));
                    if (origMenu != null) _menu.MergeMenu(origMenu);
                    VRCAvatarUtils.SetAvatarMenu(avatar, menu);
                });
                initializing = false;
            }
            return _menu;
        }

        [CanBeNull]
        public VRCExpressionsMenu GetReadOnlyMenu() {
            return VRCAvatarUtils.GetAvatarMenu(avatar);
        }
    }
}
