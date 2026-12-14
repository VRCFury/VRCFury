using static VF.Localization.VFLocale;
using System;
using System.Collections.Generic;
using VRC.SDK3.Avatars.ScriptableObjects;
using ControlType = VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionsMenu.Control.ControlType;

namespace VF.Utils {
    internal static class VRCExpressionsMenuExtensions {
        public static string GetControlTypeLabel(this ControlType type) => type switch {
            ControlType.Button => Tr("vrcExpressionsMenuExtensions.button"),
            ControlType.Toggle => Tr("vrcExpressionsMenuExtensions.toggle"),
            ControlType.SubMenu => Tr("vrcExpressionsMenuExtensions.subMenu"),
            ControlType.TwoAxisPuppet => Tr("vrcExpressionsMenuExtensions.twoAxisPuppet"),
            ControlType.FourAxisPuppet => Tr("vrcExpressionsMenuExtensions.fourAxisPuppet"),
            ControlType.RadialPuppet => Tr("vrcExpressionsMenuExtensions.radialPuppet"),
            _ => type.ToString()
        };

        /**
         * This method is our primary way of iterating through menus. It needs to be recursion-aware,
         * since many avatars have recursion in their menus for some reason.
         */
        public static void ForEachMenu(
            this VRCExpressionsMenu root,
            Action<VRCExpressionsMenu,IList<string>> ForEachMenu = null,
            Func<VRCExpressionsMenu.Control,IList<string>,ForEachMenuItemResult> ForEachItem = null,
            bool dirtyAll = true
        ) {
            var stack = new Stack<Tuple<string[],VRCExpressionsMenu>>();
            var seen = new HashSet<VRCExpressionsMenu>();
            stack.Push(Tuple.Create(new string[]{}, root));
            while (stack.Count > 0) {
                var (path,menu) = stack.Pop();
                if (menu == null || seen.Contains(menu)) continue;
                seen.Add(menu);
                if (ForEachMenu != null)
                    ForEachMenu(menu, path);
                for (var i = 0; i < menu.controls.Count; i++) {
                    var item = menu.controls[i];
                    var itemPath = new List<string>();
                    itemPath.AddRange(path);
                    itemPath.Add(item.name);
                    var itemPathArr = itemPath.ToArray();

                    var recurse = true;
                    if (ForEachItem != null) {
                        var result = ForEachItem(item, itemPathArr);
                        if (result == ForEachMenuItemResult.Skip) {
                            recurse = false;
                        } else if (result == ForEachMenuItemResult.Delete) {
                            menu.controls.RemoveAt(i);
                            i--;
                            menu.Dirty();
                            recurse = false;
                        }
                    }
                    if (recurse && item.type == VRCExpressionsMenu.Control.ControlType.SubMenu) {
                        stack.Push(Tuple.Create(itemPathArr, item.subMenu));
                    }
                }
                if (dirtyAll) menu.Dirty();
            }
        }
        
        public enum ForEachMenuItemResult {
            Continue,
            Delete,
            Skip
        }

    }
}
