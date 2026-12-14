using static VF.Localization.VFLocale;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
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
using VRC.SDK3.Avatars.ScriptableObjects;
using Toggle = VF.Model.Feature.Toggle;

namespace VF.Feature {

    [FeatureTitle("toggleBuilder.title")]
    internal class ToggleBuilder : FeatureBuilder<Toggle> {
        [VFAutowired] private readonly UniqueParamService uniqueParams;
        [VFAutowired] private readonly ActionClipService actionClipService;
        [VFAutowired] private readonly RestingStateService restingState;
        [VFAutowired] private readonly FixWriteDefaultsService writeDefaultsManager;
        [VFAutowired] private readonly AllClipsService allClipsService;
        [VFAutowired] private readonly ControllersService controllers;
        [VFAutowired] private readonly ExpressionParamsService expressionParams;
        private VFAvatarController fx => controllers.GetFx();
        private VFAvatarController actionController => controllers.GetAction();
        [VFAutowired] private readonly MenuService menuService;
        private MenuManager menu => menuService.GetMenu();
        [VFAutowired] private readonly GlobalsService globals;
        [VFAutowired] private readonly WorkLogService workLog;

        private VFCondition isOn;
        private VFAParam exclusiveParam;
        private Action<VFState, bool> drive;
        private VFClip savedRestingClip;
        private bool loadedRestingClip = false;
        private bool sliderDefaultOn;

        public static ISet<string> SeparateList(string str) {
            return str.Split(',')
                .Select(tag => tag.Trim())
                .Where(tag => !string.IsNullOrWhiteSpace(tag))
                .ToImmutableHashSet();
        }

        private ISet<string> GetExclusiveTags() {
            if (model.enableExclusiveTag) {
                return SeparateList(model.exclusiveTag);
            }
            return new HashSet<string>(); 
        }

        private ISet<string> GetDriveGlobalParams() {
            if (model.enableDriveGlobalParam) {
                return SeparateList(model.driveGlobalParam);
            }
            return new HashSet<string>(); 
        }

        private string GetParamName() {
            if (model.paramOverride != null) {
                return model.paramOverride;
            }
            if (model.useGlobalParam && !string.IsNullOrWhiteSpace(model.globalParam)) {
                return model.globalParam;
            }
            return model.usePrefixOnParam ? uniqueParams.GetObjectScopedName(featureBaseObject, model.name) : model.name;
        }

        [FeatureBuilderAction]
        public void Apply() {
            var hasTitle = !string.IsNullOrEmpty(model.name);
            var hasIcon = model.enableIcon && model.icon?.Get() != null;
            var addMenuItem = model.addMenuItem && (hasTitle || hasIcon);

            var synced = true;
            if (model.useGlobalParam && FullControllerBuilder.VRChatGlobalParams.Contains(model.globalParam)) {
                synced = false;
            }

            var paramName = GetParamName();
            FloatOrBool defaultValue = model.slider ? model.defaultSliderValue : model.defaultOn;
            var isInt = !model.slider && model.useInt;
            var flipbookPages = model.slider ? GetFlipbookPageCount() : 0;
            (int first, int last) sliderNetworkCodes = default;
            VFAParam param;
            if (model.slider) {
                param = fx.GetOrCreateFloat(paramName);
            } else if (isInt) {
                param = fx.GetOrCreateInt(paramName);
            } else {
                param = fx.GetOrCreateBool(paramName);
            }
            // Override the default even if the parameter already existed in the controller.
            param.SetDefault(defaultValue);
            if (synced || isInt) {
                var expressionParam = ExpressionParam.Create(param.name).Default(param.GetDefault()).Saved(model.saved);
                if (model.slider) {
                    expressionParam.Float();
                    var existing = expressionParams.FirstOrDefault(p => p.name == param.name);
                    var useExisting = existing?.valueType == expressionParam.valueType;
#if VRCSDK_HAS_DYNAMIC_PARAMETER_BIT_WIDTH
                    var bits = model.sliderBitWidthOverride == 0
                        ? GetSliderBitWidth(flipbookPages)
                        : ClampSliderBitWidth(model.sliderBitWidthOverride);
                    if (useExisting && model.sliderBitWidthOverride != 0) {
                        useExisting = existing.flippedRepresentation && existing.TypeCost() == bits;
                    }
#endif
                    if (useExisting) {
                        expressionParam = existing;
                    } else {
#if VRCSDK_HAS_DYNAMIC_PARAMETER_BIT_WIDTH
                        expressionParam.bitWidth = (byte)bits;
                        expressionParam.flippedRepresentation = true;
#endif
                    }
                } else if (isInt) expressionParam.Int();
                else expressionParam.Bool();
                if (isInt) expressionParam.DisableInterpolation();
                var registered = expressionParams.AddOrMerge(expressionParam);
                if (flipbookPages > 0 && registered.IsNetworkSynced()) {
                    registered.DisableInterpolation();
                    expressionParams.Dirty();
                    var (min, networkIntervals) = registered.GetFloatNetworkFormat();
                    sliderNetworkCodes = (model.sliderInactiveAtZero ? 1 : 0, networkIntervals / (1 - min));
                }
            }
            VFCondition onCase;
            VFAParam weight = null;
            bool defaultOn;
            if (model.slider) {
                var firstActiveValue = sliderNetworkCodes.last > 0
                    ? VRCExpressionParameterExtensions.GetFloatNetworkThreshold(1, sliderNetworkCodes.last)
                    : VRCFuryEditorUtils.MinNormalFloat;
                onCase = model.sliderInactiveAtZero ? param.IsGreaterThanOrEquals(firstActiveValue) : fx.Always();
                exclusiveParam = model.sliderInactiveAtZero ? param : null;
                if (model.sliderInactiveAtZero) {
                    drive = (state,on) => { if (!on) state.Drives(param, 0); };
                }
                defaultOn = sliderDefaultOn = !model.sliderInactiveAtZero || model.defaultSliderValue >= firstActiveValue;
                weight = param;
                if (addMenuItem) {
                    menu.NewMenuSlider(
                        model.name,
                        param,
                        icon: model.enableIcon ? model.icon?.Get() : null
                    );
                }
            } else if (model.useInt) {
                onCase = param.IsNotEqualTo(0);
                exclusiveParam = param;
                drive = (state,on) => state.Drives(param, on);
                defaultOn = model.defaultOn;
            } else {
                onCase = param.IsTrue();
                exclusiveParam = param;
                drive = (state,on) => state.Drives(param, on);
                defaultOn = model.defaultOn;
                if (addMenuItem) {
                    if (model.holdButton) {
                        menu.NewMenuButton(
                            model.name,
                            param,
                            icon: model.enableIcon ? model.icon?.Get() : null
                        );
                    } else {
                        menu.NewMenuToggle(
                            model.name,
                            param,
                            icon: model.enableIcon ? model.icon?.Get() : null
                        );
                    }
                }
            }
            
            this.isOn = onCase;

            var layerName = model.name;
            if (string.IsNullOrEmpty(layerName) && model.useGlobalParam) layerName = model.globalParam;
            if (string.IsNullOrEmpty(layerName)) layerName = "Toggle";

            var layer = fx.NewLayer(layerName);
            var off = layer.NewState("Off");

            if (model.separateLocal) {
                var isLocal = fx.IsLocal().IsTrue();
                Apply(
                    layer,
                    off,
                    onCase.And(isLocal.Not()),
                    weight,
                    defaultOn,
                    "On Remote",
                    model.state,
                    model.transitionStateIn,
                    model.transitionStateOut,
                    model.transitionTimeIn,
                    model.transitionTimeOut,
                    sliderNetworkCodes
                );
                Apply(
                    layer,
                    off,
                    onCase.And(isLocal),
                    weight,
                    defaultOn,
                    "On Local",
                    model.localState,
                    model.localTransitionStateIn,
                    model.localTransitionStateOut,
                    model.localTransitionTimeIn,
                    model.localTransitionTimeOut,
                    sliderNetworkCodes
                );
            } else {
                Apply(
                    layer,
                    off,
                    onCase,
                    weight,
                    defaultOn,
                    "On",
                    model.state,
                    model.transitionStateIn,
                    model.transitionStateOut,
                    model.transitionTimeIn,
                    model.transitionTimeOut,
                    sliderNetworkCodes
                );
            }
        }

        private int GetFlipbookPageCount() {
            var actions = ActionClipService.GetActiveActions(model.state).AsEnumerable();
            if (model.separateLocal) actions = actions.Concat(ActionClipService.GetActiveActions(model.localState));
            return actions.OfType<FlipBookBuilderAction>().Select(action => action.pages.Count).DefaultIfEmpty(0).Max();
        }

#if VRCSDK_HAS_DYNAMIC_PARAMETER_BIT_WIDTH
        private const int DefaultSliderBitWidth = 7;

        private static int ClampSliderBitWidth(int bits) => Mathf.Clamp(
            bits,
            VRCExpressionParameters.Parameter.MinBitWidth,
            VRCExpressionParameters.Parameter.MaxBitWidth
        );

        private byte GetSliderBitWidth(int pages) {
            if (pages == 0) return DefaultSliderBitWidth;

            var requiredValues = pages + (model.sliderInactiveAtZero ? 1 : 0);
            var bits = (int)VRCExpressionParameters.Parameter.MinBitWidth;
            // Unsigned float sync provides 2^bits - 1 values including both endpoints.
            while (bits < VRCExpressionParameters.Parameter.MaxBitWidth && (1 << bits) - 1 < requiredValues) bits++;
            return (byte)bits;
        }

        private static VisualElement SliderBitWidthEditor(SerializedProperty bitsProp) {
            var row = new VisualElement().Row();
            var slider = new SliderInt(
                VRCExpressionParameters.Parameter.MinBitWidth,
                VRCExpressionParameters.Parameter.MaxBitWidth
            ) { showInputField = true };
            var precision = new Label();
            precision.style.marginLeft = 8;
            row.Add(slider.FlexGrow(1));
            row.Add(precision);
            var editor = VRCFuryEditorUtils.Prop(null, Tr("toggleBuilder.sliderParameterBits"), fieldOverride: row);

            void Refresh() {
                var bits = ClampSliderBitWidth(bitsProp.intValue);
                slider.SetValueWithoutNotify(bits);
                var intervals = VRCExpressionParameterExtensions.GetFloatNetworkIntervals(bits);
                precision.text = Tr("toggleBuilder.precision", 1f / intervals);
                editor.SetVisible(bitsProp.intValue != 0);
            }

            slider.RegisterValueChangedCallback(evt => {
                bitsProp.intValue = evt.newValue;
                bitsProp.serializedObject.ApplyModifiedProperties();
                Refresh();
            });
            editor.TrackProperty(bitsProp, _ => Refresh());
            Refresh();
            return editor;
        }
#endif

        private void Apply(
            VFLayer layer,
            VFState off,
            VFCondition onCase,
            VFAParam weight,
            bool defaultOn,
            string onName,
            State action,
            State inAction,
            State outAction,
            float inTime,
            float outTime,
            (int first, int last) sliderNetworkCodes
        ) {
            if (model.securityEnabled) {
                var securityLockUnlocked = globals.allBuildersInRun
                    .OfType<SecurityLockBuilder>()
                    .Select(f => f.GetEnabled())
                    .FirstOrDefault();
                if (securityLockUnlocked != null) {
                    onCase = onCase.And(securityLockUnlocked.IsTrue());
                } else {
                    workLog.AddNote(Tr("toggleBuilder.securityPinIsUnset", model.name));
                }
            }

            VFState inState;
            VFState onState;

            VFMotion restingMotion = null;
            VFClip restingClip = null;
            if (weight != null) {
                var builtAction = actionClipService.LoadStateAdv(
                    onName,
                    action,
                    motionTime: ActionClipService.MotionTimeMode.Always,
                    sliderNetworkCodes: sliderNetworkCodes
                );
                inState = onState = layer.NewState(onName);
                onState.WithAnimation(builtAction.onClip).MotionTime(weight);
                onState.TransitionsToExit().When(onCase.Not());
                restingClip = builtAction.onClip.EvaluateMotion(model.defaultSliderValue)
                    .FlattenToClip(VFMotionFlattenMode.DefaultVisibleClips);
            } else if (model.hasTransition) {
                var builtAction = actionClipService.LoadStateAdv(onName, action);
                var motion = builtAction.onClip;
                var inClip = actionClipService.LoadState(onName + " In", inAction);
                // if clip is empty, copy last frame of transition
                if (!new AnimatorIterator.Clips().From(motion).Any(clip => clip.GetAllBindings().Count > 0)) {
                    motion = inClip.EvaluateMotion(1);
                }
                var outClip = model.simpleOutTransition ? inClip.Clone() : actionClipService.LoadState(onName + " Out", outAction);
                var outSpeed = model.simpleOutTransition ? -1 : 1;

                // Copy "object enabled" and "material" states to in and out clips if they don't already have them
                // This is a convenience feature, so that people don't need to turn on objects in their transitions
                // if it's already on in the main clip.
                VFMotion ExpandIntoTransition(VFMotion transitionMotion, bool useLast) {
                    var bindingsInTransition = new AnimatorIterator.Clips().From(transitionMotion)
                        .SelectMany(clip => clip.GetAllBindings())
                        .ToHashSet();
                    bool ShouldExpand(VFBinding binding, FloatOrObjectCurve curve) {
                        if (bindingsInTransition.Contains(binding)) return false;
                        if (!curve.IsFloat) return true;
                        if (binding.type == typeof(GameObject)) {
                            // Only expand gameobject state if it's turning something "on", not "off"
                            // If we're turning it off, it probably shouldn't be off during the transition.
                            return curve.GetFirst().GetFloat() > 0.99 && curve.GetLast().GetFloat() > 0.99;
                        }
                        return false;
                    }
                    var onCopy = motion.Clone();
                    var keptOne = false;
                    foreach (var clip in new AnimatorIterator.Clips().From(onCopy)) {
                        clip.Rewrite(AnimationRewriter.RewriteCurve((binding,curve) => {
                            if (ShouldExpand(binding, curve)) {
                                keptOne = true;
                                return (binding, curve, false);
                            }
                            return (binding, null, false);
                        }));
                    }
                    if (keptOne) {
                        var directTree = VFBlendTreeDirect.Create($"{onName} (with expanded on state)");
                        directTree.Add(onCopy.EvaluateMotion(useLast ? 1 : 0));
                        directTree.Add(transitionMotion);
                        return directTree;
                    }
                    return transitionMotion;
                }
                if (model.expandIntoTransition) {
                    inClip = ExpandIntoTransition(inClip, false);
                    outClip = ExpandIntoTransition(outClip, true);
                }

                foreach (var clip in new AnimatorIterator.Clips().From(inClip)) {
                    clip.SetLooping(false);
                }
                foreach (var clip in new AnimatorIterator.Clips().From(outClip)) {
                    clip.SetLooping(false);
                }

                inState = layer.NewState(onName + " In").WithAnimation(inClip);
                onState = layer.NewState(onName).WithAnimation(motion);
                inState.TransitionsTo(onState).When(fx.Always()).WithTransitionExitTime(inClip.IsEmptyOrZeroLength() ? -1 : 1).WithTransitionDurationSeconds(inTime);

                var outState = layer.NewState(onName + " Out").WithAnimation(outClip).Speed(outSpeed);
                onState.TransitionsTo(outState).When(onCase.Not()).WithTransitionExitTime(model.hasExitTime ? 1 : -1).WithTransitionDurationSeconds(outTime);
                outState.TransitionsToExit().When(fx.Always()).WithTransitionExitTime(outClip.IsEmptyOrZeroLength() ? -1 : 1);
                restingMotion = builtAction.onClip;
            } else {
                var builtAction = actionClipService.LoadStateAdv(onName, action);
                inState = onState = layer.NewState(onName).WithAnimation(builtAction.onClip);
                onState.TransitionsToExit().When(onCase.Not()).WithTransitionExitTime(model.hasExitTime ? 1 : -1);
                restingMotion = builtAction.onClip;
            }

            off.TransitionsTo(inState).When(onCase);

            if (model.enableDriveGlobalParam) {
                foreach(var p in GetDriveGlobalParams()) {
                    off.Drives(p, false);
                    inState.Drives(p, true);
                }
            }

            if (defaultOn && !model.separateLocal && !model.securityEnabled) {
                onState.SetAsDefaultState();
                off.TransitionsFromEntry().When();
            }

            if (!loadedRestingClip) {
                loadedRestingClip = true;
                var restingMotionLoops = restingMotion != null && new AnimatorIterator.Clips().From(restingMotion)
                    .Any(clip => clip.IsLooping() && !clip.IsStatic());
                if (!restingMotionLoops) {
                    savedRestingClip = restingClip ?? restingMotion?.EvaluateMotion(1)
                        .FlattenToClip(VFMotionFlattenMode.DefaultVisibleClips);
                    allClipsService.AddAdditionalManagedClip(savedRestingClip);
                }
            }
        }

        [FeatureBuilderAction(FeatureOrder.CollectToggleExclusiveTags)]
        public void ApplyExclusiveTags() {
            if (!globals.IsFirst(this)) return;

            var allToggles = globals.allBuildersInRun
                .OfType<ToggleBuilder>()
                .Where(toggle => toggle.isOn != null && toggle.drive != null)
                .ToArray();

            var tagToToggles = new VFMultimapSet<string, ToggleBuilder>();
            foreach (var toggle in allToggles) {
                foreach (var tag in toggle.GetExclusiveTags()) {
                    tagToToggles.Put(tag, toggle);
                }
            }
            var existingGroups = new List<ISet<ToggleBuilder>>();
            foreach (var tag in tagToToggles.GetKeys()) {
                var groupToggles = tagToToggles.Get(tag);
                if (groupToggles.Count == 1) {
                    // A group of one :(
                    continue;
                }
                if (existingGroups.Any(a => a.SetEquals(groupToggles))) {
                    // An identical group already got added
                    continue;
                }
                existingGroups.Add(groupToggles);

                var layer = actionController.NewLayer($"Exclusive Tag - {tag}");
                layer.NewState("Idle");
                foreach (var toggle in groupToggles) {
                    toggle.exclusiveParam?.CopyTo(actionController);
                    var state = layer.NewState(toggle.model.name);
                    state.TransitionsFromAny().When(toggle.isOn);
                    foreach (var other in groupToggles.Where(o => o != toggle)) {
                        other.drive(state, false);
                    }
                }
            }

            var exclusiveOffLayer = new Lazy<(VFLayer,VFState)>(() => {
                var layer = actionController.NewLayer("Exclusive Tag - Off States");
                var idle = layer.NewState("Idle");
                return (layer,idle);
            });
            foreach (var toggle in allToggles.Where(t => t.model.exclusiveOffState)) {
                var members = toggle.GetExclusiveTags()
                    .SelectMany(tag => tagToToggles.Get(tag))
                    .Distinct()
                    .ToArray();
                if (members.Length == 0) continue;
                foreach (var member in members) member.exclusiveParam?.CopyTo(actionController);
                var state = exclusiveOffLayer.Value.Item1.NewState(toggle.model.name);
                state.TransitionsFromAny().When(VFCondition.All(members.Select(member => member.isOn.Not())));
                toggle.drive(state, true);
            }
            if (exclusiveOffLayer.IsValueCreated) {
                exclusiveOffLayer.Value.Item2.TransitionsFromAny().When(actionController.Always());
            }
        }

        public override string GetClipPrefix() {
            return model.name.Replace('/', '_');
        }

        [FeatureBuilderAction(FeatureOrder.ApplyToggleRestingState)]
        public void ApplyRestingState() {
            if (savedRestingClip == null) return;

            bool includeInRest;
            if (model.slider) {
                includeInRest = sliderDefaultOn;
            } else {
                includeInRest = model.defaultOn;
            }
            if (model.invertRestLogic) includeInRest = !includeInRest;
            if (!includeInRest) return;

            if (!savedRestingClip.IsStatic()) return;

            foreach (var b in savedRestingClip.GetFloatBindings())
                writeDefaultsManager.RecordDefaultNow(b, true, true);
            foreach (var b in savedRestingClip.GetObjectBindings())
                writeDefaultsManager.RecordDefaultNow(b, false, true);
            restingState.ApplyClipToRestingState(savedRestingClip);
        }

        [FeatureEditor]
        public static VisualElement Editor(SerializedProperty prop, VFGameObject avatarObject, VFGameObject componentObject, Toggle model) {
            var content = new VisualElement();

            var savedProp = prop.FindPropertyRelative("saved");
            var sliderProp = prop.FindPropertyRelative("slider");
#if VRCSDK_HAS_DYNAMIC_PARAMETER_BIT_WIDTH
            var sliderBitWidthProp = prop.FindPropertyRelative("sliderBitWidthOverride");
#endif
            var securityEnabledProp = prop.FindPropertyRelative("securityEnabled");
            var defaultOnProp = prop.FindPropertyRelative("defaultOn");
            var invertRestLogicProp = prop.FindPropertyRelative("invertRestLogic");
            var exclusiveOffStateProp = prop.FindPropertyRelative("exclusiveOffState");
            var enableExclusiveTagProp = prop.FindPropertyRelative("enableExclusiveTag");
            var enableIconProp = prop.FindPropertyRelative("enableIcon");
            var enableDriveGlobalParamProp = prop.FindPropertyRelative("enableDriveGlobalParam");
            var separateLocalProp = prop.FindPropertyRelative("separateLocal");
            var hasTransitionProp = prop.FindPropertyRelative("hasTransition");
            var simpleOutTransitionProp = prop.FindPropertyRelative("simpleOutTransition");
            var defaultSliderProp = prop.FindPropertyRelative("defaultSliderValue");
            var hasExitTimeProp = prop.FindPropertyRelative("hasExitTime");
            var useGlobalParamProp = prop.FindPropertyRelative("useGlobalParam");
            var globalParamProp = prop.FindPropertyRelative("globalParam");
            var holdButtonProp = prop.FindPropertyRelative("holdButton");

            var flex = new VisualElement().Row();
            content.Add(flex);

            var pathProp = prop.FindPropertyRelative("name");
            flex.Add(VRCFuryEditorUtils.Prop(
                pathProp,
                Tr("toggleBuilder.menuPath"),
                tooltip: Tr("toggleBuilder.menuPathTooltip")
            ).FlexGrow(1));

            var button = new Button()
                .Text(Tr("toggleBuilder.options"))
                .OnClick(() => {
                    var advMenu = new GenericMenu();
                    var pos = Event.current.mousePosition;
                    
                    advMenu.AddItem(new GUIContent(Tr("toggleBuilder.selectMenuFolder")), false, () => {
                        MoveMenuItemBuilder.SelectButton(
                            avatarObject,
                            true,
                            pathProp,
                            append: () => MoveMenuItemBuilder.GetLastMenuSlug(pathProp.stringValue, "New Toggle"),
                            immediate: true,
                            pos: pos
                        );
                    });

                    advMenu.AddItem(new GUIContent(Tr("toggleBuilder.savedBetweenWorlds")), savedProp.boolValue, () => {
                        savedProp.boolValue = !savedProp.boolValue;
                        prop.serializedObject.ApplyModifiedProperties();
                    });

                    advMenu.AddItem(new GUIContent(Tr("toggleBuilder.useASliderRadial")), sliderProp.boolValue, () => {
                        sliderProp.boolValue = !sliderProp.boolValue;
                        invertRestLogicProp.boolValue = false;
                        prop.serializedObject.ApplyModifiedProperties();
                    });

#if VRCSDK_HAS_DYNAMIC_PARAMETER_BIT_WIDTH
                    if (sliderProp.boolValue) {
                        advMenu.AddItem(
                            new GUIContent(Tr("toggleBuilder.overrideSliderParameterBits")),
                            sliderBitWidthProp.intValue != 0,
                            () => {
                                sliderBitWidthProp.intValue = sliderBitWidthProp.intValue == 0
                                    ? DefaultSliderBitWidth
                                    : 0;
                                prop.serializedObject.ApplyModifiedProperties();
                            }
                        );
                    }
#endif

                    advMenu.AddItem(new GUIContent(Tr("toggleBuilder.protectWithSecurity")), securityEnabledProp.boolValue, () => {
                        securityEnabledProp.boolValue = !securityEnabledProp.boolValue;
                        prop.serializedObject.ApplyModifiedProperties();
                    });

                    if (!sliderProp.boolValue) {
                        advMenu.AddItem(new GUIContent(Tr("toggleBuilder.defaultOn")), defaultOnProp.boolValue, () => {
                            defaultOnProp.boolValue = !defaultOnProp.boolValue;
                            invertRestLogicProp.boolValue = false;
                            prop.serializedObject.ApplyModifiedProperties();
                        });
                        
                        advMenu.AddItem(new GUIContent(Tr("toggleBuilder.runAnimationToCompletion")), hasExitTimeProp.boolValue, () => {
                            hasExitTimeProp.boolValue = !hasExitTimeProp.boolValue;
                            prop.serializedObject.ApplyModifiedProperties();
                        });
                        
                        advMenu.AddItem(new GUIContent(Tr("toggleBuilder.holdButton")), holdButtonProp.boolValue, () => {
                            holdButtonProp.boolValue = !holdButtonProp.boolValue;
                            prop.serializedObject.ApplyModifiedProperties();
                        });
                    }

                    advMenu.AddItem(new GUIContent((defaultOnProp.boolValue || sliderProp.boolValue) ? Tr("toggleBuilder.hideWhenAnimatorDisabled") : Tr("toggleBuilder.showWhenAnimatorDisabled")), invertRestLogicProp.boolValue, () => {
                        invertRestLogicProp.boolValue = !invertRestLogicProp.boolValue;
                        prop.serializedObject.ApplyModifiedProperties();
                    });

                    advMenu.AddItem(new GUIContent(Tr("toggleBuilder.enableExclusiveTags")), enableExclusiveTagProp.boolValue, () => {
                        enableExclusiveTagProp.boolValue = !enableExclusiveTagProp.boolValue;
                        prop.serializedObject.ApplyModifiedProperties();
                    });

                    advMenu.AddItem(new GUIContent(Tr("toggleBuilder.thisIsTheExclusive")), exclusiveOffStateProp.boolValue, () => {
                        exclusiveOffStateProp.boolValue = !exclusiveOffStateProp.boolValue;
                        prop.serializedObject.ApplyModifiedProperties();
                    });

                    advMenu.AddItem(new GUIContent(Tr("toggleBuilder.setCustomMenuIcon")), enableIconProp.boolValue, () => {
                        enableIconProp.boolValue = !enableIconProp.boolValue;
                        prop.serializedObject.ApplyModifiedProperties();
                    });

                    advMenu.AddItem(new GUIContent(Tr("toggleBuilder.driveAGlobalParameter")), enableDriveGlobalParamProp.boolValue, () => {
                        enableDriveGlobalParamProp.boolValue = !enableDriveGlobalParamProp.boolValue;
                        prop.serializedObject.ApplyModifiedProperties();
                    });

                    advMenu.AddItem(new GUIContent(Tr("toggleBuilder.separateLocalState")), separateLocalProp.boolValue, () => {
                        separateLocalProp.boolValue = !separateLocalProp.boolValue;
                        prop.serializedObject.ApplyModifiedProperties();
                    });

                    advMenu.AddItem(new GUIContent(Tr("toggleBuilder.enableTransitionState")), hasTransitionProp.boolValue, () => {
                        hasTransitionProp.boolValue = !hasTransitionProp.boolValue;
                        prop.serializedObject.ApplyModifiedProperties();
                    });

                    advMenu.AddItem(new GUIContent(Tr("toggleBuilder.useAGlobalParameter")), useGlobalParamProp.boolValue, () => {
                        useGlobalParamProp.boolValue = !useGlobalParamProp.boolValue;
                        prop.serializedObject.ApplyModifiedProperties();
                    });

                    advMenu.ShowAsContext();
                });
            flex.Add(button);

            content.Add(VRCFuryEditorUtils.RefreshOnChange(() => {
                var c = new VisualElement();
                if (enableExclusiveTagProp.boolValue) {
                    c.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("exclusiveTag"), Tr("toggleBuilder.exclusiveTags")));
                }
                return c;
            }, enableExclusiveTagProp));

            content.Add(VRCFuryEditorUtils.RefreshOnChange(() => {
                var c = new VisualElement();
                if (useGlobalParamProp.boolValue) {
                    c.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("globalParam"), Tr("toggleBuilder.globalParameter")));
                }

                return c;
            }, useGlobalParamProp));

            content.Add(VRCFuryEditorUtils.RefreshOnChange(() => {
                var c = new VisualElement();
                if (enableIconProp.boolValue) {
                    c.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("icon"), Tr("toggleBuilder.menuIcon")));
                }
                return c;
            }, enableIconProp));

            content.Add(VRCFuryEditorUtils.RefreshOnChange(() => {
                var c = new VisualElement();
                if (enableDriveGlobalParamProp.boolValue) {
                    c.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("driveGlobalParam"), Tr("toggleBuilder.driveGlobalParam")));
                    c.Add(VRCFuryEditorUtils.Warn(
                        Tr("toggleBuilder.warningDriveGlobalParam")));
                }
                return c;
            }, enableDriveGlobalParamProp));

            content.Add(VRCFuryEditorUtils.RefreshOnChange(() => {

                VisualElement MakeSingle(string tin, string state, string tout, string timeIn, string timeOut) {
                    var single = new VisualElement();
                    if (hasTransitionProp.boolValue) {
                        single.Add(MakeTabbed(
                            Tr("toggleBuilder.transitionIn"),
                            VRCFuryEditorUtils.Prop(prop.FindPropertyRelative(tin))
                        ));
                        single.Add(MakeTabbed(
                            Tr("toggleBuilder.thenBlendForThis"),
                            VRCFuryEditorUtils.Prop(prop.FindPropertyRelative(timeIn))
                        ));
                        single.Add(MakeTabbed(
                            Tr("toggleBuilder.thenDoThisUntil"),
                            VRCFuryActionSetDrawer.render(prop.FindPropertyRelative(state))
                        ));
                        single.Add(MakeTabbed(
                            Tr("toggleBuilder.thenBlendForThis"),
                            VRCFuryEditorUtils.Prop(prop.FindPropertyRelative(timeOut))
                        ));
                        var cout = new VisualElement();
                        cout.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("simpleOutTransition"), Tr("toggleBuilder.transitionOutIsReverse")));
                        if (!simpleOutTransitionProp.boolValue)
                            cout.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative(tout)));
                        single.Add(MakeTabbed(Tr("toggleBuilder.thenPlayThisTransition"), cout));
                        single.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("expandIntoTransition"), Tr("toggleBuilder.extendObjectEnablingAnd")));
                    } else {
                        single.Add(VRCFuryActionSetDrawer.render(prop.FindPropertyRelative(state)));
                    }
                    return single;
                }

                var remoteSingle = MakeSingle("transitionStateIn", "state", "transitionStateOut", "transitionTimeIn", "transitionTimeOut");
                var c = new VisualElement();
                if (separateLocalProp.boolValue) {
                    var localSingle = MakeSingle("localTransitionStateIn", "localState", "localTransitionStateOut", "localTransitionTimeIn", "localTransitionTimeOut");
                    c.Add(MakeTabbed(Tr("toggleBuilder.inLocal"), localSingle));
                    c.Add(MakeTabbed(Tr("toggleBuilder.inRemote"), remoteSingle));
                } else {
                    c = remoteSingle;
                }
                
                var output = new VisualElement();
                if (sliderProp.boolValue) {
                    var sliderOptions = new VisualElement();
                    sliderOptions.Add(VRCFuryEditorUtils.Prop(null, Tr("toggleBuilder.default"), fieldOverride: new PercentSlider2(prop.FindPropertyRelative("defaultSliderValue"))));
#if VRCSDK_HAS_DYNAMIC_PARAMETER_BIT_WIDTH
                    sliderOptions.Add(SliderBitWidthEditor(sliderBitWidthProp));
#endif
                    sliderOptions.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("sliderInactiveAtZero"), Tr("toggleBuilder.passthroughAtUnusual"), tooltip: Tr("toggleBuilder.whenCheckedTheSlider")));
                    output.Add(MakeTabbed(Tr("toggleBuilder.thisToggleIsA"), sliderOptions));

                    output.Add(MakeTabbed(
                        Tr("toggleBuilder.whenSliderIsAt2"),
                        VRCFuryEditorUtils.WrappedLabel(Tr("toggleBuilder.theAvatarWillBe"))
                    ));
                    output.Add(MakeTabbed(Tr("toggleBuilder.whenSliderIsAt"), c));
                    return output;
                } else {
                    output.Add(MakeTabbed(Tr("toggleBuilder.whenToggleIsEnabled"), c));
                    output.Add(MakeTabbed(
                        Tr("toggleBuilder.whenToggleIsDisabled"),
                        VRCFuryEditorUtils.WrappedLabel(Tr("toggleBuilder.behaviourWillReturnTo"))
                    ));
                }
                return output;
            }, sliderProp, separateLocalProp, hasTransitionProp, simpleOutTransitionProp));

            // Tags
            content.Add(VRCFuryEditorUtils.RefreshOnChange(() => {
                    var tags = new List<string>();
                    if (savedProp.boolValue)
                        tags.Add(Tr("toggleBuilder.saved"));
                    if (securityEnabledProp.boolValue)
                        tags.Add(Tr("toggleBuilder.security"));
                    if (!sliderProp.boolValue) {
                        if (defaultOnProp.boolValue)
                            tags.Add(Tr("toggleBuilder.defaultOn"));
                        if (holdButtonProp.boolValue)
                            tags.Add(Tr("toggleBuilder.holdButton"));
                        if (hasExitTimeProp.boolValue)
                            tags.Add(Tr("toggleBuilder.runToCompletion"));
                    }
                    if (invertRestLogicProp.boolValue)
                        tags.Add((defaultOnProp.boolValue || sliderProp.boolValue) ? Tr("toggleBuilder.hideWhenAnimatorDisabled") : Tr("toggleBuilder.showWhenAnimatorDisabled"));
                    if (exclusiveOffStateProp.boolValue)
                        tags.Add(Tr("toggleBuilder.thisIsTheExclusive"));

                    var row = new VisualElement().Row().FlexWrap();
                    foreach (var tag in tags) {
                        var flag = new Label(tag).Padding(2,4);
                        flag.style.width = StyleKeyword.Auto;
                        flag.style.backgroundColor = new Color(1f, 1f, 1f, 0.1f);
                        flag.style.borderTopRightRadius = 5;
                        flag.style.marginRight = 5;
                        row.Add(flag);
                    }

                    return row;
                },
                savedProp,
                securityEnabledProp,
                defaultOnProp,
                invertRestLogicProp,
                exclusiveOffStateProp,
                holdButtonProp,
                hasExitTimeProp,
                sliderProp
            ));

            content.Add(VRCFuryEditorUtils.Debug(refreshElement: () => {
                var baseObject = avatarObject != null ? avatarObject : componentObject.NullSafe()?.root;
                // componentObject can be null when this method is called while the editor is being torn down (leaving prefab mode)
                if (baseObject == null) return new VisualElement();

                var turnsOff = model.state.actions
                    .OfType<ObjectToggleAction>()
                    .Where(a => a.mode == ObjectToggleAction.Mode.TurnOff)
                    .Select(a => a.obj)
                    .Where(o => o != null)
                    .ToImmutableHashSet();
                if (turnsOff.Count == 0) return new VisualElement();
                var othersTurnOn = baseObject.GetComponentsInSelfAndChildren<VRCFury>()
                    .SelectMany(vf => vf.GetAllFeatures())
                    .OfType<Toggle>()
                    .SelectMany(toggle => toggle.state.actions)
                    .OfType<ObjectToggleAction>()
                    .Where(a => a.mode == ObjectToggleAction.Mode.TurnOn)
                    .Select(a => a.obj)
                    .Where(o => o != null)
                    .ToImmutableHashSet();
                var overlap = turnsOff.Intersect(othersTurnOn);
                if (overlap.Count > 0) {
                    return VRCFuryEditorUtils.Error(
                        Tr("toggleBuilder.youCannotUseTurn"));
                }

                return new VisualElement();
            }));

            return content;
        }

        private static VisualElement MakeTabbed(string label, VisualElement child) {
            var output = new VisualElement();
            output.Add(VRCFuryEditorUtils.WrappedLabel(label).Bold());
            var tabbed = new VisualElement { style = { paddingLeft = 10 } };
            tabbed.Add(child);
            output.Add(tabbed);
            return output;
        }
    }

}


