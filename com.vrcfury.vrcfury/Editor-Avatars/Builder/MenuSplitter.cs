using static VF.Localization.VFLocale;
using System.Linq;
using UnityEngine;
using VF.Model.Feature;
using VF.Utils;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace VF.Builder {
    
    /**
     * This is responsible for fixing pagination for menus before / after VRCFury is done with them.
     * It is capable of splitting menus with more than the maximum allowed controls into separate pages,
     * and also capable of re-joining them back into oversized menus again.
     */
    internal static class MenuSplitter {
        public static void SplitMenus(MenuManager manager, OverrideMenuSettings menuSettings) {
            var nextText = "Next";
            Texture2D nextIcon = null;
            if (menuSettings != null) {
                if (!string.IsNullOrEmpty(menuSettings.nextText)) nextText = menuSettings.nextText;
                nextIcon = menuSettings.nextIcon?.Get();
            }
            var maxControlsPerPage = GetMaxControlsPerPage();
            var icon = nextIcon != null ? Tr("menuManager.withIcon", nextIcon.GetPathAndName()) : "";
            manager.GetRaw().ForEachMenu((menu, path) => {
                var page = menu;
                var pageNum = 1;
                var menuPath = path.Count == 0 ? Tr("menuSplitter.theRootMenu") : MenuManager.FormatPath(path);
                while (page.controls.Count > maxControlsPerPage) {
                    var controlCount = page.controls.Count;
                    var nextPage = VrcfObjectFactory.Create<VRCExpressionsMenu>();
                    nextPage.name = $"{menu.name} (Page {pageNum + 1})";
                    while (page.controls.Count > maxControlsPerPage - 1) {
                        nextPage.controls.Insert(0, page.controls[page.controls.Count - 1]);
                        page.controls.RemoveAt(page.controls.Count - 1);
                    }
                    var kept = FormatControls(page);
                    page.controls.Add(new VRCExpressionsMenu.Control() {
                        name = nextText,
                        icon = nextIcon,
                        type = VRCExpressionsMenu.Control.ControlType.SubMenu,
                        subMenu = nextPage
                    });
                    manager.LogChange(
                        Tr(
                            "menuSplitter.splitPageBecauseControls",
                            menuPath,
                            pageNum,
                            controlCount,
                            maxControlsPerPage,
                            kept,
                            nextText,
                            icon,
                            pageNum + 1
                        )
                    );
                    page = nextPage;
                    pageNum++;
                }
                if (pageNum > 1) {
                    manager.LogChange(Tr("menuSplitter.pageContains", menuPath, pageNum, FormatControls(page)));
                }
            });
        }

        private static string FormatControls(VRCExpressionsMenu menu) =>
            string.Join(", ", menu.controls.Select(control => $"\"{control.name}\""));

        private static int GetMaxControlsPerPage() {
            var num = VRCExpressionsMenu.MAX_CONTROLS;
            // In some SDK releases, this seems to be an unreasonable number. Auto-correct it to 8 in that case.
            if (num > 1000) {
                num = 8;
            }
            return num;
        }
    }
}
