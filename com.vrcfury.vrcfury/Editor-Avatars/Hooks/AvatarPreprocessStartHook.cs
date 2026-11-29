using UnityEngine;
using VF.Builder;
using VF.Hooks.UnityFixes;
using VF.Menu;
using VF.Service;
using VF.Utils;
using VRC.SDK3.Avatars.Components;

namespace VF.Hooks {
    /**
     * Cleans up old build output before capturing the opt-in Start backup.
     */
    internal class AvatarPreprocessStartHook : VrcfAvatarPreprocessor {
        protected override int order => int.MinValue;
        protected override bool UsesBuildContext => false;

        protected override void Process(VFGameObject avatarObject) {
            var avatar = avatarObject.GetComponent<VRCAvatarDescriptor>();
            if (avatar == null) return;
            if (!Application.isPlaying) {
                using var suppression = SkipAssetPostprocessorsForVrcfAssetWritesHook.Suppress();
                CleanTmpDirService.Cleanup();
            }
            if (!DebugCopyMenuItem.Get()) return;
            using var context = new VRCFuryBuildContext();
            VRCFuryInjectorBuilder.GetInjector(avatar).GetService<SaveDebugCopiesService>().SaveStart();
        }
    }
}
