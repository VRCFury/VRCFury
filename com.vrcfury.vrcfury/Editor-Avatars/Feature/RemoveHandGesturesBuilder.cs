using static VF.Localization.VFLocale;
using System.Collections.Generic;
using UnityEngine.UIElements;
using VF.Feature.Base;
using VF.Injector;
using VF.Inspector;
using VF.Model.Feature;
using VF.Service;
using VF.Utils;
using VF.Utils.Controller;

namespace VF.Feature {
    [FeatureTitle("removeHandGesturesBuilder.title")]
    [FeatureOnlyOneAllowed]
    [FeatureRootOnly]
    internal class RemoveHandGesturesBuilder : FeatureBuilder<RemoveHandGestures2> {
        [VFAutowired] private readonly ControllersService controllers;
        
        public static readonly ISet<string> GestureParams = new HashSet<string>(new [] {
            "GestureLeft",
            "GestureRight",
            "GestureLeftWeight",
            "GestureRightWeight",
        });

        [FeatureBuilderAction]
        public void Apply() {
            foreach (var controller in controllers.GetAllUsedControllers()) {
                VFParameterRewriteSettings.WithoutCopyDriverSourceRewrites(() => {
                    controller.RewriteParameters(p => {
                        if (GestureParams.Contains(p)) {
                            return controller.Zero();
                        }
                        return p;
                    }, includeWrites: false, limitToLayers: controller.GetUnmanagedLayers());
                });
            }
        }

        [FeatureEditor]
        public static VisualElement Editor() {
            return VRCFuryEditorUtils.Info(
                Tr("removeHandGesturesBuilder.thisFeatureWillRemove"));
        }
    }
}
