using System;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VF.Builder;
using VF.Feature.Base;
using VF.Injector;
using VF.Utils;
using VF.Utils.Controller;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace VF.Service {
    [VFService]
    internal class SaveAssetsService {
        [VFAutowired] private readonly VRCAvatarDescriptor avatar;
        [VFAutowired] private readonly ControllersService controllers;
        [VFAutowired] private readonly VFGameObject avatarObject;
        [VFAutowired] private readonly OriginalAvatarService originalAvatarService;
        [VFAutowired] private readonly AnimationBindingReportService bindingReport;
        [VFAutowired] private readonly WorkLogService workLog;
        private readonly Lazy<SaveAssetsSession> session;

        public SaveAssetsService() {
            session = new Lazy<SaveAssetsSession>(() => {
                var outputDirName = originalAvatarService.GetOriginalName() ?? avatarObject.name;
                return new SaveAssetsSession(outputDirName, (asset, isMainAsset) => {
                    if (asset is not VRCExpressionsMenu) workLog.RecordSavedAsset(asset, isMainAsset);
                });
            });
        }

        public SaveAssetsSession Session => session.Value;

        public AnimatorController SaveController(VFController controller, VFGameObject bindingRoot) {
            return controller.Save(
                bindingRoot,
                Session,
                reportBindingChange: bindingReport.AddChange
            );
        }

        private void SaveAvatarController(VFAvatarController controller) {
            controller.name = $"VRCFury {controller.GetType()}";
            var saved = SaveController(controller, avatarObject);
            VRCAvatarUtils.SetAvatarController(avatar, controller.GetType(), saved);
        }

        public void SaveCompressionChanges(VFAvatarController actionController = null) {
            if (actionController != null) SaveAvatarController(actionController);
            // Alignment can replace the descriptor's parameter asset even if no compression layer was added.
            Session.SaveAssetAndChildren(avatar);
            Session.FlushAssets();
        }

        [FeatureBuilderAction(FeatureOrder.SaveAssets)]
        public void Run() {
            var used = controllers.GetAllUsedControllers();
            foreach (var controller in used) SaveAvatarController(controller);
            if (used.Any(controller => controller.GetType() == VRCAvatarDescriptor.AnimLayerType.FX)) {
                var rootAnimator = avatarObject.GetComponent<Animator>();
                if (rootAnimator != null && rootAnimator.runtimeAnimatorController != null) {
                    var fxController = VRCAvatarUtils.GetAvatarController(avatar, VRCAvatarDescriptor.AnimLayerType.FX).Item2;
                    // Assigning the controller reinitializes the Animator, which can compile editor preview shader variants.
                    ShaderExtensions.WithAsyncCompilationDuringBuild(() => rootAnimator.runtimeAnimatorController = fxController);
                }
            }

            NameMenuAssets(VRCAvatarUtils.GetAvatarMenu(avatar));

            // Save mats and meshes
            Session.SaveAssetAndChildren(avatar);
            foreach (var component in avatarObject.GetComponentsInSelfAndChildren<Renderer>()) {
                Session.SaveAssetAndChildren(component);
            }
            foreach (var component in avatarObject.GetComponentsInSelfAndChildren<MeshFilter>()) {
                Session.SaveAssetAndChildren(component);
            }
            foreach (var audioSource in avatarObject.GetComponentsInSelfAndChildren<AudioSource>()) {
                Session.SaveAssetAndChildren(audioSource);
            }
            // Generated Avatars on generic rigs
            foreach (var animator in avatarObject.GetComponentsInSelfAndChildren<Animator>()) {
                Session.SaveAssetAndChildren(animator);
            }

            Session.FlushAssets();
        }

        internal static void NameMenuAssets(VRCExpressionsMenu root) {
            if (root == null) return;
            root.ForEachMenu(
                (menu, path) => {
                    if (!VrcfObjectFactory.DidCreate(menu) || EditorUtility.IsPersistent(menu)) return;
                    menu.name = path.Count == 0 ? "VRCFury Menu" : string.Join(
                        " » ",
                        path.Select(name => {
                            name = Regex.Replace(name, "<.*?>", "");
                            name = Regex.Replace(name, "\n.*", "");
                            return Regex.Replace(name, " +", " ").Trim();
                        })
                    );
                },
                dirtyAll: false
            );
        }
    }
}
