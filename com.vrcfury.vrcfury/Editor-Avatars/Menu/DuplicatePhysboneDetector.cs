using static VF.Localization.VFLocale;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using VF.Builder;
using VF.Exceptions;
using VF.Utils;
using VRC.SDK3.Dynamics.PhysBone.Components;
using Object = UnityEngine.Object;

namespace VF.Menu {
    internal static class DuplicatePhysboneDetector {
        [MenuItem(MenuItems.detectDuplicatePhysbones, priority = MenuItems.detectDuplicatePhysbonesPriority)]
        private static void Run() {
            VRCFuryBuildContext.Run(RunUnsafe);
        }
        
        private static void RunUnsafe() {
            var start = DialogUtils.DisplayDialog(
                Tr("duplicatePhysboneDetector.duplicatePhysbones"),
                Tr("duplicatePhysboneDetector.thisToolWillLoad"),
                Tr("common.yes"),
                Tr("common.cancel")
            );
            if (!start) return;

            BulkUpgradeUtils.WithAllScenesOpen(() => {
                var bad = new List<string>();
                FindDupes<VRCPhysBone>(c => c.GetRootTransform(), bad);

                if (bad.Count == 0) {
                    DialogUtils.DisplayDialog(
                        Tr("duplicatePhysboneDetector.duplicatePhysbones"),
                        Tr("duplicatePhysboneDetector.noDuplicatesFoundIn"),
                        Tr("common.ok")
                    );
                    return;
                }

                var split = bad.Join("\n\n").Split('\n').ToList();
                while (split.Count > 0) {
                    var numToPick = Math.Min(split.Count, 40);
                    var part = split.GetRange(0, numToPick);
                    split.RemoveRange(0, numToPick);
                    
                    var message = Tr("duplicatePhysboneDetector.duplicatePhysbonesFoundIn", part.Join('\n'));
                    if (split.Count > 0) message += Tr("duplicatePhysboneDetector.andMoreWillBe");
                    
                    message += Tr("duplicatePhysboneDetector.deleteTheDuplicates");
                    var ok = DialogUtils.DisplayDialog(
                        Tr("duplicatePhysboneDetector.duplicatePhysbones"),
                        message,
                        Tr("duplicatePhysboneDetector.okDeleteDuplicates"),
                        Tr("common.cancel")
                    );
                    if (!ok) return;
                }

                FixDupes<VRCPhysBone>(c => c.GetRootTransform());
            });
        }

        private static string GetName(VFGameObject t) {
            return t.GetDebugPath()
                   + " (" + AssetDatabase.GetAssetPath(t) + ")";
        }
        private static string GetName<T>(T c, Dictionary<T, string> sources) where T : UnityEngine.Component {
            return c.owner().GetDebugPath()
                   + " (" + sources[c] + ")"
                   + (IsMutable(c) ? "" : " (Immutable)");
        }

        private static void FindDupes<T>(Func<T, VFGameObject> GetTarget, List<string> badList) where T : UnityEngine.Component {
            var (map, sources) = BulkUpgradeUtils.FindAll(GetTarget);
            foreach (var ((transform,target),components) in map.Select(x => (x.Key, x.Value))) {
                if (components.Count == 1) continue;
                var mutable = components.Where(IsMutable).ToList();
                if (mutable.Count == 0) continue;
                var targetStr = GetName(target);
                var cStrs = components.Select(c => GetName(c, sources)).Join('\n');
                badList.Add( Tr("duplicatePhysboneDetector.isTargetedBy", targetStr, cStrs));
            }
        }

        private static bool IsMutable(UnityEngine.Component c) {
            return !PrefabUtility.IsPartOfImmutablePrefab(c) && !PrefabUtility.IsPartOfPrefabInstance(c);
        }
        
        private static void FixDupes<T>(Func<T, VFGameObject> GetTarget) where T : UnityEngine.Component {
            var (map, sources) = BulkUpgradeUtils.FindAll(GetTarget);
            foreach (var ((transform,target),components) in map.Select(x => (x.Key, x.Value))) {
                if (components.Count == 1) continue;
                var mutable = components.Where(IsMutable).ToList();
                if (mutable.Count == components.Count) {
                    mutable.RemoveAt(0);
                }

                foreach (var c in mutable) {
                    var obj = c.owner();
                    Object.DestroyImmediate(c, true);
                    obj.Dirty();
                }
            }
        }
    }
}
