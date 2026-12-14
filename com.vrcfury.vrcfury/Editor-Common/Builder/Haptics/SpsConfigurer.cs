using static VF.Localization.VFLocale;
using System;
using System.Collections.Generic;
using System.Linq;
using JetBrains.Annotations;
using UnityEngine;
using VF.Builder.Haptics.Patcher;
using VF.Component;
using VF.Hooks;
using VF.Injector;
using VF.Inspector;
using VF.Menu;
using VF.Model;
using VF.Utils;
using Party = VF.Builder.Haptics.SelfAndOthersReceiverService.Party;

namespace VF.Builder.Haptics {
    [VFService]
    internal class SpsConfigurer {
        public const string SpsEnabled = "_SPS_Enabled";
        public const string SpsObjectEnabled = "_SPS_ObjectEnabled";
        public const string SpsBakedLength = "_SPS_BakedLength";
        public const string SpsBakedRadius = "_SPS_BakedRadius";
        public const string SpsRadiusProfileSamples = "_SPS_RadiusProfileSamples";
        public const string SpsBaseActivationRadiusOverride = "_SPS_BaseActivationRadiusOverride";
        public const string SpsDisableShadows = "_SPS_DisableShadows";
        public const string SpsDisableDepth = "_SPS_DisableDepth";
        private const string SpsBake = "_SPS_Bake";

        [VFAutowired] [CanBeNull] private readonly SpsAutoChannelGenerator autoChannelGenerator;
        internal readonly string selfTagSuffix = "/self/" + BitConverter.ToUInt32(Guid.NewGuid().ToByteArray(), 0);
        private readonly SpsPatcher patcher = new();

        private static bool KeepShaderImports => SpsDevModeMenuItem.Get() && !IsActuallyUploadingHook.Get();

        public static void ExtendBoundsForSps(Renderer renderer, VFGameObject bakeRoot, float worldLength) {
            if (renderer == null || bakeRoot == null) return;

            var bounds = renderer.GetLocalBounds();
            var rendererRoot = renderer.GetRootBone();
            Vector3 ToRendererLocal(Vector3 direction) {
                return rendererRoot.InverseTransformPoint(
                    bakeRoot.worldPosition + bakeRoot.TransformDirection(direction));
            }
            bounds.Encapsulate(ToRendererLocal(Vector3.zero));
            bounds.Encapsulate(ToRendererLocal(Vector3.right * worldLength));
            bounds.Encapsulate(ToRendererLocal(Vector3.left * worldLength));
            bounds.Encapsulate(ToRendererLocal(Vector3.up * worldLength));
            bounds.Encapsulate(ToRendererLocal(Vector3.down * worldLength));
            bounds.Encapsulate(ToRendererLocal(Vector3.back * worldLength * 0.5f));
            renderer.SetLocalBounds(bounds, Tr("spsConfigurer.spsBoundsExpansion"));
        }

        public void ConfigureSpsMaterial(
            Renderer skin,
            Material m,
            float worldLength,
            float worldRadius,
            Texture2D spsBaked,
            VRCFuryHapticPlug plug,
            VFGameObject bakeRoot,
            IList<string> spsBlendshapes
        ) {
            patcher.PatchMaterial(m, KeepShaderImports, spsBlendshapes.Count > 0);
            {
                // Prevent poi from stripping our parameters
                var count = m.shader.GetPropertyCount();
                for (var i = 0; i < count; i++) {
                    var propertyName = m.shader.GetPropertyName(i);
                    if (propertyName.StartsWith("_SPS_")) {
                       m.SetOverrideTag(propertyName + "Animated", "1");
                    }
                }
            }
            if (plug.spsAnimatedEnabled == 0) bakeRoot.active = false;
            m.SetTextureFast(SpsBake, spsBaked);
            m.SetFloatFast(SpsRadiusProfileSamples, SpsBaker.RadiusProfileSamples);
            m.SetFloatFast(SpsEnabled, plug.spsAnimatedEnabled);
            m.SetFloatFast(SpsObjectEnabled, 1);
            m.SetFloatFast(SpsBakedLength, worldLength);
            m.SetFloatFast(SpsBakedRadius, worldRadius);
            m.SetFloatFast(SpsBaseActivationRadiusOverride, 0);
            m.SetFloatFast(SpsDisableShadows, 0);
            m.SetFloatFast(SpsDisableDepth, 0);
            m.SetFloatFast("_SPS_BlendshapeCount", spsBlendshapes.Count);
            m.SetFloatFast("_SPS_BlendshapeVertCount", skin.GetVertexCount());
            for (var i = 0; i < spsBlendshapes.Count; i++) {
                var name = spsBlendshapes[i];
                if (skin.HasBlendshape(name)) {
                    m.SetFloatFast("_SPS_Blendshape" + i, skin.GetBlendshapeWeight(name));
                }
            }
        }

        internal HashSet<string> GetChannels(UnityEngine.Component component, Party party, SpsChannelSettings settings) {
            HashSet<string> ForParty(bool self) => GetLogicalChannels(component, self, settings)
                .Select(c => self ? c + selfTagSuffix : c).ToHashSet();
            return party switch {
                Party.Self => ForParty(true),
                Party.Others => ForParty(false),
                Party.Merged => ForParty(true).Union(ForParty(false)).ToHashSet(),
                _ => throw new ArgumentOutOfRangeException(nameof(party))
            };
        }

        internal HashSet<string> GetLogicalChannels(UnityEngine.Component component, bool self, SpsChannelSettings settings) {
            var channels = GetRuleChannels(settings.channels, self);
            if (settings.useSharedTag) {
                if (component is VRCFuryHapticSocket socket) channels.UnionWith(GetAutoSocketChannels(socket, self));
                channels.Add(self && component is VRCFuryHapticPlug && settings.useHipAvoidance
                    && IsHipAvoidanceBone(autoChannelGenerator?.GetClosestBone(component.owner()))
                    ? SpsTags.NotHipsChannel : SpsTags.PublicChannel);
            }
            return channels;
        }

        private static HashSet<string> GetRuleChannels(IEnumerable<SpsChannelSettings.Channel> rules, bool self) =>
            rules.Take(SpsTags.MaxUserChannels).Where(rule => rule != null && (self ? rule.allowSelf : rule.allowOthers))
                .Select(rule => NormalizeUserChannel(rule.id)).Where(channel => !string.IsNullOrWhiteSpace(channel)).ToHashSet();

        private static string NormalizeUserChannel(string channel) => channel?.Trim().ToLowerInvariant() ?? "";

        private static bool IsHipAvoidanceBone(HumanBodyBones? bone) =>
            bone is HumanBodyBones.Hips or HumanBodyBones.LeftUpperLeg or HumanBodyBones.RightUpperLeg
                or HumanBodyBones.Spine or HumanBodyBones.Chest or HumanBodyBones.UpperChest;

        internal string GetAutoHipFrontBackChannel(
            VRCFuryHapticSocket socket,
            VRCFuryHapticSocket.DeformationNode[] nodes
        ) {
            if (!nodes.Any(node => node.collapse)) return null;
            var obj = socket.owner();
            var hips = autoChannelGenerator?.GetBone(obj, HumanBodyBones.Hips);
            var leftLeg = autoChannelGenerator?.GetBone(obj, HumanBodyBones.LeftUpperLeg);
            var rightLeg = autoChannelGenerator?.GetBone(obj, HumanBodyBones.RightUpperLeg);
            if (hips == null || leftLeg == null || rightLeg == null) return null;

            var right = rightLeg.worldPosition - leftLeg.worldPosition;
            var forward = Vector3.Cross(right.normalized, Vector3.up);
            if (forward.sqrMagnitude <= 0.000001f) return null;
            var offset = obj.TransformPoint(socket.position) - hips.worldPosition;
            // Allow 1 mm of placement error for entrances directly below the hips.
            const float frontTolerance = 0.001f;
            return Vector3.Dot(offset, forward.normalized) < -frontTolerance
                ? SpsTags.HipsBackChannel
                : SpsTags.HipsFrontChannel;
        }

        internal HashSet<string> GetAutoSocketChannels(VRCFuryHapticSocket socket, bool self) {
            var bone = autoChannelGenerator?.GetClosestBone(socket.owner());
            var channels = bone switch {
                HumanBodyBones.Hips => new[] {
                    SpsTags.HipsChannel,
                    GetAutoHipFrontBackChannel(socket, VRCFuryHapticSocketBaker.GetDeformationNodes(socket, bone))
                },
                HumanBodyBones.Head or HumanBodyBones.Jaw => new[] { "head" },
                HumanBodyBones.Chest or HumanBodyBones.UpperChest => new[] { "chest" },
                HumanBodyBones.LeftHand => new[] { "hand", "handleft" },
                HumanBodyBones.RightHand => new[] { "hand", "handright" },
                HumanBodyBones.LeftFoot or HumanBodyBones.LeftToes => new[] { "foot", "footleft" },
                HumanBodyBones.RightFoot or HumanBodyBones.RightToes => new[] { "foot", "footright" },
                _ => Array.Empty<string>()
            };
            var result = channels.Where(channel => !string.IsNullOrWhiteSpace(channel)).ToHashSet();
            if (self && !IsHipAvoidanceBone(bone)) result.Add(SpsTags.NotHipsChannel);
            return result;
        }
    }
}
