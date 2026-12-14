using static VF.Localization.VFLocale;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VF.Injector;
using Object = UnityEngine.Object;

namespace VF.Utils {
    [VFService]
    internal class WorkLogService {
        private readonly Dictionary<Object, bool> savedAssets = new();
        private readonly List<(string title, Func<string> body)> additionalSections = new();
        private readonly List<string> notes = new();

        public void RecordSavedAsset(Object obj, bool isMainAsset) {
            if (obj is AnimatorTransitionBase
                || obj is Motion
                || obj is AnimatorState
                || obj is StateMachineBehaviour
                || obj is AnimatorStateMachine
                || obj is AvatarMask) {
                // Controller internals are covered by the controller's worklog.
                return;
            }

            var workLog = obj.GetWorkLog();
            if (workLog.Count <= 0) return;

            savedAssets[obj] = isMainAsset;
        }

        public void AddSection(string title, string body) {
            AddSection(title, () => body);
        }

        public void AddSection(string title, Func<string> body) {
            additionalSections.Add((title, body));
        }

        public void AddNote(string note) {
            notes.Add(note);
        }

        public void Write(string outputDir) {
            if (savedAssets.Count == 0 && additionalSections.Count == 0 && notes.Count == 0) return;
            VRCFuryAssetDatabase.CreateFolder(outputDir);

            var manifestPath = VRCFuryAssetDatabase.GetUniquePath(outputDir, "_ work-log", "txt");
            var builder = new StringBuilder();
            string GetName(Object obj, bool isMainAsset) {
                var path = VRCFuryAssetDatabase.GetAssetPath(obj);
                return isMainAsset ? path : $"{path} ({obj.name})";
            }
            foreach (var entry in savedAssets
                         .Where(entry => entry.Key != null)
                         .Select(entry => (name: GetName(entry.Key, entry.Value), workLog: entry.Key.GetWorkLog()))
                         .Where(entry => entry.workLog.Count > 0)
                         .OrderBy(entry => entry.name)) {
                builder.AppendLine($"{entry.name}:");

                foreach (var item in entry.workLog) {
                    var singleLine = item?.Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ');
                    builder.AppendLine($"* {singleLine}");
                }
                builder.AppendLine();
            }
            foreach (var (title, body) in additionalSections) {
                builder.AppendLine($"{title}:");
                builder.AppendLine(body());
                builder.AppendLine();
            }
            if (notes.Count > 0) {
                builder.AppendLine(Tr("workLogService.notes"));
                foreach (var note in notes) {
                    var indented = note?.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", Environment.NewLine + "  ");
                    builder.AppendLine($"* {indented}");
                }
                builder.AppendLine();
            }
            builder.AppendLine();

            File.WriteAllText(manifestPath, builder.ToString());
            AssetDatabase.ImportAsset(manifestPath, ImportAssetOptions.ForceSynchronousImport);
            savedAssets.Clear();
            additionalSections.Clear();
            notes.Clear();
        }
    }
}
