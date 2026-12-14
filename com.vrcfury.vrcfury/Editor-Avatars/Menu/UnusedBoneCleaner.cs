using static VF.Localization.VFLocale;
using System.Collections.Generic;
using UnityEditor;
using VF.Builder;
using VF.Exceptions;
using VF.Hooks;
using VF.Service;
using VF.Utils;

namespace VF.Menu {
    internal static class UnusedBoneCleaner {
        [VFInit]
        private static void InitHierarchyMenu() {
            MenuUtils.AddAvatarHierarchyCommand(
                "unusedBoneCleaner.nukeUnusedBones",
                obj => VRCFuryBuildContext.Run(() => Run(obj))
            );
        }

        private static void Run(VFGameObject avatarObj) {
            if (!DialogUtils.DisplayDialog(
                    Tr("unusedBoneCleaner.unusedBoneCleanup"),
                    Tr("unusedBoneCleaner.makeSureYouBacked"),
                    Tr("common.yes"),
                    Tr("common.cancel")
                )) return;

            var effects = Clean(avatarObj, false);
            if (effects.Count == 0) {
                DialogUtils.DisplayDialog(
                    Tr("unusedBoneCleaner.unusedBoneCleanup"),
                    Tr("unusedBoneCleaner.noUnusedBonesFound"),
                    Tr("common.ok")
                );
                return;
            }
            var doIt = DialogUtils.DisplayDialog(
                Tr("unusedBoneCleaner.unusedBoneCleanup"),
                Tr("unusedBoneCleaner.theFollowingBonesWill", effects.Join('\n')),
                Tr("unusedBoneCleaner.yesDeleteThem"),
                Tr("common.cancel")
            );
            if (!doIt) return;
            Clean(avatarObj, true);
        }
        
        private static List<string> Clean(VFGameObject avatarObj, bool perform = false) {
            var used = ArmatureLinkService.GetUsedObjects(avatarObj.GetAvatarRoot());
            return VRCFuryInjectorBuilder.CreateForManualEditing(avatarObj).GetService<AvatarCleaner>().Cleanup(
                avatarObj,
                perform: perform,
                ShouldRemoveObj: obj => {
                    if (PrefabUtility.IsPartOfPrefabInstance(obj) && !PrefabUtility.IsOutermostPrefabInstanceRoot(obj))
                        return false;
                    if (used.Contains(obj))
                        return false;
                    return true;
                }
            );
        }
    }
}
