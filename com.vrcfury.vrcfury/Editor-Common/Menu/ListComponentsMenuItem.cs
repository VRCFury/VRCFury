using static VF.Localization.VFLocale;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using VF.Component;
using VF.Hooks;
using VF.Model;
using VF.Utils;

namespace VF.Menu {
    internal static class ListComponentsMenuItem {
        [VFInit]
        private static void InitHierarchyMenu() {
            EditorMenuHook.AddHierarchyCommand(
                "listComponentsMenuItem.listAllComponents",
                _ => true,
                obj => ListChildComponents(obj)
            );
        }

        private static void ListChildComponents(VFGameObject obj) {
            VRCFuryBuildContext.Run(() => {
                if (obj == null) return;
                var list = new List<string>();
                foreach (var c in obj.GetComponentsInSelfAndChildren()) {
                    if (c == null || c is Transform) continue;
                    var type = c.GetType().Name;
                    if (c is VRCFury vf) {
                        type += " (" + vf.GetAllFeatures().Select(f => f.GetType().Name).Join(',') + ")";
                    }
                    list.Add(Tr("listComponentsMenuItem.in", type, c.owner().GetPath(obj)));
                }

                var output = Tr(
                    "listComponentsMenuItem.listOfComponentsOn",
                    obj.GetDebugPath(),
                    list.Join('\n')
                );
                GUIUtility.systemCopyBuffer = output;

                DialogUtils.DisplayDialog(
                    Tr("listComponentsMenuItem.debug"),
                    Tr("listComponentsMenuItem.foundComponentsInAnd", list.Count, obj.name),
                    Tr("common.ok")
                );
            });
        }
    }
}
