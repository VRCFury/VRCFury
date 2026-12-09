using System.Linq;
using NUnit.Framework;
using UnityEditor.Animations;
using VF.Utils;
using VF.Utils.Controller;

namespace VF.Tests {
    internal class VFLayerTest {
        [Test]
        public void RewritingOneConditionKeepsSurroundingConditionsInEachBranch() {
            var controller = VFController.Create();
            var layer = controller.NewLayer("Condition rewrites");
            var parameter = controller.GetOrCreateFloat("Middle");
            layer.NewState("Target").TransitionsFromAny().When(parameter.IsGreaterThan(0));
            var transition = layer.allTransitions.Single();
            var middle = transition.conditions.Single();
            var prefix = middle;
            prefix.parameter = "Prefix";
            var suffix = middle;
            suffix.parameter = "Suffix";
            transition.conditions = new[] { prefix, middle, suffix };

            layer.RewriteConditions(condition => condition);
            Assert.That(layer.allTransitions.Single(), Is.SameAs(transition));

            var first = middle;
            first.parameter = "First";
            var second = middle;
            second.parameter = "Second";
            var renamedPrefix = prefix;
            renamedPrefix.parameter = "Renamed";
            layer.RewriteConditions(condition => {
                if (condition.parameter == "Prefix") return renamedPrefix;
                if (condition.parameter == "Middle") return AnimatorConditionExtensions.Rewritten.Or(first, second);
                return condition;
            });

            Assert.That(layer.allTransitions.Select(t => t.conditions), Is.EqualTo(new[] {
                new[] { renamedPrefix, first, suffix },
                new[] { renamedPrefix, second, suffix }
            }));
            Assert.That(transition.conditions, Is.EqualTo(new[] { prefix, middle, suffix }));
            Assert.That(layer.allTransitions.All(t => t.destinationState == transition.destinationState), Is.True);

            var expanded = layer.allTransitions.ToArray();
            layer.RewriteConditions(condition => condition.parameter == "Renamed" ? prefix : condition);
            var restored = layer.allTransitions.ToArray();
            Assert.That(restored.Select(t => t.conditions[0]), Is.All.EqualTo(prefix));
            Assert.That(expanded.Select(t => t.conditions[0]), Is.All.EqualTo(renamedPrefix));
        }
    }
}
