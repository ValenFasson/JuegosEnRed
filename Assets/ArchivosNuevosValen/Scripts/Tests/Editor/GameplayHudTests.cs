using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Shooter.Rounds.Tests
{
    public sealed class GameplayHudTests
    {
        [Test]
        public void DeathOverlayStartsHiddenAndHasAllThreeLabels()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/UI/Prefabs/GameplayHUD.prefab");
            Assert.That(prefab, Is.Not.Null);
            var hud = prefab.GetComponentsInChildren<MonoBehaviour>(true)
                .Single(component => component != null && component.GetType().FullName == "Shooter.UI.RoundHud");
            using var serialized = new SerializedObject(hud);
            var panel = serialized.FindProperty("deathOverlay").objectReferenceValue as GameObject;
            Assert.That(panel, Is.Not.Null);
            Assert.That(panel.activeSelf, Is.False);

            foreach (string field in new[] { "deathTitle", "deathCause", "deathStatus" })
            {
                var label = serialized.FindProperty(field).objectReferenceValue as Component;
                Assert.That(label, Is.Not.Null, field);
                Assert.That(label.transform.parent, Is.EqualTo(panel.transform), field);
            }
        }
    }
}
