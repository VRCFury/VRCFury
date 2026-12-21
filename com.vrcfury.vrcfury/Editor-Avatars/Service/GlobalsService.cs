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

        private readonly Dictionary<(Type, VFGameObject), int> featureCounts = new();
        private readonly Dictionary<FeatureBuilder, (int number, string description)> descriptions = new();
        private int indexedBuilders;

        public string DescribeFeature(FeatureBuilder builder) {
            // Features can add more builders during the build. Number each one in registration order.
            while (indexedBuilders < allBuildersInRun.Count) {
                var next = allBuildersInRun[indexedBuilders++];
                var key = (next.GetType(), next.featureBaseObject);
                var number = featureCounts.GetValueOrDefault(key) + 1;
                featureCounts[key] = number;
                descriptions[next] = (number, null);
            }
            var (index, description) = descriptions.GetValueOrDefault(builder);
            if (description != null) return description;
            var type = builder.GetType();
            var title = type.GetCustomAttribute<FeatureTitleAttribute>()?.Title ?? type.Name;
            var owner = builder.featureBaseObject;
            if (owner == null) return title;

            var suffix = featureCounts.GetValueOrDefault((type, owner)) > 1 ? $" #{index}" : "";
            description = Tr("globalsService.on", title, suffix, owner.GetDebugPath());
            descriptions[builder] = (index, description);
            return description;
        }

        public bool IsFirst(FeatureBuilder builder) {
            var first = allBuildersInRun.FirstOrDefault(b => b.GetType() == builder.GetType());
            return first != null && first == builder;
        }
    }
}
