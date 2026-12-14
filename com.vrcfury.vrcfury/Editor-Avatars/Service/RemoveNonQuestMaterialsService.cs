using static VF.Localization.VFLocale;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using VF.Builder;
using VF.Feature.Base;
using VF.Injector;
using VF.Utils;

namespace VF.Service {
    [VFService]
    internal class RemoveNonQuestMaterialsService {
        [VFAutowired] private readonly ControllersService controllers;
        [VFAutowired] private readonly VFGameObject avatarObject;
        
        [FeatureBuilderAction(FeatureOrder.RemoveNonQuestMaterials)]
        public void Apply() {
            if (BuildTargetUtils.IsDesktop()) {
                return;
            }

            var removedMats = new HashSet<string>();
            var removedFromActiveRootRenderer = false;

            foreach (var ctrl in controllers.GetAllUsedControllers()) {
                ctrl.Rewrite(AnimationRewriter.RewriteObject(obj => {
                    if (obj is Material m && !IsMobileMat(m)) {
                        removedMats.Add(Tr("removeNonQuestMaterialsService.inController", m.name, ctrl.name));
                        return null;
                    }
                    return obj;
                }));
            }

            foreach (var renderer in avatarObject.GetComponentsInSelfAndChildren<Renderer>()) {
                renderer.sharedMaterials = renderer.sharedMaterials.Select(m => {
                    if (!IsMobileMat(m)) {
                        removedMats.Add(Tr(
                            "removeNonQuestMaterialsService.in",
                            m.name,
                            renderer.owner().GetPath(avatarObject, true)
                        ));
                        if (renderer.owner().active && renderer.owner().parent == avatarObject) {
                            removedFromActiveRootRenderer = true;
                        }
                        return null;
                    }
                    return m;
                }).ToArray();
            }

            foreach (var light in avatarObject.GetComponentsInSelfAndChildren<Light>()) {
                Object.DestroyImmediate(light);
            }
            
            if (removedFromActiveRootRenderer) {
                var sorted = removedMats.OrderBy(a => a.Length).Take(10).ToArray();
                var more = removedMats.Count - sorted.Length;
                var moreText = more > 0 ? Tr("removeNonQuestMaterialsService.andMore", more) : "";
                EditorUtility.DisplayDialog(Tr("removeNonQuestMaterialsService.invalidMobileMaterials"), 
                                            Tr(
                                                "removeNonQuestMaterialsService.youAreCurrentlyBuilding",
                                                sorted.Join('\n'),
                                                moreText
                                            ), 
                                            Tr("common.uppercaseOk"));
            }
        }

        private bool IsMobileMat(Material m) {
            if (m == null) return true;
            if (m.shader == null) return true;
            return m.shader.name.StartsWith("VRChat/Mobile/");
        }
    }
}
