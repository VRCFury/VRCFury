using Party = VF.Builder.Haptics.SelfAndOthersReceiverService.Party;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using VF.Builder.Haptics;
using VF.Component;
using VF.Exceptions;
using VF.Feature;
using VF.Feature.Base;
using VF.Injector;
using VF.Inspector;
using VF.Menu;
using VF.Model.Feature;
using VF.Utils;
using VF.Utils.Controller;
using VRC.Dynamics;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Dynamics.Contact.Components;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace VF.Service {
    [VFService]
    internal class BakeHapticSocketsService {

        [VFAutowired] private readonly UniqueParamService uniqueParams;
        [VFAutowired] private readonly SelfAndOthersReceiverAnimatorService receiverAnimator;
        [VFAutowired] private readonly GlobalsService globals;
        [VFAutowired] private readonly VFGameObject avatarObject;
        [VFAutowired] private readonly ActionClipService actionClipService;
        [VFAutowired] private readonly SpsDepthAnimationService depthAnimations;
        [VFAutowired] private readonly SpsOptionsService spsOptions;
        [VFAutowired] private readonly HapticContactsService hapticContacts;
        [VFAutowired] private readonly SpsSocketMeasurementsService socketMeasurements;
        [VFAutowired] private readonly ExpressionParamsService expressionParams;
        [VFAutowired] private readonly DbtLayerService directTreeService;
        [VFAutowired] private readonly ClipFactoryService clipFactory;
        [VFAutowired] private readonly ObjectTreeService objectTrees;
        [VFAutowired] private readonly WorldScaleDetectorService worldScale;
        [VFAutowired] private readonly IsObjectEnabledService objectEnabled;
        [VFAutowired] private readonly VRCAvatarDescriptor avatar;
        [VFAutowired] private readonly ControllersService controllers;
        [VFAutowired] private readonly VRCFuryHapticSocketBaker socketBaker;
        [VFAutowired] private readonly BakeHapticPlugsService bakedPlugs;
        [VFAutowired] private readonly SpsChannelsService channels;
        [VFAutowired] private readonly SpsAutoChannelGenerator autoChannelGenerator;
        [VFAutowired] private readonly ParameterInjectService parameterInjectService;
        [VFAutowired] private readonly WorkLogService workLog;
        private VFAvatarController fx => controllers.GetFx();
        private VFAvatarController actionController => controllers.GetAction();
        [VFAutowired] private readonly MenuService menuService;
        private MenuManager menu => menuService.GetMenu();
        private readonly List<VFGameObject> forceEnable = new List<VFGameObject>();


        [FeatureBuilderAction(FeatureOrder.ForceStateInAnimator)]
        public void ForceSocketsOn() {
            if (forceEnable.Count == 0) return;

            var layer = fx.NewLayer("Force Sockets On");
            var clip = clipFactory.NewClip("Force Sockets On");
            foreach (var obj in forceEnable) {
                clip.SetEnabled(obj, true);
            }
            layer.NewState("On").WithAnimation(clip);
        }

        [FeatureBuilderAction]
        public void Apply() {
            var options = spsOptions.GetOptions();
            var saved = options.saveSockets;

            var enableAuto = options.autoModeAvailable
                && avatarObject.GetComponentsInSelfAndChildren<VRCFuryHapticSocket>().Any(socket => socket.addMenuItem && socket.enableAuto);
            VFAParam autoOn = null;
            VFClip autoOnClip = null;
            if (enableAuto) {
                autoOn = spsOptions.GetAutoParameter();
                if (BuildTargetUtils.IsDesktop()) {
                    autoOnClip = clipFactory.NewClip("Enable SPS Auto Contacts");
                    var directTree = directTreeService.Create($"Auto Mode Toggle");
                    directTree.Add(
                        BlendtreeMath.GreaterThan(fx.IsLocal(), 0, name: "SPS: Auto Contacts").And(
                            BlendtreeMath.GreaterThan(autoOn, 0, name: "When Local")
                        ).create(autoOnClip, null));
                }
            }

            var hasSockets = avatarObject.GetComponentsInSelfAndChildren<VRCFuryHapticSocket>().Any();
            var legacyOn = hasSockets ? spsOptions.GetLegacyParameter() : null;
            var legacyOnClip = hasSockets ? spsOptions.GetLegacyOnClip() : null;

            var autoSockets = new List<(string name, VFAParam enabled, VFGameObject receiverSpace, HumanBodyBones? bone)>();
            var exclusiveTriggers = new List<(string name, VFAParam on)>();
            var usedToggleParameters = new HashSet<string>();
            var usedMenuNames = new HashSet<string>();
            var usedOscIds = new HashSet<string>();
            var bakedSockets = new List<(string path, VRCFuryHapticSocketEditor.BakeResult baked)>();
            foreach (var socket in avatarObject.GetComponentsInSelfAndChildren<VRCFuryHapticSocket>()) {
                try {
                    VFGameObject obj = socket.owner();
                    PhysboneUtils.RemoveFromPhysbones(socket.owner());

                    var preferredMenuName = VRCFuryHapticSocketEditor.GetMenuName(socket);
                    var menuName = HapticUtils.MakeUniqueId(usedMenuNames, preferredMenuName);
                    var oscId = HapticUtils.MakeUniqueOgbId(
                        usedOscIds,
                        HapticUtils.GetPreferredId(socket, s => s.oscId, _ => preferredMenuName)
                    );

                    VFAParam toggleParam = null;
                    if (socket.addMenuItem) {
                        var parameterName = string.IsNullOrWhiteSpace(socket.menuGlobalParameter)
                            ? uniqueParams.GetObjectScopedName(obj, "Socket")
                            : socket.menuGlobalParameter;
                        if (!usedToggleParameters.Add(parameterName)) {
                            throw new VRCFBuilderException($"Multiple SPS sockets use the parameter '{parameterName}'. Give each socket a different parameter name.");
                        }
                        toggleParam = fx.GetOrCreateBool(parameterName);
                        toggleParam.MakeExpressionBool(saved: saved);
                        var icon = socket.menuIcon?.Get();
                        menu.NewMenuToggle($"{spsOptions.GetMenuPath()}/{menuName}", toggleParam, icon: icon);
                    }

                    if (!BuildTargetUtils.IsDesktop()) {
                        bakedSockets.Add((obj.GetPath(avatarObject, true), null));
                        continue;
                    }

                    var bakeResult = socketBaker.Bake(socket, legacyPlugCompatibility: options.legacyModeAvailable,
                        tpsDepthAnimationCompatibility: options.tpsDepthAnimationCompatibility, avatarRoot: avatarObject);
                    bakedSockets.Add((obj.GetPath(avatarObject, true), bakeResult));
                    var receiverSpace = bakeResult.plugReceivers.request.frame;
                    channels.Register(socket, new Lazy<VFBlendTreeDirect>(() => objectTrees.Get(receiverSpace)));
                    foreach (var limit in bakeResult.radiusOffsetLimits) {
                        // Keep the encoding marker fixed while the local cap follows avatar scaling.
                        worldScale.AddScaledProp(
                            limit.scaleReference,
                            new[] { ((UnityEngine.Component)(Transform)limit.sender, "m_LocalScale.y", limit.localLimit) },
                            objectTrees.Get(receiverSpace),
                            offset: 2
                        );
                    }
                    foreach (var visible in new[] { bakeResult.bakeRoot }.Concat(bakeResult.pathRoots)) {
                        globals.addOtherFeature(new ShowInFirstPerson {
                            useObjOverride = true,
                            objOverride = visible,
                            onlyIfChildOfHead = true
                        });
                    }

                    var mainReceivers = socketMeasurements.GetReceivers(socket, receiverSpace, oscId);

                    if (HapticsToggleMenuItem.Get()) {
                        var paramPrefix = "OGB/Socket/" + oscId;
                        expressionParams.AddOrMerge(ExpressionParam.Create(paramPrefix + "/DepthRadius")
                            .Float().Default(mainReceivers.request.worldRadius).Unsynced());

                        if (VRCFuryHapticSocketBaker.ShouldSupportOgbTouch(socket, autoChannelGenerator.GetClosestBone(socket.owner()))) {
                            var radius = (autoChannelGenerator.GetAvatarViewPosition(socket.owner())?.y ?? 0) * 0.03f;
                            if (radius > 0) {
                                foreach (var self in new[] { true, false }) {
                                    hapticContacts.AddReceiver(new HapticContactsService.ReceiverRequest {
                                        obj = receiverSpace,
                                        radius = radius,
                                        paramName = paramPrefix + (self ? "/TouchSelf" : "/TouchOthers"),
                                        objName = self ? "Receiver - Touch (Self)" : "Receiver - Touch (Others)",
                                        tags = HapticUtils.SelfContacts,
                                        party = self ? HapticUtils.ReceiverParty.Self : HapticUtils.ReceiverParty.Others,
                                        localOnly = true,
                                        usePrefix = false,
                                        enableWithOgb = true
                                    });
                                }

                                hapticContacts.AddReceiver(new HapticContactsService.ReceiverRequest {
                                    obj = receiverSpace,
                                    radius = 0.1f,
                                    paramName = paramPrefix + "/FrotOthers",
                                    objName = "Receiver - Sockets (Others)",
                                    tags = new[] { SpsTags.FormatSocket(SpsTags.PublicChannel), SpsTags.LegacySocket },
                                    party = HapticUtils.ReceiverParty.Others,
                                    localOnly = true,
                                    usePrefix = false,
                                    enableWithOgb = true
                                });
                            }
                        }

                        receiverAnimator.RegisterOgbDepth(mainReceivers, paramPrefix);
                    }

                    var math = new Lazy<BlendtreeMath>(() => new BlendtreeMath(fx, objectTrees.Get(receiverSpace)));
                    var measurements = new Lazy<Func<Party, Func<string, VFAParam>>>(() =>
                        socketMeasurements.GetMeasurements(bakeResult, oscId));

                    if (socket.depthActions2.Count > 0) {
                        depthAnimations.CreateAnims(
                            socket.depthActions2,
                            socket.owner(),
                            oscId,
                            party => measurements.Value(party),
                            receiverSpace
                        );
                    }

                    if (socket.plugEntryRadiusActions.Count > 0) {
                        depthAnimations.CreateAnims(socket.plugEntryRadiusActions, socket.owner(), oscId + "/PlugEntryRadius",
                            party => measurements.Value(party), receiverSpace,
                            measurement: VRCFuryHapticPlugEditor.SpsParamPlugEntryRadius);
                    }

                    var injectRequests = parameterInjectService.GetRequests()
                        .Where(r => r.sourceObject == socket.owner())
                        .ToList();
                    if (socket.IsValidPlugLength) {
                        injectRequests.Add(new ParameterInjectService.Request() {
                            sourceObject = socket.owner(),
                            resolvedParam = socket.plugLengthParameterName,
                            sourceParam = VRCFuryHapticPlugEditor.SpsPlugLengthMeters
                        });
                    }
                    if (socket.IsValidPlugWidth) {
                        injectRequests.Add(new ParameterInjectService.Request() {
                            sourceObject = socket.owner(),
                            resolvedParam = socket.plugWidthParameterName,
                            sourceParam = VRCFuryHapticPlugEditor.SpsPlugRadiusMeters
                        });
                    }

                    foreach (var inject in injectRequests) {
                        var value = measurements.Value(Party.Merged)(inject.sourceParam);
                        if (value != null) {
                            math.Value.CopyInPlace(value, inject.resolvedParam);
                            parameterInjectService.MarkResolved(inject);
                        }
                    }

                    if (legacyOnClip != null) {
                        bakeResult.channelContacts.OnAllSetsAvailable(_ => {
                            foreach (var child in new[] { bakeResult.legacyLights, bakeResult.legacyFrontSender }.NotNull()) {
                                spsOptions.RegisterLegacyObject(child);
                            }
                            var legacyGizmo = obj.GetComponent<VRCFurySocketGizmo>();
                            if (legacyGizmo != null) {
                                legacyGizmo.data.useLegacyLights = false;
                                legacyOnClip.SetCurve(legacyGizmo, "data.useLegacyLights", bakeResult.legacyLights != null ? 1 : 0);
                            }
                        });
                    }

                    if (toggleParam != null) {
                        exclusiveTriggers.Add((oscId, toggleParam));
                    }

                    // Do the toggle last so all the objects have been generated and can be toggled on/off
                    var relocated = bakeResult.bakeRoot.parent != obj;
                    VFClip onClip = null;
                    if (toggleParam != null || relocated) {
                        bakeResult.bakeRoot.active = false;
                        onClip = clipFactory.NewClip($"{oscId}");
                        onClip.SetEnabled(bakeResult.bakeRoot, true);
                        var toggleTree = directTreeService.Create($"{oscId} - Toggle");
                        if (relocated) {
                            var condition = BlendtreeMath.GreaterThan(objectEnabled.Get(obj), 0);
                            if (toggleParam != null) condition = condition.And(BlendtreeMath.GreaterThan(toggleParam, 0));
                            var offClip = clipFactory.NewClip($"{oscId} - Off");
                            offClip.SetEnabled(bakeResult.bakeRoot, false);
                            toggleTree.Add(condition.create(onClip, offClip));
                        } else {
                            toggleTree.Add(toggleParam, onClip);
                        }
                    }
                    if (toggleParam != null) {
                        obj.active = true;
                        forceEnable.Add(obj);

                        var activeClip = actionClipService.LoadState($"SPS - Menu Actions for {oscId}", socket.activeActions);
                        if (new AnimatorIterator.Clips().From(activeClip).Any(clip => clip.GetAllBindings().Count > 0)) {
                            var activeAnimLayer = fx.NewLayer($"SPS - Menu Actions for {oscId}");
                            var off = activeAnimLayer.NewState("Off");
                            var on = activeAnimLayer.NewState("On").WithAnimation(activeClip);

                            off.TransitionsTo(on).When(toggleParam.IsTrue());
                            on.TransitionsTo(off).When(toggleParam.IsFalse());
                        }

                        var gizmo = obj.GetComponent<VRCFurySocketGizmo>();
                        if (gizmo != null) {
                            gizmo.show = false;
                            onClip.SetCurve(gizmo, "show", 1);
                        }

                        if (autoOnClip != null && socket.enableAuto) {
                            autoSockets.Add((oscId, toggleParam, receiverSpace, autoChannelGenerator.GetClosestBone(obj)));
                        }
                    }
                } catch (Exception e) {
                    throw new ExceptionWithCause($"Failed to build SPS Socket: {socket.owner().GetDebugPath()}", e);
                }
            }

            if (bakedSockets.Count > 0) {
                workLog.AddSection("SPS Socket Bake Report", () => FormatBakeReport(bakedSockets, options.legacyModeAvailable));
            }

            if (legacyOn != null && exclusiveTriggers.Count >= 2) {
                var exclusiveLayer = actionController.NewLayer("SPS - Socket Exclusivity");
                exclusiveLayer.NewState("Start");
                legacyOn.CopyTo(actionController);
                for (var i = 0; i < exclusiveTriggers.Count; i++) {
                    var (name, on) = exclusiveTriggers[i];
                    on.CopyTo(actionController);
                    var state = exclusiveLayer.NewState(name);
                    state.TransitionsFromAny().When(on.IsTrue()
                        .And(actionController.IsLocal().IsTrue()).And(legacyOn.IsTrue()));
                    for (var j = 0; j < exclusiveTriggers.Count; j++) {
                        if (i != j) state.Drives(exclusiveTriggers[j].on, false);
                    }
                }
            }

            if (autoOn != null && autoSockets.Count > 0) {
                var plugsByBone = bakedPlugs.GetBakedPlugs().ToLookup(plug => autoChannelGenerator.GetClosestBone(plug.plug.owner()));
                var autoProximity = fx.CreateUniqueFloat("AutoContact");

                var autoReceiverObj = GameObjects.Create("SpsAutoDistance", avatarObject);
                ConstraintUtils.MakeWorldSpace(autoReceiverObj);
                autoReceiverObj.active = false;
                autoOnClip.SetEnabled(autoReceiverObj, true);

                var receiver = autoReceiverObj.AddComponent<VRCContactReceiver>();
                receiver.parameter = autoProximity;
                receiver.radius = avatar.ViewPosition.y * 0.1f;
                receiver.receiverType = ContactReceiver.ReceiverType.Proximity;
                receiver.collisionTags.Add(SpsTags.PlugClose);
                receiver.allowOthers = true;
                receiver.allowSelf = true;
                receiver.localOnly = true;
                receiver.shapeType = ContactBase.ShapeType.Sphere;

                var constraint = VFConstraint.CreateParent(autoReceiverObj);

                var layer = fx.NewLayer("SPS - Auto Socket Selection");
                var remoteTrap = layer.NewState("Remote trap");
                var idle = layer.NewState("Idle");
                remoteTrap.TransitionsTo(idle).When(fx.IsLocal().IsTrue());

                var active = layer.NewState("Active");
                idle.TransitionsTo(active).When(autoOn.IsTrue());

                active.TransitionsTo(idle).When(autoOn.IsFalse());

                var lastState = idle;
                Action<VFState> addNext = (next) => active.TransitionsTo(next).When(fx.Always());

                var settleTime = 0.05f;

                for (var i = 0; i < autoSockets.Count && i < 16; i++) {
                    var (name, enabled, obj, bone) = autoSockets[i];
                    constraint.AddSource(obj);

                    // We need to settle for a frame for the constraint to move
                    var evalClip = clipFactory.NewClip($"Settle1 {name}");
                    evalClip.SetCurve(constraint.GetComponent(), constraint.GetWeightProperty(i), 1);
                    var settleState = layer.NewState($"Settle {name}").WithAnimation(evalClip).Move(lastState, 1, 0);
                    lastState = settleState;
                    if (addNext != null) addNext(settleState);

                    // We need to settle for a moment because contacts don't update every frame
                    var settleState2 = layer.NewState($"Settle2 {name}").WithAnimation(evalClip);
                    settleState.TransitionsTo(settleState2).When().WithTransitionExitTime(settleTime);

                    // Read the contact only after the constraint and contact system have settled.
                    var settleState3 = layer.NewState($"Settle3 {name}").WithAnimation(evalClip);
                    settleState2.TransitionsTo(settleState3).When(fx.Always());

                    var switchToState = layer.NewState($"Switch To {name}").WithAnimation(evalClip);
                    switchToState.Drives(enabled, true);
                    var canSwitch = autoOn.IsTrue().And(enabled.IsFalse()).And(autoProximity.IsGreaterThan(0.5f));
                    if (bone.HasValue) {
                        foreach (var plug in plugsByBone[bone]) {
                            canSwitch = canSwitch.And(objectEnabled.Get(plug.bakeRoot).IsLessThan(0.5f));
                        }
                    }
                    settleState3.TransitionsTo(switchToState).When(canSwitch);
                    // Hold the receiver at this socket; do not scan or switch while it remains active.
                    // A manual off relinquishes ownership without writing the toggle again.
                    switchToState.TransitionsTo(idle).When(enabled.IsFalse());
                    var turnOffState = layer.NewState($"Turn Off {name}");
                    turnOffState.Drives(enabled, false);
                    switchToState.TransitionsTo(turnOffState).When(autoOn.IsFalse().Or(autoProximity.IsLessThan(0.01f)));
                    turnOffState.TransitionsTo(idle).When(fx.Always());

                    addNext = (next) => {
                        settleState3.TransitionsTo(next).When(fx.Always());
                    };
                }

                if (addNext != null) addNext(active);
            }
        }

        // Legacy lights and TPS senders are created when the socket's final channel sets are known.
        private static string FormatBakeReport(
            IEnumerable<(string path, VRCFuryHapticSocketEditor.BakeResult baked)> bakedSockets,
            bool legacyModeAvailable
        ) {
            var report = new List<string>();
            foreach (var (path, baked) in bakedSockets) {
                if (baked == null) {
                    report.Add($"* {path}: Socket contacts and deformation skipped on this platform.");
                    continue;
                }
                report.Add($"* {path}");
                if (baked.mainSender is null) {
                    report.Add("  Deformation and legacy plug lights disabled for this socket.");
                    continue;
                }
                report.Add($"  Deformation enabled. Guided path nodes after entrance: {baked.pathRoots.Length}.");
                if (baked.legacyLights is not null) {
                    report.Add("  Legacy plug lights baked.");
                } else {
                    report.Add(legacyModeAvailable
                        ? "  Legacy plug lights skipped because the socket has no public channel."
                        : "  Legacy plug compatibility disabled in SPS Options.");
                }
                if (baked.legacyFrontSender is not null) report.Add("  TPS depth animation compatibility baked.");
            }
            return report.Join('\n');
        }
    }
}
