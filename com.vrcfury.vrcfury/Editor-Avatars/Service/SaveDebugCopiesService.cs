using VF.Builder;
using System;
using VF.Feature.Base;
using VF.Injector;
using VF.Menu;
using VF.Utils;
using VF.Utils.Controller;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace VF.Service {
    [VFService]
    internal class SaveDebugCopiesService {
        [VFAutowired] private readonly VRCAvatarDescriptor avatar;
        [VFAutowired] private readonly SaveAssetsService saveAssets;

        private static readonly Type[] MenuAssetTypes = { typeof(VRCExpressionsMenu) };

        public void SaveStart() {
            Backup("Start");
        }
        
        [FeatureBuilderAction(FeatureOrder.BackupBefore)]
        public void SaveBefore() {
            Backup("BeforeVrcf");
        }
        
        [FeatureBuilderAction(FeatureOrder.BackupAfter)]
        public void SaveAfter() {
            Backup("AfterVrcf");
        }
        
        public void SaveEnd() {
            Backup("End");
        }

        private void Backup(string stage) {
            if (!DebugCopyMenuItem.Get()) return;
            var session = saveAssets.Session.CreateSubfolderSession("Backups", stage);
            foreach (var layer in VRCAvatarUtils.GetAllControllers(avatar)) {
                if (layer.controller == null) continue;
                var controller = VFController.Load(layer.controller, new VFLoadContext());
                if (controller == null) continue;
                controller.name = VRCFEnumUtils.GetName(layer.type);
                controller.Save(
                    avatar.owner(),
                    session,
                    reuseSourceAssets: false,
                    allowSeparateClipFile: false
                );
            }
            CopyAsset(VRCAvatarUtils.GetAvatarMenu(avatar), "Menu", MenuAssetTypes);
            CopyAsset(VRCAvatarUtils.GetAvatarParams(avatar), "Parameters", Type.EmptyTypes);
            session.FlushAssets();

            void CopyAsset(UnityEngine.Object source, string name, Type[] subAssetTypes) {
                if (source == null) return;
                var copy = MutableManager.CopyRecursive(source, null, subAssetTypes);
                copy.name = name;
                session.SaveAssetWithChildren(copy, MutableManager.GetDependencies(copy, subAssetTypes));
            }
        }
    }
}
