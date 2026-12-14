using static VF.Localization.VFLocale;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using VF.Feature.Base;
using VF.Model.Feature;
using VF.Utils;

namespace VF.Service {
    /**
     * Holds things that are otherwise hard to autowire
     */
    internal class GlobalsService {
        public VFGameObject avatarObject;
        public bool useOriginalAssets;
        public Action<FeatureModel> addOtherFeature;
        public List<FeatureBuilder> allBuildersInRun = new();
        public int currentFeatureNum = 0;
        public int currentMenuSortPosition = 0;

        public string DescribeFeature(FeatureBuilder builder) {
            var type = builder.GetType();
            var title = type.GetCustomAttribute<FeatureTitleAttribute>()?.Title ?? type.Name;
            var owner = builder.featureBaseObject;
            if (owner == null) return title;

            var matching = allBuildersInRun.Where(b => b.GetType() == type && b.featureBaseObject == owner).ToArray();
            var suffix = matching.Length > 1 ? $" #{Array.IndexOf(matching, builder) + 1}" : "";
            return Tr("globalsService.on", title, suffix, owner.GetDebugPath());
        }

        public bool IsFirst(FeatureBuilder builder) {
            var first = allBuildersInRun.FirstOrDefault(b => b.GetType() == builder.GetType());
            return first != null && first == builder;
        }
    }
}
