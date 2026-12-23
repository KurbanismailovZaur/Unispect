using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Unispect.Editor;
using UnityEditor;
using UnityEngine;
using Fire = Unispect.Tests.ActionTestAsset.Fire;
using Frost = Unispect.Tests.ActionTestAsset.Frost;
using Object = UnityEngine.Object;

namespace Unispect.Tests
{
    internal sealed class MissingReferenceTests
    {
        [Test]
        public void RecoversReadableFieldsAndReportsDroppedBlocks()
        {
            const string data = "damage: 42\nobsolete: Copper\npoint: {x: 1, y: 2, z: 3}\n" +
                                "icon: {fileID: 0}\nother:\n  damage: 9\nitems:\n- 0\n- 1\n";
            var source = new MissingReference(123, "Retired", "Old.Game", "Abilities", data, false);
            var plan = new ReferenceTransfer(null, typeof(Frost), true, true, source);
            var frost = (Frost)plan.Create();
            Assert.That(frost.power, Is.EqualTo(42));
            Assert.That(frost.point, Is.EqualTo(new Vector3(1, 2, 3)));
            Assert.That(frost.icon, Is.Null);
            Assert.That(frost.obsolete, Is.EqualTo(11));
            Assert.That(plan.Lost, Is.EquivalentTo(new[] { "obsolete", "other", "items" }));
            Assert.That(source.Migration, Does.Contain("sourceNamespace: \"Old.Game\""));
            Assert.That(source.Migration, Does.Contain("sourceAssembly: \"Abilities\""));
            Assert.That(source.Migration, Does.Contain("sourceClassName: \"Retired\""));
        }

        [Test]
        public void InvalidOrAmbiguousValuesRemainInLossReport()
        {
            Assert.That(MissingData.TryRead("{x: 1}", typeof(Vector2), out _), Is.False);
            Assert.That(MissingData.TryRead("{fileID: 123}", typeof(Object), out _), Is.False);
            Assert.That(MissingData.TryRead("500", typeof(byte), out _), Is.False);
            Assert.That(MissingData.TryRead("0", typeof(bool), out var flag), Is.True);
            Assert.That(flag, Is.False);
            Assert.That(MissingData.TryRead("'It''s Tuesday'", typeof(string), out var text), Is.True);
            Assert.That(text, Is.EqualTo("It's Tuesday"));
        }

        [Test]
        public void MissingTypeCanBeRecoveredAndSavedWithoutModifyingOtherFields()
        {
            if (EditorSettings.serializationMode != SerializationMode.ForceText)
                Assert.Ignore("The temporary missing-type fixture requires text serialization.");

            string path = AssetDatabase.GenerateUniqueAssetPath($"Assets/UnispectTest-{Guid.NewGuid():N}.asset");
            var original = ScriptableObject.CreateInstance<ActionTestAsset>();
            bool created = false;
            try
            {
                original.score = 63;
                original.ability = new Fire { damage = 28, Radius = 18, point = new Vector3(2, 3, 5) };
                original.hidden = new Frost { power = 987 };
                AssetDatabase.CreateAsset(original, path);
                created = true;
                string yaml = File.ReadAllText(path);
                // Воспроизводим удаление класса только в новом временном ассете теста.
                string broken = yaml.Replace("class: ActionTestAsset/Fire,", "class: ActionTestAsset/Retired,");
                Assert.That(broken, Is.Not.EqualTo(yaml));
                File.WriteAllText(path, broken);
                const ImportAssetOptions import = ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate;
                AssetDatabase.ImportAsset(path, import);
                var target = AssetDatabase.LoadAssetAtPath<ActionTestAsset>(path);
                Assert.That(SerializationUtility.HasManagedReferencesWithMissingTypes(target), Is.True);
                using (var serialized = new SerializedObject(target))
                using (var session = new InspectorSession(serialized))
                {
                    var node = session.Root(typeof(ActionTestAsset).GetField(nameof(ActionTestAsset.ability)));
                    var missing = MissingReference.Find(node, 0).Single();
                    Assert.That(missing.ClassName, Does.EndWith("Retired"));
                    var recovery = new ReferenceChange(node, typeof(Frost), true, missing);
                    Assert.That(recovery.Kept, Does.Contain("damage → power"));
                    if (recovery.Lost.Count != 0)
                        Assert.Throws<InvalidOperationException>(recovery.Apply);
                    recovery.Apply(true);
                    Assert.That(((Frost)target.ability).power, Is.EqualTo(28));
                }
                AssetDatabase.SaveAssetIfDirty(target);
                Undo.ClearUndo(target);
                AssetDatabase.ImportAsset(path, import);
                var saved = AssetDatabase.LoadAssetAtPath<ActionTestAsset>(path);
                var result = (Frost)saved.ability;
                Assert.That(result.power, Is.EqualTo(28));
                Assert.That(result.Radius, Is.EqualTo(18));
                Assert.That(result.point, Is.EqualTo(new Vector3(2, 3, 5)));
                Assert.That(((Frost)saved.hidden).power, Is.EqualTo(987));
                Assert.That(saved.score, Is.EqualTo(63));
            }
            finally
            {
                if (created)
                {
                    if (AssetDatabase.LoadMainAssetAtPath(path) is Object current)
                        Undo.ClearUndo(current);
                    AssetDatabase.DeleteAsset(path);
                }
                if (original && !EditorUtility.IsPersistent(original))
                    Object.DestroyImmediate(original);
            }
        }
    }
}
