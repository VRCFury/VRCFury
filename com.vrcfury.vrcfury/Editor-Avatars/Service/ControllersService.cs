using static VF.Localization.VFLocale;
using System;
using System.Collections.Generic;
using System.Linq;
using VF.Builder;
using VF.Injector;
using VF.Utils;
using VF.Utils.Controller;
using UnityEditor.Animations;
using VRC.SDK3.Avatars.Components;

namespace VF.Service {
    [VFService]
    internal class ControllersService {
        [VFAutowired] private readonly GlobalsService globals;
        [VFAutowired] private readonly LayerSourceService layerSourceService;
        [VFAutowired] private readonly VRCAvatarDescriptor avatar;
        [VFAutowired] private readonly VRCFObjectPathCache objectPaths;
        [VFAutowired] private readonly ExpressionParamsService expressionParams;
        [VFAutowired] private readonly VRCFuryInjector injector;
        private readonly Lazy<UniqueParamService> uniqueParams;

        public ControllersService() {
            uniqueParams = new Lazy<UniqueParamService>(() => injector.GetService<UniqueParamService>());
        }

        private readonly Dictionary<VRCAvatarDescriptor.AnimLayerType, VFAvatarController> _controllers
            = new Dictionary<VRCAvatarDescriptor.AnimLayerType, VFAvatarController>();
        private readonly Dictionary<VRCAvatarDescriptor.AnimLayerType, VFAvatarController> inspectionControllers = new();
        private bool applyBaseMask = true;
        private bool controllerLoadingAllowed;
        private readonly Dictionary<VFAvatarController, (HashSet<VFLayer> layers, HashSet<string> parameters)> originals
            = new Dictionary<VFAvatarController, (HashSet<VFLayer>, HashSet<string>)>();

        public VFAvatarController GetController(VRCAvatarDescriptor.AnimLayerType type) {
            return _controllers.GetOrCreate(type, () => MakeController(type));
        }

        private VFAvatarController MakeController(VRCAvatarDescriptor.AnimLayerType type, bool skipAnimationClips = false) {
            if (!globals.useOriginalAssets && applyBaseMask && !controllerLoadingAllowed) {
                throw new System.InvalidOperationException(
                    Tr("controllersService.aPlayableLayerController")
                );
            }

            var (isDefault, existingController) = VRCAvatarUtils.GetAvatarController(avatar, type);

            VFController ctrl = null;
            if (existingController != null) {
                var context = new VFLoadContext {
                    OwnerObject = globals.avatarObject,
                    AnimatorObject = globals.avatarObject,
                    RootBindingsApplyToAvatar = true,
                    SkipAnimationClips = skipAnimationClips,
                    ObjectPaths = objectPaths,
                    ReverseObjectPaths = true
                };
                ctrl = applyBaseMask && !globals.useOriginalAssets
                    ? VFControllerWithVrcType.Load(existingController, type, context)
                    : VFController.Load(existingController, context);
            }
            if (ctrl == null) {
                ctrl = VFController.Create();
            }
            // Loading already made a private copy of the descriptor's controller.
            var output = new VFAvatarController(
                ctrl,
                type,
                () => globals.currentFeatureNum,
                name => uniqueParams.Value.GetInternalName(name),
                layerSourceService,
                expressionParams,
                takeOwnership: true
            );
            if (existingController != null && !skipAnimationClips) {
                foreach (var layer in output.GetLayers()) {
                    layerSourceService.SetSource(layer,
                        isDefault ? LayerSourceService.VrcDefaultSource : LayerSourceService.AvatarDescriptorSource);
                }
            }
            if (globals.useOriginalAssets) {
                originals[output] = (new HashSet<VFLayer>(output.GetLayers()), new HashSet<string>(output.parameters.Select(p => p.name)));
            }
            return output;
        }

        public void ClearCache(bool applyBaseMask = true) {
            this.applyBaseMask = applyBaseMask;
            _controllers.Clear();
            inspectionControllers.Clear();
            originals.Clear();
        }

        public void LoadAllControllers() {
            controllerLoadingAllowed = true;
            GetAllUsedControllers();
        }

        public VFAvatarController GetFx() {
            return GetController(VRCAvatarDescriptor.AnimLayerType.FX);
        }
        public VFAvatarController GetAction() {
            return GetController(VRCAvatarDescriptor.AnimLayerType.Action);
        }
        public IList<VFAvatarController> GetAllMutatedControllers() {
            return _controllers.Values.ToArray();
        }
        public IList<VFAvatarController> GetAllUsedControllers() => GetAllUsedControllers(GetController);

        public IList<VFAvatarController> GetControllersForParameterInspection() {
            if (applyBaseMask) return GetAllUsedControllers();
            return GetAllUsedControllers(type => {
                // Reuse pending edits on loaded controllers. The compressor loads Action
                // through GetAction when it has changes to make.
                if (_controllers.TryGetValue(type, out var loaded)) return loaded;
                return inspectionControllers.GetOrCreate(type, () => MakeController(type, skipAnimationClips: true));
            });
        }

        private IList<VFAvatarController> GetAllUsedControllers(Func<VRCAvatarDescriptor.AnimLayerType, VFAvatarController> load) {
            var result = new List<VFAvatarController>();
            foreach (var type in VRCAvatarUtils.GetAssignedControllerTypes(avatar)) {
                var controller = load(type);
                if (!result.Contains(controller)) result.Add(controller);
            }
            foreach (var controller in _controllers.Values) {
                if (!result.Contains(controller)) result.Add(controller);
            }
            return result;
        }

        public void CommitRemovals() {
            if (!globals.useOriginalAssets) return;
            foreach (var pair in originals) {
                var controller = pair.Key;
                var source = controller.GetSourceAsset() as AnimatorController;
                if (source == null) continue;
                var removedLayers = new HashSet<string>(pair.Value.layers.Except(controller.GetLayers())
                    .Select(layer => layer.name));
                var removedParams = new HashSet<string>(pair.Value.parameters.Except(controller.parameters.Select(p => p.name)));
                if (removedLayers.Count == 0 && removedParams.Count == 0) continue;
                // Cleanup only removes layers/declarations. Preserve all authored data on the surviving entries,
                // rather than running build finalization (which normalizes types, defaults, and ordering).
                source.layers = source.layers.Where(layer => !removedLayers.Contains(layer.name)).ToArray();
                source.parameters = source.parameters.Where(parameter => !removedParams.Contains(parameter.name)).ToArray();
                source.Dirty();
            }
        }

    }
}
