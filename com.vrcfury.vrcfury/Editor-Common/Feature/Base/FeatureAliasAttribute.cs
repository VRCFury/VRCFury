using System;

using static VF.Localization.VFLocale;

namespace VF.Feature.Base {
    [AttributeUsage(AttributeTargets.Class)]
    internal class FeatureAliasAttribute : Attribute {
        private readonly string key;

        public FeatureAliasAttribute(string key) {
            this.key = key;
        }

        public string OldTitle => Tr(key);
    }
}
