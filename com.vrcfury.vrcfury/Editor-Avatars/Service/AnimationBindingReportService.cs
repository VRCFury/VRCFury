using System.Collections.Generic;
using System.Linq;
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
            var lines = clips.OrderBy(clip => clip.name).SelectMany(clip =>
                new[] { $"* {clip.name}" }.Concat(clip.changes.OrderBy(change => change).Select(change => $"  - {change}")));
            workLog.AddSection("Animation Binding Changes", lines.Join('\n'));
            changesByClip.Clear();
        }
    }
}
