using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEditor;
using UnityEngine;
using VF.Utils;

namespace VF.Hooks.UnityFixes {
    /**
     * Unity reserves the same height for collapsed and expanded component headers, even though
     * only expanded headers draw a bottom border. Shorten the collapsed layout by one point.
     */
    internal static class CompactCollapsedInspectorHeadersHook {
        private abstract class Reflection : ReflectionHelper {
            public static readonly MethodInfo GetRect = typeof(GUILayoutUtility).VFStaticMethod(
                nameof(GUILayoutUtility.GetRect),
                new[] { typeof(GUIContent), typeof(GUIStyle) }
            );
            public static readonly HarmonyUtils.PatchObj Patch = HarmonyUtils.Patch(
                typeof(EditorGUILayout).VFStaticMethod(
                    nameof(EditorGUILayout.InspectorTitlebar),
                    new[] { typeof(bool), typeof(Editor) }
                ),
                (typeof(CompactCollapsedInspectorHeadersHook), nameof(Transpile)),
                HarmonyUtils.PatchMode.Transpiler
            );
        }

        private static float collapsedHeight;
        private static GUILayoutOption[] collapsedOptions;

        [VFInit]
        private static void Init() {
            if (ReflectionHelper.IsReady<Reflection>()) Reflection.Patch.apply();
        }

        private static IEnumerable<CodeInstruction> Transpile(IEnumerable<CodeInstruction> instructions) {
            foreach (var instruction in instructions) {
                if (instruction.Calls(Reflection.GetRect)) {
                    var loadExpanded = new CodeInstruction(OpCodes.Ldarg_0);
                    loadExpanded.labels.AddRange(instruction.labels);
                    instruction.labels.Clear();
                    yield return loadExpanded;
                    instruction.operand = typeof(CompactCollapsedInspectorHeadersHook).VFStaticMethod(nameof(GetHeaderRect));
                }
                yield return instruction;
            }
        }

        private static Rect GetHeaderRect(GUIContent content, GUIStyle style, bool expanded) {
            if (expanded || style.fixedHeight <= 1) return GUILayoutUtility.GetRect(content, style);

            var height = style.fixedHeight - 1;
            if (collapsedHeight != height) {
                collapsedOptions = new[] { GUILayout.Height(height) };
                collapsedHeight = height;
            }
            return GUILayoutUtility.GetRect(content, style, collapsedOptions);
        }
    }
}
