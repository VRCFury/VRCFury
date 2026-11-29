using System.Collections.Immutable;
using System.Linq;
using UnityEngine;
using VF.Builder;
using VF.Utils;
using VRC.SDK3.Avatars.Components;

namespace VF.Service {
    internal static class CleanTmpDirService {
        public static void Cleanup() {
            var usedFolders = Resources.FindObjectsOfTypeAll<VRCAvatarDescriptor>()
                .SelectMany(VRCAvatarUtils.GetAllControllers)
                .Where(c => !c.isDefault && c.controller != null)
                .Select(c => VRCFuryAssetDatabase.GetAssetPath(c.controller))
                .Where(path => !string.IsNullOrEmpty(path))
                .Select(VRCFuryAssetDatabase.GetDirectoryName)
                .ToImmutableHashSet();

            TmpFilePackage.Cleanup(usedFolders);
        }
    }
}
