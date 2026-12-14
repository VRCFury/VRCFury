using static VF.Localization.VFLocale;
using System.Linq;
using UnityEditor;
using VF.Builder;
using VF.Builder.Haptics;
using VF.Component;
using VF.Exceptions;
using VF.Utils;

namespace VF.Menu {
    internal static class SpsMenuItem {
        [MenuItem("GameObject/VRCFury/Create SPS Socket", priority = 40)]
        [MenuItem(MenuItems.createSocket, priority = MenuItems.createSocketPriority)]
        public static void RunSocket() {
            VRCFuryBuildContext.Run(() => {
                Create(false);
            });
        }

        [MenuItem("GameObject/VRCFury/Create SPS Plug", priority = 41)]
        [MenuItem(MenuItems.createPlug, priority = MenuItems.createPlugPriority)]
        public static void RunPlug() {
            VRCFuryBuildContext.Run(() => {
                Create(true);
            });
        }

        private static string DialogTitle => Tr("spsMenuItem.dialogTitle");

        private static void Create(bool plug) {
            var newObj = GameObjects.Create(plug ? "SPS Plug" : "SPS Socket", Selection.activeTransform);

            if (plug) {
                newObj.AddComponent<VRCFuryHapticPlug>();
            } else {
                newObj.AddComponent<VRCFuryHapticSocket>();
            }

            Tools.pivotRotation = PivotRotation.Local;
            Tools.pivotMode = PivotMode.Pivot;
            Tools.current = Tool.Move;
            Selection.SetActiveObjectWithContext(newObj, newObj);
            //SceneView.FrameLastActiveSceneView();

            var componentLabel = Tr(plug ? "spsMenuItem.plug" : "spsMenuItem.socket");
            DialogUtils.DisplayDialog(
                DialogTitle,
                Tr("spsMenuItem.createdDonTForget", componentLabel),
                Tr("common.ok")
            );

            var sv = EditorWindowFinder.GetWindows<SceneView>().FirstOrDefault();
            if (sv != null) sv.drawGizmos = true;
        }
    }
}
