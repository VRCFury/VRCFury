using static VF.Localization.VFLocale;
using JetBrains.Annotations;
using UnityEngine;
using UnityEngine.UIElements;
using VF.Feature.Base;
using VF.Injector;
using VF.Inspector;
using VF.Model.StateAction;
using VF.Service;
using VF.Utils;
using VF.Utils.Controller;

namespace VF.Actions {
    [FeatureTitle("disableGesturesActionBuilder.title")]
    internal class DisableGesturesActionBuilder : ActionBuilder<DisableGesturesAction> {
        [VFAutowired] [CanBeNull] private readonly HandGestureDisablingService handGestureDisablingService;

        public VFClip Build(string actionName) {
            var onClip = NewClip();
            if (handGestureDisablingService == null) return onClip;
            var disableGestures = handGestureDisablingService.AddInhibitor(actionName);
            onClip.SetAap(disableGestures, 1);
            return onClip;
        }

        [FeatureEditor]
        public static VisualElement Editor() {
            return VRCFuryEditorUtils.Warn(
                Tr("disableGesturesActionBuilder.whileThisActionIs"));
        }
    }
}
