using static VF.Localization.VFLocale;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using VF.Injector;
using VF.Utils;
using VF.Utils.Controller;

namespace VF.Service {
    [VFService]
    internal class AnimationBindingReportService {
        private readonly Dictionary<(Motion source, string generatedName), HashSet<string>> changesByClip = new();

        public void AddChange(VFClip clip, string change) {
            var source = clip.GetSourceAsset();
            var key = (source, generatedName: source == null ? clip.name : null);
            changesByClip.GetOrCreate(key, () => new HashSet<string>()).Add(change);
        }

        public void WriteTo(WorkLogService workLog) {
            if (changesByClip.Count == 0) return;
            var clips = changesByClip.Select(pair => (
                name: pair.Key.source?.GetPathAndName() ?? pair.Key.generatedName,
                changes: pair.Value
            ));
            var report = new StringBuilder();
            foreach (var clip in clips.OrderBy(clip => clip.name, StringComparer.Ordinal)) {
                if (report.Length > 0) report.Append('\n');
                report.Append("* ").Append(clip.name);
                foreach (var change in clip.changes.OrderBy(change => change, StringComparer.Ordinal)) {
                    report.Append("\n  - ").Append(change);
                }
            }
            workLog.AddSection(Tr("animationBindingReportService.animationBindingChanges"), report.ToString());
            changesByClip.Clear();
        }
    }
}
