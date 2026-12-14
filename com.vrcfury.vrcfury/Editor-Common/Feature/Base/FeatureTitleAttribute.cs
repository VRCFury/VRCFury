using System;
using JetBrains.Annotations;
using static VF.Localization.VFLocale;

namespace VF.Feature.Base {
    [MeansImplicitUse(ImplicitUseKindFlags.InstantiatedNoFixedConstructorSignature)]
    [AttributeUsage(AttributeTargets.Class)]
    internal class FeatureTitleAttribute : Attribute {
        private readonly string key;

        public FeatureTitleAttribute(string key) {
            this.key = key;
        }

        public string Title => Tr(key);
    }
}
