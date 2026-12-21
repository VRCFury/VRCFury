using System;
using System.Collections.Generic;
using System.Linq;
using VF.Builder;
using VF.Service;
using VF.Utils.Controller;
using VRC.SDK3.Avatars.Components;

namespace VF.Utils {
    internal class VFAvatarController : VFControllerWithVrcType {
        public const string AvatarDescriptorSource = "VRC Avatar Descriptor";
        public const string VrcDefaultSource = "VRC Default";

        private readonly Func<int> currentFeatureNumProvider;
        private readonly Func<string, string> internalParamName;
        internal readonly ExpressionParamsService expressionParams;

        public VFAvatarController(
            VFController ctrl,
            VRCAvatarDescriptor.AnimLayerType type,
            Func<int> currentFeatureNumProvider,
            Func<string, string> internalParamName,
            ExpressionParamsService expressionParams = null,
            bool takeOwnership = false
        ) : base(ctrl, type, takeOwnership) {
            this.currentFeatureNumProvider = currentFeatureNumProvider;
            this.internalParamName = internalParamName;
            this.expressionParams = expressionParams;
        }

        private VFAvatarController(VFAvatarController source) : this(
            source,
            source.vrcType,
            source.currentFeatureNumProvider,
            source.internalParamName,
            source.expressionParams
        ) {
            randomPrefix = source.randomPrefix;
        }

        public override VFController Clone() => new VFAvatarController(this);

        public VFLayer EnsureEmptyBaseLayer() {
            var oldLayer0 = GetLayer(0);
            if (oldLayer0 != null && !oldLayer0.hasDefaultState) {
                return oldLayer0;
            }
            var newLayer0 = NewLayer("Base Mask", insertAt: 0);
            if (oldLayer0 != null) {
                newLayer0.mask = oldLayer0.mask;
            }
            return newLayer0;
        }

        protected override string NewLayerName(string name) {
            return "[VF" + currentFeatureNumProvider() + "] " + name;
        }

        protected override VFLayer.LayerSource NewLayerSource(string name) =>
            new(name, vrcType.ToString(), createdByVrcFury: true);

        public IList<VFLayer> GetManagedLayers() {
            return GetLayers().Where(l => IsManaged(l)).ToArray();
        }
        public IList<VFLayer> GetUnmanagedLayers() {
            return GetLayers().Where(l => !IsManaged(l)).ToArray();
        }

        private bool IsManaged(VFLayer layer) {
            return layer.sourceOwner != AvatarDescriptorSource;
        }

        private readonly int randomPrefix = (new System.Random()).Next(100_000_000, 999_999_999);

        public VFAParam CreateUniqueFloat(string name, FloatOrBool def = null) =>
            GetOrCreateFloat(internalParamName(name), def);
        public VFAParam CreateUniqueInt(string name, FloatOrBool def = null) =>
            GetOrCreateInt(internalParamName(name), def);
        public VFAParam CreateUniqueBool(string name, FloatOrBool def = null) =>
            GetOrCreateBool(internalParamName(name), def);

        public VFAParam One() {
            return GetOrCreateFloat($"VF_{randomPrefix}_One", def: 1f);
        }
        public VFAParam Zero() {
            return GetOrCreateFloat($"VF_{randomPrefix}_Zero", def: 0f);
        }
        public VFCondition Always() {
            return One().IsGreaterThan(0);
        }
        public VFCondition Never() {
            return One().IsLessThan(0);
        }
        public VFAParam GestureLeft() {
            return GetOrCreateInt("GestureLeft");
        }
        public VFAParam GestureRight() {
            return GetOrCreateInt("GestureRight");
        }
        public VFAParam GestureLeftWeight() {
            return GetOrCreateFloat("GestureLeftWeight");
        }
        public VFAParam GestureRightWeight() {
            return GetOrCreateFloat("GestureRightWeight");
        }
        public VFAParam Viseme() {
            return GetOrCreateInt("Viseme");
        }
        public VFAParam IsLocal() {
            return GetOrCreateBool("IsLocal");
        }
        public VFAParam IsAnimatorEnabled() {
            return GetOrCreateBool("IsAnimatorEnabled", def: true);
        }
        public VFCondition IsMmd() {
            return GetOrCreateBool("Seated").IsFalse()
                .And(GetOrCreateBool("InStation").IsTrue());
        }

        public void ForEachClip(Action<VFClip> action) {
            foreach (var clip in GetClips()) {
                action(clip);
            }
        }
    }
}
