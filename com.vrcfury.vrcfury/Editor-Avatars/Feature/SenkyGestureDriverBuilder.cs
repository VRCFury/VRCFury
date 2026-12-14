using static VF.Localization.VFLocale;
using UnityEditor;
using UnityEngine.UIElements;
using VF.Feature.Base;
using VF.Injector;
using VF.Inspector;
using VF.Model;
using VF.Model.Feature;
using VF.Model.StateAction;
using VF.Service;

namespace VF.Feature {

    [FeatureTitle("senkyGestureDriverBuilder.title")]
    internal class SenkyGestureDriverBuilder : FeatureBuilder<SenkyGestureDriver> {
        [VFAutowired] private readonly ActionClipService actionClipService;
        [VFAutowired] private readonly GlobalsService globals;
        
        [FeatureBuilderAction(FeatureOrder.SenkyGestureDriver)]
        public void Apply() {
            var feature = new GestureDriver {
                gestures = {
                    new GestureDriver.Gesture {
                        sign = GestureDriver.HandSign.THUMBSUP,
                        state = WithBlinkingDisabled(model.eyesHappy),
                        lockMenuItem = "Emote Lock/Happy",
                        exclusiveTag = "eyes",
                    },
                    new GestureDriver.Gesture {
                        sign = GestureDriver.HandSign.HANDGUN,
                        state = WithBlinkingDisabled(model.eyesSad),
                        lockMenuItem = "Emote Lock/Sad",
                        exclusiveTag = "eyes",
                    },
                    new GestureDriver.Gesture {
                        sign = GestureDriver.HandSign.ROCKNROLL,
                        state = WithBlinkingDisabled(model.eyesAngry),
                        lockMenuItem = "Emote Lock/Angry",
                        exclusiveTag = "eyes",
                    },

                    new GestureDriver.Gesture {
                        sign = GestureDriver.HandSign.VICTORY,
                        state = model.mouthBlep,
                        lockMenuItem = "Emote Lock/Tongue",
                        exclusiveTag = "mouth",
                    },
                    new GestureDriver.Gesture {
                        sign = GestureDriver.HandSign.THUMBSUP,
                        state = model.mouthHappy,
                        lockMenuItem = "Emote Lock/Happy",
                        exclusiveTag = "mouth",
                    },
                    new GestureDriver.Gesture {
                        sign = GestureDriver.HandSign.HANDGUN,
                        state = model.mouthSad,
                        lockMenuItem = "Emote Lock/Sad",
                        exclusiveTag = "mouth",
                    },
                    new GestureDriver.Gesture {
                        sign = GestureDriver.HandSign.ROCKNROLL,
                        state = model.mouthAngry,
                        lockMenuItem = "Emote Lock/Angry",
                        exclusiveTag = "mouth",
                    },
                    
                    new GestureDriver.Gesture {
                        sign = GestureDriver.HandSign.HANDGUN,
                        state = model.earsBack,
                        lockMenuItem = "Emote Lock/Sad",
                        exclusiveTag = "ears",
                    },
                    new GestureDriver.Gesture {
                        sign = GestureDriver.HandSign.ROCKNROLL,
                        state = model.earsBack,
                        lockMenuItem = "Emote Lock/Angry",
                        exclusiveTag = "ears",
                    },
                }
            };

            foreach (var gesture in feature.gestures) {
                gesture.hand = GestureDriver.Hand.EITHER;
                gesture.enableLockMenuItem = true;
                gesture.enableExclusiveTag = true;
                gesture.customTransitionTime = model.transitionTime >= 0;
                gesture.transitionTime = model.transitionTime;
            }

            globals.addOtherFeature(feature);
        }

        private State WithBlinkingDisabled(State input) {
            var clip = actionClipService.LoadState("senkygesture", input);
            return new State() {
                actions = {
                    new AnimationClipAction { vfClip = clip },
                    new BlockBlinkingAction()
                }
            };
        }

        [FeatureEditor]
        public static VisualElement Editor(SerializedProperty prop) {
            var content = new VisualElement();
            
            content.Add(VRCFuryEditorUtils.Info(Tr("senkyGestureDriverBuilder.thisFeatureIsDesigned")));

            content.Add(VRCFuryActionSetDrawer.render(prop.FindPropertyRelative("eyesClosed"), Tr("senkyGestureDriverBuilder.eyesClosed")));
            content.Add(VRCFuryActionSetDrawer.render(prop.FindPropertyRelative("eyesHappy"), Tr("senkyGestureDriverBuilder.eyesHappy")));
            content.Add(VRCFuryActionSetDrawer.render(prop.FindPropertyRelative("eyesSad"), Tr("senkyGestureDriverBuilder.eyesSad")));
            content.Add(VRCFuryActionSetDrawer.render(prop.FindPropertyRelative("eyesAngry"), Tr("senkyGestureDriverBuilder.eyesAngry")));

            content.Add(VRCFuryActionSetDrawer.render(prop.FindPropertyRelative("mouthBlep"), Tr("senkyGestureDriverBuilder.mouthBlep")));
            content.Add(VRCFuryActionSetDrawer.render(prop.FindPropertyRelative("mouthSuck"), Tr("senkyGestureDriverBuilder.mouthSuck")));
            content.Add(VRCFuryActionSetDrawer.render(prop.FindPropertyRelative("mouthSad"), Tr("senkyGestureDriverBuilder.mouthSad")));
            content.Add(VRCFuryActionSetDrawer.render(prop.FindPropertyRelative("mouthAngry"), Tr("senkyGestureDriverBuilder.mouthAngry")));
            content.Add(VRCFuryActionSetDrawer.render(prop.FindPropertyRelative("mouthHappy"), Tr("senkyGestureDriverBuilder.mouthHappy")));

            content.Add(VRCFuryActionSetDrawer.render(prop.FindPropertyRelative("earsBack"), Tr("senkyGestureDriverBuilder.earsBack")));
            
            var adv = new Foldout {
                text = Tr("senkyGestureDriverBuilder.advanced"),
                value = false
            };
            adv.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("transitionTime"), Tr("senkyGestureDriverBuilder.transitionTimeInSeconds")));
            content.Add(adv);

            return content;
        }
    }

}
