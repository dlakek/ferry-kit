using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace FerryKit.Tests
{
    public class SingletonPlayerTests
    {
        private static FieldInfo QuitFlag => typeof(SingletonBase<RootPlayerSingleton>).Assembly
            .GetType("FerryKit.SingletonResetRegistry", throwOnError: true)
            .GetField("_isQuitting", BindingFlags.Static | BindingFlags.NonPublic);

        [Test]
        public void RootSingleton_MovesToDontDestroyOnLoadScene()
        {
            var go = new GameObject("singleton-root");
            try
            {
                // Awake runs inside AddComponent in Play Mode.
                var component = go.AddComponent<RootPlayerSingleton>();
                Assert.That(go.scene.name, Is.EqualTo("DontDestroyOnLoad"));
                Assert.That(RootPlayerSingleton.Instance, Is.SameAs(component));
            }
            finally { Object.DestroyImmediate(go); }
        }

        [UnityTest]
        public IEnumerator FirstAwakenedInstance_ReplacesInactiveInstanceCachedByLookup()
        {
            var inactive = new GameObject("singleton-inactive");
            inactive.SetActive(false);
            GameObject active = null;
            try
            {
                // Lookups include inactive objects, so the cache can hold an instance that has not run Awake.
                var cached = inactive.AddComponent<LookupPlayerSingleton>();
                Assert.That(LookupPlayerSingleton.Instance, Is.SameAs(cached));

                active = new GameObject("singleton-active");
                var awakened = active.AddComponent<LookupPlayerSingleton>();
                yield return null;
                Assert.That(awakened != null, Is.True, "the first instance to run Awake must not destroy itself");
                Assert.That(LookupPlayerSingleton.Instance, Is.SameAs(awakened));

                // The cached instance becomes the duplicate once it wakes up.
                inactive.SetActive(true);
                yield return null;
                Assert.That(cached == null, Is.True);
                Assert.That(LookupPlayerSingleton.Instance, Is.SameAs(awakened));
            }
            finally
            {
                if (inactive != null)
                    Object.DestroyImmediate(inactive);
                if (active != null)
                    Object.DestroyImmediate(active);
            }
        }

        [UnityTest]
        public IEnumerator ActiveInstanceCachedByLookup_KeepsItsPlaceAmongDuplicates()
        {
            var parent = new GameObject("singleton-duplicates");
            parent.SetActive(false);
            try
            {
                var first = AddUnderInactiveParent(parent, "duplicate-a");
                var second = AddUnderInactiveParent(parent, "duplicate-b");
                // Neither has run Awake yet, as in a scene where another script reads Instance first.
                var cached = DuplicatePlayerSingleton.Instance;
                Assert.That(cached, Is.SameAs(first).Or.SameAs(second));

                parent.SetActive(true);
                yield return null;
                Assert.That(cached != null, Is.True, "the instance handed out by the lookup must survive");
                Assert.That(DuplicatePlayerSingleton.Instance, Is.SameAs(cached));
                Assert.That((cached == first ? second : first) == null, Is.True);
            }
            finally { Object.DestroyImmediate(parent); }
        }

        [Test]
        public void QuitFlag_BlocksDynamicCreationInPlayMode()
        {
            bool original = (bool)QuitFlag.GetValue(null);
            try
            {
                QuitFlag.SetValue(null, true);
                Assert.That(DynamicPlayerSingleton.Instance, Is.Null);
                Assert.That(Object.FindAnyObjectByType<DynamicPlayerSingleton>(FindObjectsInactive.Include), Is.Null);

                QuitFlag.SetValue(null, false);
                Assert.That(DynamicPlayerSingleton.Instance, Is.Not.Null);
            }
            finally
            {
                QuitFlag.SetValue(null, original);
                var created = Object.FindAnyObjectByType<DynamicPlayerSingleton>(FindObjectsInactive.Include);
                if (created != null)
                    Object.DestroyImmediate(created.gameObject);
            }
        }

        [Test]
        public void QuitMessage_SetsSharedQuitFlag()
        {
            bool original = (bool)QuitFlag.GetValue(null);
            var go = new GameObject("singleton-quit-message");
            try
            {
                go.AddComponent<QuitMessagePlayerSingleton>();
                QuitFlag.SetValue(null, false);
                // A domain reload during Play Mode drops the Application.quitting subscription, but Unity still sends this message.
                go.SendMessage("OnApplicationQuit");
                Assert.That((bool)QuitFlag.GetValue(null), Is.True);
            }
            finally
            {
                QuitFlag.SetValue(null, original);
                Object.DestroyImmediate(go);
            }
        }

        private static DuplicatePlayerSingleton AddUnderInactiveParent(GameObject parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent.transform);
            return go.AddComponent<DuplicatePlayerSingleton>();
        }
    }

    public sealed class RootPlayerSingleton : SingletonStatic<RootPlayerSingleton> { }

    public sealed class LookupPlayerSingleton : SingletonStatic<LookupPlayerSingleton> { }

    public sealed class DuplicatePlayerSingleton : SingletonStatic<DuplicatePlayerSingleton> { }

    public sealed class DynamicPlayerSingleton : SingletonDynamic<DynamicPlayerSingleton> { }

    public sealed class QuitMessagePlayerSingleton : SingletonStatic<QuitMessagePlayerSingleton> { }
}
