using static VF.Localization.VFLocale;
using System.Collections.Immutable;
using System.Linq;
using JetBrains.Annotations;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using VF.Builder;
using VF.Feature.Base;
using VF.Injector;
using VF.Inspector;
using VF.Model;
using VF.Model.StateAction;
using VF.Service;
using VF.Utils;
using VF.Utils.Controller;

namespace VF.Actions {
    [FeatureTitle("animationClipActionBuilder.title")]
    [FeatureHideTitleInEditor]
    internal class AnimationClipActionBuilder : ActionBuilder<AnimationClipAction> {
        [VFAutowired] private readonly VFGameObject avatarObject;
        [VFAutowired] [CanBeNull] private readonly FullBodyEmoteService fullBodyEmoteService;
        [VFAutowired] private readonly VRCFObjectPathCache objectPaths;

        public VFMotion Build(AnimationClipAction clipAction, VFGameObject animObject) {
            VFMotion copy;

            if (clipAction.vfClip is VFMotion vfClip) {
                copy = vfClip.Clone();
            } else {
                var input = clipAction.motion;
                if (input == null) input = clipAction.clip.Get();
                if (input == null) return NewClip();

                copy = VFMotion.Load(
                    input,
                    new VFLoadContext {
                        OwnerObject = animObject,
                        AnimatorObject = avatarObject,
                        AdjustRootScale = true,
                        ObjectPaths = objectPaths
                    }
                );
            }

            foreach (var clip in new AnimatorIterator.Clips().From(copy)) {
                AddFullBodyClip(clip);
            }

            return copy;
        }

        [FeatureEditor]
        public static VisualElement Editor(SerializedProperty prop, VFGameObject componentObject) {
            var row = new VisualElement().Row();
            row.Add(VRCFuryActionDrawer.Title(Tr("animationClipActionBuilder.animationClip")).FlexBasis(100));
            var clipProp = prop.FindPropertyRelative("clip");
            row.Add(VRCFuryEditorUtils.Prop(clipProp).FlexGrow(1));
            row.Add(new Button(() => {
                var clip = (clipProp.GetObject() as GuidAnimationClip)?.Get();
                if (clip == null) {
                    var newPath = EditorUtility.SaveFilePanelInProject(Tr("animationClipActionBuilder.vrcfuryRecorder"), Tr("animationClipActionBuilder.newAnimation"), "anim", Tr("animationClipActionBuilder.pathToNewAnimation"));
                    if (string.IsNullOrEmpty(newPath)) return;
                    clip = VFClip.Create().Save(componentObject) as AnimationClip;
                    VRCFuryAssetDatabase.SaveAsset(clip, newPath);
                    GuidWrapperPropertyDrawer.SetValue(clipProp, clip);
                    clipProp.serializedObject.ApplyModifiedProperties();
                }
                RecorderUtils.Record(clip, componentObject);
            }) { text = Tr("animationClipActionBuilder.record") });
            return row;
        }
        
        private void AddFullBodyClip(VFClip clip) {
            if (fullBodyEmoteService == null) return;
            var types = clip.GetMuscleBindingTypes();
            if (types.Contains(VFBinding.MuscleBindingType.NonMuscle)) {
                types = types.Remove(VFBinding.MuscleBindingType.NonMuscle);
            }
            if (types.Contains(VFBinding.MuscleBindingType.Body)) {
                types = ImmutableHashSet.Create(VFBinding.MuscleBindingType.Body);
            }
            // Copy each emote before adding its triggers to the original FX clip.
            var triggers = types.Select(muscleType => fullBodyEmoteService.AddClip(clip, muscleType)).ToArray();
            foreach (var trigger in triggers) {
                clip.SetAap(trigger, 1);
            }
            clip.RemoveBindings(b => b.GetPropType() == EditorCurveBindingType.Muscle);
        }
    }
}
