using static VF.Localization.VFLocale;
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
using VF.Hooks;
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

        [VFInit]
        private static void Init() {
            AddComponentHook.RegisterComponent<VRCFuryHapticSocket>("vrcFuryHapticSocketGizmo.spsSocket");
        }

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
                row.Add(new Label(index == 0 ? Tr("vrcFuryHapticSocketEditor.entrance") : Tr("vrcFuryHapticSocketEditor.node", index + 1)).Bold().PaddingBottom(5));
            } else {
                var modes = new List<VRCFuryHapticSocket.AddLight> {
                    VRCFuryHapticSocket.AddLight.Auto,
                    VRCFuryHapticSocket.AddLight.Hole,
                    VRCFuryHapticSocket.AddLight.Ring,
                    VRCFuryHapticSocket.AddLight.RingOneWay
                };
                VRCFuryHapticSocket.AddLight ModeValue() {
                    var value = (VRCFuryHapticSocket.AddLight)addLight.enumValueIndex;
                    return modes.Contains(value) ? value : VRCFuryHapticSocket.AddLight.Auto;
                }
                string ModeLabel(VRCFuryHapticSocket.AddLight value) => value switch {
                    VRCFuryHapticSocket.AddLight.Hole => Tr("vrcFuryHapticSocketEditor.hole"),
                    VRCFuryHapticSocket.AddLight.Ring => Tr("vrcFuryHapticSocketEditor.ring"),
                    VRCFuryHapticSocket.AddLight.RingOneWay => Tr("vrcFuryHapticSocketEditor.oneWayRing"),
                    _ => Tr("vrcFuryHapticSocketEditor.auto")
                };
                var mode = new PopupField<VRCFuryHapticSocket.AddLight>(
                    modes,
                    ModeValue(),
                    ModeLabel,
                    ModeLabel
                );
                mode.TrackProperty(addLight, _ => mode.SetValueWithoutNotify(ModeValue()));
                mode.RegisterValueChangedCallback(evt => {
                    addLight.enumValueIndex = (int)evt.newValue;
                    serializedObject.ApplyModifiedProperties();
                });
                row.Add(VRCFuryEditorUtils.BetterProp(
                    addLight,
                    Tr("vrcFuryHapticSocketEditor.mode"),
                    fieldOverride: mode,
                    tooltip: Tr("vrcFuryHapticSocketEditor.autoSelectsHoleIf")
                ));
            }
            if (node != null) row.Add(VRCFuryEditorUtils.BetterProp(Prop("transform")));
            var radiusOffset = Prop("useRadiusOffset");
            row.Add(VRCFuryEditorUtils.BetterProp(
                radiusOffset,
                Tr("vrcFuryHapticSocketEditor.radiusOffset"),
                tooltip: Tr(
                    "vrcFuryHapticSocketEditor.offsetsSpsTargetingIn",
                    index == 0 ? " " + Tr("vrcFuryHapticSocketEditor.radiusOffsetLegacyLights") : ""
                )
            ));
            row.Add(VRCFuryEditorUtils.RefreshOnChange(() => {
                if (!radiusOffset.boolValue) return new VisualElement();
                var maximum = Prop("maxRadiusOffset");
                var checkbox = new Toggle { name = "limitRadiusOffset" };
                var field = VRCFuryEditorUtils.BetterProp(
                    null,
                    Tr("vrcFuryHapticSocketEditor.maximumLocal"),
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
                    Tr("vrcFuryHapticSocketEditor.limitRadiusOffset"),
                    tooltip: Tr("vrcFuryHapticSocketEditor.capsTheRadiusOffset"),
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
                        Tr("vrcFuryHapticSocketEditor.collapseUntilNextNode")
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
                    row.Add(VRCFuryEditorUtils.BetterProp(null, Tr("vrcFuryHapticSocketEditor.collapsePlugAtExit"), fieldOverride: collapse));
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
                Tr("vrcFuryHapticSocketEditor.deformationSuperPlugShader"),
                Tr("vrcFuryHapticSocketEditor.sps3PlugsWillDeform")
            );
            var pathList = VRCFuryEditorUtils.List(
                stopsProp,
                onPlus: AddGuidedPathStop,
                onEmpty: () => new Button(AddGuidedPathStop) { text = Tr("vrcFuryHapticSocketEditor.addGuidedPathNode") },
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
                Tr("vrcFuryHapticSocketEditor.legacyCompatibility"),
                Tr("vrcFuryHapticSocketEditor.dpsTpsSps1Sps2")
            );
            legacySupport.Add(VRCFuryEditorUtils.Debug(refreshElement: () => {
                if (target == null) return null;
                var options = target.owner().GetComponentsInUploadRoot<VRCFury>()
                    .SelectMany(component => component.GetAllFeatures())
                    .OfType<SpsOptions>()
                    .FirstOrDefault();
                return options != null && !options.legacyModeAvailable
                    ? VRCFuryEditorUtils.Warn(Tr("vrcFuryHapticSocketEditor.legacyPlugCompatibilityIs"))
                    : VRCFuryEditorUtils.Info(Tr("vrcFuryHapticSocketEditor.youCanDisableLegacy"));
            }));
            var overrideLegacySocketType = serializedObject.FindProperty("overrideLegacySocketType");
            legacySupport.Add(VRCFuryEditorUtils.BetterProp(
                overrideLegacySocketType,
                Tr("vrcFuryHapticSocketEditor.overrideLegacyType")
            ));
            legacySupport.Add(VRCFuryEditorUtils.RefreshOnChange(() => {
                if (!overrideLegacySocketType.boolValue) return new VisualElement();
                var legacyType = serializedObject.FindProperty("legacySocketType");
                // Previously serialized one-way rings behave identically to rings.
                string LegacyTypeLabel(int value) => value == 0
                    ? Tr("vrcFuryHapticSocketEditor.hole")
                    : Tr("vrcFuryHapticSocketEditor.ring");
                var field = new PopupField<int>(
                    new List<int> { 0, 1 },
                    legacyType.intValue == 0 ? 0 : 1,
                    LegacyTypeLabel,
                    LegacyTypeLabel
                );
                field.TrackPropertyValue(legacyType, p => field.SetValueWithoutNotify(p.intValue == 0 ? 0 : 1));
                field.RegisterValueChangedCallback(cb => {
                    legacyType.intValue = cb.newValue;
                    serializedObject.ApplyModifiedProperties();
                });
                return VRCFuryEditorUtils.BetterProp(
                    legacyType,
                    Tr("vrcFuryHapticSocketEditor.legacyType"),
                    fieldOverride: field
                );
            }, overrideLegacySocketType));
            var overrideLegacyOffset = serializedObject.FindProperty("overrideLegacyOffset");
            legacySupport.Add(VRCFuryEditorUtils.BetterProp(
                overrideLegacyOffset,
                Tr("vrcFuryHapticSocketEditor.overrideLegacyOffset")
            ));
            legacySupport.Add(VRCFuryEditorUtils.RefreshOnChange(() => {
                if (!overrideLegacyOffset.boolValue) return new VisualElement();
                return VRCFuryEditorUtils.BetterProp(
                    serializedObject.FindProperty("legacyOffsetLocal"),
                    Tr("vrcFuryHapticSocketEditor.legacyEntryOffset")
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
            container.Add(VRCFuryEditorUtils.BetterProp(addLightProp, Tr("vrcFuryHapticSocketEditor.enableDeformation"), fieldOverride: spsEnabledCheckbox));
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
            container.Add(VRCFuryEditorUtils.BetterProp(addMenuItemProp, Tr("vrcFuryHapticSocketEditor.enableMenuToggle"), fieldOverride: menuToggle));
            container.Add(VRCFuryEditorUtils.RefreshOnChange(() => {
                if (!addMenuItemProp.boolValue) return new VisualElement();
                var toggles = VRCFuryEditorUtils.Section(Tr("vrcFuryHapticSocketEditor.menuToggle"), Tr("vrcFuryHapticSocketEditor.aMenuItemWill"));
                toggles.Add(SpsEditorUtils.AutoHapticIdProp(
                    serializedObject.FindProperty("name"),
                    Tr("vrcFuryHapticSocketEditor.nameInMenu"),
                    target,
                    target.owner(),
                    avatar => avatar.GetComponentsInSelfAndChildren<VRCFuryHapticSocket>(),
                    GetMenuName,
                    isOgbId: false
                ));
                toggles.Add(VRCFuryEditorUtils.BetterProp(serializedObject.FindProperty("menuIcon"), Tr("vrcFuryHapticSocketEditor.menuIcon"), tooltip: Tr("vrcFuryHapticSocketEditor.overrideTheMenuIcon")));
                toggles.Add(VRCFuryEditorUtils.BetterProp(serializedObject.FindProperty("enableAuto"), Tr("vrcFuryHapticSocketEditor.includeInAutoSelection"),
                    tooltip: Tr("vrcFuryHapticSocketEditor.ifCheckedThisSocket")));
                var parameter = serializedObject.FindProperty(nameof(VRCFuryHapticSocket.menuGlobalParameter));
                var useGlobalParameter = new Toggle();
                var parameterField = VRCFuryEditorUtils.BetterProp(
                    parameter,
                    Tr("vrcFuryHapticSocketEditor.parameterName"),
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
                toggles.Add(VRCFuryEditorUtils.BetterProp(parameter, Tr("vrcFuryHapticSocketEditor.useAGlobalParameter"), fieldOverride: useGlobalParameter));
                toggles.Add(parameterField);
                toggles.Add(VRCFuryEditorUtils.CheckboxList(
                    serializedObject.FindProperty("activeActions.actions"),
                    Tr("vrcFuryHapticSocketEditor.additionalActionsWhileMenu"),
                    Tr("vrcFuryHapticSocketEditor.theseActionsRunWhile"),
                    Tr("vrcFuryHapticSocketEditor.additionalActionsWhileMenu"),
                    VRCFuryEditorUtils.BetterProp(serializedObject.FindProperty("activeActions"))
                ));
                return toggles;
            }, addMenuItemProp));

            // Depth Animations
            container.Add(VRCFuryEditorUtils.CheckboxList(
                serializedObject.FindProperty("depthActions2"),
                Tr("vrcFuryHapticSocketEditor.enableDepthAnimations"),
                Tr("vrcFuryHapticSocketEditor.allowsYouToAnimate"),
                Tr("vrcFuryHapticSocketEditor.depthAnimations")
            ));

            var radiusActions = serializedObject.FindProperty("plugEntryRadiusActions");
            container.Add(VRCFuryEditorUtils.CheckboxList(
                radiusActions,
                Tr("vrcFuryHapticSocketEditor.enablePlugEntryRadius"),
                Tr("vrcFuryHapticSocketEditor.animateBasedOnThe"),
                Tr("vrcFuryHapticSocketEditor.plugEntryRadiusAnimations"),
                VRCFuryEditorUtils.List(radiusActions, () => VRCFuryEditorUtils.AddToList(radiusActions, action => {
                    action.FindPropertyRelative("range").vector2Value = new Vector2(0, 0.1f);
                }))
            ));

            container.Add(VRCFuryHapticPlugEditor.GetOgbHapticsSection(haptics => {
                haptics.Add(SpsEditorUtils.AutoHapticIdProp(
                    serializedObject.FindProperty("oscId"),
                    Tr("vrcFuryHapticSocketEditor.idSentToOgb"),
                    target,
                    target.owner(),
                    avatar => avatar.GetComponentsInSelfAndChildren<VRCFuryHapticSocket>(),
                    GetOscId
                ));
            }));

            container.Add(VRCFuryHapticPlugEditor.SpsChannelsEditor(target, serializedObject.FindProperty("channelSettings")));
            
            var adv = new Foldout {
                text = Tr("vrcFuryHapticSocketEditor.deprecatedOptions"),
                value = false,
            };
            container.Add(adv);

            var enablePlugLengthParameterProp = serializedObject.FindProperty("enablePlugLengthParameter");
            var enablePlugWidthParameterProp = serializedObject.FindProperty("enablePlugWidthParameter");
            adv.Add(VRCFuryEditorUtils.BetterProp(enablePlugLengthParameterProp, Tr("vrcFuryHapticSocketEditor.plugLengthMetersDeprecated")));
            adv.Add(VRCFuryEditorUtils.BetterProp(serializedObject.FindProperty("plugLengthParameterName")));
            adv.Add(VRCFuryEditorUtils.BetterProp(enablePlugWidthParameterProp, Tr("vrcFuryHapticSocketEditor.plugRadiusMetersDeprecated")));
            adv.Add(VRCFuryEditorUtils.BetterProp(serializedObject.FindProperty("plugWidthParameterName")));
            adv.Add(VRCFuryEditorUtils.BetterProp(serializedObject.FindProperty("position"), Tr("vrcFuryHapticSocketEditor.positionDeprecatedMoveThe")));
            adv.Add(VRCFuryEditorUtils.BetterProp(serializedObject.FindProperty("rotation"), Tr("vrcFuryHapticSocketEditor.rotationDeprecatedMoveThe")));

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
                        IsRadius ? Tr("depthActionDrawer.plugEntryRadius") : Tr("depthActionDrawer.activationDistance"),
                        tooltip: IsRadius ? Tr("depthActionDrawer.theAnimationIsOff")
                            : Tr("depthActionDrawer.animationWillBeginAt"),
                        fieldOverride: new DepthActionSlider(prop.FindPropertyRelative("range"), (VRCFuryHapticSocket.DepthActionUnits)units.enumValueIndex, radius: IsRadius)
                    )
                , units));
                var unitChoices = IsRadius
                    ? new List<VRCFuryHapticSocket.DepthActionUnits> {
                        VRCFuryHapticSocket.DepthActionUnits.Local,
                        VRCFuryHapticSocket.DepthActionUnits.Meters
                    }
                    : ((VRCFuryHapticSocket.DepthActionUnits[])Enum.GetValues(typeof(VRCFuryHapticSocket.DepthActionUnits))).ToList();
                string UnitLabel(VRCFuryHapticSocket.DepthActionUnits value) => value switch {
                    VRCFuryHapticSocket.DepthActionUnits.Local => Tr("depthActionDrawer.local"),
                    VRCFuryHapticSocket.DepthActionUnits.Meters => Tr("depthActionDrawer.meters"),
                    VRCFuryHapticSocket.DepthActionUnits.Plugs => Tr("depthActionDrawer.plugs"),
                    _ => value.ToString()
                };
                var unitField = new PopupField<VRCFuryHapticSocket.DepthActionUnits>(unitChoices, 0, UnitLabel, UnitLabel);
                void UpdateUnits(SerializedProperty value) => unitField.SetValueWithoutNotify((VRCFuryHapticSocket.DepthActionUnits)value.enumValueIndex);
                UpdateUnits(units);
                unitField.TrackPropertyValue(units, UpdateUnits);
                unitField.RegisterValueChangedCallback(change => {
                    var oldUnits = (VRCFuryHapticSocket.DepthActionUnits)units.enumValueIndex;
                    var newUnits = change.newValue;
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
                c.Add(VRCFuryEditorUtils.BetterProp(null, Tr("depthActionDrawer.rangeUnits"), fieldOverride: unitField));
                c.Add(VRCFuryEditorUtils.RefreshOnChange(() =>
                    (VRCFuryHapticSocket.DepthActionUnits)units.enumValueIndex == VRCFuryHapticSocket.DepthActionUnits.Meters
                        ? SpsEditorUtils.MetersWarning()
                        : new VisualElement(), units));
                c.Add(VRCFuryEditorUtils.CheckboxPair(prop.FindPropertyRelative("enableSelf"), Tr("depthActionDrawer.allowSelf"),
                    prop.FindPropertyRelative("enableOthers"), Tr("depthActionDrawer.allowOthers")));
                if (prop.serializedObject.targetObject is VRCFuryHapticPlug) {
                    c.Add(VRCFuryEditorUtils.CheckboxPair(prop.FindPropertyRelative("allowHole"), Tr("depthActionDrawer.allowHole"),
                        prop.FindPropertyRelative("allowRing"), Tr("depthActionDrawer.allowRing")));
                }
                c.Add(VRCFuryEditorUtils.BetterProp(prop.FindPropertyRelative("smoothingSeconds"), Tr("depthActionDrawer.smoothingSeconds"), tooltip: Tr("depthActionDrawer.itWillTakeApproximately")));
                if (!IsRadius) c.Add(VRCFuryEditorUtils.BetterProp(prop.FindPropertyRelative("reverseClip"), Tr("depthActionDrawer.reverseClipDeprecatedDo")));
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
                    radiusControls.Add(VRCFuryEditorUtils.BetterProp(null, Tr("depthActionDrawer.localPlugRadiusFor"), fieldOverride: field));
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
                    c.Add(VRCFuryEditorUtils.BetterProp(null, Tr("depthActionDrawer.weightByLocalPlug"), fieldOverride: toggle,
                        tooltip: Tr("depthActionDrawer.scalesTheAnimationWeight")));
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
