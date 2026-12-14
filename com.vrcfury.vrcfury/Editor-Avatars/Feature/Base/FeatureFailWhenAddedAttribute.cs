using System;

using static VF.Localization.VFLocale;

namespace VF.Feature.Base {
    [AttributeUsage(AttributeTargets.Class)]
    internal class FeatureFailWhenAddedAttribute : Attribute {
        private readonly string key;

        public FeatureFailWhenAddedAttribute(string key) {
            this.key = key;
        }

        public string Message => Tr(key);
    }
}
