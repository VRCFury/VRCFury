using static VF.Localization.VFLocale;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using VF.Builder;
using VF.Component;
using VF.Exceptions;
using VF.Feature.Base;
using VF.Injector;
using VF.Inspector;
using VF.Model;
using VF.Model.Feature;
using VF.Model.StateAction;
using VF.Service;
using VF.Utils;
using VF.Utils.Controller;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;
using VRC.SDK3.Dynamics.Contact.Components;
using VRC.SDK3.Dynamics.PhysBone.Components;
#if VRCSDK_HAS_FACE_TRACKING
using VRC.SDKBase;
#endif
using Toggle = VF.Model.Feature.Toggle;

namespace VF.Feature {

    [FeatureTitle("fullControllerBuilder.title")]
    internal class FullControllerBuilder : FeatureBuilder<FullController> {
        private const string InhibitHandControlsParam = "_VRCF_InhibitHandControls";
        [VFAutowired] private readonly UniqueParamService uniqueParams;
        [VFAutowired] private readonly GlobalsService globals;
        [VFAutowired] private readonly WorkLogService workLog;
        [VFAutowired] private readonly AnimatorLayerControlOffsetService animatorLayerControlManager;
        [VFAutowired] private readonly SmoothingService smoothingService;
        [VFAutowired] private readonly LayerSourceService layerSourceService;
        [VFAutowired] private readonly VRCAvatarDescriptor avatar;
        [VFAutowired] private readonly ExpressionParamsService expressionParams;
        [VFAutowired] private readonly DbtLayerService dbtLayerService;
        [VFAutowired] private readonly MenuService menuService;
        private MenuManager avatarMenu => menuService.GetMenu();
        [VFAutowired] private readonly ControllersService controllers;
        [VFAutowired] private readonly ParameterInjectService parameterInjectService;
        [VFAutowired] private readonly VRCFObjectPathCache objectPaths;
        [VFAutowired] private readonly HandGestureDisablingService handGestureDisablingService;

#if VRCSDK_HAS_FACE_TRACKING
        [VFAutowired] private readonly FaceTrackingService faceTracking;
        [VFAutowired] private readonly VRCFArmatureCache armatureCache;
#endif

        [FeatureBuilderAction(FeatureOrder.FullController)]
        public void Apply() {
            var missingAssets = new List<GuidWrapper>();
            var hasInhibitHandControlsParam = false;
            var inhibitHandControlsDefault = 0f;

            foreach (var p in model.prms) {
                var prms = p.parameters.Get();
                if (prms == null) {
                    missingAssets.Add(p.parameters);
                    continue;
                }
                var inhibitHandControlsParam = prms.parameters
                    .FirstOrDefault(param => param.name == InhibitHandControlsParam);
                if (inhibitHandControlsParam != null) {
                    hasInhibitHandControlsParam = true;
                    inhibitHandControlsDefault = inhibitHandControlsParam.defaultValue;
                }
                var copy = prms.parameters.Select(param => param.Clone()).ToArray();
                foreach (var param in copy) {
                    param.name = RewriteParamName(param.name);
                    if (string.IsNullOrWhiteSpace(param.name)) continue;
                    if (model.ignoreSaved) {
                        param.saved = false;
                    }
                    expressionParams.AddOrMerge(param);
                }
                expressionParams.WorkLog(
                    Tr(
                        "fullControllerBuilder.mergedInExpressionParameters",
                        copy.Length,
                        prms.GetPathAndName()
                    )
                );
            }

            var fromControllers = new List<(VFController controller, VRCAvatarDescriptor.AnimLayerType type)>();
            var baseObject = GetBaseObject(model, featureBaseObject);
            Func<string, string> rewritePath = null;
            if (model.rewriteBindings.Count > 0) {
                var rewrittenPaths = new Dictionary<string, string>();
                rewritePath = path => {
                    if (!rewrittenPaths.TryGetValue(path, out var rewritten)) {
                        rewritten = AnimationBindingUtils.RewriteRelativePath(path, model.rewriteBindings);
                        rewrittenPaths[path] = rewritten;
                    }
                    return rewritten;
                };
            }
            foreach (var c in model.controllers) {
                var source = c.controller.Get();
                if (source == null) {
                    missingAssets.Add(c.controller);
                    continue;
                }
                var copy = VFControllerWithVrcType.Load(
                    source,
                    c.type,
                    new VFLoadContext {
                        OwnerObject = baseObject,
                        AnimatorObject = globals.avatarObject,
                        RootBindingsApplyToAvatar = model.rootBindingsApplyToAvatar,
                        AdjustRootScale = true,
                        ObjectPaths = objectPaths,
                        RewritePath = rewritePath
                    }
                );
                if (copy != null) {
                    fromControllers.Add((copy, c.type));
                }
            }

#if VRCSDK_HAS_FACE_TRACKING
            var faceTrackingSetNames = RegisterFaceTrackingSets();
            foreach (var (from, _) in fromControllers)
                RewriteFaceTrackingSetNames(from, faceTrackingSetNames);
#endif

            // Record the offsets so we can fix them later
            animatorLayerControlManager.RegisterControllerSet(fromControllers);

            foreach (var (from, type) in fromControllers) {
                var to = controllers.GetController(type);
                if (type == VRCAvatarDescriptor.AnimLayerType.FX
                    && from.TryGetParam(InhibitHandControlsParam, out var inhibitHandControlsParam)) {
                    hasInhibitHandControlsParam = true;
                    inhibitHandControlsDefault = inhibitHandControlsParam.GetDefault();
                }

                // Fail if trying to merge a controller that is on the avatar descriptor
                var toSource = to.GetSourceAsset();
                var fromSource = from.GetSourceAsset();
                if (toSource != null && toSource == fromSource) {
                    if (AssetDatabase.GetAssetPath(toSource)?.ToLower().Contains("goloco") ?? false) {
                        throw new Exception(
                            Tr("fullControllerBuilder.youVeInstalledGogoloco")
                        );
                    } else {
                        throw new Exception(
                            Tr("fullControllerBuilder.thisFullControllerComponent")
                        );
                    }
                }

                Merge(from, to);
            }

            if (hasInhibitHandControlsParam) {
                var rewritten = RewriteParamName(InhibitHandControlsParam);
                var fx = controllers.GetFx();
                handGestureDisablingService.AddInhibitor(fx.GetOrCreateFloat(rewritten, inhibitHandControlsDefault));
            }

            var loggedMenuRenames = new HashSet<(VRCExpressionsMenu menu, string parameter)>();
            foreach (var m in model.menus) {
                var menu = m.menu.Get();
                if (menu == null) {
                    missingAssets.Add(m.menu);
                    continue;
                }

                CheckMenuParams(menu);

                var prefix = MenuManager.SplitPath(m.prefix);
                var destination = avatarMenu;
                var asset = menu.GetPathAndName();
                destination.MergeMenu(
                    prefix,
                    menu,
                    rewriteParameter: from => {
                        var to = RewriteParamName(from);
                        if (from != to && loggedMenuRenames.Add((menu, from))) {
                            destination.LogChange(Tr("fullControllerBuilder.rewroteParameterToOn", from, to, asset));
                        }
                        return to;
                    }
                );
            }

            foreach (var component in GetBaseObject(model, featureBaseObject).GetComponentsInSelfAndChildren<MonoBehaviour>()) {
                if (!component.GetVrcParameterNames().Any(rewrittenParams.ContainsKey)) continue;
                switch (component) {
                    case VRCContactReceiver receiver:
                        receiver.parameter = RewriteParamName(receiver.parameter);
                        break;
                    case VRCPhysBone physbone:
                        physbone.parameter = RewriteParamName(physbone.parameter);
                        break;
#if VRCSDK_HAS_VRCRAYCAST
                    case VRCRaycast raycast:
                        raycast.Parameter = RewriteParamName(raycast.Parameter);
                        break;
#endif
                    default:
                        throw new Exception(Tr(
                            "fullControllerBuilder.noVrcParameterRename",
                            component.GetType().FullName
                        ));
                }
            }

            foreach (var inject in model.injectParams) {
                if (inject == null) continue;
                if (inject.sourceObject == null) continue;
                if (string.IsNullOrWhiteSpace(inject.sourceParam)) continue;
                if (string.IsNullOrWhiteSpace(inject.targetParam)) continue;
                var resolvedParam = RewriteParamName(inject.targetParam);
                if (string.IsNullOrWhiteSpace(resolvedParam)) continue;
                parameterInjectService.Register(new ParameterInjectService.Request {
                    sourceObject = inject.sourceObject,
                    sourceParam = inject.sourceParam,
                    resolvedParam = resolvedParam
                });
            }

            foreach (var socket in featureBaseObject.GetComponentsInSelfAndParents<VRCFuryHapticSocket>()) {
                if (!string.IsNullOrWhiteSpace(model.injectSpsDepthParam)) {
                    var resolvedParam = RewriteParamName(model.injectSpsDepthParam);
                    if (resolvedParam != null) {
                        parameterInjectService.Register(new ParameterInjectService.Request {
                            sourceObject = socket.owner(),
                            sourceParam = VRCFuryHapticPlugEditor.SpsDepthPlugLengths,
                            resolvedParam = resolvedParam
                        });
                    }
                }
                if (!string.IsNullOrWhiteSpace(model.injectSpsVelocityParam)) {
                    var resolvedParam = RewriteParamName(model.injectSpsVelocityParam);
                    if (resolvedParam != null) {
                        parameterInjectService.Register(new ParameterInjectService.Request {
                            sourceObject = socket.owner(),
                            sourceParam = VRCFuryHapticPlugEditor.SpsVelocityMeters,
                            resolvedParam = resolvedParam
                        });
                    }
                }
                break;
            }

            if (missingAssets.Count > 0) {
                var missingPaths = missingAssets.Select(asset => VrcfObjectId.FromId(asset.id).Pretty());
                if (model.allowMissingAssets) {
                    workLog.AddNote(
                        Tr(
                            "fullControllerBuilder.skippedMissingFullController",
                            featureBaseObject.GetDebugPath(),
                            missingPaths.Select(path => $"- {path}").Join('\n')
                        )
                    );
                } else {
                    throw new Exception(
                        Tr("fullControllerBuilder.youReMissingSome", missingPaths.Join('\n')));
                }
            }
        }

#if VRCSDK_HAS_FACE_TRACKING
        internal SkinnedMeshRenderer[] ResolveFaceTrackingMeshes() {
            return (model.faceTrackingMeshes ?? new())
                .Select(entry => {
                    try {
                        return entry.Resolve(avatar.gameObject, objectPaths, armatureCache);
                    } catch (Exception e) {
                        throw new VRCFBuilderException(
                            Tr(
                                "fullControllerBuilder.faceTrackingMeshCould",
                                e.Message,
                                featureBaseObject.GetDebugPath()
                            ));
                    }
                }).Distinct().ToArray();
        }

        private Dictionary<string, string> RegisterFaceTrackingSets() {
            var rewrites = new Dictionary<string, string>();
            var skins = ResolveFaceTrackingMeshes();
            faceTracking.RegisterFullControllerMeshes(skins);
            faceTracking.ConfigureRootSettings(
                skins,
                model.visemeDampenMode,
                model.visemeDampenAmount,
                model.disableAvatarDescriptorEyeBoneRotation
            );
            if (skins.Contains(avatar.VisemeSkinnedMesh) && avatar.VisemeSkinnedMesh != null
                && (avatar.lipSync == VRC_AvatarDescriptor.LipSyncStyle.VisemeBlendShape
                    || avatar.lipSync == VRC_AvatarDescriptor.LipSyncStyle.JawFlapBlendShape))
                faceTracking.EnsureVisemesEnabled();
            if (avatar.enableEyeLook && avatar.customEyeLookSettings.eyelidType == VRCAvatarDescriptor.EyelidType.Blendshapes
                && avatar.customEyeLookSettings.eyelidsSkinnedMesh != null
                && skins.Contains(avatar.customEyeLookSettings.eyelidsSkinnedMesh))
                faceTracking.EnsureEyelidsEnabled();
            foreach (var source in model.faceTrackingBlendshapeSets ?? new()) {
                if (source == null) continue;
                var sourceName = source.setName ?? "";
                if (rewrites.ContainsKey(sourceName))
                    throw new VRCFBuilderException(Tr("fullControllerBuilder.fullControllerContainsMultiple", sourceName));
                var copy = UnitySerializationUtils.CloneSerializable(source);
                copy.setName = $"VF{globals.currentFeatureNum}_{(string.IsNullOrEmpty(sourceName) ? "FaceTracking" : sourceName)}";
                faceTracking.RegisterImportedSet(copy, skins);
                rewrites[sourceName] = copy.setName;
            }
            foreach (var source in model.faceTrackingParameterBehaviors ?? new()) {
                if (source == null) continue;
                var copy = UnitySerializationUtils.CloneSerializable(source);
                if (rewrites.TryGetValue(copy.targetBlendSetName ?? "", out var target)) copy.targetBlendSetName = target;
                if (!string.IsNullOrEmpty(copy.weightBlendSetName)
                    && rewrites.TryGetValue(copy.weightBlendSetName, out var weight)) copy.weightBlendSetName = weight;
                if (copy.targetMode == VRCAvatarDescriptor.ParameterBehaviorTargetMode.ForwardToAnimator
                    && !string.IsNullOrEmpty(copy.outputParameterName))
                    copy.outputParameterName = RewriteParamName(copy.outputParameterName);
                faceTracking.RegisterImportedBehavior(copy, skins);
            }
            return rewrites;
        }

        private static void RewriteFaceTrackingSetNames(VFController controller, IReadOnlyDictionary<string, string> rewrites) {
            foreach (var behavior in controller.GetLayers().SelectMany(layer => layer.allBehaviours)) {
                var raw = behavior.Read<VRC_AnimatorFaceTrackingBlendshapesSet>();
                if (raw?.blendSets == null) continue;
                raw.blendSets = FaceTrackingUtils.RewriteSetReferences(raw.blendSets,
                    name => rewrites.TryGetValue(name, out var rewritten) ? new[] { rewritten } : null);
            }
        }
#endif

        private void CheckMenuParams(VRCExpressionsMenu menu) {
            var failedParams = new List<string>();
            void CheckParam(string param, IList<string> path) {
                if (string.IsNullOrEmpty(param)) return;
                if (expressionParams.Contains(RewriteParamName(param))) return;
                failedParams.Add(Tr("fullControllerBuilder.usedBy", param, path.Join('/')));
            }
            menu.ForEachMenu(ForEachItem: (item, path) => {
                CheckParam(item.parameter?.name, path);
                if (item.subParameters != null) {
                    foreach (var p in item.subParameters) {
                        CheckParam(p?.name, path);
                    }
                }
                return VRCExpressionsMenuExtensions.ForEachMenuItemResult.Continue;
            });
            if (failedParams.Count > 0) {
                throw new Exception(
                    Tr("fullControllerBuilder.theMergedMenuUses", failedParams.Join('\n')));
            }
        }

        [FeatureBuilderAction]
        public void ApplyOldToggle() {
            if (string.IsNullOrWhiteSpace(model.toggleParam)) {
                return;
            }
            
            var toggleIsInt = model.prms
                .Select(entry => entry.parameters.Get())
                .Where(paramFile => paramFile != null)
                .SelectMany(file => file.parameters)
                .Where(param => param.valueType == VRCExpressionParameters.ValueType.Int)
                .Any(param => param.name == model.toggleParam);

            var toggleParam = RewriteParamName(model.toggleParam);
            globals.addOtherFeature(new Toggle {
                name = toggleParam,
                state = new State {
                    actions = { new ObjectToggleAction { obj = GetBaseObject(model, featureBaseObject), mode = ObjectToggleAction.Mode.TurnOn} }
                },
                addMenuItem = false,
                paramOverride = toggleParam,
                useInt = toggleIsInt
            });
        }
        
        private readonly Dictionary<string, string> rewrittenParams = new Dictionary<string, string>();

        internal IEnumerable<string> GetPrivateSyncedParameters() {
            return model.prms.Select(p => p.parameters.Get())
                .Where(asset => asset != null)
                .SelectMany(asset => asset.parameters)
                .Where(p => p.IsNetworkSynced())
                .Select(p => p.name)
                .Append(model.toggleParam)
                .Where(name => !string.IsNullOrWhiteSpace(name) && GetGlobalParamName(name) == null);
        }

        string RewriteParamName(string name) {
            if (!rewrittenParams.TryGetValue(name, out var cached)) {
                cached = rewrittenParams[name] = GetGlobalParamName(name) ?? uniqueParams.GetObjectScopedName(featureBaseObject, name);
            }
            return cached;
        }
        private bool? isGogoLoco;

        private string GetGlobalParamName(string name) {
            if (string.IsNullOrWhiteSpace(name)) return name;
            if (VRChatGlobalParams.Contains(name)) return name;
            if (name == InhibitHandControlsParam) return null;
            
            isGogoLoco ??= model.controllers.Any(c => c?.type == VRCAvatarDescriptor.AnimLayerType.Base)
                && model.prms.Select(p => p?.parameters?.Get())
                    .Where(p => p != null)
                    .SelectMany(p => p.parameters)
                    .Any(p => p.name == "Go/Locomotion");
            if (isGogoLoco.Value) {
                if (name.StartsWith("Go/")) return name;
                return "Go/" + name;
            }

            var isGlobal = model.allNonsyncedAreGlobal;
            foreach (var _global in model.globalParams) {
                var global = _global;
                var negative = false;
                var wildcard = false;
                if (global.StartsWith("!")) {
                    negative = true;
                    global = global.Substring(1);
                }
                if (global.EndsWith("*")) {
                    wildcard = true;
                    global = global.Substring(0, global.Length - 1);
                }
                if (name == global || (wildcard && name.StartsWith(global))) {
                    if (negative) {
                        isGlobal = false;
                        break;
                    } else {
                        isGlobal = true;
                    }
                }
            }

            return isGlobal ? name : null;
        }

        private readonly HashSet<VFLayer> appendedLocomotionLayers = new HashSet<VFLayer>();

        private void Merge(VFController from, VFAvatarController to) {
            var type = to.GetType();

            // Check for gogoloco
            foreach (var p in from.parameters) {
                if (p.name == "Go/Locomotion") {
                    avatar.autoLocomotion = false;
                }
            }

            // Rewrite params
            // (we do this after rewriting paths to ensure animator bindings all hit "")
            from.RewriteParameters(RewriteParamName);

            var myLayers = from.GetLayers();
            
            // Rip out default Action if this controller handles everything
            if (type == VRCAvatarDescriptor.AnimLayerType.Action) {
                var menuUsesVrcEmote = false;
                avatarMenu.GetRaw().ForEachMenu(ForEachItem: (item,path) => {
                    if (item?.parameter?.name == "VRCEmote") {
                        menuUsesVrcEmote = true;
                    }
                    return VRCExpressionsMenuExtensions.ForEachMenuItemResult.Continue;
                });
                var transitionParams = from.GetLayers()
                    .SelectMany(l => l.allTransitions)
                    .SelectMany(transition => transition.conditions)
                    .Select(condition => condition.parameter)
                    .ToImmutableHashSet();
                var afkCustomized = transitionParams.Contains("AFK");
                var vrcEmoteCustomized = transitionParams.Contains("VRCEmote");
                if (afkCustomized && (vrcEmoteCustomized || !menuUsesVrcEmote)) {
                    foreach (var layer in to.GetLayers()) {
                        if (to.GetLayerOwner(layer) == LayerSourceService.VrcDefaultSource) {
                            layer.Remove();
                        }
                    }
                }
            }

            var isLocomotion = type == VRCAvatarDescriptor.AnimLayerType.Base || type == VRCAvatarDescriptor.AnimLayerType.TPose
                || type == VRCAvatarDescriptor.AnimLayerType.IKPose || type == VRCAvatarDescriptor.AnimLayerType.Sitting;
            var overwriteLocomotion = isLocomotion && model.overwriteLocomotion;
            // Replace descriptor locomotion, but retain layers explicitly added in append mode.
            if (overwriteLocomotion) {
                foreach (var layer in to.GetLayers()) {
                    var owner = to.GetLayerOwner(layer);
                    if (owner == LayerSourceService.AvatarDescriptorSource || owner == LayerSourceService.VrcDefaultSource) {
                        layer.Remove();
                    } else if (globals.allBuildersInRun.OfType<FullControllerBuilder>()
                                   .Any(builder => builder.appendedLocomotionLayers.Contains(layer))) {
                        continue;
                    } else {
                        throw new VRCFBuilderException(
                            Tr(
                                "fullControllerBuilder.yourAvatarContainsMultiple",
                                VRCFEnumUtils.GetName(type),
                                BuildScope.CurrentDescription,
                                layerSourceService.GetSource(layer)
                            )
                        );
                    }
                }
            }

            // Merge Layers
            foreach (var layer in from.GetLayers()) {
                layerSourceService.SetSourceToCurrent(layer);
            }
            if (isLocomotion && !overwriteLocomotion)
                appendedLocomotionLayers.UnionWith(myLayers);
            to.TakeOwnershipOf(from, putOnTop: overwriteLocomotion);

            // Parameter smoothing
            if (type == VRCAvatarDescriptor.AnimLayerType.FX && model.smoothedPrms.Count > 0) {
                var smoothedDict = new Dictionary<string, string>();
                foreach (var smoothedParam in model.smoothedPrms) {
                    var rewritten = RewriteParamName(smoothedParam.name);
                    if (smoothedDict.ContainsKey(rewritten)) continue;
                    if (!to.TryGetParam(rewritten, out var target)) continue;
                    if (target.type != AnimatorControllerParameterType.Float) continue;

                    float minSupported, maxSupported;
                    switch (smoothedParam.range) {
                        case FullController.SmoothingRange.NegOneToOne:
                            minSupported = -1;
                            maxSupported = 1;
                            break;
                        case FullController.SmoothingRange.Neg10kTo10k:
                            minSupported = -10000;
                            maxSupported = 10000;
                            break;
                        default:
                            minSupported = 0;
                            maxSupported = float.MaxValue;
                            break;
                    }
                    var directTree = dbtLayerService.Create("Smoothing for Full Controller");
                    var smoothed = smoothingService.Smooth(
                        directTree,
                        $"{rewritten}/Smoothed",
                        target,
                        smoothedParam.smoothingDuration,
                        minSupported: minSupported,
                        maxSupported: maxSupported
                    );
                    smoothedDict[rewritten] = smoothed;
                }

                VFParameterRewriteSettings.WithoutCopyDriverSourceRewrites(() => {
                    to.RewriteParameters(name => {
                        if (smoothedDict.TryGetValue(name, out var smoothed)) {
                            return smoothed;
                        }
                        return name;
                    }, includeWrites: false, limitToLayers: myLayers);
                });
            }
        }

        private static VFGameObject GetBaseObject(FullController model, VFGameObject componentObject) {
            if (model.rootObjOverride) return model.rootObjOverride;
            return componentObject;
        }
        
        [CustomPropertyDrawer(typeof(FullController.ControllerEntry))]
        public class ControllerEntryDrawer : PropertyDrawer {
            public override VisualElement CreatePropertyGUI(SerializedProperty prop) {
                var row = new VisualElement();
                row.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("controller"), label: Tr("controllerEntryDrawer.file")));
                row.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("type"), label: Tr("controllerEntryDrawer.type")));
                return row;
            }
        }
        
        [CustomPropertyDrawer(typeof(FullController.MenuEntry))]
        public class MenuEntryDrawer : PropertyDrawer {
            public override VisualElement CreatePropertyGUI(SerializedProperty prop) {
                var row = new VisualElement();
                row.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("menu"), Tr("menuEntryDrawer.file")));
                row.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("prefix"), Tr("menuEntryDrawer.prefix"), tooltip:
                    Tr("menuEntryDrawer.thisIsWhereThe")
                ));
                return row;
            }
        }
        
        [CustomPropertyDrawer(typeof(FullController.ParamsEntry))]
        public class ParamsEntryDrawer : PropertyDrawer {
            public override VisualElement CreatePropertyGUI(SerializedProperty prop) {
                return VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("parameters"));
            }
        }
        
        [CustomPropertyDrawer(typeof(FullController.BindingRewrite))]
        public class BindingRewriteDrawer : PropertyDrawer {
            public override VisualElement CreatePropertyGUI(SerializedProperty rewrite) {

                var row = new VisualElement();
                row.Add(VRCFuryEditorUtils.WrappedLabel(Tr("bindingRewriteDrawer.ifAnimatedPathHas")));
                row.Add(VRCFuryEditorUtils.Prop(rewrite.FindPropertyRelative("from")).PaddingLeft(15));
                row.Add(VRCFuryEditorUtils.WrappedLabel(Tr("bindingRewriteDrawer.then")));
                var deleteProp = rewrite.FindPropertyRelative("delete");
                var selector = new PopupField<string>(new List<string>{ Tr("bindingRewriteDrawer.rewriteThePrefixTo"), Tr("bindingRewriteDrawer.deleteIt") }, deleteProp.boolValue ? 1 : 0);
                selector.style.paddingLeft = 15;
                row.Add(selector);
                var to = VRCFuryEditorUtils.Prop(rewrite.FindPropertyRelative("to")).PaddingLeft(15);
                row.Add(to);

                void Update() {
                    deleteProp.boolValue = selector.index == 1;
                    deleteProp.serializedObject.ApplyModifiedProperties();
                    to.SetVisible(!deleteProp.boolValue);
                }
                selector.RegisterValueChangedCallback(str => Update());
                Update();
                
                return row;
            }
        }

        [CustomPropertyDrawer(typeof(FullController.SmoothParamEntry))]
        public class SmoothParamDrawer : PropertyDrawer {
            public override VisualElement CreatePropertyGUI(SerializedProperty prop) {

                var nameProp = prop.FindPropertyRelative("name");

                void SelectButtonPress() {
                    var menu = new GenericMenu();

                    if (!(prop.serializedObject.GetVrcFuryFeature() is FullController model)) return;
                    var alreadySmoothedParams = model.smoothedPrms
                        .Select(s => s.name)
                        .ToImmutableHashSet();

                    var paramNames = model.controllers
                        .Where(c => c.type == VRCAvatarDescriptor.AnimLayerType.FX)
                        .Select(c => c.controller.Get() as AnimatorController)
                        .Where(c => c != null)
                        .SelectMany(c => c.parameters)
                        .Where(p => p.type == AnimatorControllerParameterType.Float)
                        .Select(p => p.name)
                        .Except(alreadySmoothedParams)
                        .OrderBy(name => name)
                        .ToList();

                    if (paramNames.Count > 0) {
                        foreach (var paramName in paramNames) {
                            menu.AddItem(new GUIContent(paramName.Replace("/", "\u2215")), false, () => {
                                nameProp.stringValue = paramName;
                                nameProp.serializedObject.ApplyModifiedProperties();
                            });
                        }
                    } else {
                        menu.AddDisabledItem(new GUIContent(Tr("smoothParamDrawer.noMoreParametersFound")));
                    }

                    menu.ShowAsContext();
                }

                var content = new VisualElement();
                var row = new VisualElement().Row();
                content.Add(row);
                row.Add(VRCFuryEditorUtils.Prop(nameProp, Tr("smoothParamDrawer.property")).FlexGrow(1));
                row.Add(new Button(SelectButtonPress) { text = Tr("smoothParamDrawer.select") });
                content.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("smoothingDuration"), Tr("smoothParamDrawer.durationSec")));
                content.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("range"), Tr("smoothParamDrawer.supportedRange"), formatEnum:
                    s => {
                        switch (s) {
                            case nameof(FullController.SmoothingRange.ZeroToInfinity): return Tr("smoothParamDrawer.toInfinityNoJitter");
                            case nameof(FullController.SmoothingRange.NegOneToOne): return Tr("smoothParamDrawer.toInsignificantJitter");
                            case nameof(FullController.SmoothingRange.Neg10kTo10k): return Tr("smoothParamDrawer.toMinorJitter");
                        }
                        return null;
                    }));

                return content;
            }
        }

        [CustomPropertyDrawer(typeof(FullController.InjectParamEntry))]
        public class InjectParamDrawer : PropertyDrawer {
            public override VisualElement CreatePropertyGUI(SerializedProperty prop) {
                var content = new VisualElement();
                var sourceObjectProp = prop.FindPropertyRelative("sourceObject");
                var sourceParamProp = prop.FindPropertyRelative("sourceParam");
                void SelectDefaultIfInvalid() {
                    var sourceObject = sourceObjectProp.objectReferenceValue as GameObject;
                    if (sourceObject == null) return;
                    if (sourceObject.GetComponent<VRCFuryHapticPlug>() == null
                        && sourceObject.GetComponent<VRCFuryHapticSocket>() == null) return;
                    if (VRCFuryHapticPlugEditor.ParseSpsMagicParam(sourceParamProp.stringValue,
                        isSocket: sourceObject.GetComponent<VRCFuryHapticSocket>() != null) != null) return;
                    sourceParamProp.stringValue = VRCFuryHapticPlugEditor.SpsDepthLocal;
                }
                var sourceField = new ObjectField { objectType = typeof(GameObject), name = "SourceObject" };
                sourceField.SetValueWithoutNotify(sourceObjectProp.objectReferenceValue);
                sourceField.RegisterValueChangedCallback(evt => {
                    sourceObjectProp.objectReferenceValue = evt.newValue;
                    SelectDefaultIfInvalid();
                    prop.serializedObject.ApplyModifiedProperties();
                });
                content.Add(VRCFuryEditorUtils.Prop(null, Tr("injectParamDrawer.sourceObject"), fieldOverride: sourceField));
                sourceField.TrackProperty(sourceObjectProp,
                    p => sourceField.SetValueWithoutNotify(p.objectReferenceValue));
                var showingSpsEditor = false;
                content.Add(VRCFuryEditorUtils.RefreshOnTrigger(() => {
                    var sourceObject = sourceObjectProp.objectReferenceValue as GameObject;
                    var spsEditor = VRCFuryHapticPlugEditor.CanHandle(prop)
                        ? VRCFuryHapticPlugEditor.RenderSpsInjectParamEditor(prop) : null;
                    showingSpsEditor = spsEditor != null;
                    if (spsEditor != null) return spsEditor;
                    var wrapper = new VisualElement();
                    if (sourceObject != null && sourceObject.GetComponent<VRCFuryHapticPlug>() == null
                        && sourceObject.GetComponent<VRCFuryHapticSocket>() == null) {
                        wrapper.Add(VRCFuryEditorUtils.Warn(Tr("injectParamDrawer.thisObjectDoesnT")));
                    }
                    var field = new TextField { name = "SourceParam" };
                    field.SetValueWithoutNotify(sourceParamProp.stringValue);
                    field.RegisterValueChangedCallback(evt => {
                        sourceParamProp.stringValue = evt.newValue;
                        if (string.IsNullOrEmpty(evt.newValue)) SelectDefaultIfInvalid();
                        prop.serializedObject.ApplyModifiedProperties();
                    });
                    wrapper.Add(VRCFuryEditorUtils.Prop(null, Tr("injectParamDrawer.sourceParam"), fieldOverride: field));
                    field.TrackProperty(sourceParamProp, p => field.SetValueWithoutNotify(p.stringValue));
                    return wrapper;
                }, prop.serializedObject, out var refresh));
                content.TrackProperty(sourceObjectProp, _ => refresh());
                content.TrackProperty(sourceParamProp, _ => {
                    var handled = VRCFuryHapticPlugEditor.CanHandle(prop);
                    if (handled != showingSpsEditor) refresh();
                });
                content.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("targetParam"), Tr("injectParamDrawer.targetParam")));
                return content;
            }
        }

        [FeatureEditor]
        public static VisualElement Editor(SerializedProperty prop, VFGameObject avatarObject, VFGameObject componentObject, FullController model) {
            var content = new VisualElement();
            
            content.Add(VRCFuryEditorUtils.Info(
                Tr("fullControllerBuilder.thisFeatureWillMerge")));
            
            var controllerSection = VRCFuryEditorUtils.Section(Tr("fullControllerBuilder.controller")).AddTo(content);
            controllerSection.Add(VRCFuryEditorUtils.List(prop.FindPropertyRelative("controllers")));
            
            var menuSection = VRCFuryEditorUtils.Section(Tr("fullControllerBuilder.menu")).AddTo(content);
            menuSection.Add(VRCFuryEditorUtils.List(prop.FindPropertyRelative("menus")));
            
            var parametersSection = VRCFuryEditorUtils.Section(Tr("fullControllerBuilder.parameters")).AddTo(content);
            parametersSection.Add(VRCFuryEditorUtils.List(prop.FindPropertyRelative("prms")));

#if VRCSDK_HAS_FACE_TRACKING
            content.Add(FaceTrackingEditor.Create(
                prop.FindPropertyRelative("faceTrackingMeshes"),
                prop.FindPropertyRelative("faceTrackingBlendshapeSets"),
                prop.FindPropertyRelative("faceTrackingParameterBehaviors"),
                prop.FindPropertyRelative("visemeDampenMode"),
                prop.FindPropertyRelative("visemeDampenAmount"),
                prop.FindPropertyRelative("disableAvatarDescriptorEyeBoneRotation")
            ));
#endif

            var adv = new Foldout {
                text = Tr("fullControllerBuilder.advancedOptions"),
                value = false
            };
            
            {
                var (a, b) = VRCFuryEditorUtils.CreateTooltip(
                    Tr("fullControllerBuilder.globalParameters"),
                    Tr("fullControllerBuilder.vrcfuryNormallyRenamesAll")
                );
                adv.Add(a);
                adv.Add(b);
                adv.Add(VRCFuryEditorUtils.List(prop.FindPropertyRelative("globalParams")));
                adv.Add(VRCFuryEditorUtils.Prop(
                    prop.FindPropertyRelative("allNonsyncedAreGlobal"),
                    Tr("fullControllerBuilder.deprecatedMarkAllParams"),
                    tooltip: Tr("fullControllerBuilder.useInTheGlobal")
                ));
            }

            {
                var (a, b) = VRCFuryEditorUtils.CreateTooltip(
                    Tr("fullControllerBuilder.smoothParameters"),
                    Tr("fullControllerBuilder.allParametersListedHere"));
                adv.Add(a);
                adv.Add(b);
                adv.Add(VRCFuryEditorUtils.List(prop.FindPropertyRelative("smoothedPrms")));
            }
            
            {
                var (a, b) = VRCFuryEditorUtils.CreateTooltip(
                    Tr("fullControllerBuilder.pathRewriteRules"),
                    Tr("fullControllerBuilder.thisAllowsYouTo")
                );
                adv.Add(a);
                adv.Add(b);
                adv.Add(VRCFuryEditorUtils.List(prop.FindPropertyRelative("rewriteBindings")));
            }

            {
                var (a, b) = VRCFuryEditorUtils.CreateTooltip(
                    Tr("fullControllerBuilder.injectParameters"),
                    Tr("fullControllerBuilder.injectValuesFromOther")
                );
                adv.Add(a);
                adv.Add(b);
                adv.Add(VRCFuryEditorUtils.List(prop.FindPropertyRelative("injectParams")));
            }

            adv.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("ignoreSaved"), Tr("fullControllerBuilder.forceAllSyncedParameters")));
            adv.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("overwriteLocomotion"),
                Tr("fullControllerBuilder.overwriteLocomotion"), tooltip:
                Tr("fullControllerBuilder.forBaseTposeIkpose")));
            adv.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("rootBindingsApplyToAvatar"), Tr("fullControllerBuilder.rootBindingsAlwaysApply")));
            adv.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("toggleParam"), Tr("fullControllerBuilder.deprecatedToggleUsingParam")));
            adv.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("rootObjOverride"), Tr("fullControllerBuilder.deprecatedRootObjectOverride")));
            adv.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("allowMissingAssets"), Tr("fullControllerBuilder.deprecatedDonTFail")));
            adv.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("injectSpsDepthParam"), Tr("fullControllerBuilder.deprecatedInjectNearestSps2")));
            adv.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("injectSpsVelocityParam"), Tr("fullControllerBuilder.deprecatedInjectNearestSps")));

            content.Add(adv);

            if (avatarObject != null) {
                var rewrites = prop.FindPropertyRelative("rewriteBindings");
                IVisualElementScheduledItem scheduledRefresh = null;
                System.Action refreshWarnings = null;
                void ScheduleRefreshWarnings() {
                    scheduledRefresh?.Pause();
                    scheduledRefresh = content.ScheduleSafe(() => {
                        scheduledRefresh = null;
                        refreshWarnings?.Invoke();
                    }).StartingIn(2000);
                }
                VisualElement BuildWarnings() {
                    var warningsContainer = new VisualElement();
                    warningsContainer.Clear();
                    var warnings = VrcfAnimationDebugInfo.BuildDebugInfo(
                        model.controllers
                            .Select(c => c?.controller?.Get())
                            .NotNull(),
                        GetBaseObject(model, componentObject),
                        path => AnimationBindingUtils.RewriteRelativePath(path, model.rewriteBindings),
                        addPathRewrite: path => {
                            VRCFuryEditorUtils.AddToList(rewrites, entry => {
                                entry.FindPropertyRelative("from").stringValue = path;
                                entry.FindPropertyRelative("to").stringValue = "";
                            });
                            ScheduleRefreshWarnings();
                        }
                    );
                    foreach (var warning in warnings) {
                        warningsContainer.Add(warning);
                    }
                    warningsContainer.TrackSerializedObjectValue(
                        prop.serializedObject,
                        _ => ScheduleRefreshWarnings()
                    );

                    return warningsContainer;
                }
                content.Add(VRCFuryEditorUtils.RefreshOnTrigger(
                    BuildWarnings,
                    prop.serializedObject,
                    out refreshWarnings
                ));
            }

            return content;
        }

        // https://creators.vrchat.com/avatars/animator-parameters/
        public static readonly HashSet<string> VRChatGlobalParams = new HashSet<string> {
            "IsLocal",
            "PreviewMode",
            "Viseme",
            "Voice",
            "GestureLeft",
            "GestureRight",
            "GestureLeftWeight",
            "GestureRightWeight",
            "AngularY",
            "VelocityX",
            "VelocityY",
            "VelocityZ",
            "VelocityMagnitude",
            "Upright",
            "Grounded",
            "Seated",
            "AFK",
            "TrackingType",
            "VRMode",
            "MuteSelf",
            "InStation",
            "Earmuffs",
            "IsOnFriendsList",
            "AvatarVersion",
            "IsAnimatorEnabled",

            "UserEyeTracking",
            "UserFaceTracking",

            "ScaleModified",
            "ScaleFactor",
            "ScaleFactorInverse",
            "EyeHeightAsMeters",
            "EyeHeightAsPercent",
        };
    }

}
