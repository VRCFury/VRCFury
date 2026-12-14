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
using VF.Injector;
using VF.Menu;
using VF.Model;
using VF.Utils;
using SpsOptions = VF.Model.Feature.SpsOptions;

namespace VF.Inspector {
    [CustomEditor(typeof(VRCFuryHapticPlug), true)]
    internal class VRCFuryHapticPlugEditor : VRCFuryComponentEditor<VRCFuryHapticPlug> {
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
                SpsParamInteractingWithLegacy => isSocket ? "Plug Is Legacy" : "Socket Is Legacy",
                SpsParamInteractingWithOthers => isSocket ? "Plug is Other Player" : "Socket is Other Player",
                _ => parameter
            };
            var paramField = new PopupField<string>("Parameter", parameters, selectedParam, ParameterLabel, ParameterLabel);
            var unitsField = new PopupField<string>("Units", SpsUnits.ToList(), selectedUnits ?? SpsUnitsMeters);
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
                    label.text = "The selected SPS component is missing.";
                    return;
                }
                if (settings.GetObject() is not SpsChannelSettings value) return;
                var configurer = VRCFuryPerFrameInjector.GetPerFrameInjector(target.owner()).GetService<SpsConfigurer>();
                var self = configurer.GetLogicalChannels(target, true, value);
                var others = configurer.GetLogicalChannels(target, false, value);
                var channels = self.Union(others).OrderBy(c => c, StringComparer.Ordinal)
                    .Select(c => c + (self.Contains(c) && others.Contains(c) ? "" : self.Contains(c) ? " (Self)" : " (Others)"));
                label.text = "Final channel list:\n" + string.Join("\n", channels.DefaultIfEmpty("none"));
            }

            preview.TrackProperty(settings, _ => Refresh());
            if (target is VRCFuryHapticSocket) preview.TrackEditorChanges(Refresh);
            Refresh();
            return preview;
        }

        internal static VisualElement SpsChannelsEditor(UnityEngine.Component target, SerializedProperty settings) {
            var isPlug = target is VRCFuryHapticPlug;
            SerializedProperty Prop(string name) => settings.FindPropertyRelative(name);
            var content = VRCFuryEditorUtils.Section("Channels", isPlug
                ? "Filter which sockets this plug will target" : "Filter which plugs can target this socket");
            var listProp = Prop("channels");
            content.Add(VRCFuryEditorUtils.List(
                listProp,
                renderItem: (item, _) => {
                    var entry = new VisualElement();
                    entry.Add(SpsChannelProp(item.FindPropertyRelative("id"), null));
                    entry.Add(VRCFuryEditorUtils.CheckboxPair(item.FindPropertyRelative("allowSelf"), "Allow Self",
                        item.FindPropertyRelative("allowOthers"), "Allow Others"));
                    return entry;
                },
                max: SpsTags.MaxUserChannels
            ));
            var useSharedTag = Prop("useSharedTag");
            content.Add(VRCFuryEditorUtils.BetterProp(useSharedTag, "Include Public SPS Channel",
                tooltip: "Includes the public SPS channel for compatibility with most plugs and sockets."));
            content.Add(VRCFuryEditorUtils.RefreshOnChange(() => useSharedTag.boolValue ? new VisualElement()
                : VRCFuryEditorUtils.Warn(isPlug ? "This plug does not include the public SPS channel, so it will not target most sockets!"
                    : "This socket does not have the public SPS channel, so most plugs will not target it."), useSharedTag));
            if (isPlug) {
                content.Add(VRCFuryEditorUtils.RefreshOnChange(() => useSharedTag.boolValue
                    ? VRCFuryEditorUtils.BetterProp(Prop("useHipAvoidance"), "Exclude own hip sockets if plug is on hips",
                        tooltip: "If this plug is on your hips, its public channel excludes sockets on your hips. Custom channels can still match them.")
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
                container.Add(VRCFuryEditorUtils.Warn("This avatar uses DexProtect. Plug may not scale properly when deforming. If affected, consider removing DexProtect."));
            }
            if (MaterialLocker.UsesD4rk(target.owner().uploadRoots.First(), false)) {
                container.Add(VRCFuryEditorUtils.Warn("This avatar uses D4rk Optimizer. Plug may break unexpectedly when deforming. If affected, consider removing D4rk Optimizer."));
            }
            
            container.Add(ConstraintWarning(target));
            
            var boneWarning = VRCFuryEditorUtils.Warn(
                "WARNING: This renderer is rigged with bones, but you didn't put the SPS Plug inside a bone! When SPS is used" +
                " with rigged meshes, you should put the SPS Plug inside the bone nearest the 'base'!");
            boneWarning.SetVisible(false);
            container.Add(boneWarning);

            var legacyMaterialWarning = VRCFuryEditorUtils.Warn(
                "This plug's renderer uses DPS or TPS materials. There is no reason to do this with SPS. Replace the material with a normal non-deforming shader.");
            legacyMaterialWarning.SetVisible(false);
            container.Add(legacyMaterialWarning);

            var sizeSection = VRCFuryEditorUtils.Section("Size and Masking");
            container.Add(sizeSection);
            
            var autoMesh = serializedObject.FindProperty("autoRenderer");
            sizeSection.Add(VRCFuryEditorUtils.BetterProp(autoMesh, "Automatically find mesh"));
            sizeSection.Add(VRCFuryEditorUtils.RefreshOnChange(() => {
                var c = new VisualElement();
                if (!autoMesh.boolValue) {
                    c.Add(VRCFuryEditorUtils.List(serializedObject.FindProperty("configureTpsMesh")));
                }
                return c;
            }, autoMesh));

            var autoLength = serializedObject.FindProperty("autoLength");
            sizeSection.Add(VRCFuryEditorUtils.BetterProp(autoLength, "Detect length from mesh"));
            sizeSection.Add(VRCFuryEditorUtils.RefreshOnChange(() => {
                var c = new VisualElement();
                if (!autoLength.boolValue) {
                    c.Add(VRCFuryEditorUtils.BetterProp(serializedObject.FindProperty("length"), "Length"));
                }
                return c;
            }, autoLength));

            var autoRadius = serializedObject.FindProperty("autoRadius");
            sizeSection.Add(VRCFuryEditorUtils.BetterProp(autoRadius, "Detect radius from mesh"));
            sizeSection.Add(VRCFuryEditorUtils.RefreshOnChange(() => {
                var c = new VisualElement();
                if (!autoRadius.boolValue) {
                    c.Add(VRCFuryEditorUtils.BetterProp(serializedObject.FindProperty("radius"), "Radius"));
                }
                return c;
            }, autoRadius));
            
            sizeSection.Add(VRCFuryEditorUtils.BetterProp(
                serializedObject.FindProperty("useBoneMask"),
                "Automatically mask using bone weights"
            ));

            sizeSection.Add(VRCFuryEditorUtils.BetterProp(
                serializedObject.FindProperty("textureMask"),
                "Optional additional texture mask (white = 'do not deform or use in length calculations')"
            ));
            
            sizeSection.Add(VRCFuryEditorUtils.Debug(refreshMessage: () => {
                var size = PlugSizeDetector.GetWorldSize(target);
                var text = new List<string>();
                text.Add("Attached renderers: " + size.renderers.Select(r => r.owner().name).Join(", "));
                text.Add($"Detected Length: {size.worldLength}m");
                text.Add($"Detected Radius: {size.worldRadius}m");

                text.Add("Patching Material Slots:");
                foreach (var renderer in size.matSlots.GetKeys()) {
                    text.Add($"  {renderer.name}");
                    foreach (var slot in size.matSlots.Get(renderer)) {
                        var matName = renderer.GetComponent<Renderer>()?.sharedMaterials[slot]?.name ?? "Unset";
                        text.Add($"    #{slot} (currently {matName})");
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
            
            container.Add(VRCFuryEditorUtils.BetterProp(enableSps, "Enable Deformation"));
            container.Add(VRCFuryEditorUtils.RefreshOnChange(() => {
                var c = new VisualElement();
                if (enableSps.boolValue) {
                    var spsBox = VRCFuryEditorUtils.Section("Deformation (Super Plug Shader)", "This plug will deform toward sockets\nCheck out vrcfury.com/sps for details");
                    c.Add(spsBox);
                    spsBox.Add(VRCFuryEditorUtils.BetterProp(
                        serializedObject.FindProperty("spsAutorig"),
                        "Auto-Rig (If mesh is static, add bones and a physbone to make it sway)"
                    ));
                    
                    spsBox.Add(VRCFuryEditorUtils.BetterProp(
                        serializedObject.FindProperty("postBakeActions"),
                        "Post-Bake Actions",
                        tooltip: "SPS Plug meshes should be posed 'straight' so that length and pose calculations" +
                                 " can be performed. If you'd like it to appear in a different way by default in game, you can add actions here" +
                                 " which will be applied to the avatar after the calculations are finished."
                    ));

                    var animatedProp = serializedObject.FindProperty("spsAnimatedEnabled");
                    var animatedField = new Toggle();
                    animatedField.SetValueWithoutNotify(animatedProp.floatValue > 0);
                    animatedField.RegisterValueChangedCallback(cb => {
                        animatedProp.floatValue = cb.newValue ? 1 : 0;
                        animatedProp.serializedObject.ApplyModifiedProperties();
                    });
                    spsBox.Add(VRCFuryEditorUtils.BetterProp(
                        serializedObject.FindProperty("spsAnimatedEnabled"),
                        "Animated Toggle",
                        fieldOverride: animatedField,
                        tooltip: "You can ANIMATE this box on and off with an animation clip, in order to" +
                                 " turn deformation off during certain situations."
                    ));
                    spsBox.Add(VRCFuryEditorUtils.BetterProp(
                        serializedObject.FindProperty("spsBlendshapes"),
                        "Animated blendshapes to keep while deforming",
                        fieldOverride: VRCFuryEditorUtils.List(serializedObject.FindProperty("spsBlendshapes")),
                        tooltip: "Usually, SPS penetrators revert blendshapes back to exactly the way they look in the editor while deforming toward a socket." +
                                 " You can specify up to 16 blendshapes in this list which can still be animated while deforming."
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
                var legacySupport = VRCFuryEditorUtils.Section("Legacy Compatibility",
                    "Compatibility with DPS/TPS/SPS1/SPS2 sockets");
                legacySupport.Add(VRCFuryEditorUtils.Warn("Legacy socket compatibility is disabled in SPS Options. This plug will not target legacy sockets. Enable 'DPS/TPS/SPS1/SPS2 Sockets' under Legacy Compatibility to use them."));
                return legacySupport;
            }));

            // Depth Animations
            var list = serializedObject.FindProperty("depthActions2");
            container.Add(VRCFuryEditorUtils.CheckboxList(
                list,
                "Enable Depth Animations",
                "Allows you to animate anything based on the proximity of a socket near this plug",
                "Depth Animations",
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
                    "ID sent to OGB",
                    target,
                    target.owner(),
                    avatar => avatar.GetComponentsInSelfAndChildren<VRCFuryHapticPlug>(),
                    GetOscId
                ));
            }));

            container.Add(SpsChannelsEditor(target, serializedObject.FindProperty("channelSettings")));

            var adv = new Foldout {
                text = "Deprecated Options",
                value = false
            };
            container.Add(adv);
            adv.Add(VRCFuryEditorUtils.BetterProp(serializedObject.FindProperty("position"), "Position (Deprecated, move the object instead)"));
            adv.Add(VRCFuryEditorUtils.BetterProp(serializedObject.FindProperty("rotation"), "Rotation (Deprecated, move the object instead)"));
            adv.Add(VRCFuryEditorUtils.BetterProp(serializedObject.FindProperty("unitsInMeters"),
                "Length and radius are in world-space meters (Deprecated, specifying these in world units breaks if you resize the plug in the editor)",
                tooltip: "When checked, manually entered length and radius ignore the plug object's scale at build time. " +
                         "When unchecked, they use local units and are multiplied by the object's scale. " +
                         "Automatically detected dimensions are unaffected."));
            adv.Add(VRCFuryEditorUtils.BetterProp(serializedObject.FindProperty("useLegacyRendererFinder"), "Use legacy renderer search (Deprecated)"));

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
                "Enable OGB Haptics",
                fieldOverride: hapticsEnabledToggle
            ));

            var haptics = VRCFuryEditorUtils.Section("OGB Haptics");
            if (!hapticsEnabled) {
                haptics.Add(VRCFuryEditorUtils.Error("Haptics have been disabled in the VRCFury unity settings"));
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
                if (tipLightPaths.Any()) {
                    var warning = VRCFuryEditorUtils.Warn(
                        "Your avatar still contains legacy DPS tip lights!" +
                        " Run Tools > VRCFury > SPS > Upgrade to SPS to finish upgrading this avatar to SPS.\n\n" +
                        tipLightPaths.Join('\n')
                    );
                    output.Add(warning);
                }
                if (orificeLightPaths.Any()) {
                    var warning = VRCFuryEditorUtils.Warn(
                        "This avatar still contains legacy DPS orifice lights!" +
                        " Run Tools > VRCFury > SPS > Upgrade to SPS to finish upgrading this avatar to SPS.\n\n" +
                        orificeLightPaths.Join('\n')
                    );
                    output.Add(warning);
                }
                var inConstraints = c.owner().GetConstraints(true).Any();
                if (inConstraints) {
                    var warning = VRCFuryEditorUtils.Warn(
                        "This SPS component is used within a Constraint! " +
                        "AVOID using SPS within constraints if at all possible. " +
                        (isSocket
                            ? "Sharing one socket in multiple locations will make your avatar LESS performant, not more! "
                            : "") +
                        " Check out https://vrcfury.com/sps/constraints for details.");
                    output.Add(warning);
                }

                if (reg.TryGet("VRC_AV_INTERACT_SELF", out var val) && val != 1) {
                    output.Add(VRCFuryEditorUtils.Error(
                        "You must enable 'Settings > Avatar > Avatar Interactions > Avatar Self Interact' in the VRChat settings" +
                        " for SPS to work properly."
                    ));
                }
                if (reg.TryGet("VRC_AV_INTERACT_LEVEL", out var val2) && val2 != 2) {
                    output.Add(VRCFuryEditorUtils.Warn(
                        "You do not have 'Settings > Avatar > Avatar Interactions > Avatar Allowed to Interact' set to 'Everyone' in the VRChat settings." +
                        " This may prevent SPS from working properly with other players."
                    ));
                }
                if (reg.TryGet("PIXEL_LIGHT_COUNT", out var val3) && val3 != 3) {
                    output.Add(VRCFuryEditorUtils.Warn(
                        "Your VRChat 'Pixel Light Count' setting is not set to HIGH. This may cause SPS to work improperly in some worlds." +
                        " Please set 'Settings > Graphics > Advanced > Pixel Light Count' to 'High' in the VRChat settings."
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
                VRCFuryGizmoUtils.DrawText(
                    worldRoot + (worldEnd - worldRoot) / 2,
                    "SPS Plug" + (error == null ? "" : $"\n({error})"),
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

