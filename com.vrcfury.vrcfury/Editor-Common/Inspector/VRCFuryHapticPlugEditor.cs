using static VF.Localization.VFLocale;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using JetBrains.Annotations;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using VF.Builder;
using VF.Builder.Haptics;
using VF.Component;
using VF.Exceptions;
using VF.Hooks;
using VF.Injector;
using VF.Menu;
using VF.Model;
using VF.Utils;
using SpsOptions = VF.Model.Feature.SpsOptions;

namespace VF.Inspector {
    [CustomEditor(typeof(VRCFuryHapticPlug), true)]
    internal class VRCFuryHapticPlugEditor : VRCFuryComponentEditor<VRCFuryHapticPlug> {
        [VFInit]
        private static void Init() {
            EditorMenuHook.RegisterComponent<VRCFuryHapticPlug>("vrcFuryHapticPlugEditor.spsPlug");
        }

        public const string SpsParamDepth = "Depth";
        public const string SpsParamVelocity = "Velocity";
        public const string SpsParamPlugLength = "Plug Length";
        public const string SpsParamPlugRadius = "Plug Radius";
        public const string SpsParamPlugEntryRadius = "Plug Entry Radius";
        public const string SpsParamInteractingWithLegacy = "Interacting With Legacy";
        public const string SpsParamInteractingWithOthers = "Interacting With Others";
        public const string SpsParamSocketIsHole = "Socket Is Hole";
        public const string SpsUnitsMeters = "Meters";
        public const string SpsUnitsLocal = "Local";
        public const string SpsUnitsPlugLengths = "Plug Lengths";
        public const string SpsDepthMeters = "__sps_depth_meters";
        public const string SpsDepthLocal = "__sps_depth_local";
        public const string SpsDepthPlugLengths = "__sps_depth_plug_lengths";
        public const string SpsVelocityMeters = "__sps_velocity_meters";
        public const string SpsVelocityLocal = "__sps_velocity_local";
        public const string SpsVelocityPlugLengths = "__sps_velocity_plug_lengths";
        public const string SpsPlugLengthMeters = "__sps_plug_length_meters";
        public const string SpsPlugLengthLocal = "__sps_plug_length_local";
        public const string SpsPlugLengthPlugLengths = "__sps_plug_length_plug_lengths";
        public const string SpsPlugRadiusMeters = "__sps_plug_radius_meters";
        public const string SpsPlugRadiusLocal = "__sps_plug_radius_local";
        public const string SpsPlugRadiusPlugLengths = "__sps_plug_radius_plug_lengths";
        public const string SpsPlugEntryRadiusMeters = "__sps_plug_entry_radius_meters";
        public const string SpsPlugEntryRadiusLocal = "__sps_plug_entry_radius_local";
        public const string SpsPlugEntryRadiusPlugLengths = "__sps_plug_entry_radius_plug_lengths";
        public const string SpsInteractingWithLegacy = "__sps_interacting_with_legacy";
        public const string SpsInteractingWithOthers = "__sps_interacting_with_others";
        public const string SpsSocketIsHole = "__sps_socket_is_hole";

        public static readonly string[] SpsParams = {
            SpsParamDepth,
            SpsParamVelocity,
            SpsParamPlugLength,
            SpsParamPlugRadius,
            SpsParamInteractingWithLegacy,
            SpsParamInteractingWithOthers,
            SpsParamSocketIsHole
        };
        public static readonly string[] SpsUnits = {
            SpsUnitsMeters,
            SpsUnitsLocal,
            SpsUnitsPlugLengths
        };

        public static string GetSpsMagicParam(string param, string units) {
            if (param == SpsParamInteractingWithLegacy) return SpsInteractingWithLegacy;
            if (param == SpsParamInteractingWithOthers) return SpsInteractingWithOthers;
            if (param == SpsParamSocketIsHole) return SpsSocketIsHole;
            if (param == SpsParamDepth && units == SpsUnitsMeters) return SpsDepthMeters;
            if (param == SpsParamDepth && units == SpsUnitsLocal) return SpsDepthLocal;
            if (param == SpsParamDepth && units == SpsUnitsPlugLengths) return SpsDepthPlugLengths;
            if (param == SpsParamVelocity && units == SpsUnitsMeters) return SpsVelocityMeters;
            if (param == SpsParamVelocity && units == SpsUnitsLocal) return SpsVelocityLocal;
            if (param == SpsParamVelocity && units == SpsUnitsPlugLengths) return SpsVelocityPlugLengths;
            if (param == SpsParamPlugLength && units == SpsUnitsMeters) return SpsPlugLengthMeters;
            if (param == SpsParamPlugLength && units == SpsUnitsLocal) return SpsPlugLengthLocal;
            if (param == SpsParamPlugLength && units == SpsUnitsPlugLengths) return SpsPlugLengthPlugLengths;
            if (param == SpsParamPlugRadius && units == SpsUnitsMeters) return SpsPlugRadiusMeters;
            if (param == SpsParamPlugRadius && units == SpsUnitsLocal) return SpsPlugRadiusLocal;
            if (param == SpsParamPlugRadius && units == SpsUnitsPlugLengths) return SpsPlugRadiusPlugLengths;
            if (param == SpsParamPlugEntryRadius && units == SpsUnitsMeters) return SpsPlugEntryRadiusMeters;
            if (param == SpsParamPlugEntryRadius && units == SpsUnitsLocal) return SpsPlugEntryRadiusLocal;
            if (param == SpsParamPlugEntryRadius && units == SpsUnitsPlugLengths) return SpsPlugEntryRadiusPlugLengths;
            return "";
        }

        public static (string param, string units)? ParseSpsMagicParam(string sourceParam, bool isSocket) {
            switch (sourceParam) {
                case SpsInteractingWithLegacy: return (SpsParamInteractingWithLegacy, null);
                case SpsInteractingWithOthers: return (SpsParamInteractingWithOthers, null);
                case SpsSocketIsHole: return (SpsParamSocketIsHole, null);
                case SpsDepthMeters: return (SpsParamDepth, SpsUnitsMeters);
                case SpsDepthLocal: return (SpsParamDepth, SpsUnitsLocal);
                case SpsDepthPlugLengths: return (SpsParamDepth, SpsUnitsPlugLengths);
                case SpsVelocityMeters: return (SpsParamVelocity, SpsUnitsMeters);
                case SpsVelocityLocal: return (SpsParamVelocity, SpsUnitsLocal);
                case SpsVelocityPlugLengths: return (SpsParamVelocity, SpsUnitsPlugLengths);
                case SpsPlugLengthMeters: return (SpsParamPlugLength, SpsUnitsMeters);
                case SpsPlugLengthLocal: return (SpsParamPlugLength, SpsUnitsLocal);
                case SpsPlugLengthPlugLengths: return (SpsParamPlugLength, SpsUnitsPlugLengths);
                case SpsPlugRadiusMeters: return (SpsParamPlugRadius, SpsUnitsMeters);
                case SpsPlugRadiusLocal: return (SpsParamPlugRadius, SpsUnitsLocal);
                case SpsPlugRadiusPlugLengths: return (SpsParamPlugRadius, SpsUnitsPlugLengths);
                case SpsPlugEntryRadiusMeters when isSocket: return (SpsParamPlugEntryRadius, SpsUnitsMeters);
                case SpsPlugEntryRadiusLocal when isSocket: return (SpsParamPlugEntryRadius, SpsUnitsLocal);
                case SpsPlugEntryRadiusPlugLengths when isSocket: return (SpsParamPlugEntryRadius, SpsUnitsPlugLengths);
                default: return null;
            }
        }

        public static bool CanHandle(SerializedProperty injectProp) {
            var sourceObject = injectProp.FindPropertyRelative("sourceObject").objectReferenceValue as GameObject;
            if (sourceObject == null) return false;
            var isSocket = sourceObject.GetComponent<VRCFuryHapticSocket>() != null;
            if (!isSocket && sourceObject.GetComponent<VRCFuryHapticPlug>() == null) return false;
            return ParseSpsMagicParam(injectProp.FindPropertyRelative("sourceParam").stringValue,
                isSocket) != null;
        }

        public static VisualElement RenderSpsInjectParamEditor(SerializedProperty injectProp) {
            var sourceParamProp = injectProp.FindPropertyRelative("sourceParam");

            var sourceObject = injectProp.FindPropertyRelative("sourceObject").objectReferenceValue as GameObject;
            var isSocket = sourceObject.GetComponent<VRCFuryHapticSocket>() != null;
            var parsed = ParseSpsMagicParam(sourceParamProp.stringValue, isSocket);
            if (parsed == null) return null;
            var content = new VisualElement();
            var parameters = SpsParams.ToList();
            if (isSocket) {
                parameters.Add(SpsParamPlugEntryRadius);
            }
            var (selectedParam, selectedUnits) = parsed.Value;
            string ParameterLabel(string parameter) => parameter switch {
                SpsParamDepth => Tr("vrcFuryHapticPlugEditor.depth"),
                SpsParamVelocity => Tr("vrcFuryHapticPlugEditor.velocity"),
                SpsParamPlugLength => Tr("vrcFuryHapticPlugEditor.plugLength"),
                SpsParamPlugRadius => Tr("vrcFuryHapticPlugEditor.plugRadius"),
                SpsParamPlugEntryRadius => Tr("vrcFuryHapticPlugEditor.plugEntryRadius"),
                SpsParamSocketIsHole => Tr("vrcFuryHapticPlugEditor.socketIsHole"),
                SpsParamInteractingWithLegacy => isSocket ? Tr("vrcFuryHapticPlugEditor.plugIsLegacy") : Tr("vrcFuryHapticPlugEditor.socketIsLegacy"),
                SpsParamInteractingWithOthers => isSocket ? Tr("vrcFuryHapticPlugEditor.plugIsOtherPlayer") : Tr("vrcFuryHapticPlugEditor.socketIsOtherPlayer"),
                _ => parameter
            };
            string UnitLabel(string units) => units switch {
                SpsUnitsLocal => Tr("depthActionDrawer.local"),
                SpsUnitsMeters => Tr("depthActionDrawer.meters"),
                SpsUnitsPlugLengths => Tr("vrcFuryHapticPlugEditor.plugLengths"),
                _ => units
            };
            var paramField = new PopupField<string>(Tr("vrcFuryHapticPlugEditor.parameter"), parameters, selectedParam, ParameterLabel, ParameterLabel);
            var unitsField = new PopupField<string>(
                Tr("vrcFuryHapticPlugEditor.units"),
                SpsUnits.ToList(),
                selectedUnits ?? SpsUnitsMeters,
                UnitLabel,
                UnitLabel
            );
            var metersWarning = SpsEditorUtils.MetersWarning();
            void UpdateUnitsVisibility(string units) {
                unitsField.style.display = units == null ? DisplayStyle.None : DisplayStyle.Flex;
                metersWarning.style.display = units == SpsUnitsMeters ? DisplayStyle.Flex : DisplayStyle.None;
            }
            UpdateUnitsVisibility(selectedUnits);

            void Save() {
                sourceParamProp.stringValue = GetSpsMagicParam(paramField.value, unitsField.value);
                UpdateUnitsVisibility(ParseSpsMagicParam(sourceParamProp.stringValue, isSocket)?.units);
                sourceParamProp.serializedObject.ApplyModifiedProperties();
            }

            paramField.RegisterValueChangedCallback(_ => Save());
            unitsField.RegisterValueChangedCallback(_ => Save());
            content.TrackProperty(sourceParamProp, p => {
                var current = ParseSpsMagicParam(p.stringValue, isSocket);
                if (current == null) return;
                paramField.SetValueWithoutNotify(current.Value.param);
                unitsField.SetValueWithoutNotify(current.Value.units ?? SpsUnitsMeters);
                UpdateUnitsVisibility(current.Value.units);
            });

            content.Add(paramField);
            content.Add(unitsField);
            content.Add(metersWarning);
            return content;
        }

        public static VisualElement SpsChannelProp(SerializedProperty prop, string label) {
            var field = new TextField {
                isDelayed = true
            };
            field.SetValueWithoutNotify(SanitizeSpsChannel(prop.stringValue));
            field.RegisterValueChangedCallback(cb => {
                var sanitized = SanitizeSpsChannel(cb.newValue);
                if (field.value != sanitized) {
                    field.SetValueWithoutNotify(sanitized);
                }
                prop.stringValue = sanitized;
                prop.serializedObject.ApplyModifiedProperties();
            });
            return VRCFuryEditorUtils.Prop(prop, label, fieldOverride: field);
        }

        public static string SanitizeSpsChannel(string input) {
            if (string.IsNullOrEmpty(input)) return "";

            var chars = input
                .Trim()
                .ToLowerInvariant()
                .Where(c => c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || c == '_')
                .ToArray();
            return new string(chars);
        }

        private static VisualElement FinalSpsChannels(UnityEngine.Component target, SerializedProperty settings) {
            var preview = VRCFuryEditorUtils.Info("");
            var label = preview.Q<Label>();
            void Refresh() {
                if (target == null) {
                    label.text = Tr("vrcFuryHapticPlugEditor.theSelectedSpsComponent");
                    return;
                }
                if (settings.GetObject() is not SpsChannelSettings value) return;
                var configurer = VRCFuryPerFrameInjector.GetPerFrameInjector(target.owner()).GetService<SpsConfigurer>();
                var self = configurer.GetLogicalChannels(target, true, value);
                var others = configurer.GetLogicalChannels(target, false, value);
                var channels = self.Union(others).OrderBy(c => c, StringComparer.Ordinal)
                    .Select(channel => {
                        var allowsSelf = self.Contains(channel);
                        if (allowsSelf && others.Contains(channel)) return channel;
                        return Tr(
                            allowsSelf ? "vrcFuryHapticPlugEditor.channelForSelf" : "vrcFuryHapticPlugEditor.channelForOthers",
                            channel
                        );
                    });
                label.text = Tr(
                    "vrcFuryHapticPlugEditor.finalChannelList",
                    string.Join("\n", channels.DefaultIfEmpty(Tr("vrcFuryHapticPlugEditor.noChannels")))
                );
            }

            preview.TrackProperty(settings, _ => Refresh());
            if (target is VRCFuryHapticSocket) preview.TrackEditorChanges(Refresh);
            Refresh();
            return preview;
        }

        internal static VisualElement SpsChannelsEditor(UnityEngine.Component target, SerializedProperty settings) {
            var isPlug = target is VRCFuryHapticPlug;
            SerializedProperty Prop(string name) => settings.FindPropertyRelative(name);
            var content = VRCFuryEditorUtils.Section(Tr("vrcFuryHapticPlugEditor.channels"), isPlug
                ? Tr("vrcFuryHapticPlugEditor.filterWhichSocketsThis") : Tr("vrcFuryHapticPlugEditor.filterWhichPlugsCan"));
            var listProp = Prop("channels");
            content.Add(VRCFuryEditorUtils.List(
                listProp,
                emptyAddLabel: Tr("vrcFuryHapticPlugEditor.addCustomChannel"),
                renderItem: (item, _) => {
                    var entry = new VisualElement();
                    entry.Add(SpsChannelProp(item.FindPropertyRelative("id"), null));
                    entry.Add(VRCFuryEditorUtils.CheckboxPair(item.FindPropertyRelative("allowSelf"), Tr("vrcFuryHapticPlugEditor.allowSelf"),
                        item.FindPropertyRelative("allowOthers"), Tr("vrcFuryHapticPlugEditor.allowOthers")));
                    return entry;
                },
                max: SpsTags.MaxUserChannels
            ));
            var useSharedTag = Prop("useSharedTag");
            content.Add(VRCFuryEditorUtils.BetterProp(useSharedTag, Tr("vrcFuryHapticPlugEditor.includePublicSpsChannel"),
                tooltip: Tr("vrcFuryHapticPlugEditor.includesThePublicSps")));
            content.Add(VRCFuryEditorUtils.RefreshOnChange(() => useSharedTag.boolValue ? new VisualElement()
                : VRCFuryEditorUtils.Warn(isPlug ? Tr("vrcFuryHapticPlugEditor.thisPlugDoesNot")
                    : Tr("vrcFuryHapticPlugEditor.thisSocketDoesNot")), useSharedTag));
            if (isPlug) {
                content.Add(VRCFuryEditorUtils.RefreshOnChange(() => useSharedTag.boolValue
                    ? VRCFuryEditorUtils.BetterProp(Prop("useHipAvoidance"), Tr("vrcFuryHapticPlugEditor.excludeOwnHipSockets"),
                        tooltip: Tr("vrcFuryHapticPlugEditor.ifThisPlugIs"))
                    : new VisualElement(), useSharedTag));
            }
            content.Add(FinalSpsChannels(target, settings));
            return content;
        }

        internal static string GetOscId(VRCFuryHapticPlug plug) {
            return HapticUtils.GetPreferredId(
                plug,
                p => p.name,
                p => {
                    var renderers = PlugRendererFinder.GetRenderers(p);
                    if (renderers.Count > 0) {
                        return HapticUtils.GetFallbackId(renderers.First().owner());
                    }

                    return HapticUtils.GetFallbackId(p.owner());
                }
            );
        }

        protected override VisualElement CreateEditor(SerializedObject serializedObject, VRCFuryHapticPlug target) {
            var container = new VisualElement();
            var enableSps = serializedObject.FindProperty("enableSps");

            if (DexProtectUtils.IsDexProtectPresent()) {
                container.Add(VRCFuryEditorUtils.Warn(Tr("vrcFuryHapticPlugEditor.thisAvatarUsesDexprotect")));
            }
            if (MaterialLocker.UsesD4rk(target.owner().uploadRoots.First(), false)) {
                container.Add(VRCFuryEditorUtils.Warn(Tr("vrcFuryHapticPlugEditor.thisAvatarUsesD4rk")));
            }
            
            container.Add(ConstraintWarning(target));
            
            var boneWarning = VRCFuryEditorUtils.Warn(
                Tr("vrcFuryHapticPlugEditor.warningThisRendererIs"));
            boneWarning.SetVisible(false);
            container.Add(boneWarning);

            var legacyMaterialWarning = VRCFuryEditorUtils.Warn(
                Tr("vrcFuryHapticPlugEditor.thisPlugSRenderer"));
            legacyMaterialWarning.SetVisible(false);
            container.Add(legacyMaterialWarning);

            var sizeSection = VRCFuryEditorUtils.Section(Tr("vrcFuryHapticPlugEditor.sizeAndMasking"));
            container.Add(sizeSection);
            
            var autoMesh = serializedObject.FindProperty("autoRenderer");
            sizeSection.Add(VRCFuryEditorUtils.BetterProp(autoMesh, Tr("vrcFuryHapticPlugEditor.automaticallyFindMesh")));
            sizeSection.Add(VRCFuryEditorUtils.RefreshOnChange(() => {
                var c = new VisualElement();
                if (!autoMesh.boolValue) {
                    c.Add(VRCFuryEditorUtils.List(serializedObject.FindProperty("configureTpsMesh")));
                }
                return c;
            }, autoMesh));

            var autoLength = serializedObject.FindProperty("autoLength");
            sizeSection.Add(VRCFuryEditorUtils.BetterProp(autoLength, Tr("vrcFuryHapticPlugEditor.detectLengthFromMesh")));
            sizeSection.Add(VRCFuryEditorUtils.RefreshOnChange(() => {
                var c = new VisualElement();
                if (!autoLength.boolValue) {
                    c.Add(VRCFuryEditorUtils.BetterProp(serializedObject.FindProperty("length"), Tr("vrcFuryHapticPlugEditor.length")));
                }
                return c;
            }, autoLength));

            var autoRadius = serializedObject.FindProperty("autoRadius");
            sizeSection.Add(VRCFuryEditorUtils.BetterProp(autoRadius, Tr("vrcFuryHapticPlugEditor.detectRadiusFromMesh")));
            sizeSection.Add(VRCFuryEditorUtils.RefreshOnChange(() => {
                var c = new VisualElement();
                if (!autoRadius.boolValue) {
                    c.Add(VRCFuryEditorUtils.BetterProp(serializedObject.FindProperty("radius"), Tr("vrcFuryHapticPlugEditor.radius")));
                }
                return c;
            }, autoRadius));
            
            sizeSection.Add(VRCFuryEditorUtils.BetterProp(
                serializedObject.FindProperty("useBoneMask"),
                Tr("vrcFuryHapticPlugEditor.automaticallyMaskUsingBone")
            ));

            sizeSection.Add(VRCFuryEditorUtils.BetterProp(
                serializedObject.FindProperty("textureMask"),
                Tr("vrcFuryHapticPlugEditor.optionalAdditionalTextureMask")
            ));
            
            sizeSection.Add(VRCFuryEditorUtils.Debug(refreshMessage: () => {
                var size = PlugSizeDetector.GetWorldSize(target);
                var text = new List<string>();
                text.Add(Tr(
                    "vrcFuryHapticPlugEditor.attachedRenderers",
                    size.renderers.Select(r => r.owner().name).Join(", ")
                ));
                text.Add(Tr("vrcFuryHapticPlugEditor.detectedLengthM", size.worldLength));
                text.Add(Tr("vrcFuryHapticPlugEditor.detectedRadiusM", size.worldRadius));

                text.Add(Tr("vrcFuryHapticPlugEditor.patchingMaterialSlots"));
                foreach (var renderer in size.matSlots.GetKeys()) {
                    text.Add($"  {renderer.name}");
                    foreach (var slot in size.matSlots.Get(renderer)) {
                        var matName = renderer.GetComponent<Renderer>()?.sharedMaterials[slot]?.name ?? Tr("vrcFuryHapticPlugEditor.unset");
                        text.Add(Tr("vrcFuryHapticPlugEditor.currently", slot, matName));
                    }
                }

                var bones = size.renderers.OfType<SkinnedMeshRenderer>()
                    .SelectMany(skin => skin.bones)
                    .Where(bone => bone != null)
                    .ToArray();
                var isInsideBone = bones.Any(bone => target.owner().IsSameOrChildOf(bone));
                var displayWarning = bones.Length > 0 && !isInsideBone;
                boneWarning.SetVisible(displayWarning);

                legacyMaterialWarning.SetVisible(size.renderers.Any(TpsUtils.HasDpsOrTpsMaterial));
                
                return text.Join('\n');
            }));
            
            container.Add(VRCFuryEditorUtils.BetterProp(enableSps, Tr("vrcFuryHapticPlugEditor.enableDeformation")));
            container.Add(VRCFuryEditorUtils.RefreshOnChange(() => {
                var c = new VisualElement();
                if (enableSps.boolValue) {
                    var spsBox = VRCFuryEditorUtils.Section(Tr("vrcFuryHapticPlugEditor.deformationSuperPlugShader"), Tr("vrcFuryHapticPlugEditor.thisPlugWillDeform"));
                    c.Add(spsBox);

                    var animatedProp = serializedObject.FindProperty("spsAnimatedEnabled");
                    var animatedField = new Toggle();
                    animatedField.SetValueWithoutNotify(animatedProp.floatValue > 0);
                    animatedField.RegisterValueChangedCallback(cb => {
                        animatedProp.floatValue = cb.newValue ? 1 : 0;
                        animatedProp.serializedObject.ApplyModifiedProperties();
                    });
                    spsBox.Add(VRCFuryEditorUtils.BetterProp(
                        serializedObject.FindProperty("spsAnimatedEnabled"),
                        Tr("vrcFuryHapticPlugEditor.animatedToggle"),
                        fieldOverride: animatedField,
                        tooltip: Tr("vrcFuryHapticPlugEditor.youCanAnimateThis")
                    ));
                    spsBox.Add(VRCFuryEditorUtils.BetterProp(
                        serializedObject.FindProperty("spsAutorig"),
                        Tr("vrcFuryHapticPlugEditor.autoRigIfMesh")
                    ));
                    spsBox.Add(VRCFuryEditorUtils.BetterProp(
                        serializedObject.FindProperty("postBakeActions"),
                        Tr("vrcFuryHapticPlugEditor.postBakeActions"),
                        tooltip: Tr("vrcFuryHapticPlugEditor.spsPlugMeshesShould")
                    ));
                    spsBox.Add(VRCFuryEditorUtils.BetterProp(
                        serializedObject.FindProperty("spsBlendshapes"),
                        Tr("vrcFuryHapticPlugEditor.animatedBlendshapesToKeep"),
                        fieldOverride: VRCFuryEditorUtils.List(serializedObject.FindProperty("spsBlendshapes")),
                        tooltip: Tr("vrcFuryHapticPlugEditor.usuallySpsPenetratorsRevert")
                    ));
                }
                return c;
            }, enableSps));

            container.Add(VRCFuryEditorUtils.Debug(refreshElement: () => {
                if (target == null) return null;
                var options = target.owner().GetComponentsInUploadRoot<VRCFury>()
                    .SelectMany(component => component.GetAllFeatures())
                    .OfType<SpsOptions>()
                    .FirstOrDefault();
                if (options == null || options.legacySocketCompatibility) return null;
                var legacySupport = VRCFuryEditorUtils.Section(Tr("vrcFuryHapticPlugEditor.legacyCompatibility"),
                    Tr("vrcFuryHapticPlugEditor.compatibilityWithDpsTps"));
                legacySupport.Add(VRCFuryEditorUtils.Warn(Tr("vrcFuryHapticPlugEditor.legacySocketCompatibilityIs")));
                return legacySupport;
            }));

            // Depth Animations
            var list = serializedObject.FindProperty("depthActions2");
            container.Add(VRCFuryEditorUtils.CheckboxList(
                list,
                Tr("vrcFuryHapticPlugEditor.enableDepthAnimations"),
                Tr("vrcFuryHapticPlugEditor.allowsYouToAnimate"),
                Tr("vrcFuryHapticPlugEditor.depthAnimations"),
                VRCFuryEditorUtils.List(list, () => {
                    VRCFuryEditorUtils.AddToList(list, newAction => {
                        newAction.FindPropertyRelative("range").vector2Value = new Vector2(-1, 0);
                        newAction.FindPropertyRelative("units").enumValueIndex =
                            (int)VRCFuryHapticSocket.DepthActionUnits.Local;
                    });
                })
            ));

            container.Add(GetOgbHapticsSection(haptics => {
                haptics.Add(SpsEditorUtils.AutoHapticIdProp(
                    serializedObject.FindProperty("name"),
                    Tr("vrcFuryHapticPlugEditor.idSentToOgb"),
                    target,
                    target.owner(),
                    avatar => avatar.GetComponentsInSelfAndChildren<VRCFuryHapticPlug>(),
                    GetOscId
                ));
            }));

            container.Add(SpsChannelsEditor(target, serializedObject.FindProperty("channelSettings")));

            var adv = new Foldout {
                text = Tr("vrcFuryHapticPlugEditor.deprecatedOptions"),
                value = false
            };
            container.Add(adv);
            adv.Add(VRCFuryEditorUtils.BetterProp(serializedObject.FindProperty("position"), Tr("vrcFuryHapticPlugEditor.positionDeprecatedMoveThe")));
            adv.Add(VRCFuryEditorUtils.BetterProp(serializedObject.FindProperty("rotation"), Tr("vrcFuryHapticPlugEditor.rotationDeprecatedMoveThe")));
            adv.Add(VRCFuryEditorUtils.BetterProp(serializedObject.FindProperty("unitsInMeters"),
                Tr("vrcFuryHapticPlugEditor.lengthAndRadiusAre"),
                tooltip: Tr("vrcFuryHapticPlugEditor.whenCheckedManuallyEntered")));
            adv.Add(VRCFuryEditorUtils.BetterProp(serializedObject.FindProperty("useLegacyRendererFinder"), Tr("vrcFuryHapticPlugEditor.useLegacyRendererSearch")));

            return container;
        }

        public static Func<bool> getHapticsEnabled;
        public static VisualElement GetOgbHapticsSection(Action<VisualElement> buildBody) {
            var container = new VisualElement();
            if (getHapticsEnabled == null) return container;

            var hapticsEnabled = getHapticsEnabled();
            var hapticsEnabledToggle = new Toggle();
            hapticsEnabledToggle.SetValueWithoutNotify(hapticsEnabled);
            hapticsEnabledToggle.SetEnabled(false);
            container.Add(VRCFuryEditorUtils.BetterProp(
                null,
                Tr("vrcFuryHapticPlugEditor.enableOgbHaptics"),
                fieldOverride: hapticsEnabledToggle
            ));

            var haptics = VRCFuryEditorUtils.Section(Tr("vrcFuryHapticPlugEditor.ogbHaptics"));
            if (!hapticsEnabled) {
                haptics.Add(VRCFuryEditorUtils.Error(Tr("vrcFuryHapticPlugEditor.hapticsHaveBeenDisabled")));
            }
            buildBody(haptics);
            container.Add(haptics);

            return container;
        }

        public static VisualElement ConstraintWarning(UnityEngine.Component c, bool isSocket = false) {
            var reg = new VrcRegistryConfig();
            
            return VRCFuryEditorUtils.Debug(refreshElement: () => {
                var output = new VisualElement();
                var tipLightPaths = new List<string>();
                var orificeLightPaths = new List<string>();

                foreach (var light in c.owner().GetComponentsInUploadRoot<Light>()) {
                    if (light.type != LightType.Point && light.type != LightType.Spot) continue;
                    var path = light.owner().GetDebugPath();
                    var type = DpsUtils.GetLegacyDpsLightType(light);
                    if (type == DpsUtils.LegacyDpsLightType.Tip)
                        tipLightPaths.Add(path);
                    else if (type == DpsUtils.LegacyDpsLightType.Hole ||
                             type == DpsUtils.LegacyDpsLightType.Ring ||
                             type == DpsUtils.LegacyDpsLightType.Front)
                        orificeLightPaths.Add(path);
                }
                output.Clear();
                var upgradeMenuPath = MenuItems.GetToolsPath(MenuItems.Sps, "menuItems.upgradeLegacyHaptics").Replace("/", " > ");
                if (tipLightPaths.Any()) {
                    var warning = VRCFuryEditorUtils.Warn(
                        Tr(
                            "vrcFuryHapticPlugEditor.yourAvatarStillContains",
                            tipLightPaths.Join('\n'),
                            upgradeMenuPath
                        )
                    );
                    output.Add(warning);
                }
                if (orificeLightPaths.Any()) {
                    var warning = VRCFuryEditorUtils.Warn(
                        Tr(
                            "vrcFuryHapticPlugEditor.thisAvatarStillContains",
                            orificeLightPaths.Join('\n'),
                            upgradeMenuPath
                        )
                    );
                    output.Add(warning);
                }
                var inConstraints = c.owner().GetConstraints(true).Any();
                if (inConstraints) {
                    var warning = VRCFuryEditorUtils.Warn(
                        Tr(
                            "vrcFuryHapticPlugEditor.thisSpsComponentIs",
                            isSocket ? "\n" + Tr("vrcFuryHapticPlugEditor.sharingOneSocket") : ""
                        ));
                    output.Add(warning);
                }

                if (reg.TryGet("VRC_AV_INTERACT_SELF", out var val) && val != 1) {
                    output.Add(VRCFuryEditorUtils.Error(
                        Tr("vrcFuryHapticPlugEditor.youMustEnableSettings")
                    ));
                }
                if (reg.TryGet("VRC_AV_INTERACT_LEVEL", out var val2) && val2 != 2) {
                    output.Add(VRCFuryEditorUtils.Warn(
                        Tr("vrcFuryHapticPlugEditor.youDoNotHave")
                    ));
                }
                if (reg.TryGet("PIXEL_LIGHT_COUNT", out var val3) && val3 != 3) {
                    output.Add(VRCFuryEditorUtils.Warn(
                        Tr("vrcFuryHapticPlugEditor.yourVrchatPixelLight")
                    ));
                }

                return output;
            });
        }

        private class GizmoCache {
            public bool initialized;
            public PlugSizeDetector.SizeResult size;
            public AnimationCurve radiusCurve;
            public string error;
            public long nonTransformVersion;
            public Vector3 worldScale;
            public (Transform transform, Matrix4x4 matrix)[] dependencies = Array.Empty<(Transform, Matrix4x4)>();
        }

        private static readonly ConditionalWeakTable<VRCFuryHapticPlug, GizmoCache> gizmoCache
            = new ConditionalWeakTable<VRCFuryHapticPlug, GizmoCache>();
        
        internal static PlugSizeDetector.SizeResult GetGizmoSize(
            VRCFuryHapticPlug plug,
            out string error,
            bool includeRadiusCurve = false
        ) {
            var transform = plug.owner();
            var worldToPlug = plug.transform.worldToLocalMatrix;
            
            var cache = gizmoCache.GetOrCreateValue(plug);
            if (!cache.initialized || cache.nonTransformVersion != EditorChanges.NonTransformVersion
                || cache.worldScale != transform.worldScale
                || cache.dependencies.Any(d => d.transform == null || (cache.error != null
                    ? d.transform.localToWorldMatrix : worldToPlug * d.transform.localToWorldMatrix) != d.matrix)
                || (includeRadiusCurve && cache.radiusCurve == null && cache.error == null)) {
                // Moving transforms cannot change which renderers the search selects.
                var renderers = cache.nonTransformVersion == EditorChanges.NonTransformVersion ? cache.size?.renderers : null;
                cache.initialized = true;
                cache.dependencies = new[] { (plug.transform, plug.transform.localToWorldMatrix) };
                cache.nonTransformVersion = EditorChanges.NonTransformVersion;
                cache.worldScale = transform.worldScale;
                cache.size = null;
                cache.radiusCurve = null;
                cache.error = null;
                try {
                    var copy = VRCFuryComponentEditor.CreateUpgradedClone(plug, out var cloneObject);
                    try {
                        cache.size = renderers != null
                            ? PlugSizeDetector.GetWorldSize(copy, renderers)
                            : PlugSizeDetector.GetWorldSize(copy);
                        if (includeRadiusCurve) cache.radiusCurve = PlugRadiusCurve.GetRadiusCurve(
                            copy,
                            cache.size,
                            transform.worldScale.x
                        );
                        // Track the posed geometry relative to the plug. Moving the whole avatar
                        // does not change its size/profile. Weighted geometry follows its bones.
                        cache.dependencies = cache.size.renderers
                            .SelectMany(renderer => {
                                if (!(renderer is SkinnedMeshRenderer skin) || !skin.sharedMesh.HasSkinningData()) {
                                    return new[] { renderer.transform };
                                }
                                var bones = skin.bones;
                                var dependencies = bones.Append(skin.rootBone);
                                if (bones.Length != 0 && bones.All(bone => bone != null)) return dependencies;
                                return dependencies.Append(renderer.transform);
                            })
                            .Prepend(plug.transform).Where(t => t != null).Distinct()
                            .Select(t => (t, worldToPlug * t.localToWorldMatrix)).ToArray();
                    } finally {
                        UnityEngine.Object.DestroyImmediate(cloneObject);
                    }
                } catch (Exception e) {
                    cache.error = e.Message;
                }
            }

            error = cache.error;
            return cache.size;
        }

        [DrawGizmo(GizmoType.Selected | GizmoType.NonSelected | GizmoType.Pickable)]
        static void DrawGizmo(VRCFuryHapticPlug plug, GizmoType gizmoType) {
            var transform = plug.owner();
            var isSelected = transform.IsSelected();
            var size = GetGizmoSize(plug, out var error, includeRadiusCurve: isSelected);
            Vector3 worldRoot;
            Vector3 worldForward;
            float worldLength;
            float worldRadius;
            Color color;
            if (size == null) {
                worldRoot = transform.TransformPoint(Vector3.zero);
                worldForward = transform.TransformDirection(Vector3.forward);
                worldLength = 0.3f;
                worldRadius = 0.05f;
                color = Color.red;
            } else {
                worldRoot = transform.TransformPoint(size.localPosition);
                worldForward = transform.TransformDirection(size.localRotation * Vector3.forward);
                worldLength = size.worldLength;
                worldRadius = size.worldRadius;
                color = new Color(1f, 0.5f, 0);
            }

            var worldEnd = worldRoot + worldForward * worldLength;
            VRCFuryGizmoUtils.DrawCappedCylinder(worldRoot, worldEnd, worldRadius, color);

            var radiusCurve = gizmoCache.GetOrCreateValue(plug).radiusCurve;
            if (isSelected && radiusCurve != null) {
                foreach (var key in radiusCurve.keys) {
                    VRCFuryGizmoUtils.DrawDisc(
                        worldRoot + worldForward * (worldLength * key.time),
                        worldForward,
                        key.value * transform.worldScale.x,
                        new Color(0.5f, 0.5f, 0.5f, 0.3f)
                    );
                }
            }

            if (isSelected) {
                var label = error == null
                    ? Tr("vrcFuryHapticPlugEditor.spsPlug")
                    : Tr("vrcFuryHapticPlugEditor.spsPlugWithError", error);
                VRCFuryGizmoUtils.DrawText(
                    worldRoot + (worldEnd - worldRoot) / 2,
                    label,
                    Color.gray,
                    true
                );
            }

            Gizmos.color = Color.clear;
            var gizmoStart = worldRoot;
            var gizmoEnd = worldEnd - worldForward * worldRadius;
            var gizmoCount = 5;
            for (var i = 0; i < gizmoCount; i++) {
                Gizmos.DrawSphere(gizmoStart + (gizmoEnd - gizmoStart) * i / (gizmoCount-1), worldRadius);
            }
        }

        public class BakeResult {
            public SpsChannelContacts channelContacts;
            public VFGameObject mainSender;
            public AnimationCurve radiusCurve; // Normalized plug length -> local radius.
            public SelfAndOthersReceiverService.Receivers socketReceivers;
            public VFGameObject pathReceiverRoot;
            public VFGameObject bakeRoot;
            public ICollection<RendererResult> renderers;
            public float localLength;
            public float localRadius;
            public float localMinimumRadius;
            public float worldLength => localLength * bakeRoot.worldScale.x;
            public float worldRadius => localRadius * bakeRoot.worldScale.x;
            public string oscId;
        }

        public class RendererResult {
            public Renderer renderer;
            public Func<int, Material, Material> configureMaterial;
            public Func<int, bool> shouldPatchMaterial;
            public IList<string> spsBlendshapes;
            public float[] activeFromMask;
        }
    }
}

