using static VF.Localization.VFLocale;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using VF.Feature.Base;
using VF.Injector;
using VF.Inspector;
using VF.Model.Feature;
using VF.Service;
using VF.Utils;
using VF.Utils.Controller;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace VF.Feature {
    
    [FeatureTitle("gestureDriverBuilder.title")]
    internal class GestureDriverBuilder : FeatureBuilder<GestureDriver> {
        private int i = 0;
        private readonly Dictionary<string, VFAParam> lockMenuItems = new Dictionary<string, VFAParam>();
        private readonly Dictionary<string, VFCondition> exclusiveConditions = new Dictionary<string, VFCondition>();
        [VFAutowired] private readonly UniqueParamService uniqueParams;
        [VFAutowired] private readonly SmoothingService smoothing;
        [VFAutowired] private readonly ActionClipService actionClipService;
        [VFAutowired] private readonly ControllersService controllers;
        private VFAvatarController fx => controllers.GetFx();
        [VFAutowired] private readonly MenuService menuService;
        private MenuManager menu => menuService.GetMenu();
        [VFAutowired] private readonly GlobalsService globals;
        [VFAutowired] private readonly DbtLayerService dbtLayerService;
        
        [FeatureBuilderAction]
        public void Apply() {
            foreach (var gesture in model.gestures) {
                MakeGesture(gesture);
            }
        }

        private void MakeGesture(GestureDriver.Gesture gesture, GestureDriver.Hand handOverride = GestureDriver.Hand.EITHER) {
            var hand = handOverride == GestureDriver.Hand.EITHER ? gesture.hand : handOverride;

            var uniqueNum = i++;
            var name = "Gesture " + uniqueNum + " - " + hand + " " + gesture.sign;
            if (hand == GestureDriver.Hand.COMBO) {
                name += " " + gesture.comboSign;
            }
            var uid = "gesture_" + uniqueNum;

            var layer = fx.NewLayer(name);
            var off = layer.NewState("Off");
            var on = layer.NewState("On");

            VFAParam lockMenuParam = null;
            if (gesture.enableLockMenuItem && !string.IsNullOrWhiteSpace(gesture.lockMenuItem)) {
                if (!lockMenuItems.TryGetValue(gesture.lockMenuItem, out lockMenuParam)) {
                    var paramName = uniqueParams.GetObjectScopedName(featureBaseObject, "GestureLock/" + gesture.lockMenuItem);
                    lockMenuParam = fx.GetOrCreateBool(paramName);
                    lockMenuParam.MakeExpressionBool();
                    menu.NewMenuToggle(gesture.lockMenuItem, lockMenuParam);
                    lockMenuItems[gesture.lockMenuItem] = lockMenuParam;
                }
            }

            var weights = new List<VFAParam>(2);
            void MakeHand(bool right, ref VFCondition aggCondition) {
                if (hand == GestureDriver.Hand.LEFT && right) return;
                if (hand == GestureDriver.Hand.RIGHT && !right) return;
                var sign = (right && hand == GestureDriver.Hand.COMBO) ? gesture.comboSign : gesture.sign;

                var myCondition = (right ? fx.GestureRight() : fx.GestureLeft()).IsEqualTo((int)sign);
                if (aggCondition == null) aggCondition = myCondition;
                else if (hand == GestureDriver.Hand.EITHER) aggCondition = aggCondition.Or(myCondition);
                else if (hand == GestureDriver.Hand.COMBO) aggCondition = aggCondition.And(myCondition);

                if (sign == GestureDriver.HandSign.FIST && gesture.enableWeight) {
                    weights.Add(right ? fx.GestureRightWeight() : fx.GestureLeftWeight());
                }
            }

            VFCondition onCondition = null;
            MakeHand(false, ref onCondition);
            MakeHand(true, ref onCondition);

            var transitionTime = gesture.customTransitionTime && gesture.transitionTime >= 0 ? gesture.transitionTime : 0.1f;
            
            if (weights.Count > 0) {
                var clip = actionClipService.LoadState(uid, gesture.state, motionTime: ActionClipService.MotionTimeMode.Always);
                var smoothedWeight = MakeWeightLayer(
                    dbtLayerService.Create(),
                    weights,
                    onCondition
                );
                onCondition = smoothedWeight.IsGreaterThan(0.05f);
                transitionTime = 0.05f;
                on.WithAnimation(clip).MotionTime(smoothedWeight);
            } else {
                var clip = actionClipService.LoadState(uid, gesture.state);
                on.WithAnimation(clip);
            }

            if (lockMenuParam != null) {
                onCondition = onCondition.Or(lockMenuParam.IsTrue());
            }

            if (gesture.enableExclusiveTag) {
                var tags = ToggleBuilder.SeparateList(gesture.exclusiveTag);
                if (tags.Any()) {
                    var myOn = fx.CreateUniqueBool(name);
                    on.Drives(myOn, true);
                    off.Drives(myOn, false);
                    foreach (var tag in tags) {
                        var main = globals.allBuildersInRun.OfType<GestureDriverBuilder>().First();
                        if (main.exclusiveConditions.TryGetValue(tag, out var exclusiveCondition)) {
                            main.exclusiveConditions[tag] = exclusiveCondition.And(myOn.IsFalse());
                            onCondition = onCondition.And(exclusiveCondition);
                        } else {
                            main.exclusiveConditions[tag] = myOn.IsFalse();
                        }
                    }
                }
            }

            off.TransitionsTo(on).WithTransitionDurationSeconds(transitionTime).When(onCondition).Interruptable();
            on.TransitionsTo(off).WithTransitionDurationSeconds(transitionTime).When(onCondition.Not()).Interruptable();
        }

        private VFAParam MakeWeightLayer(VFBlendTreeDirect directTree, IReadOnlyList<VFAParam> weights, VFCondition enabled) {
            var first = weights[0];
            var second = weights.Count > 1 ? weights[1] : null;
            var name = second == null ? first.name : $"MAX({first},{second})";
            var defaultWeight = second == null ? first.GetDefault() : Mathf.Max(first.GetDefault(), second.GetDefault());
            var layer = fx.NewLayer($"{name} Target");

            var target = fx.CreateUniqueFloat($"{name}/Target", def: defaultWeight);
            var firstMotion = target.MakeCopier(first);
            var activeMotion = second == null ? firstMotion : BlendtreeMath.GreaterThan(first, second, unitRange: true)
                .create(firstMotion, target.MakeCopier(second));

            var off = layer.NewState("Off").WithAnimation(target.MakeSetter(0));
            var on = layer.NewState("On").WithAnimation(activeMotion);
            off.TransitionsTo(on).When(enabled);
            on.TransitionsTo(off).When(enabled.Not());

            return smoothing.Smooth(directTree, $"{name}/Smoothed", target, 0.15f);
        }

        [FeatureEditor]
        public static VisualElement Editor(SerializedProperty prop) {
            return VRCFuryEditorUtils.List(prop.FindPropertyRelative("gestures"));
        }
        
        [CustomPropertyDrawer(typeof(GestureDriver.Gesture))]
        public class GestureDrawer : PropertyDrawer {
            public override VisualElement CreatePropertyGUI(SerializedProperty prop) {
                return RenderGestureEditor(prop);
            }
        }

        private static VisualElement RenderGestureEditor(SerializedProperty gesture) {
            var wrapper = new VisualElement();
            
            var handProp = gesture.FindPropertyRelative("hand");
            var signProp = gesture.FindPropertyRelative("sign");
            var comboSignProp = gesture.FindPropertyRelative("comboSign");

            VisualElement SignField(SerializedProperty sign) => VRCFuryEditorUtils.Prop(
                sign,
                formatEnum: name => name switch {
                    nameof(GestureDriver.HandSign.NEUTRAL) => Tr("gestureDriverBuilder.signNeutral"),
                    nameof(GestureDriver.HandSign.FIST) => Tr("gestureDriverBuilder.signFist"),
                    nameof(GestureDriver.HandSign.HANDOPEN) => Tr("gestureDriverBuilder.signHandOpen"),
                    nameof(GestureDriver.HandSign.FINGERPOINT) => Tr("gestureDriverBuilder.signFingerPoint"),
                    nameof(GestureDriver.HandSign.VICTORY) => Tr("gestureDriverBuilder.signVictory"),
                    nameof(GestureDriver.HandSign.ROCKNROLL) => Tr("gestureDriverBuilder.signRockNRoll"),
                    nameof(GestureDriver.HandSign.HANDGUN) => Tr("gestureDriverBuilder.signHandGun"),
                    nameof(GestureDriver.HandSign.THUMBSUP) => Tr("gestureDriverBuilder.signThumbsUp"),
                    _ => null
                }
            ).FlexGrow(1).FlexShrink(1);

            var row = new VisualElement().Row();
            row.Add(VRCFuryEditorUtils.Prop(
                handProp,
                formatEnum: name => name switch {
                    nameof(GestureDriver.Hand.EITHER) => Tr("gestureDriverBuilder.handEither"),
                    nameof(GestureDriver.Hand.LEFT) => Tr("gestureDriverBuilder.handLeft"),
                    nameof(GestureDriver.Hand.RIGHT) => Tr("gestureDriverBuilder.handRight"),
                    nameof(GestureDriver.Hand.COMBO) => Tr("gestureDriverBuilder.handCombo"),
                    _ => null
                }
            ).FlexBasis(70));
            var handSigns = VRCFuryEditorUtils.RefreshOnChange(() => {
                var w = new VisualElement().Row().AlignItems(Align.Center);
                if ((GestureDriver.Hand)handProp.enumValueIndex == GestureDriver.Hand.COMBO) {
                    w.Add(new Label(Tr("gestureDriverBuilder.l")).FlexBasis(10).TextAlign(TextAnchor.MiddleCenter));
                    w.Add(SignField(signProp));
                    w.Add(new Label(Tr("gestureDriverBuilder.r")).FlexBasis(10).TextAlign(TextAnchor.MiddleCenter));
                    w.Add(SignField(comboSignProp));
                } else {
                    w.Add(SignField(signProp));
                }
                return w;
            }, handProp);
            handSigns.FlexGrow(1);
            row.Add(handSigns);
            wrapper.Add(row);

            wrapper.Add(VRCFuryActionSetDrawer.render(gesture.FindPropertyRelative("state")));

            var customTransitionTimeProp = gesture.FindPropertyRelative("customTransitionTime");
            var transitionTimeProp = gesture.FindPropertyRelative("transitionTime");
            var enableLockMenuItemProp = gesture.FindPropertyRelative("enableLockMenuItem");
            var lockMenuItemProp = gesture.FindPropertyRelative("lockMenuItem");
            var enableExclusiveTagProp = gesture.FindPropertyRelative("enableExclusiveTag");
            var exclusiveTagProp = gesture.FindPropertyRelative("exclusiveTag");
            var enableWeightProp = gesture.FindPropertyRelative("enableWeight");

            row.Add(new Button().Text(Tr("gestureDriverBuilder.options")).FlexBasis(70).OnClick(() => {
                var advMenu = new GenericMenu();
                advMenu.AddItem(new GUIContent(Tr("gestureDriverBuilder.customizeTransitionTime")), customTransitionTimeProp.boolValue, () => {
                    customTransitionTimeProp.boolValue = !customTransitionTimeProp.boolValue;
                    gesture.serializedObject.ApplyModifiedProperties();
                });
                advMenu.AddItem(new GUIContent(Tr("gestureDriverBuilder.addGestureLockToggle")), enableLockMenuItemProp.boolValue,
                    () => {
                        enableLockMenuItemProp.boolValue = !enableLockMenuItemProp.boolValue;
                        gesture.serializedObject.ApplyModifiedProperties();
                    });
                advMenu.AddItem(new GUIContent(Tr("gestureDriverBuilder.enableExclusiveTag")), enableExclusiveTagProp.boolValue, () => {
                    enableExclusiveTagProp.boolValue = !enableExclusiveTagProp.boolValue;
                    gesture.serializedObject.ApplyModifiedProperties();
                });
                advMenu.AddItem(new GUIContent(Tr("gestureDriverBuilder.useGestureWeightFist")), enableWeightProp.boolValue, () => {
                    enableWeightProp.boolValue = !enableWeightProp.boolValue;
                    gesture.serializedObject.ApplyModifiedProperties();
                });
                advMenu.ShowAsContext();
            }));
            
            wrapper.Add(VRCFuryEditorUtils.RefreshOnChange(() => {
                var w = new VisualElement();
                if (customTransitionTimeProp.boolValue) w.Add(VRCFuryEditorUtils.Prop(transitionTimeProp, Tr("gestureDriverBuilder.customTransitionTimeSeconds")));
                if (enableLockMenuItemProp.boolValue) w.Add(VRCFuryEditorUtils.Prop(lockMenuItemProp, Tr("gestureDriverBuilder.lockMenuItemPath")));
                if (enableExclusiveTagProp.boolValue) w.Add(VRCFuryEditorUtils.Prop(exclusiveTagProp, Tr("gestureDriverBuilder.exclusiveTag")));
                if (enableWeightProp.boolValue) w.Add(VRCFuryEditorUtils.WrappedLabel(Tr("gestureDriverBuilder.useGestureWeightFist")));
                return w;
            }, customTransitionTimeProp, enableLockMenuItemProp, enableExclusiveTagProp, enableWeightProp));
            
            return wrapper;
        }
    }
}
