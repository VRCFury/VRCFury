using System;
using JetBrains.Annotations;
using static VF.Localization.VFLocale;

namespace VF.Feature.Base {
    [MeansImplicitUse(ImplicitUseKindFlags.InstantiatedNoFixedConstructorSignature)]
    [AttributeUsage(AttributeTargets.Class)]
    internal class FeatureTitleAttribute : Attribute {
        public string Key { get; }

        public FeatureTitleAttribute(string key) {
            Key = key;
        }

        public string Title => Tr(Key);
    }
}
