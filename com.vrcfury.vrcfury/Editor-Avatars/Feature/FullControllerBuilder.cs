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

    [FeatureTitle("Full Controller")]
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
                    $"Merged in {copy.Length} expression parameters from {prms.GetPathAndName()}"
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
                            "You've installed GogoLoco using VRCFury, but your avatar descriptor also contains GogoLoco controllers." +
                            " Make sure your Avatar Descriptor does not contain any GogoLoco files."
                        );
                    } else {
                        throw new Exception(
                            "This Full Controller component is set up to merge the same controller file that is already on your avatar descriptor. VRCFury Full Controller components" +
                            " should only contain the things you want to ADD to your avatar. Do not include your avatar's base files."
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
                            destination.LogChange($"Rewrote parameter {from} to {to} on controls imported from {asset}");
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
                        throw new Exception("No VRC parameter rename handler for " + component.GetType().FullName);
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
                        $"Skipped missing Full Controller assets on {featureBaseObject.GetDebugPath()}:\n"
                        + missingPaths.Select(path => $"- {path}").Join('\n')
                    );
                } else {
                    throw new Exception(
                        "You're missing some files needed for this VRCFury asset. " +
                        "Are you sure you've imported all the packages needed? Here are the files that are missing:\n\n" +
                        missingPaths.Join('\n'));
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
                            $"Face Tracking mesh could not be resolved: {e.Message}\nFull Controller on {featureBaseObject.GetDebugPath()}");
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
                    throw new VRCFBuilderException($"Full Controller contains multiple Face Tracking blendshape sets named '{sourceName}'.");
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
                failedParams.Add($"{param} (used by {path.Join('/')})");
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
                    "The merged menu uses parameters that aren't in the merged parameters file:\n\n" +
                    failedParams.Join('\n'));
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
                            $"Your avatar contains multiple locomotion implementations ({VRCFEnumUtils.GetName(type)}).\n\n" +
                            "You can only use one of these:\n" +
                            $"{BuildScope.CurrentDescription}\n" +
                            layerSourceService.GetSource(layer)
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
                row.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("controller"), label: "File"));
                row.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("type"), label: "Type"));
                return row;
            }
        }
        
        [CustomPropertyDrawer(typeof(FullController.MenuEntry))]
        public class MenuEntryDrawer : PropertyDrawer {
            public override VisualElement CreatePropertyGUI(SerializedProperty prop) {
                var row = new VisualElement();
                row.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("menu"), "File"));
                row.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("prefix"), "Prefix", tooltip:
                    "This is where the menu will be merged into the avatar's existing menu." +
                    " If the box is empty, it will be merged into the root of the avatar's menu. If you put (for example) 'Clothes', then the menu file will be" +
                    " placed within a submenu called 'Clothes'."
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
                row.Add(VRCFuryEditorUtils.WrappedLabel("If animated path has this prefix:"));
                row.Add(VRCFuryEditorUtils.Prop(rewrite.FindPropertyRelative("from")).PaddingLeft(15));
                row.Add(VRCFuryEditorUtils.WrappedLabel("Then:"));
                var deleteProp = rewrite.FindPropertyRelative("delete");
                var selector = new PopupField<string>(new List<string>{ "Rewrite the prefix to", "Delete it" }, deleteProp.boolValue ? 1 : 0);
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
                        menu.AddDisabledItem(new GUIContent("No more parameters found"));
                    }

                    menu.ShowAsContext();
                }

                var content = new VisualElement();
                var row = new VisualElement().Row();
                content.Add(row);
                row.Add(VRCFuryEditorUtils.Prop(nameProp, "Property").FlexGrow(1));
                row.Add(new Button(SelectButtonPress) { text = "Select" });
                content.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("smoothingDuration"), "Duration (sec)"));
                content.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("range"), "Supported Range", formatEnum:
                    s => {
                        switch (s) {
                            case "Zero To Infinity": return "0 to Infinity (No Jitter)";
                            case "Neg One To One": return "-1 to 1 (Insignificant Jitter)";
                            case "Neg 10k To 10k": return "-10,000 to 10,000 (Minor Jitter)";
                        }
                        return s;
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
                content.Add(VRCFuryEditorUtils.Prop(null, "Source Object", fieldOverride: sourceField));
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
                        wrapper.Add(VRCFuryEditorUtils.Warn("This object doesn't contain any injectable parameters"));
                    }
                    var field = new TextField { name = "SourceParam" };
                    field.SetValueWithoutNotify(sourceParamProp.stringValue);
                    field.RegisterValueChangedCallback(evt => {
                        sourceParamProp.stringValue = evt.newValue;
                        if (string.IsNullOrEmpty(evt.newValue)) SelectDefaultIfInvalid();
                        prop.serializedObject.ApplyModifiedProperties();
                    });
                    wrapper.Add(VRCFuryEditorUtils.Prop(null, "Source Param", fieldOverride: field));
                    field.TrackProperty(sourceParamProp, p => field.SetValueWithoutNotify(p.stringValue));
                    return wrapper;
                }, prop.serializedObject, out var refresh));
                content.TrackProperty(sourceObjectProp, _ => refresh());
                content.TrackProperty(sourceParamProp, _ => {
                    var handled = VRCFuryHapticPlugEditor.CanHandle(prop);
                    if (handled != showingSpsEditor) refresh();
                });
                content.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("targetParam"), "Target Param"));
                return content;
            }
        }

        [FeatureEditor]
        public static VisualElement Editor(SerializedProperty prop, VFGameObject avatarObject, VFGameObject componentObject, FullController model) {
            var content = new VisualElement();
            
            content.Add(VRCFuryEditorUtils.Info(
                "This feature will merge the given controller / menu / parameters into the avatar" +
                " during the upload process."));
            
            var controllerSection = VRCFuryEditorUtils.Section("Controller").AddTo(content);
            controllerSection.Add(VRCFuryEditorUtils.List(prop.FindPropertyRelative("controllers")));
            
            var menuSection = VRCFuryEditorUtils.Section("Menu").AddTo(content);
            menuSection.Add(VRCFuryEditorUtils.List(prop.FindPropertyRelative("menus")));
            
            var parametersSection = VRCFuryEditorUtils.Section("Parameters").AddTo(content);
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
                text = "Advanced Options",
                value = false
            };
            
            {
                var (a, b) = VRCFuryEditorUtils.CreateTooltip(
                    "Global Parameters",
                    "VRCFury normally renames all merged parameters so that they will never conflict with parameters already existing on the" +
                    " avatar / other copies of this prefab.\n" +
                    "\n" +
                    "Parameters in this list will have their name kept as is, allowing you to interact with " +
                    "parameters in the avatar itself or other instances of the prop. Note that VRChat global " +
                    "parameters (such as gestures) are included by default.\n" +
                    "\n" +
                    "If you want to make all parameters global, you can enter a *\n" +
                    "\n" +
                    "You can also make a specific prefix global by adding a * to the end: MyGlobalParams/*\n" +
                    "\n" +
                    "If you want to make all parameters global except for a few, you can mark specific parameters " +
                    "as not global by prefixing them with a !"
                );
                adv.Add(a);
                adv.Add(b);
                adv.Add(VRCFuryEditorUtils.List(prop.FindPropertyRelative("globalParams")));
                adv.Add(VRCFuryEditorUtils.Prop(
                    prop.FindPropertyRelative("allNonsyncedAreGlobal"),
                    "(Deprecated) Mark all params as global",
                    tooltip: "Use * in the Global Parameters list instead."
                ));
            }

            {
                var (a, b) = VRCFuryEditorUtils.CreateTooltip(
                    "Smooth Parameters",
                    "All parameters listed here that are found in FX controllers listed above will have their " +
                    "values smoothed. The duration represents how many seconds it should take to reach 90% of the target value.");
                adv.Add(a);
                adv.Add(b);
                adv.Add(VRCFuryEditorUtils.List(prop.FindPropertyRelative("smoothedPrms")));
            }
            
            {
                var (a, b) = VRCFuryEditorUtils.CreateTooltip(
                    "Path Rewrite Rules",
                    "This allows you to rewrite the path to objects used in the animation clips of this controller. Useful if the animations" +
                    " in the controller were originally written to be based from a specific avatar root," +
                    " but you are now trying to use as a re-usable VRCFury prop."
                );
                adv.Add(a);
                adv.Add(b);
                adv.Add(VRCFuryEditorUtils.List(prop.FindPropertyRelative("rewriteBindings")));
            }

            {
                var (a, b) = VRCFuryEditorUtils.CreateTooltip(
                    "Inject Parameters",
                    "Inject values from other VRCFury components into this controller (or global if it's also marked as a global param)"
                );
                adv.Add(a);
                adv.Add(b);
                adv.Add(VRCFuryEditorUtils.List(prop.FindPropertyRelative("injectParams")));
            }

            adv.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("ignoreSaved"), "Force all synced parameters to be un-saved"));
            adv.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("overwriteLocomotion"),
                "Overwrite Locomotion", tooltip:
                "For Base, TPose, IKPose, and Sitting controllers, replace the avatar descriptor's existing controller " +
                "of the same type instead of appending to it. Its layers will be placed above layers added by other " +
                "Full Controllers in append mode. Uncheck to keep the existing controllers and append this controller's layers."));
            adv.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("rootBindingsApplyToAvatar"), "Root bindings always apply to avatar (Basically only for gogoloco)"));
            adv.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("toggleParam"), "(Deprecated) Toggle using param"));
            adv.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("rootObjOverride"), "(Deprecated) Root object override"));
            adv.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("allowMissingAssets"), "(Deprecated) Don't fail if assets are missing"));
            adv.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("injectSpsDepthParam"), "(Deprecated) Inject nearest SPS depth (use Inject Parameters instead)"));
            adv.Add(VRCFuryEditorUtils.Prop(prop.FindPropertyRelative("injectSpsVelocityParam"), "(Deprecated) Inject nearest SPS velocity (use Inject Parameters instead)"));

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
