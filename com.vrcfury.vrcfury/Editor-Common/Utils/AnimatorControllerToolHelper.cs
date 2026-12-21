using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Animations;

namespace VF.Utils {
    public static class AnimatorControllerToolHelper {
        private abstract class Reflection : ReflectionHelper {
            public static readonly Type AnimatorControllerTool = ReflectionUtils.GetTypeFromAnyAssembly("UnityEditor.Graphs.AnimatorControllerTool");
            public static readonly PropertyInfo AnimatorControllerToolAnimatorController = AnimatorControllerTool?
                .VFProperty("animatorController");
            public static readonly PropertyInfo SelectedLayer = AnimatorControllerTool?.VFProperty("selectedLayerIndex");
            public static readonly MethodInfo AddBreadCrumb = AnimatorControllerTool?.VFMethod("AddBreadCrumb");
            public static readonly MethodInfo FrameSelection = AnimatorControllerTool?.VFMethod("FrameSelection");
        }

        /** Unity only highlights selected states in the currently visible state machine. */
        internal static void FocusState(AnimatorState state) {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(AssetDatabase.GetAssetPath(state));
            if (controller == null || !ReflectionHelper.IsReady<Reflection>()) {
                Selection.activeObject = state;
                return;
            }
            var window = EditorWindow.GetWindow(Reflection.AnimatorControllerTool);
            Reflection.AnimatorControllerToolAnimatorController.SetValue(window, controller);
            var path = new List<AnimatorStateMachine>();
            var index = Array.FindIndex(controller.layers, layer => Find(layer.stateMachine));
            if (index >= 0) {
                Reflection.SelectedLayer.SetValue(window, index);
                foreach (var machine in path.Skip(1)) {
                    Reflection.AddBreadCrumb.Invoke(window, new object[] { machine, true });
                }
            }
            Selection.activeObject = state;
            window.Focus();
            EditorApplication.delayCall += () => {
                if (window != null && Selection.activeObject == state) Reflection.FrameSelection.Invoke(window, null);
            };

            bool Find(AnimatorStateMachine machine) {
                if (machine == null || path.Contains(machine)) return false;
                path.Add(machine);
                if (machine.states.Any(s => s.state == state) || machine.stateMachines.Any(m => Find(m.stateMachine))) return true;
                path.RemoveAt(path.Count - 1);
                return false;
            }
        }

        public static AnimatorController GetPreviewedAnimatorController() {
            var tool = EditorWindowFinder.GetWindows(Reflection.AnimatorControllerTool).FirstOrDefault();
            if (tool == null) return null;
            return Reflection.AnimatorControllerToolAnimatorController.GetValue(tool) as AnimatorController;
        }
    }
}
