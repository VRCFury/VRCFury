using System.Linq;
using UnityEditor;
using UnityEngine;
using VRC.SDK3.Avatars.ScriptableObjects;
using VF.Utils;

namespace VF.Hooks.VrcsdkFixes {
    /**
     * Several SDK inspectors assign fields directly. Tell Unity about those edits so it saves them.
     * https://feedback.vrchat.com/sdk-bug-reports/p/vrc-animator-tracking-control-does-not-save-and-reverts-on-unity-restart
     */
    internal static class FixInspectorSavingHook {
        private abstract class Reflection : ReflectionHelper {
            public static readonly HarmonyUtils.PatchObj[] InspectorPatches = new[] {
                "VRCAnimatorTrackingControlEditor",
                "VRCAnimatorLocomotionControlEditor",
                "VRCAnimatorSetViewEditor",
                "VRCAvatarPlayerStationEditor3",
#if !VRCSDK_HAS_UI_TOOLKIT_EXPRESSION_PARAMETER_INSPECTOR
                ParameterEditor,
#endif
            }.SelectMany(editor => new[] {
                HarmonyUtils.Patch(
                    typeof(FixInspectorSavingHook),
                    nameof(BeginInspector),
                    editor,
                    "OnInspectorGUI"
                ),
                HarmonyUtils.Patch(
                    typeof(FixInspectorSavingHook),
                    nameof(EndInspector),
                    editor,
                    "OnInspectorGUI",
                    HarmonyUtils.PatchMode.Finalizer
                )
            }).ToArray();
        }

        private abstract class ParameterReflection : ReflectionHelper {
            public static readonly HarmonyUtils.PatchObj CaptureParameters = HarmonyUtils.Patch(
                typeof(FixInspectorSavingHook),
                nameof(BeginParameterEdit),
                ParameterEditor,
                ParameterMethod
            );

            public static readonly HarmonyUtils.PatchObj SaveParameters = HarmonyUtils.Patch(
                typeof(FixInspectorSavingHook),
                nameof(EndParameterEdit),
                ParameterEditor,
                ParameterMethod,
                HarmonyUtils.PatchMode.Postfix
            );
        }

#if VRCSDK_HAS_UI_TOOLKIT_EXPRESSION_PARAMETER_INSPECTOR
        private const string ParameterEditor = "VRC.SDK3.Editor.VRCExpressionParametersEditor";
        private const string ParameterMethod = "AddParameters";
#else
        private const string ParameterEditor = "VRCExpressionParametersEditor";
        private const string ParameterMethod = "InitExpressionParameters";
#endif

        [VFInit]
        private static void Init() {
            if (ReflectionHelper.IsReady<Reflection>()) {
                foreach (var patch in Reflection.InspectorPatches) patch.apply();
            }
            if (ReflectionHelper.IsReady<ParameterReflection>()) {
                ParameterReflection.CaptureParameters.apply();
                ParameterReflection.SaveParameters.apply();
            }
        }

        private static void BeginInspector(out bool __state) {
            // Isolate changes made by this inspector from earlier controls in the same GUI event.
            __state = GUI.changed;
            GUI.changed = false;
        }

        private static void EndInspector(Editor __instance, bool __state) {
            var changed = GUI.changed;
            GUI.changed = __state || changed;
            if (!changed || __instance.target == null) return;

            var target = __instance.target;
            if (target is UnityEngine.Component && PrefabUtility.IsPartOfPrefabInstance(target)) {
                PrefabUtility.RecordPrefabInstancePropertyModifications(target);
            }
            EditorUtility.SetDirty(target);
        }

        private static void BeginParameterEdit(Editor __instance, out VRCExpressionParameters.Parameter[] __state) {
            __state = ((VRCExpressionParameters)__instance.target).parameters;
        }

        private static void EndParameterEdit(Editor __instance, VRCExpressionParameters.Parameter[] __state) {
            var target = (VRCExpressionParameters)__instance.target;
            // The SDK replaces the array only when the operation changes the list.
            if (!ReferenceEquals(__state, target.parameters)) EditorUtility.SetDirty(target);
        }
    }
}
