using static VF.Localization.VFLocale;
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using UnityEditor;
using VF.Utils;
using Debug = UnityEngine.Debug;

namespace VF.Exceptions {
    internal static class VRCFExceptionUtils {
        public static string NewerVrcsdkRequired => Tr("vrcfExceptionUtils.newerVrcsdkRequired");

        public static Exception GetGoodCause(Exception e) {
            while (e is TargetInvocationException && e.InnerException != null) {
                e = e.InnerException;
            }

            return e;
        }

        public static async Task ErrorDialogBoundaryAsync(Func<Task> go) {
            try {
                await go();
            } catch(Exception e) {
                await AsyncUtils.InMainThread(() => {
                    DisplayErrorPopup(e);
                });
            }
        }

        public static bool ErrorDialogBoundary(Action go) {
            try {
                go();
            } catch(Exception e) {
                DisplayErrorPopup(e);
                return false;
            }

            return true;
        }

        private static void DisplayErrorPopup(Exception e) {
            Debug.LogException(e);
                
            var sneaky = SneakyException.GetFromStack(e);
            if (sneaky != null) {
                EditorUtility.DisplayDialog(
                    Tr("vrcfExceptionUtils.avatarError"),
                    sneaky.Message,
                    Tr("common.ok")
                );
            } else {
                var message = GetGoodCause(e).Message.Trim();
                
                var output = Tr("vrcfExceptionUtils.vrcfuryEncounteredAnError");
                if (!string.IsNullOrWhiteSpace(message)) output += "\n\n" + message;

                DialogUtils.DisplayDialog(
                    Tr("vrcfExceptionUtils.vrcfuryError"),
                    output,
                    Tr("common.ok"),
                    ex: e
                );
            }
        }

        public static string GetClosestVrcfuryLine(Exception e) {
            var causes = new List<Exception>();
            var current = e;
            while (current != null) {
                causes.Add(current);
                current = current.InnerException;
            }
            causes.Reverse();
            foreach (var cause in causes) {
                var stack = new System.Diagnostics.StackTrace(cause, true);
                var frames = stack.GetFrames();
                if (frames == null) continue;
                foreach (var frame in frames) {
                    if (frame.GetMethod()?.DeclaringType?.FullName?.StartsWith("VF") ?? false) {
                        var filename = Path.GetFileName(frame.GetFileName());
                        return
                            Tr(
                                "vrcfExceptionUtils.at",
                                frame.GetMethod().Name,
                                filename,
                                frame.GetFileLineNumber(),
                                frame.GetFileColumnNumber()
                            );
                    }
                }
            }
            return "";
        }
    }
}
