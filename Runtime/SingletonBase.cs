using FerryKit.Core;
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace FerryKit
{
    /// <summary>
    /// Contains shared singleton lifecycle, duplicate destruction, lookup, and application-quit handling.
    /// Do not inherit directly; instead, inherit from <see cref="SingletonDynamic{T}"/> or <see cref="SingletonStatic{T}"/>.
    /// The cached lookup stays on an inlineable hot path while search, creation, and logging remain cold paths.
    /// Place singletons on root objects: Unity applies DontDestroyOnLoad only to roots, so a nested singleton is unloaded with its scene.
    /// </summary>
    public abstract class SingletonBase<T> : MonoBehaviour where T : SingletonBase<T>
    {
        private static T _instance;

        private bool _isAwake;

        protected virtual void OnAwake() { }
        protected virtual void OnBeforeDestroy() { }

        private void Awake()
        {
            SingletonResetRegistry.Register<T>();
            // A lookup can cache an instance before its Awake. An active one keeps its place because its Awake follows in this activation,
            // but an inactive one may never wake, so the first instance to run Awake replaces it.
            if (_instance != null && _instance != this && (_instance._isAwake || _instance.gameObject.activeInHierarchy))
            {
                Destroy(gameObject);
                return;
            }
            _instance = this as T;
            _isAwake = true;
            DontDestroyOnLoad(gameObject);
            OnAwake();
        }

        private void OnDestroy()
        {
            if (_instance != this)
                return;

            _instance = null;
            OnBeforeDestroy();
        }

        // Unity also sends this message if an earlier Application.quitting subscriber throws.
        private void OnApplicationQuit() => SingletonResetRegistry.MarkQuitting();

        internal static void ResetStatics() => _instance = null;

        // Inactive objects can be destroyed before Awake/OnDestroy; reject detached Unity objects too.
        [MethodImpl(Opt.Inline)]
        private protected static T GetInstance() => _instance == null ? FindAndRegisterInstance() : _instance;

        /// <summary>
        /// Keeps the scene search out of the inlined getter. An inactive instance found here has not run Awake,
        /// so the type is registered for the static reset here as well.
        /// </summary>
        [MethodImpl(Opt.NoInline)]
        private static T FindAndRegisterInstance()
        {
            SingletonResetRegistry.Register<T>();
            return _instance = FindAnyObjectByType<T>(FindObjectsInactive.Include);
        }

        /// <summary>
        /// To enable instance getter inlining optimization, the cold path logic is separated into a separate function.
        /// Outside Play Mode nothing is created, since Awake does not run there and the object would only be added to the edited scene.
        /// </summary>
        [MethodImpl(Opt.NoInline)]
        private protected static T FallbackToCreateInstance()
        {
            if (Application.isPlaying && !SingletonResetRegistry.IsQuitting)
            {
                new GameObject(typeof(T).Name).AddComponent<T>(); // Awake is called within AddComponent and _instance is set.
            }
            return _instance;
        }

        /// <summary>
        /// A missing instance is only an error in Play Mode; Edit Mode code may run before the scene holds one.
        /// </summary>
        [MethodImpl(Opt.NoInline)]
        private protected static T FallbackToLogging()
        {
            if (Application.isPlaying && !SingletonResetRegistry.IsQuitting)
            {
                DevLog.LogError($"'{typeof(T)}' is missing in the scene! this singleton does not auto-create.");
            }
            return _instance;
        }
    }

    /// <summary>
    /// [Dynamic creation version]
    /// If an instance doesn't exist in Play Mode, a new GameObject is automatically created and attached.
    /// Suitable for manager objects that don't require a prefab.
    /// </summary>
    public abstract class SingletonDynamic<T> : SingletonBase<T> where T : SingletonDynamic<T>
    {
        public static T Instance
        {
            [MethodImpl(Opt.Inline)]
            get => GetInstance() ?? FallbackToCreateInstance();
        }
    }

    /// <summary>
    /// [Static version]
    /// If there is no GameObject placed in the scene, it will not be automatically created and will return null.
    /// Suitable for manager objects that require data connection via the Inspector.
    /// </summary>
    public abstract class SingletonStatic<T> : SingletonBase<T> where T : SingletonStatic<T>
    {
        public static T Instance
        {
            [MethodImpl(Opt.Inline)]
            get => GetInstance() ?? FallbackToLogging();
        }
    }

    /// <summary>
    /// Tracks initialized singleton types and the shared application-quit state, and resets them during subsystem registration,
    /// including when Unity enters Play Mode with domain reload disabled.
    /// </summary>
    internal static class SingletonResetRegistry
    {
        private static readonly List<Action> _resetters = new();
        private static bool _isQuitting;
        private static bool _isQuitSubscribed;

        /// <summary>
        /// Set when the application starts quitting, before objects are destroyed, so that no singleton is created during teardown.
        /// The flag is shared by every singleton type, including types that never had an instance to receive a quit message.
        /// In the Editor it stays set after Play Mode ends, which is harmless because the fallbacks only act in Play Mode
        /// and entering Play Mode clears it.
        /// </summary>
        internal static bool IsQuitting => _isQuitting;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetRegisteredSingletons()
        {
            _isQuitting = false;
            SubscribeToQuit();
            foreach (var resetter in _resetters)
            {
                resetter();
            }
        }

        // Subscribes once per domain. Subscribing again would move the handler behind callbacks added since, which could then
        // read a singleton before the flag is set. A domain reload clears both the event and this field.
        private static void SubscribeToQuit()
        {
            if (_isQuitSubscribed)
                return;

            _isQuitSubscribed = true;
            Application.quitting += MarkQuitting;
        }

#if UNITY_EDITOR
        // Runs after every domain reload, including a script reload during Play Mode, which subsystem registration does not repeat.
        [UnityEditor.InitializeOnLoadMethod]
        private static void SubscribeInEditor()
        {
            SubscribeToQuit();
            UnityEditor.EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        }

        // Exiting Play Mode is announced before teardown and before any quitting callback, so an earlier callback that reads
        // a singleton or throws cannot get ahead of the flag in the Editor.
        private static void OnPlayModeStateChanged(UnityEditor.PlayModeStateChange state)
        {
            if (state == UnityEditor.PlayModeStateChange.ExitingPlayMode)
            {
                MarkQuitting();
            }
        }
#endif

        internal static void MarkQuitting() => _isQuitting = true;

        internal static void Register<T>() where T : SingletonBase<T>
        {
            if (Registration<T>.IsRegistered)
                return;

            Registration<T>.IsRegistered = true;
            _resetters.Add(SingletonBase<T>.ResetStatics);
        }

        private static class Registration<T>
        {
            internal static bool IsRegistered { get; set; }
        }
    }
}
