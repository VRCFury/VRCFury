using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using VF.Utils;

namespace VF.Builder.Haptics {
    // Shared inputs and hierarchy checks for one upgrade run.
    internal class SpsUpgradeContext {
        public readonly VFGameObject root;
        public readonly bool dryRun;
        private readonly Func<VFGameObject, bool> shouldRemoveObj;

        public SpsUpgradeContext(VFGameObject root, bool dryRun, Func<VFGameObject, bool> shouldRemoveObj) {
            this.root = root;
            this.dryRun = dryRun;
            this.shouldRemoveObj = shouldRemoveObj;
        }

        public bool WillSurvive(VFGameObject obj) => !obj.GetSelfAndAllParents().Any(shouldRemoveObj);

        public bool AlreadyExistsAboveOrBelow(VFGameObject obj, IEnumerable<VFGameObject> existing) {
            if (!WillSurvive(obj)) return true;
            return existing.Any(other => other != null && (obj.IsSameOrChildOf(other) || other.IsSameOrChildOf(obj)));
        }

        public string GetPath(VFGameObject obj) => obj.GetPath(root);

        private VFGameObject[] legacyParents;

        /**
         * All legacy bake and marker names start with OGB_ or Baked. Only their parents
         * need the exact child-name checks. Restore them in the original hierarchy order
         * so nested setups retain the same priority.
         */
        public VFGameObject[] GetLegacyParents() {
            if (legacyParents != null) return legacyParents;
            var hierarchy = root.GetComponentsInSelfAndChildren<Transform>();
            var parents = new HashSet<Transform>();
            foreach (var child in hierarchy) {
                var name = child.name;
                if (name.StartsWith("OGB_", StringComparison.Ordinal) || name.StartsWith("Baked", StringComparison.Ordinal)) {
                    parents.Add(child.parent);
                }
            }
            return legacyParents = parents.Count == 0
                ? Array.Empty<VFGameObject>()
                : hierarchy.Where(parents.Contains).Select(t => (VFGameObject)t).ToArray();
        }

        public static string GetNameFromBakeInfo(VFGameObject info) {
            foreach (var child in info.Children()) {
                if (child.name.StartsWith("name=")) return child.name.Substring(5);
            }
            return "";
        }
    }
}
