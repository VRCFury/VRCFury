using System;

using static VF.Localization.VFLocale;

namespace VF.Feature.Base {
    [AttributeUsage(AttributeTargets.Class)]
    internal class FeatureAliasAttribute : Attribute {
        public string Key { get; }

        public FeatureAliasAttribute(string key) {
            Key = key;
        }

        public string OldTitle => Tr(Key);
    }
}
