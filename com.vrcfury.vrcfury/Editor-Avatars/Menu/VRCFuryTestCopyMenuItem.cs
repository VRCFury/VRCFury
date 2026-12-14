using static VF.Localization.VFLocale;
using System;
using System.Linq;
using UnityEditor;
using UnityEngine.SceneManagement;
using VF.Builder;
using VF.Utils;
using VRC.SDK3.Avatars.Components;
using VRC.SDKBase.Editor.BuildPipeline;

namespace VF.Menu {
    internal static class VRCFuryTestCopyMenuItem {

        public static void RunBuildTestCopy() {
            var originalObject = MenuUtils.GetSelectedAvatar();
            if (originalObject == null || originalObject.GetComponent<VRCAvatarDescriptor>() == null) return;
            BuildTestCopy(originalObject);
        }
        
        public static void BuildTestCopy(VFGameObject originalObject) {
            if (originalObject == null || originalObject.GetComponent<VRCAvatarDescriptor>() == null) {
                throw new ArgumentException(Tr("vrcFuryTestCopyMenuItem.testCopiesCanOnly"), nameof(originalObject));
            }

            var cloneName = "VRCF Test Copy for " + originalObject.name;
            var exists = originalObject.scene.Roots()
                .FirstOrDefault(o => o.name == cloneName);
            if (exists != null) {
                exists.Destroy();
            }
            var clone = CreateBuiltClone(originalObject);
            if (clone == null) return;

            clone.active = true;
            if (clone.scene != originalObject.scene) {
                SceneManager.MoveGameObjectToScene(clone, originalObject.scene);
            }
            clone.name = cloneName;
            Undo.RegisterCreatedObjectUndo(clone, Tr("vrcFuryTestCopyMenuItem.createVrcfTestCopy"));
            Selection.SetActiveObjectWithContext(clone, clone);
        }

        internal static VFGameObject CreateBuiltClone(VFGameObject originalObject) {
            VRCFPrefabFixer.Fix(new[] { originalObject });
            var clone = originalObject.Clone();
            var built = false;
            try {
                clone.name = originalObject.name + "(Clone)";
                built = VRCBuildPipelineCallbacks.OnPreprocessAvatar(clone);
                return built ? clone : null;
            } finally {
                if (!built && clone != null) clone.Destroy();
            }
        }

        public static bool CheckBuildTestCopy() {
            return MenuUtils.GetSelectedAvatar()?.GetComponent<VRCAvatarDescriptor>() != null;
        }
    }
}
