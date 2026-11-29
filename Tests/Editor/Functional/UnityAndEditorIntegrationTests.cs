using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace FerryKit.Core.Tests.Functional
{
    public class UnityAndEditorIntegrationTests
    {
        [Test]
        public void DataTable_LoadsRowsAndReportsInvalidSource()
        {
            var table = ScriptableObject.CreateInstance<TestDataTable>();
            try
            {
                Assert.That(table.Count, Is.Zero);
                Assert.That(table.Load("id,name\n1,one\n2,two"), Is.True);
                Assert.That(table.Count, Is.EqualTo(2));
                Assert.That(table[0].Id, Is.EqualTo(1));
                Assert.That(table[1].Id, Is.EqualTo(2));
                var enumerator = table.GetEnumerator();
                Assert.That(enumerator.GetType(), Is.EqualTo(typeof(List<TestDataRow>.Enumerator)));
                int enumerated = 0;
                while (enumerator.MoveNext())
                    enumerated += enumerator.Current.Id;
                Assert.That(enumerated, Is.EqualTo(3));

                LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("parse failed"));
                Assert.That(table.Load("id,name\ninvalid,row"), Is.False);
                Assert.That(table.Count, Is.EqualTo(2));
                Assert.That(table[0].Id, Is.EqualTo(1));
            }
            finally { UnityEngine.Object.DestroyImmediate(table); }
        }

        [Test]
        public void DevLog_ForwardsEditorLogsAtEverySeverity()
        {
            LogAssert.Expect(LogType.Log, "log");
            DevLog.Log("log");
            LogAssert.Expect(LogType.Warning, "warning");
            DevLog.LogWarning("warning");
            LogAssert.Expect(LogType.Error, "error");
            DevLog.LogError("error");
            LogAssert.Expect(LogType.Exception, new System.Text.RegularExpressions.Regex("boom"));
            DevLog.LogException(new InvalidOperationException("boom"));
        }

        [Test]
        public void SingletonReset_ClearsInactiveLookupCacheAndSharedQuitFlag()
        {
            Type closedBase = typeof(SingletonBase<TestRegisteredSingleton>);
            FieldInfo instance = closedBase.GetField("_instance", BindingFlags.Static | BindingFlags.NonPublic);
            MethodInfo getInstance = closedBase.GetMethod("GetInstance", BindingFlags.Static | BindingFlags.NonPublic);
            FieldInfo quitting = SingletonRegistryField("_isQuitting");
            MethodInfo resetAll = SingletonRegistryType.GetMethod("ResetRegisteredSingletons", BindingFlags.Static | BindingFlags.NonPublic);
            bool originalQuitting = (bool)quitting.GetValue(null);
            var go = new GameObject("singleton-registration");
            go.SetActive(false);
            try
            {
                // Awake never runs on this inactive object, so only the lookup can register the type for the reset.
                var component = go.AddComponent<TestRegisteredSingleton>();
                Assert.That(getInstance.Invoke(null, null), Is.SameAs(component));
                quitting.SetValue(null, true);
                resetAll.Invoke(null, null);
                Assert.That(instance.GetValue(null), Is.Null);
                Assert.That(quitting.GetValue(null), Is.False);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
                quitting.SetValue(null, originalQuitting);
            }
        }

        [Test]
        public void SingletonFallbacks_DoNotCreateOrLogOutsidePlayMode()
        {
            MethodInfo resetDynamic = typeof(SingletonBase<TestDynamicSingleton>).GetMethod("ResetStatics", BindingFlags.Static | BindingFlags.NonPublic);
            MethodInfo resetStatic = typeof(SingletonBase<TestMissingStaticSingleton>).GetMethod("ResetStatics", BindingFlags.Static | BindingFlags.NonPublic);
            FieldInfo quitting = SingletonRegistryField("_isQuitting");
            bool originalQuitting = (bool)quitting.GetValue(null);
            resetDynamic.Invoke(null, null);
            resetStatic.Invoke(null, null);
            try
            {
                // With the quit flag clear, only the Play Mode check keeps the fallbacks away from the edited scene.
                quitting.SetValue(null, false);
                Assert.That(TestDynamicSingleton.Instance, Is.Null);
                Assert.That(UnityEngine.Object.FindAnyObjectByType<TestDynamicSingleton>(FindObjectsInactive.Include), Is.Null);
                Assert.That(TestMissingStaticSingleton.Instance, Is.Null);
                LogAssert.NoUnexpectedReceived();
            }
            finally
            {
                quitting.SetValue(null, originalQuitting);
                var created = UnityEngine.Object.FindAnyObjectByType<TestDynamicSingleton>(FindObjectsInactive.Include);
                if (created != null)
                    UnityEngine.Object.DestroyImmediate(created.gameObject);
                resetDynamic.Invoke(null, null);
                resetStatic.Invoke(null, null);
            }
        }

        [UnityTest]
        public IEnumerator SingletonQuitFlag_BlocksCreationWhilePlayModeTearsDown()
            => CheckQuitDuringTeardown(reloadScripts: false);

        [UnityTest]
        public IEnumerator SingletonQuitFlag_BlocksFirstLookupAfterScriptsReloadInPlayMode()
            => CheckQuitDuringTeardown(reloadScripts: true);

        [UnityTest]
        public IEnumerator SingletonQuitFlag_HoldsWhenAnEarlierQuittingCallbackReadsAndThrows()
        {
            // Without a domain reload on entry, a callback subscribed before Play Mode stays ahead of anything subscribed on entry.
            bool optionsEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            var options = EditorSettings.enterPlayModeOptions;
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EarlierQuitCallback.Reset();
            Application.quitting += EarlierQuitCallback.OnQuitting;
            try
            {
                yield return new EnterPlayMode(expectDomainReload: false);
                QuitProbe.Reset();
                var probe = new GameObject("quit-probe").AddComponent<QuitProbe>();
                UnityEngine.Object.DontDestroyOnLoad(probe.gameObject);
                LogAssert.Expect(LogType.Exception, new System.Text.RegularExpressions.Regex("earlier quitting callback"));
                yield return new ExitPlayMode();
                yield return null;

                Assert.That(EarlierQuitCallback.Called, Is.True);
                Assert.That(EarlierQuitCallback.CreatedSingleton, Is.False, "a callback running before FerryKit's must already see the quit flag");
                Assert.That(QuitProbe.Destroyed, Is.True);
                Assert.That(QuitProbe.CreatedDuringDestroy, Is.False, "an exception in an earlier callback must not leave the flag unset");
            }
            finally
            {
                Application.quitting -= EarlierQuitCallback.OnQuitting;
                EditorSettings.enterPlayModeOptionsEnabled = optionsEnabled;
                EditorSettings.enterPlayModeOptions = options;
            }
        }

        private static IEnumerator CheckQuitDuringTeardown(bool reloadScripts)
        {
            yield return new EnterPlayMode();
            if (reloadScripts)
            {
                // Other packages in the host project may log errors while the domain reloads; only that span ignores them.
                // The test framework restores the setting after the reload, so it is turned off again before teardown is checked.
                LogAssert.ignoreFailingMessages = true;
                EditorUtility.RequestScriptReload();
                yield return new WaitForDomainReload();
                LogAssert.ignoreFailingMessages = false;
                Assert.That(Application.isPlaying, Is.True);
            }
            QuitProbe.Reset();
            var probe = new GameObject("quit-probe").AddComponent<QuitProbe>();
            // A project's own start scene may load another scene; only quitting should destroy the probe.
            UnityEngine.Object.DontDestroyOnLoad(probe.gameObject);
            yield return new ExitPlayMode();
            yield return null;

            Assert.That(QuitProbe.Destroyed, Is.True);
            Assert.That(QuitProbe.QuittingDuringDestroy, Is.True, "Application.quitting must be raised before objects are destroyed");
            Assert.That(QuitProbe.CreatedDuringDestroy, Is.False);
            // The flag outlives Play Mode in the Editor, which must not matter once back in Edit Mode.
            Assert.That(QuitProbeSingleton.Instance, Is.Null);
            Assert.That(UnityEngine.Object.FindAnyObjectByType<QuitProbeSingleton>(FindObjectsInactive.Include), Is.Null);
        }

        private static Type SingletonRegistryType => typeof(SingletonBase<TestSingleton>).Assembly.GetType("FerryKit.SingletonResetRegistry", throwOnError: true);

        private static FieldInfo SingletonRegistryField(string name) => SingletonRegistryType.GetField(name, BindingFlags.Static | BindingFlags.NonPublic);

        [Test]
        public void SingletonSearch_DiscoversInactiveInstanceCreatedAfterMiss()
        {
            Type closedBase = typeof(SingletonBase<TestSingleton>);
            MethodInfo reset = closedBase.GetMethod("ResetStatics", BindingFlags.Static | BindingFlags.NonPublic);
            MethodInfo getInstance = closedBase.GetMethod("GetInstance", BindingFlags.Static | BindingFlags.NonPublic);

            reset.Invoke(null, null);
            Assert.That(getInstance.Invoke(null, null), Is.Null);
            Assert.That(getInstance.Invoke(null, null), Is.Null);

            var go = new GameObject("singleton-fast-path");
            go.SetActive(false);
            try
            {
                var component = go.AddComponent<TestSingleton>();
                Assert.That(getInstance.Invoke(null, null), Is.SameAs(component));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
                reset.Invoke(null, null);
            }
        }

        [Test]
        public void SingletonSearch_DropsDestroyedInactiveCachedInstances()
        {
            Type closedBase = typeof(SingletonBase<TestInactiveSingleton>);
            MethodInfo reset = closedBase.GetMethod("ResetStatics", BindingFlags.Static | BindingFlags.NonPublic);
            MethodInfo getInstance = closedBase.GetMethod("GetInstance", BindingFlags.Static | BindingFlags.NonPublic);
            reset.Invoke(null, null);
            var go = new GameObject("singleton-inactive-cache");
            go.SetActive(false);
            try
            {
                var component = go.AddComponent<TestInactiveSingleton>();
                Assert.That(getInstance.Invoke(null, null), Is.SameAs(component));
                UnityEngine.Object.DestroyImmediate(go);
                Assert.That(getInstance.Invoke(null, null), Is.Null);
            }
            finally
            {
                if (go != null)
                    UnityEngine.Object.DestroyImmediate(go);
                reset.Invoke(null, null);
            }
        }

        [Test]
        public void DataImporterTypes_PreserveEditorAndSerializationContracts()
        {
            Assert.That(typeof(DataImporter).IsSubclassOf(typeof(EditorWindow)), Is.True);
            Assert.That(typeof(DataImporterSetting).GetCustomAttribute<CreateAssetMenuAttribute>(), Is.Not.Null);
            var setting = ScriptableObject.CreateInstance<DataImporterSetting>();
            var source = new TextAsset("header\nvalue");
            var table = ScriptableObject.CreateInstance<TestDataTable>();
            try
            {
                Assert.That(setting.infoList, Is.Not.Null);
                setting.infoList = new List<DataImporterSetting.Info>
                {
                    new DataImporterSetting.Info { source = source, dest = table }
                };
                var serialized = new SerializedObject(setting);
                Assert.That(serialized.FindProperty("infoList").arraySize, Is.EqualTo(1));
                Assert.That(setting.infoList[0].source, Is.SameAs(source));
                Assert.That(setting.infoList[0].dest, Is.SameAs(table));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(source);
                UnityEngine.Object.DestroyImmediate(table);
                UnityEngine.Object.DestroyImmediate(setting);
            }
        }

    }

    public sealed class TestSingleton : SingletonStatic<TestSingleton> { }

    public sealed class TestInactiveSingleton : SingletonStatic<TestInactiveSingleton> { }

    public sealed class TestRegisteredSingleton : SingletonStatic<TestRegisteredSingleton> { }

    public sealed class TestDynamicSingleton : SingletonDynamic<TestDynamicSingleton> { }

    public sealed class TestMissingStaticSingleton : SingletonStatic<TestMissingStaticSingleton> { }

    public sealed class QuitProbeSingleton : SingletonDynamic<QuitProbeSingleton> { }

    /// <summary>
    /// A quitting callback subscribed before Play Mode that reads a singleton and then throws.
    /// </summary>
    public static class EarlierQuitCallback
    {
        public static bool Called;
        public static bool CreatedSingleton;

        public static void Reset() => Called = CreatedSingleton = false;

        public static void OnQuitting()
        {
            Called = true;
            CreatedSingleton = QuitProbeSingleton.Instance != null;
            throw new InvalidOperationException("earlier quitting callback");
        }
    }

    /// <summary>
    /// Records, while Play Mode tears down, whether the quit flag was set and whether a singleton could still be created.
    /// </summary>
    public sealed class QuitProbe : MonoBehaviour
    {
        public static bool Destroyed;
        public static bool QuittingDuringDestroy;
        public static bool CreatedDuringDestroy;

        public static void Reset() => Destroyed = QuittingDuringDestroy = CreatedDuringDestroy = false;

        private void OnDestroy()
        {
            Destroyed = true;
            QuittingDuringDestroy = (bool)typeof(SingletonBase<QuitProbeSingleton>).Assembly
                .GetType("FerryKit.SingletonResetRegistry", throwOnError: true)
                .GetField("_isQuitting", BindingFlags.Static | BindingFlags.NonPublic)
                .GetValue(null);
            CreatedDuringDestroy = QuitProbeSingleton.Instance != null;
        }
    }

    public sealed class TestDataTable : DataTable<TestDataRow> { }

    [Serializable]
    public sealed class TestDataRow : ITryParsable
    {
        public int Id;
        public string Name;
        public bool TryParse(ref LineReader reader)
            => reader.TryRead(out Id) && reader.TryRead(out Name);
    }
}
