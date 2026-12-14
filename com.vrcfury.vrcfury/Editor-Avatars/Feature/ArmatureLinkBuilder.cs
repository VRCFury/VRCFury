using static VF.Localization.VFLocale;
using System;
using System.Collections.Generic;
using System.Linq;
using JetBrains.Annotations;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using VF.Builder;
using VF.Feature.Base;
using VF.Hooks;
using VF.Inspector;
using VF.Model.Feature;
using VF.Service;
using VF.Utils;

namespace VF.Feature {
    [FeatureTitle("armatureLinkBuilder.title")]
    internal class ArmatureLinkBuilder : FeatureBuilder<ArmatureLink> {

        internal static VisualElement LinkTargetsEditor(SerializedProperty list, bool showOffsetPath = false) {
            var options = new ObjectReferenceDrawer.Options {
                showOffsetPath = showOffsetPath || Enumerable.Range(0, list.arraySize)
                    .Any(i => !string.IsNullOrEmpty(list.GetArrayElementAtIndex(i).FindPropertyRelative("offset").stringValue))
            };
            VisualElement RenderTarget(SerializedProperty entry, int index) {
                var target = new VisualElement();
                if (index > 0) target.Add(VRCFuryEditorUtils.WrappedLabel(Tr("armatureLinkBuilder.fallback", index)));
                target.Add(ObjectReferenceDrawer.CreateEditor(entry, options));
                return target;
            }
            return VRCFuryEditorUtils.RefreshOnChange(() => list.arraySize == 1
                ? RenderTarget(list.GetArrayElementAtIndex(0), 0)
                : VRCFuryEditorUtils.List(list,
                    onPlus: () => ObjectReferenceDrawer.AddEntry(list, options),
                    renderItem: RenderTarget), list);
        }

        [FeatureEditor]
        public static VisualElement Editor(SerializedProperty prop, ArmatureLink model, VFGameObject avatarObject) {
            var container = new VisualElement();
            
            container.Add(VRCFuryEditorUtils.Info(
                Tr("armatureLinkBuilder.thisFeatureWillAttach")));
            
            Action UpdateVisibleSettings = null;
            
            var propBoneProp = prop.FindPropertyRelative("propBone");
            var propBoneField = new ObjectField { objectType = typeof(GameObject), name = "LinkFrom" };
            propBoneField.SetValueWithoutNotify(propBoneProp.objectReferenceValue);
            propBoneField.RegisterValueChangedCallback(evt => {
                SetLinkFrom(prop, evt.newValue as GameObject);
                prop.serializedObject.ApplyModifiedProperties();
                UpdateVisibleSettings();
            });
            propBoneField.TrackProperty(propBoneProp, p => propBoneField.SetValueWithoutNotify(p.objectReferenceValue));
            container.Add(VRCFuryEditorUtils.Prop(
                null,
                label: Tr("armatureLinkBuilder.linkFromPropClothing"),
                tooltip: Tr("armatureLinkBuilder.forClothingThisShould"),
                fieldOverride: propBoneField
            ).MarginBottom(10));

            container.Add(VRCFuryEditorUtils.WrappedLabel(Tr("armatureLinkBuilder.linkTo")));
            var linkToList = prop.FindPropertyRelative("linkTo");
            var showOffsetPath = model.linkTo.Any(entry => !string.IsNullOrEmpty(entry.offset));
            container.Add(VRCFuryEditorUtils.RefreshOnTrigger(() => LinkTargetsEditor(linkToList, showOffsetPath),
                prop.serializedObject, out var refreshTargets).MarginBottom(10));

            var adv = new Foldout {
                text = Tr("armatureLinkBuilder.advancedOptions"),
                value = false
            }.AddTo(container);

            var matching = VRCFuryEditorUtils.Section(Tr("armatureLinkBuilder.searchMatching")).AddTo(adv);
            var fallbackOption = new VisualElement().AddTo(matching);
            fallbackOption.Add(new Button(() => ObjectReferenceDrawer.AddEntry(linkToList, new ObjectReferenceDrawer.Options())) {
                text = Tr("armatureLinkBuilder.addFallbackLinkTo")
            });
            fallbackOption.Add(VRCFuryEditorUtils.Info(Tr("armatureLinkBuilder.addsAnotherTargetTo")));
            var offsetOption = new VisualElement().AddTo(matching);
            var addOffsetPath = new Button { text = Tr("armatureLinkBuilder.addOffsetPath") };
            offsetOption.Add(addOffsetPath);
            offsetOption.SetVisible(!showOffsetPath);
            addOffsetPath.clicked += () => {
                showOffsetPath = true;
                refreshTargets();
                offsetOption.SetVisible(false);
            };
            offsetOption.Add(VRCFuryEditorUtils.Info(Tr("armatureLinkBuilder.showsAnOffsetPath")));

            var recursiveProp = prop.FindPropertyRelative("recursive");
            matching.Add(VRCFuryEditorUtils.Prop(
                recursiveProp,
                label: Tr("armatureLinkBuilder.recursive"),
                tooltip: Tr("armatureLinkBuilder.ifEnabledChildObjects"),
                onChange: () => UpdateVisibleSettings()
            ).MarginBottom(10));

            matching.Add(VRCFuryEditorUtils.BetterProp(
                prop.FindPropertyRelative("removeBoneSuffix"),
                label: Tr("armatureLinkBuilder.ignoreNameSuffixPrefix"),
                tooltip: Tr("armatureLinkBuilder.ifSetThisSubstring")
            ));

            var alignment = VRCFuryEditorUtils.Section(Tr("armatureLinkBuilder.transformAlignment"), Tr("armatureLinkBuilder.snapMergedObjectsTo")).AddTo(adv);

            alignment.Add(VRCFuryEditorUtils.BetterProp(
                prop.FindPropertyRelative("alignPosition"),
                label: Tr("armatureLinkBuilder.alignPosition")
            ));
            alignment.Add(VRCFuryEditorUtils.BetterProp(
                prop.FindPropertyRelative("alignRotation"),
                label: Tr("armatureLinkBuilder.alignRotation")
            ));

            var lockScaleOptions = new VisualElement();
            var lockScaleProp = prop.FindPropertyRelative("alignScale");
            alignment.Add(VRCFuryEditorUtils.Prop(
                lockScaleProp,
                label: Tr("armatureLinkBuilder.alignScale"),
                onChange: () => UpdateVisibleSettings()
            ).PaddingBottom(5));
            
            var autoScaleFactorProp = prop.FindPropertyRelative("autoScaleFactor");

            var powersOfTen = VRCFuryEditorUtils.BetterProp(
                prop.FindPropertyRelative("scalingFactorPowersOf10Only"),
                label: Tr("armatureLinkBuilder.restrictMultiplierToPowers")
            );

            var multiplier = VRCFuryEditorUtils.BetterProp(
                prop.FindPropertyRelative("skinRewriteScalingFactor"),
                label: Tr("armatureLinkBuilder.multiplier")
            );
            
            var autoMultiplier = VRCFuryEditorUtils.Prop(
                autoScaleFactorProp,
                label: Tr("armatureLinkBuilder.automaticScaleMultiplier"),
                tooltip: Tr("armatureLinkBuilder.whenCheckedTheScale"),
                onChange: () => UpdateVisibleSettings()
            );
            
            lockScaleOptions.Add(autoMultiplier.PaddingBottom(5));
            lockScaleOptions.Add(powersOfTen);
            lockScaleOptions.Add(multiplier);
            lockScaleOptions
                .PaddingLeft(10)
                .AddTo(alignment);
            
            var superFoldout = new Foldout {
                text = Tr("armatureLinkBuilder.superAdvancedOptions"),
                value = false
            }.AddTo(adv);
            var super = VRCFuryEditorUtils.Section(Tr("armatureLinkBuilder.superAdvancedOptions"), Tr("armatureLinkBuilder.dangerChangingMayBreak")).AddTo(superFoldout);
            
            super.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("removeParentConstraints"), Tr("armatureLinkBuilder.removeParentConstraintsFrom"), forceLabelOnOwnLine: true));
            
            super.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("forceMergedName"),
                Tr("armatureLinkBuilder.forceMergedName"),
                tooltip: Tr("armatureLinkBuilder.thisBoxAllowsYou")));
            
            super.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("forceOneWorldScale"),
                Tr("armatureLinkBuilder.forceWorldScaleTo"),
                tooltip: Tr("armatureLinkBuilder.afterLinkingForcesThe")));

            var hackWarningWrapper = new VisualElement();
            VRCFuryEditorUtils.WrappedLabel(
                Tr("armatureLinkBuilder.theseClothesAreDesigned")
            ).AddTo(hackWarningWrapper);
            var hackWarningList = VRCFuryEditorUtils.WrappedLabel("").AddTo(hackWarningWrapper);
            var hackWarning = VRCFuryEditorUtils.Warn(hackWarningWrapper);
            hackWarning.SetVisible(false);
            container.Add(hackWarning);

            var hipsWarning = VRCFuryEditorUtils.Warn(
                Tr("armatureLinkBuilder.itAppearsThisObject"));
            hipsWarning.SetVisible(false);
            container.Add(hipsWarning);

            container.Add(VRCFuryEditorUtils.Debug(refreshMessage: () => {
                hipsWarning.SetVisible(false);
                if (model.propBone != null) {
                    var hipsGuess = GuessLinkFrom(model.propBone);
                    if (hipsGuess != null && hipsGuess != model.propBone) {
                        hipsWarning.SetVisible(true);
                    }
                }
                
                hackWarning.SetVisible(false);
                if (avatarObject == null) {
                    return Tr("armatureLinkBuilder.avatarDescriptorIsMissing");
                }

                var links = ArmatureLinkService.GetLinks(
                    model,
                    avatarObject,
                    VRCFObjectPathCache.GetPerFrame(avatarObject),
                    VRCFArmatureCache.GetPerFrame(avatarObject)
                );
                if (links == null) {
                    return Tr("armatureLinkBuilder.noValidLinkTarget");
                }

                if (links.hacksUsed.Any()) {
                    hackWarningList.text = links.hacksUsed.OrderBy(a => a).Join("\n");
                    hackWarning.SetVisible(true);
                }

                var text = new List<string>();
                text.Add(Tr(
                    "armatureLinkBuilder.mergingToBone",
                    links.avatarMain.GetPath(avatarObject)
                ));
                if (model.alignScale) {
                    var (avatarMainScale, propMainScale, scalingFactor) = ArmatureLinkService.GetScalingFactor(model, links);
                    text.Add(Tr("armatureLinkBuilder.propRootBoneScale", propMainScale));
                    text.Add(Tr("armatureLinkBuilder.avatarRootBoneScale", avatarMainScale));
                    text.Add(Tr("armatureLinkBuilder.scalingFactor", scalingFactor));
                }
                if (links.unmergedChildren.Count > 0) {
                    text.Add(
                        Tr(
                            "armatureLinkBuilder.theseBonesDoNot",
                            links.unmergedChildren.Select(b =>
                            "* " + b.Item1.GetPath(links.propMain)
                        ).Join('\n')
                        ));
                }

                return text.Join('\n');
            }));

            UpdateVisibleSettings = () => {
                lockScaleOptions.SetVisible(lockScaleProp.boolValue);
                if (recursiveProp.boolValue) {
                    autoMultiplier.SetVisible(true);
                    powersOfTen.SetVisible(autoScaleFactorProp.boolValue);
                    multiplier.SetVisible(!autoScaleFactorProp.boolValue);
                } else {
                    autoMultiplier.SetVisible(false);
                    powersOfTen.SetVisible(false);
                    multiplier.SetVisible(true);
                }
            };
            UpdateVisibleSettings();

            return container;
        }
        

        [CanBeNull]
        public static VFGameObject GuessLinkFrom(VFGameObject componentObject) {
            // Try finding the hips following the same path they are on the avatar
            {
                var avatarObject = componentObject.GetAvatarRoot();
                if (componentObject == avatarObject) return null;
                var avatarHips = VRCFArmatureCache.GetPerFrame(avatarObject).FindBoneOnArmatureOrNull(HumanBodyBones.Hips);
                if (avatarHips != null) {
                    var pathToAvatarHips = avatarHips.GetPath(avatarObject);
                    var foundHips = componentObject.Find(pathToAvatarHips);
                    if (foundHips != null) return foundHips;
                }
            }

            // Try finding the hips following normal naming conventions
            {
                var armatures = new List<VFGameObject>();
                if (componentObject.name.ToLower().Contains("armature") ||
                    componentObject.name.ToLower().Contains("skeleton")) {
                    armatures.Add(componentObject);
                }

                armatures.AddRange(componentObject
                    .Children()
                    .Where(child =>
                        child.name.ToLower().Contains("armature") || child.name.ToLower().Contains("skeleton")));

                var hips = armatures
                    .SelectMany(armature => armature.Children())
                    .FirstOrDefault(child => child.name.ToLower().Contains("hip"));
                if (hips != null) {
                    return hips;
                }
            }

            return componentObject;
        }

        internal static void SetLinkFrom(SerializedProperty link, GameObject target) {
            var propBone = link.FindPropertyRelative(nameof(ArmatureLink.propBone));
            var previous = propBone.objectReferenceValue as GameObject;
            if (previous == target) return;
            propBone.objectReferenceValue = target;
            if (target == null) return;

            var hasSkin = ArmatureLink.HasExternalSkinBoneReference(target.transform);
            if (previous != null && ArmatureLink.HasExternalSkinBoneReference(previous.transform) == hasSkin) return;

            link.FindPropertyRelative(nameof(ArmatureLink.alignPosition)).boolValue = hasSkin;
            link.FindPropertyRelative(nameof(ArmatureLink.alignRotation)).boolValue = hasSkin;
            link.FindPropertyRelative(nameof(ArmatureLink.alignScale)).boolValue = hasSkin;
            link.FindPropertyRelative(nameof(ArmatureLink.recursive)).boolValue = hasSkin;
            link.FindPropertyRelative(nameof(ArmatureLink.autoScaleFactor)).boolValue = true;
            link.FindPropertyRelative(nameof(ArmatureLink.scalingFactorPowersOf10Only)).boolValue = true;
            link.FindPropertyRelative(nameof(ArmatureLink.skinRewriteScalingFactor)).floatValue = 1;
        }
    }
}
