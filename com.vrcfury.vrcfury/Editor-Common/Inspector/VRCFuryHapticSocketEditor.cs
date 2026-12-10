using System;
using System.Collections.Generic;
using System.Linq;
using JetBrains.Annotations;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using VF.Builder.Haptics;
using VF.Component;
using VF.Injector;
using VF.Model;
using VF.Utils;
using GuidedPathStop = VF.Component.VRCFuryHapticSocket.GuidedPathStop;
using SpsOptions = VF.Model.Feature.SpsOptions;

namespace VF.Inspector {
    [CustomEditor(typeof(VRCFuryHapticSocket), true)]
    internal class VRCFuryHapticSocketEditor : VRCFuryComponentEditor<VRCFuryHapticSocket> {
        internal const float GizmoRadiusOffset = 0.04f;
        internal const float LegacyRadiusOffset = 0.03f;

        private void OnSceneGUI() {
            if (!(target is VRCFuryHapticSocket socket)) return;
            if (socket.addLight == VRCFuryHapticSocket.AddLight.None) return;
            if (PrefabUtility.IsPartOfPrefabInstance(socket)) return;
            VRCFuryHapticSocketGizmo.DrawEditableStops(socket.guidedPathStops
                .Where(stop => stop != null).Select(stop => stop.transform));
            VRCFuryHapticSocketGizmo.DrawEditableLegacyOffset(socket);
        }

        internal static string GetMenuName(VRCFuryHapticSocket socket) {
            return HapticUtils.GetPreferredId(
                socket,
                s => s.name,
                s => HapticUtils.GetFallbackId(s.owner())
            );
        }

        private static string GetOscId(VRCFuryHapticSocket socket) {
            return HapticUtils.GetPreferredId(
                socket,
                s => s.oscId,
                _ => GetMenuName(socket)
            );
        }

        private static VisualElement RenderNode(SerializedObject serializedObject, int index) {
            var stops = serializedObject.FindProperty("guidedPathStops");
            var addLight = serializedObject.FindProperty("addLight");
            var node = index == 0 ? null : stops.GetArrayElementAtIndex(index - 1);
            SerializedProperty Prop(string name) => node == null
                ? serializedObject.FindProperty(name) : node.FindPropertyRelative(name);
            var row = new VisualElement();
            if (index == 0) row.name = "guidedPathEntrance";
            if (stops.arraySize > 0) {
                if (index == 0) {
                    row.AddToClassList("unity-collection-view--with-border");
                    row.Padding(5).PaddingLeft(17);
                }
                row.Add(new Label(index == 0 ? "Entrance" : $"Node {index + 1}").Bold().PaddingBottom(5));
            } else {
                int ModeIndex() => addLight.enumValueIndex == 4 ? 3 : addLight.enumValueIndex == 2 ? 2
                    : addLight.enumValueIndex == 1 ? 1 : 0;
                var mode = new PopupField<string>(
                    new List<string> { "Auto", "Hole", "Ring", "One-Way Ring (Uncommon)" },
                    ModeIndex()
                );
                mode.TrackProperty(addLight, _ => mode.SetValueWithoutNotify(mode.choices[ModeIndex()]));
                mode.RegisterValueChangedCallback(evt => {
                    addLight.enumValueIndex = evt.newValue == "Hole" ? 1 : evt.newValue == "Ring" ? 2
                        : evt.newValue == "One-Way Ring (Uncommon)" ? 4 : 3;
                    serializedObject.ApplyModifiedProperties();
                });
                row.Add(VRCFuryEditorUtils.BetterProp(
                    addLight,
                    "Mode",
                    fieldOverride: mode,
                    tooltip: "'Auto' selects Hole if the socket is attached to the hips or head bone.\n" +
                             "'Rings' can be entered from either side using SPS, but TPS/DPS will only enter one side.\n" +
                             "'One-Way Rings' can only be entered from one side."
                ));
            }
            if (node != null) row.Add(VRCFuryEditorUtils.BetterProp(Prop("transform")));
            var radiusOffset = Prop("useRadiusOffset");
            row.Add(VRCFuryEditorUtils.BetterProp(
                radiusOffset,
                "Radius Offset",
                tooltip: "Offsets SPS targeting in the node's up direction by the plug radius."
                    + (index == 0 ? " Legacy lights are also moved upward slightly for TPS/DPS compatibility." : "")
            ));
            row.Add(VRCFuryEditorUtils.RefreshOnChange(() => {
                if (!radiusOffset.boolValue) return new VisualElement();
                var maximum = Prop("maxRadiusOffset");
                var checkbox = new Toggle { name = "limitRadiusOffset" };
                var field = VRCFuryEditorUtils.BetterProp(
                    null,
                    "Maximum (Local)",
                    fieldOverride: new DepthActionSlider(
                        maximum,
                        VRCFuryHapticSocket.DepthActionUnits.Local,
                        radius: true,
                        transform: node == null ? null : Prop("transform")
                    )
                );
                field.name = "maxRadiusOffsetControls";
                var controls = new VisualElement();
                controls.Add(VRCFuryEditorUtils.BetterProp(
                    null,
                    "Limit Radius Offset",
                    tooltip: "Caps the radius offset in node-local units, scaling with the avatar. Only supported by updated SPS3 plugs.",
                    fieldOverride: checkbox
                ));
                controls.Add(field);
                void UpdateState() {
                    var enabled = maximum.floatValue != 0;
                    checkbox.SetValueWithoutNotify(enabled);
                    field.SetVisible(enabled);
                }
                checkbox.RegisterValueChangedCallback(evt => {
                    field.SetVisible(evt.newValue);
                    SceneView.RepaintAll();
                    if (!evt.newValue) {
                        maximum.floatValue = 0;
                        serializedObject.ApplyModifiedProperties();
                    }
                });
                checkbox.TrackProperty(maximum, _ => UpdateState());
                UpdateState();
                return controls;
            }, radiusOffset));
            if (stops.arraySize > 0) {
                if (index < stops.arraySize) {
                    row.Add(VRCFuryEditorUtils.BetterProp(
                        stops.GetArrayElementAtIndex(index).FindPropertyRelative("shrink"),
                        "Collapse until next node"
                    ));
                } else {
                    var collapse = new Toggle();
                    collapse.SetValueWithoutNotify(addLight.enumValueIndex == (int)VRCFuryHapticSocket.AddLight.Hole);
                    collapse.TrackProperty(addLight, p => collapse.SetValueWithoutNotify(p.enumValueIndex == (int)VRCFuryHapticSocket.AddLight.Hole));
                    collapse.RegisterValueChangedCallback(evt => {
                        addLight.enumValueIndex = (int)(evt.newValue
                            ? VRCFuryHapticSocket.AddLight.Hole : VRCFuryHapticSocket.AddLight.Ring);
                        serializedObject.ApplyModifiedProperties();
                    });
                    row.Add(VRCFuryEditorUtils.BetterProp(null, "Collapse plug at exit", fieldOverride: collapse));
                }
            }
            return row;
        }

        protected override VisualElement CreateEditor(SerializedObject serializedObject, VRCFuryHapticSocket target) {
            var container = new VisualElement();
            
            container.Add(VRCFuryHapticPlugEditor.ConstraintWarning(target, true));
            
            var addLightProp = serializedObject.FindProperty("addLight");
            var stopsProp = serializedObject.FindProperty("guidedPathStops");
            var spsEnabledCheckbox = new Toggle();
            var noneIndex = (int)VRCFuryHapticSocket.AddLight.None;
            var autoIndex = (int)VRCFuryHapticSocket.AddLight.Auto;
            var holeIndex = (int)VRCFuryHapticSocket.AddLight.Hole;
            var ringIndex = (int)VRCFuryHapticSocket.AddLight.Ring;

            bool ExitCollapses() {
                var mode = addLightProp.enumValueIndex;
                if (mode != autoIndex || stopsProp.arraySize > 0) return mode == holeIndex;
                return VRCFuryPerFrameInjector.GetPerFrameInjector(target.owner())
                    .GetService<VRCFuryHapticSocketBaker>().ShouldAutoCollapse(target);
            }

            /**
             * Give each editable node its own collapse flag, including the entrance at index zero.
             * Serialization stores that flag on the following stop, or in the exit mode for the last node.
             */
            void EditGuidedPath(Action<List<(GuidedPathStop stop, bool collapse)>> edit) {
                var nodes = new List<(GuidedPathStop stop, bool collapse)>(stopsProp.arraySize + 1);
                GuidedPathStop previousStop = null;
                for (var i = 0; i < stopsProp.arraySize; i++) {
                    var stop = (GuidedPathStop)stopsProp.GetArrayElementAtIndex(i).boxedValue ?? new GuidedPathStop();
                    nodes.Add((previousStop, stop.shrink));
                    previousStop = stop;
                }
                nodes.Add((previousStop, ExitCollapses()));
                edit(nodes);

                stopsProp.arraySize = nodes.Count - 1;
                for (var i = 0; i < stopsProp.arraySize; i++) {
                    var stop = stopsProp.GetArrayElementAtIndex(i);
                    stop.boxedValue = nodes[i + 1].stop;
                    stop.FindPropertyRelative("shrink").boolValue = nodes[i].collapse;
                }
                addLightProp.enumValueIndex = nodes[nodes.Count - 1].collapse ? holeIndex : ringIndex;
                serializedObject.ApplyModifiedProperties();
            }

            void AddGuidedPathStop() {
                if (stopsProp.arraySize >= SpsTags.MaxUserPathStops) return;
                EditGuidedPath(nodes => nodes.Add((new GuidedPathStop(), false)));
            }

            void RemoveGuidedPathStop(int index) {
                if (index < 0 || index >= stopsProp.arraySize) return;
                EditGuidedPath(nodes => nodes.RemoveAt(index + 1));
            }

            void MoveGuidedPathStop(int from, int to) {
                EditGuidedPath(nodes => {
                    var node = nodes[from + 1];
                    nodes.RemoveAt(from + 1);
                    nodes.Insert(to + 1, node);
                });
            }

            var deformationOptions = new VisualElement { name = "deformationOptions" };
            var section = VRCFuryEditorUtils.Section(
                "Deformation (Super Plug Shader)",
                "SPS3 plugs will deform toward this socket\nCheck out vrcfury.com/sps for details"
            );
            var pathList = VRCFuryEditorUtils.List(
                stopsProp,
                onPlus: AddGuidedPathStop,
                onEmpty: () => new Button(AddGuidedPathStop) { text = "Add Guided Path Node" },
                renderItem: (_, index) => RenderNode(serializedObject, index + 1),
                max: SpsTags.MaxUserPathStops,
                onRemove: RemoveGuidedPathStop,
                onMove: MoveGuidedPathStop
            );
            var entrance = VRCFuryEditorUtils.RefreshOnTrigger(
                () => RenderNode(serializedObject, 0),
                serializedObject,
                out var refreshEntrance
            );
            var hasStops = stopsProp.arraySize > 0;
            section.TrackProperty(stopsProp, _ => {
                var nowHasStops = stopsProp.arraySize > 0;
                if (hasStops == nowHasStops) return;
                hasStops = nowHasStops;
                refreshEntrance();
            });
            pathList.Insert(0, entrance);
            section.Add(pathList.PaddingBottom(5));
            deformationOptions.Add(section);

            var legacySupport = VRCFuryEditorUtils.Section(
                "Legacy Compatibility",
                "DPS/TPS/SPS1/SPS2 plugs will deform toward this socket\n"
                + "when you have Legacy enabled in the SPS menu in-game"
            );
            legacySupport.Add(VRCFuryEditorUtils.Debug(refreshElement: () => {
                if (target == null) return null;
                var options = target.owner().GetComponentsInUploadRoot<VRCFury>()
                    .SelectMany(component => component.GetAllFeatures())
                    .OfType<SpsOptions>()
                    .FirstOrDefault();
                return options != null && !options.legacyModeAvailable
                    ? VRCFuryEditorUtils.Warn("Legacy plug compatibility is disabled in SPS Options. These settings will have no effect. You can enable 'DPS/TPS/SPS1/SPS2 Plugs' in the SPS Options component if you want to remain compatible with them.")
                    : VRCFuryEditorUtils.Info("You can disable legacy plug compatibility and remove its lights by adding an SPS Options component on the avatar root.");
            }));
            var overrideLegacySocketType = serializedObject.FindProperty("overrideLegacySocketType");
            legacySupport.Add(VRCFuryEditorUtils.BetterProp(
                overrideLegacySocketType,
                "Override Legacy Type"
            ));
            legacySupport.Add(VRCFuryEditorUtils.RefreshOnChange(() => {
                if (!overrideLegacySocketType.boolValue) return new VisualElement();
                var legacyType = serializedObject.FindProperty("legacySocketType");
                // Previously serialized one-way rings behave identically to rings.
                var field = new PopupField<string>(new List<string> { "Hole", "Ring" }, legacyType.intValue == 0 ? 0 : 1);
                field.TrackPropertyValue(legacyType, p => field.SetValueWithoutNotify(p.intValue == 0 ? "Hole" : "Ring"));
                field.RegisterValueChangedCallback(cb => {
                    legacyType.intValue = cb.newValue == "Hole" ? 0 : 1;
                    serializedObject.ApplyModifiedProperties();
                });
                return VRCFuryEditorUtils.BetterProp(
                    legacyType,
                    "Legacy Type",
                    fieldOverride: field
                );
            }, overrideLegacySocketType));
            var overrideLegacyOffset = serializedObject.FindProperty("overrideLegacyOffset");
            legacySupport.Add(VRCFuryEditorUtils.BetterProp(
                overrideLegacyOffset,
                "Override Legacy Offset"
            ));
            legacySupport.Add(VRCFuryEditorUtils.RefreshOnChange(() => {
                if (!overrideLegacyOffset.boolValue) return new VisualElement();
                return VRCFuryEditorUtils.BetterProp(
                    serializedObject.FindProperty("legacyOffsetLocal"),
                    "Legacy Entry Offset"
                );
            }, overrideLegacyOffset));
            deformationOptions.Add(legacySupport);

            void UpdateDeformationVisibility() {
                var enabled = addLightProp.enumValueIndex != noneIndex;
                spsEnabledCheckbox.SetValueWithoutNotify(enabled);
                deformationOptions.SetVisible(enabled);
            }
            spsEnabledCheckbox.TrackProperty(addLightProp, _ => UpdateDeformationVisibility());
            spsEnabledCheckbox.RegisterValueChangedCallback(evt => {
                addLightProp.enumValueIndex = evt.newValue ? autoIndex : noneIndex;
                serializedObject.ApplyModifiedProperties();
                UpdateDeformationVisibility();
            });
            UpdateDeformationVisibility();
            container.Add(VRCFuryEditorUtils.BetterProp(addLightProp, "Enable Deformation", fieldOverride: spsEnabledCheckbox));
            container.Add(deformationOptions);

            var addMenuItemProp = serializedObject.FindProperty("addMenuItem");
            var menuToggle = new Toggle();
            menuToggle.SetValueWithoutNotify(addMenuItemProp.boolValue);
            menuToggle.TrackProperty(addMenuItemProp, p => menuToggle.SetValueWithoutNotify(p.boolValue));
            menuToggle.RegisterValueChangedCallback(e => {
                addMenuItemProp.boolValue = e.newValue;
                if (!e.newValue) serializedObject.FindProperty("activeActions.actions").ClearArray();
                serializedObject.ApplyModifiedProperties();
            });
            container.Add(VRCFuryEditorUtils.BetterProp(addMenuItemProp, "Enable Menu Toggle", fieldOverride: menuToggle));
            container.Add(VRCFuryEditorUtils.RefreshOnChange(() => {
                if (!addMenuItemProp.boolValue) return new VisualElement();
                var toggles = VRCFuryEditorUtils.Section("Menu Toggle", "A menu item will be created for this socket");
                toggles.Add(SpsEditorUtils.AutoHapticIdProp(
                    serializedObject.FindProperty("name"),
                    "Name in menu",
                    target,
                    target.owner(),
                    avatar => avatar.GetComponentsInSelfAndChildren<VRCFuryHapticSocket>(),
                    GetMenuName,
                    isOgbId: false
                ));
                toggles.Add(VRCFuryEditorUtils.BetterProp(serializedObject.FindProperty("menuIcon"), "Menu Icon", tooltip: "Override the menu icon used for this socket's individual toggle. Looking to move or change the icon of the main SPS menu? Add a VRCFury 'SPS Options' component to the avatar root."));
                toggles.Add(VRCFuryEditorUtils.BetterProp(serializedObject.FindProperty("enableAuto"), "Include in Auto selection?",
                    tooltip: "If checked, this socket will be eligible to be automatically enabled during Auto Mode."));
                var parameter = serializedObject.FindProperty(nameof(VRCFuryHapticSocket.menuGlobalParameter));
                var useGlobalParameter = new Toggle();
                var parameterField = VRCFuryEditorUtils.BetterProp(
                    parameter,
                    "Parameter Name",
                    fieldOverride: new TextField { bindingPath = parameter.propertyPath }
                );
                void ShowParameter(bool enabled) {
                    useGlobalParameter.SetValueWithoutNotify(enabled);
                    parameterField.SetVisible(enabled);
                }
                useGlobalParameter.TrackProperty(parameter, value => {
                    if (!string.IsNullOrWhiteSpace(value.stringValue)) ShowParameter(true);
                });
                useGlobalParameter.RegisterValueChangedCallback(e => {
                    if (!e.newValue) {
                        parameter.stringValue = "";
                        serializedObject.ApplyModifiedProperties();
                    }
                    ShowParameter(e.newValue);
                });
                ShowParameter(!string.IsNullOrWhiteSpace(parameter.stringValue));
                toggles.Add(VRCFuryEditorUtils.BetterProp(parameter, "Use a global parameter", fieldOverride: useGlobalParameter));
                toggles.Add(parameterField);
                toggles.Add(VRCFuryEditorUtils.CheckboxList(
                    serializedObject.FindProperty("activeActions.actions"),
                    "Additional Actions While Menu Item is Active",
                    "These actions run while the menu item is active, even if the socket object is inactive.",
                    "Additional Actions While Menu Item is Active",
                    VRCFuryEditorUtils.BetterProp(serializedObject.FindProperty("activeActions"))
                ));
                return toggles;
            }, addMenuItemProp));

            // Depth Animations
            container.Add(VRCFuryEditorUtils.CheckboxList(
                serializedObject.FindProperty("depthActions2"),
                "Enable Depth Animations",
                "Allows you to animate anything based on the proximity of a plug near this socket",
                "Depth Animations"
            ));

            var radiusActions = serializedObject.FindProperty("plugEntryRadiusActions");
            container.Add(VRCFuryEditorUtils.CheckboxList(
                radiusActions,
                "Enable Plug Entry Radius Animations",
                "Animate based on the plug's radius at the socket entrance",
                "Plug Entry Radius Animations",
                VRCFuryEditorUtils.List(radiusActions, () => VRCFuryEditorUtils.AddToList(radiusActions, action => {
                    action.FindPropertyRelative("range").vector2Value = new Vector2(0, 0.1f);
                }))
            ));

            container.Add(VRCFuryHapticPlugEditor.GetOgbHapticsSection(haptics => {
                haptics.Add(SpsEditorUtils.AutoHapticIdProp(
                    serializedObject.FindProperty("oscId"),
                    "ID sent to OGB",
                    target,
                    target.owner(),
                    avatar => avatar.GetComponentsInSelfAndChildren<VRCFuryHapticSocket>(),
                    GetOscId
                ));
            }));

            container.Add(VRCFuryHapticPlugEditor.SpsChannelsEditor(target, serializedObject.FindProperty("channelSettings")));
            
            var adv = new Foldout {
                text = "Deprecated Options",
                value = false,
            };
            container.Add(adv);

            var enablePlugLengthParameterProp = serializedObject.FindProperty("enablePlugLengthParameter");
            var enablePlugWidthParameterProp = serializedObject.FindProperty("enablePlugWidthParameter");
            adv.Add(VRCFuryEditorUtils.BetterProp(enablePlugLengthParameterProp, "Plug Length (meters) (Deprecated, use Inject Parameters on Full Controller)"));
            adv.Add(VRCFuryEditorUtils.BetterProp(serializedObject.FindProperty("plugLengthParameterName")));
            adv.Add(VRCFuryEditorUtils.BetterProp(enablePlugWidthParameterProp, "Plug Radius (meters) (Deprecated, use Inject Parameters on Full Controller)"));
            adv.Add(VRCFuryEditorUtils.BetterProp(serializedObject.FindProperty("plugWidthParameterName")));
            adv.Add(VRCFuryEditorUtils.BetterProp(serializedObject.FindProperty("position"), "Position (Deprecated, move the object instead)"));
            adv.Add(VRCFuryEditorUtils.BetterProp(serializedObject.FindProperty("rotation"), "Rotation (Deprecated, move the object instead)"));

            return container;
        }
        
        [CustomPropertyDrawer(typeof(VRCFuryHapticSocket.DepthActionNew))]
        public class DepthActionDrawer : PropertyDrawer {
            protected virtual bool IsRadius => false;
            public override VisualElement CreatePropertyGUI(SerializedProperty prop) {
                var c = new VisualElement();
                c.Add(VRCFuryEditorUtils.BetterProp(prop.FindPropertyRelative("actionSet")));
                var units = prop.FindPropertyRelative("units");
                c.Add(VRCFuryEditorUtils.RefreshOnChange(() =>
                    VRCFuryEditorUtils.BetterProp(
                        null,
                        IsRadius ? "Plug entry radius" : "Activation distance",
                        tooltip: IsRadius ? "The animation is off at the minimum radius and fully on at the maximum radius."
                            : "Animation will begin at the far distance, and 'max' at the near distance. If you provide a static action or clip," +
                                 " the animation will be fully 'off' at the far distance, and fully 'on' at the near distance.",
                        fieldOverride: new DepthActionSlider(prop.FindPropertyRelative("range"), (VRCFuryHapticSocket.DepthActionUnits)units.enumValueIndex, radius: IsRadius)
                    )
                , units));
                var unitNames = units.enumDisplayNames;
                var unitField = new PopupField<string>(IsRadius
                    ? new List<string> { "Local", "Meters" } : unitNames.ToList(), 0);
                void UpdateUnits(SerializedProperty value) => unitField.SetValueWithoutNotify(unitNames[value.enumValueIndex]);
                UpdateUnits(units);
                unitField.TrackPropertyValue(units, UpdateUnits);
                unitField.RegisterValueChangedCallback(change => {
                    var oldUnits = (VRCFuryHapticSocket.DepthActionUnits)units.enumValueIndex;
                    var newUnits = (VRCFuryHapticSocket.DepthActionUnits)Array.IndexOf(unitNames, change.newValue);
                    if (prop.serializedObject.targetObject is UnityEngine.Component owner) {
                        var scale = owner.transform.lossyScale.x;
                        var range = prop.FindPropertyRelative("range");
                        if (oldUnits == VRCFuryHapticSocket.DepthActionUnits.Local && newUnits == VRCFuryHapticSocket.DepthActionUnits.Meters) {
                            range.vector2Value *= scale;
                        } else if (oldUnits == VRCFuryHapticSocket.DepthActionUnits.Meters && newUnits == VRCFuryHapticSocket.DepthActionUnits.Local && scale != 0) {
                            range.vector2Value /= scale;
                        }
                    }
                    units.enumValueIndex = (int)newUnits;
                    units.serializedObject.ApplyModifiedProperties();
                });
                c.Add(VRCFuryEditorUtils.BetterProp(null, "Range Units", fieldOverride: unitField));
                c.Add(VRCFuryEditorUtils.RefreshOnChange(() =>
                    (VRCFuryHapticSocket.DepthActionUnits)units.enumValueIndex == VRCFuryHapticSocket.DepthActionUnits.Meters
                        ? SpsEditorUtils.MetersWarning()
                        : new VisualElement(), units));
                c.Add(VRCFuryEditorUtils.CheckboxPair(prop.FindPropertyRelative("enableSelf"), "Allow Self",
                    prop.FindPropertyRelative("enableOthers"), "Allow Others"));
                if (prop.serializedObject.targetObject is VRCFuryHapticPlug) {
                    c.Add(VRCFuryEditorUtils.CheckboxPair(prop.FindPropertyRelative("allowHole"), "Allow Hole",
                        prop.FindPropertyRelative("allowRing"), "Allow Ring"));
                }
                c.Add(VRCFuryEditorUtils.BetterProp(prop.FindPropertyRelative("smoothingSeconds"), "Smoothing Seconds", tooltip: "It will take approximately this many seconds to smoothly blend to the target value. Beware that this smoothing is based on framerate, so higher FPS will result in faster smoothing."));
                if (!IsRadius) c.Add(VRCFuryEditorUtils.BetterProp(prop.FindPropertyRelative("reverseClip"), "Reverse clip (Deprecated, DO NOT USE)"));
                if (!IsRadius && prop.serializedObject.targetObject is VRCFuryHapticSocket socket) {
                    var radius = prop.FindPropertyRelative("plugRadiusForFullWeight");
                    var minimumRadius = prop.FindPropertyRelative("plugRadiusForZeroWeight");
                    var minimumRadiusPath = minimumRadius.propertyPath;
                    var radiusObject = radius.serializedObject;
                    var radiusPath = radius.propertyPath;
                    // Undo can delete this action before its pooled inspector row is detached.
                    SerializedProperty CurrentRadius() => socket == null ? null : radiusObject.FindProperty(radiusPath);
                    float WorldScale() => Mathf.Max(Mathf.Abs(socket.transform.lossyScale.x), 0.000001f);
                    var toggle = new Toggle { name = "multiplyPlugRadius" };
                    var field = new DepthActionSlider(
                        radius,
                        VRCFuryHapticSocket.DepthActionUnits.Local,
                        radius: true,
                        minimum: minimumRadius
                    );
                    field.Q<Label>("rangeMetersMax").name = "plugRadiusMeters";
                    var radiusControls = new VisualElement { name = "plugRadiusControls" };
                    radiusControls.Add(VRCFuryEditorUtils.BetterProp(null, "Local plug radius for zero / full weight:", fieldOverride: field));
                    void UpdateRadius() {
                        var value = CurrentRadius()?.floatValue ?? 0;
                        toggle.SetValueWithoutNotify(value > 0);
                        radiusControls.style.display = value > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                    }
                    toggle.RegisterValueChangedCallback(evt => {
                        var current = CurrentRadius();
                        if (current == null) return;
                        current.floatValue = evt.newValue ? 0.25f / WorldScale() : 0;
                        radiusObject.FindProperty(minimumRadiusPath).floatValue = 0;
                        radiusObject.ApplyModifiedProperties();
                        UpdateRadius();
                    });
                    c.Add(VRCFuryEditorUtils.BetterProp(null, "Weight by local plug radius", fieldOverride: toggle,
                        tooltip: "Scales the animation weight using the plug's average radius in socket-local units. Full weight is reached at the configured radius."));
                    c.Add(radiusControls);
                    toggle.TrackProperty(radius, _ => UpdateRadius());
                    UpdateRadius();
                }
                return c;
            }
        }

        [CustomPropertyDrawer(typeof(VRCFuryHapticSocket.PlugEntryRadiusAction))]
        public class PlugEntryRadiusActionDrawer : DepthActionDrawer {
            protected override bool IsRadius => true;
        }



        internal static bool IsLegacyLightHole(
            VRCFuryHapticSocket socket,
            VRCFuryHapticSocket.DeformationNode[] nodes
        ) => socket.overrideLegacySocketType
            ? socket.legacySocketType == VRCFuryHapticSocket.LegacySocketType.Hole
            : nodes.Any(node => node.source != null) || nodes.LastOrDefault().collapse;

        public static TransformData GetSocketTransformLocal(VRCFuryHapticSocket socket) =>
            new TransformData(socket.position, Quaternion.Euler(socket.rotation));

        public class BakeResult {
            public SpsChannelContacts channelContacts;
            public SelfAndOthersReceiverService.Receivers plugReceivers;
            public VRCFuryHapticSocket.DeformationNode[] nodes = Array.Empty<VRCFuryHapticSocket.DeformationNode>();
            public bool animatorHole => nodes.Any(node => node.collapse);
            public VFGameObject bakeRoot;
            public VFGameObject mainSender;
            public readonly List<(VFGameObject sender, VFGameObject scaleReference, float localLimit)> radiusOffsetLimits = new();
            public VFGameObject[] pathRoots;
            public VFGameObject legacyFrontSender;
            public VFGameObject worldSpace;
            public VFGameObject legacyLights;
        }

    }
}
